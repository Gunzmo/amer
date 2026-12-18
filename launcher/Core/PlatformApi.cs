using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AmerLauncher.Core
{
    public static class PlatformApi
    {
        public readonly struct ScreenSize
        {
            public int Width { get; }
            public int Height { get; }
            public ScreenSize(int width, int height) { Width = width; Height = height; }
        }

        public struct MemoryStatus
        {
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
        }

        public sealed class GpuInfo
        {
            public string Name = "Unknown GPU";
            public uint VendorId = 0;
            public ulong VramBytes = 0;
            public double VramGB => VramBytes / (1024.0 * 1024.0 * 1024.0);
            public bool IsNvidia => VendorId == 0x10DE;
            public bool IsAmd => VendorId == 0x1002;
            public bool IsIntel => VendorId == 0x8086;

            public bool IsNvidiaAdaOrNewer
            {
                get
                {
                    if (!IsNvidia || string.IsNullOrEmpty(Name)) return false;
                    return Regex.IsMatch(Name, @"\bRTX\s*(?:40|50|60)\d{2}\b|\bAda\b|\bBlackwell\b", RegexOptions.IgnoreCase);
                }
            }

            public bool IsGtx16
            {
                get
                {
                    if (!IsNvidia || string.IsNullOrEmpty(Name)) return false;
                    return Regex.IsMatch(Name, @"\bGTX\s*16\d{2}\b", RegexOptions.IgnoreCase);
                }
            }

            public bool IsLegacyNoMesh
            {
                get
                {
                    if (string.IsNullOrEmpty(Name)) return false;
                    if (IsNvidia)
                        return Regex.IsMatch(Name, @"\bGTX\s*(?:9\d{2}|10\d{2})\b|\bGT\s*10\d{2}\b|\bTITAN\s*(?:Xp|X|V)\b|\bQuadro\s*(?:P\d+|M\d+|GV100)\b|\bMX\s*\d{3}\b", RegexOptions.IgnoreCase);
                    if (IsAmd)
                        return Regex.IsMatch(Name, @"\bRX\s*(?:4\d{2}|5\d{2}|5\d{3})\b|\bRadeon\s*(?:VII|Vega)\b", RegexOptions.IgnoreCase);
                    return false;
                }
            }

            public string RecommendedGpuMode
            {
                get
                {
                    if (IsLegacyNoMesh) return "Legacy (GTX 10xx)";
                    if (IsGtx16) return "No-RT (GTX 16xx)";
                    return "Standard (RTX / RX 6000+)";
                }
            }

            public bool IsLowVram => VramBytes > 0 && VramBytes <= 6800UL * 1024UL * 1024UL;
            public bool Is8GbVram => VramBytes > 6800UL * 1024UL * 1024UL && VramBytes <= 9200UL * 1024UL * 1024UL;
            public bool IsMidOrLowVram => VramBytes > 0 && VramBytes <= 10800UL * 1024UL * 1024UL;

            public string RecommendedVramMode
            {
                get
                {
                    if (IsLowVram) return "6 GB";
                    if (Is8GbVram) return "8 GB";
                    return "Off";
                }
            }
        }

        // ====================================================================
        // Process Window Hiding (Compile Shaders)
        // ====================================================================
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        public static int HideProcessWindows(int pid)
        {
            if (OperatingSystem.IsWindows())
            {
                int hidden = 0;
                try
                {
                    EnumWindows((h, l) =>
                    {
                        GetWindowThreadProcessId(h, out uint owner);
                        if (owner == (uint)pid && IsWindowVisible(h)) { ShowWindow(h, 0); hidden++; }
                        return true;
                    }, IntPtr.Zero);
                }
                catch { }
                return hidden;
            }

            if (OperatingSystem.IsLinux())
            {
                try
                {
                    string outp = RunCommandCapture("xdotool", $"search --pid {pid} windowunmap", 500);
                    return string.IsNullOrWhiteSpace(outp) ? 0 : 1;
                }
                catch { }
            }
            return 0;
        }

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        public static void TrimWorkingSet()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                if (OperatingSystem.IsWindows())
                    SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }

        // ====================================================================
        // System Memory Status
        // ====================================================================
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public static MemoryStatus GetMemoryStatus()
        {
            if (OperatingSystem.IsWindows())
            {
                var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                GlobalMemoryStatusEx(ref ms);
                return new MemoryStatus
                {
                    TotalPhys = ms.ullTotalPhys,
                    AvailPhys = ms.ullAvailPhys,
                    TotalPageFile = ms.ullTotalPageFile,
                    AvailPageFile = ms.ullAvailPageFile
                };
            }

            if (OperatingSystem.IsLinux() && File.Exists("/proc/meminfo"))
            {
                try
                {
                    ulong memTotalKb = 0, memAvailKb = 0, memFreeKb = 0, buffersKb = 0, cachedKb = 0, swapTotalKb = 0, swapFreeKb = 0;
                    foreach (string line in File.ReadAllLines("/proc/meminfo"))
                    {
                        int colon = line.IndexOf(':');
                        if (colon <= 0) continue;
                        string key = line[..colon].Trim();
                        string rest = line[(colon + 1)..].Trim();
                        int sp = rest.IndexOf(' ');
                        string numStr = sp > 0 ? rest[..sp] : rest;
                        if (!ulong.TryParse(numStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong kb)) continue;
                        switch (key)
                        {
                            case "MemTotal": memTotalKb = kb; break;
                            case "MemAvailable": memAvailKb = kb; break;
                            case "MemFree": memFreeKb = kb; break;
                            case "Buffers": buffersKb = kb; break;
                            case "Cached": cachedKb = kb; break;
                            case "SwapTotal": swapTotalKb = kb; break;
                            case "SwapFree": swapFreeKb = kb; break;
                        }
                    }
                    if (memAvailKb == 0) memAvailKb = memFreeKb + buffersKb + cachedKb;
                    return new MemoryStatus
                    {
                        TotalPhys = memTotalKb * 1024UL,
                        AvailPhys = memAvailKb * 1024UL,
                        TotalPageFile = (memTotalKb + swapTotalKb) * 1024UL,
                        AvailPageFile = (memAvailKb + swapFreeKb) * 1024UL
                    };
                }
                catch { }
            }

            return new MemoryStatus
            {
                TotalPhys = 16UL * 1024 * 1024 * 1024,
                AvailPhys = 8UL * 1024 * 1024 * 1024,
                TotalPageFile = 32UL * 1024 * 1024 * 1024,
                AvailPageFile = 24UL * 1024 * 1024 * 1024
            };
        }

        // ====================================================================
        // Display Resolution & Refresh Rate
        // ====================================================================
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODEW
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public uint dmFields;
            public int dmPositionX, dmPositionY;
            public uint dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsExW(string lpszDeviceName, ref DEVMODEW lpDevMode, IntPtr hwnd, uint dwflags, IntPtr lParam);

        private static string _linuxPrimaryOutput = "";

        public static int GetCurrentHz()
        {
            if (OperatingSystem.IsWindows())
            {
                var dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW)) };
                return EnumDisplaySettingsW(null, -1, ref dm) ? (int)dm.dmDisplayFrequency : 60;
            }

            if (OperatingSystem.IsLinux())
            {
                var info = QueryXrandrPrimary();
                if (info.Hz > 0) return info.Hz;
            }
            return 60;
        }

        public static ScreenSize GetCurrentResolution(ScreenSize? avaloniaFallback = null)
        {
            if (OperatingSystem.IsWindows())
            {
                var dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW)) };
                if (EnumDisplaySettingsW(null, -1, ref dm) && dm.dmPelsWidth > 0 && dm.dmPelsHeight > 0)
                    return new ScreenSize((int)dm.dmPelsWidth, (int)dm.dmPelsHeight);
            }

            if (OperatingSystem.IsLinux())
            {
                var info = QueryXrandrPrimary();
                if (info.Width > 0 && info.Height > 0)
                    return new ScreenSize(info.Width, info.Height);

                if (avaloniaFallback.HasValue && avaloniaFallback.Value.Width > 0 && avaloniaFallback.Value.Height > 0)
                    return avaloniaFallback.Value;

                try
                {
                    if (Directory.Exists("/sys/class/drm"))
                    {
                        foreach (string statusFile in Directory.EnumerateFiles("/sys/class/drm", "status", SearchOption.AllDirectories))
                        {
                            string st = File.ReadAllText(statusFile).Trim();
                            if (!string.Equals(st, "connected", StringComparison.OrdinalIgnoreCase)) continue;
                            string modesFile = Path.Combine(Path.GetDirectoryName(statusFile)!, "modes");
                            if (!File.Exists(modesFile)) continue;
                            string first = File.ReadLines(modesFile).FirstOrDefault() ?? "";
                            var m = Regex.Match(first, @"^(\d+)x(\d+)");
                            if (m.Success && int.TryParse(m.Groups[1].Value, out int w) && int.TryParse(m.Groups[2].Value, out int h))
                                return new ScreenSize(w, h);
                        }
                    }
                }
                catch { }
            }

            return avaloniaFallback ?? new ScreenSize(1920, 1080);
        }

        public static bool SetTempHz(uint targetHz)
        {
            if (OperatingSystem.IsWindows())
            {
                var dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW)) };
                if (!EnumDisplaySettingsW(null, -1, ref dm)) return false;
                dm.dmDisplayFrequency = targetHz;
                dm.dmFields = 0x00400000;
                return ChangeDisplaySettingsExW(null, ref dm, IntPtr.Zero, 0x00000004, IntPtr.Zero) == 0;
            }

            if (OperatingSystem.IsLinux())
            {
                if (string.IsNullOrEmpty(_linuxPrimaryOutput)) QueryXrandrPrimary();
                if (!string.IsNullOrEmpty(_linuxPrimaryOutput))
                {
                    try
                    {
                        string res = RunCommandCapture("xrandr", $"--output {_linuxPrimaryOutput} --rate {targetHz}", 2000);
                        return res != null;
                    }
                    catch { }
                }
            }
            return false;
        }

        public static void RestoreDefaultHz()
        {
            if (OperatingSystem.IsWindows())
            {
                var dm = new DEVMODEW();
                ChangeDisplaySettingsExW(null, ref dm, IntPtr.Zero, 0, IntPtr.Zero);
            }
        }

        private static (int Width, int Height, int Hz) QueryXrandrPrimary()
        {
            try
            {
                string xrandr = RunCommandCapture("xrandr", "--current", 1500);
                if (string.IsNullOrEmpty(xrandr)) return (0, 0, 0);
                string currentOut = "";
                bool isPrimary = false;
                int fallbackW = 0, fallbackH = 0, fallbackHz = 0;

                foreach (string raw in xrandr.Split('\n'))
                {
                    if (!char.IsWhiteSpace(raw.FirstOrDefault()))
                    {
                        var om = Regex.Match(raw, @"^(\S+)\s+connected\b(.*)$");
                        if (om.Success)
                        {
                            currentOut = om.Groups[1].Value;
                            isPrimary = om.Groups[2].Value.Contains("primary", StringComparison.OrdinalIgnoreCase);
                        }
                        else
                        {
                            currentOut = "";
                            isPrimary = false;
                        }
                        continue;
                    }
                    if (string.IsNullOrEmpty(currentOut)) continue;
                    var mm = Regex.Match(raw, @"^\s+(\d+)x(\d+)\s+.*?\b([0-9]+(?:\.[0-9]+)?)\*");
                    if (mm.Success && int.TryParse(mm.Groups[1].Value, out int w) && int.TryParse(mm.Groups[2].Value, out int h)
                        && double.TryParse(mm.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double hzD))
                    {
                        int hz = (int)Math.Round(hzD);
                        if (isPrimary)
                        {
                            _linuxPrimaryOutput = currentOut;
                            return (w, h, hz);
                        }
                        if (fallbackW == 0)
                        {
                            _linuxPrimaryOutput = currentOut;
                            fallbackW = w; fallbackH = h; fallbackHz = hz;
                        }
                    }
                }
                return (fallbackW, fallbackH, fallbackHz);
            }
            catch { return (0, 0, 0); }
        }

        // ====================================================================
        // GPU Detection (DXGI on Windows, nvidia-smi / sysfs / vulkaninfo / lspci on Linux)
        // ====================================================================
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint VendorId, DeviceId, SubSysId, Revision;
            public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            public ulong AdapterLuid;
            public uint Flags;
        }

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1Delegate(IntPtr factory, uint index, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDesc1Delegate(IntPtr adapter, out DXGI_ADAPTER_DESC1 desc);

        public static GpuInfo DetectPrimaryGpu()
        {
            if (OperatingSystem.IsWindows())
                return DetectPrimaryGpuWindows();
            if (OperatingSystem.IsLinux())
                return DetectPrimaryGpuLinux();
            return new GpuInfo();
        }

        private static GpuInfo DetectPrimaryGpuWindows()
        {
            var best = new GpuInfo();
            var iidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            IntPtr factory = IntPtr.Zero;
            try
            {
                if (CreateDXGIFactory1(ref iidFactory1, out factory) != 0 || factory == IntPtr.Zero) return best;
                IntPtr vtbl = Marshal.ReadIntPtr(factory);
                var enumAdapters = (EnumAdapters1Delegate)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtbl, 12 * IntPtr.Size), typeof(EnumAdapters1Delegate));
                for (uint i = 0; i < 16; i++)
                {
                    IntPtr adapter = IntPtr.Zero;
                    if (enumAdapters(factory, i, out adapter) != 0 || adapter == IntPtr.Zero) break;
                    try
                    {
                        IntPtr aVtbl = Marshal.ReadIntPtr(adapter);
                        var getDesc = (GetDesc1Delegate)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(aVtbl, 10 * IntPtr.Size), typeof(GetDesc1Delegate));
                        if (getDesc(adapter, out DXGI_ADAPTER_DESC1 desc) == 0 && (desc.Flags & 2) == 0)
                        {
                            ulong vram = desc.DedicatedVideoMemory.ToUInt64();
                            if (vram > best.VramBytes || (best.VramBytes == 0 && !string.IsNullOrEmpty(desc.Description)))
                            {
                                best.Name = (desc.Description ?? "GPU").Trim();
                                best.VendorId = desc.VendorId;
                                best.VramBytes = vram;
                            }
                        }
                    }
                    finally { Marshal.Release(adapter); }
                }
            }
            catch { }
            finally { if (factory != IntPtr.Zero) Marshal.Release(factory); }
            return best;
        }

        private static GpuInfo DetectPrimaryGpuLinux()
        {
            var best = new GpuInfo();

            // 1. Try nvidia-smi for exact NVIDIA GPU name & VRAM
            try
            {
                string nvOut = RunCommandCapture("nvidia-smi", "--query-gpu=name,memory.total --format=csv,noheader,nounits", 1500);
                if (!string.IsNullOrWhiteSpace(nvOut))
                {
                    foreach (string line in nvOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        int comma = line.LastIndexOf(',');
                        if (comma <= 0) continue;
                        string name = line[..comma].Trim();
                        if (ulong.TryParse(line[(comma + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong mb))
                        {
                            ulong bytes = mb * 1024UL * 1024UL;
                            if (bytes > best.VramBytes)
                            {
                                best.Name = name;
                                best.VendorId = 0x10DE;
                                best.VramBytes = bytes;
                            }
                        }
                    }
                }
            }
            catch { }

            // 2. Scan /sys/class/drm/card* for AMD/Intel/NVIDIA sysfs + lspci
            try
            {
                if (Directory.Exists("/sys/class/drm"))
                {
                    foreach (string cardDir in Directory.GetDirectories("/sys/class/drm", "card*"))
                    {
                        string cardName = Path.GetFileName(cardDir);
                        if (!Regex.IsMatch(cardName, @"^card\d+$")) continue;
                        string devDir = Path.Combine(cardDir, "device");
                        string vendorPath = Path.Combine(devDir, "vendor");
                        if (!File.Exists(vendorPath)) continue;

                        string vendorHex = File.ReadAllText(vendorPath).Trim();
                        if (vendorHex.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                            vendorHex = vendorHex[2..];
                        if (!uint.TryParse(vendorHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint vendorId))
                            continue;

                        ulong vram = 0;
                        string vramPath = Path.Combine(devDir, "mem_info_vram_total");
                        if (File.Exists(vramPath) && ulong.TryParse(File.ReadAllText(vramPath).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong sysVram))
                            vram = sysVram;

                        string gpuName = "";
                        string ueventPath = Path.Combine(devDir, "uevent");
                        if (File.Exists(ueventPath))
                        {
                            string slot = "";
                            foreach (string ul in File.ReadAllLines(ueventPath))
                            {
                                if (ul.StartsWith("PCI_SLOT_NAME=", StringComparison.Ordinal))
                                {
                                    slot = ul["PCI_SLOT_NAME=".Length..].Trim();
                                    break;
                                }
                            }
                            if (!string.IsNullOrEmpty(slot))
                            {
                                string lspci = RunCommandCapture("lspci", $"-s {slot}", 1200);
                                if (!string.IsNullOrWhiteSpace(lspci))
                                {
                                    int c = lspci.IndexOf(": ", StringComparison.Ordinal);
                                    if (c > 0)
                                    {
                                        string rawDesc = lspci[(c + 2)..].Trim();
                                        var bm = Regex.Match(rawDesc, @"\[([^\[\]]+)\]\s*(?:\(rev [^)]+\))?$");
                                        gpuName = bm.Success ? bm.Groups[1].Value.Trim() : Regex.Replace(rawDesc, @"\s*\(rev [^)]+\)$", "").Trim();
                                    }
                                }
                            }
                        }

                        if (string.IsNullOrEmpty(gpuName))
                        {
                            gpuName = vendorId == 0x10DE ? "NVIDIA GPU" : (vendorId == 0x1002 ? "AMD Radeon GPU" : (vendorId == 0x8086 ? "Intel Graphics" : "Linux GPU"));
                        }

                        if (vram > best.VramBytes || (best.VramBytes == 0 && best.VendorId == 0))
                        {
                            best.Name = gpuName;
                            best.VendorId = vendorId;
                            best.VramBytes = vram;
                        }
                    }
                }
            }
            catch { }

            // 3. Fallback / refine name via vulkaninfo --summary
            if (best.Name == "Unknown GPU" || best.VramBytes == 0)
            {
                try
                {
                    string vk = RunCommandCapture("vulkaninfo", "--summary", 2000);
                    if (!string.IsNullOrWhiteSpace(vk))
                    {
                        uint curVendor = 0;
                        string curName = "";
                        bool isDiscrete = false;
                        foreach (string raw in vk.Split('\n'))
                        {
                            string line = raw.Trim();
                            if (line.StartsWith("vendorID", StringComparison.OrdinalIgnoreCase))
                            {
                                var m = Regex.Match(line, @"0x([0-9A-Fa-f]+)");
                                if (m.Success) uint.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out curVendor);
                            }
                            else if (line.StartsWith("deviceType", StringComparison.OrdinalIgnoreCase))
                            {
                                isDiscrete = line.Contains("DISCRETE_GPU", StringComparison.OrdinalIgnoreCase);
                            }
                            else if (line.StartsWith("deviceName", StringComparison.OrdinalIgnoreCase))
                            {
                                int eq = line.IndexOf('=');
                                if (eq > 0) curName = line[(eq + 1)..].Trim();
                                if (!string.IsNullOrEmpty(curName) && !curName.Contains("llvmpipe", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (isDiscrete || best.Name == "Unknown GPU")
                                    {
                                        best.Name = curName;
                                        if (curVendor != 0) best.VendorId = curVendor;
                                        if (isDiscrete) break;
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            return best;
        }

        // ====================================================================
        // Registry / Virtual Memory / OS Helpers
        // ====================================================================
        public static bool HasHighPerfGpuPref(string larpExe)
        {
            if (!OperatingSystem.IsWindows()) return true;
            try
            {
                using RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences");
                if (k == null) return false;
                string v = k.GetValue(Path.GetFullPath(larpExe)) as string;
                return !string.IsNullOrEmpty(v) && v.IndexOf("GpuPreference=2", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        public static void EnsureHighPerfGpuSilent(string larpExe)
        {
            if (!OperatingSystem.IsWindows()) return;
            try
            {
                using RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences");
                k?.SetValue(Path.GetFullPath(larpExe), "GpuPreference=2;SwapEffectUpgradeEnable=1;", RegistryValueKind.String);
            }
            catch { }
        }

        public static void QueryVirtualMemoryStatus(out bool missing, out bool lowCommit, out long totalPhysMb, out long commitLimitMb, out long pageFileMb, out string summary, out string heroMsg)
        {
            MemoryStatus ms = GetMemoryStatus();
            totalPhysMb = (long)(ms.TotalPhys >> 20);
            commitLimitMb = (long)(ms.TotalPageFile >> 20);
            pageFileMb = Math.Max(0L, commitLimitMb - totalPhysMb);

            if (OperatingSystem.IsWindows())
            {
                bool hasExistingReg = false;
                try
                {
                    using RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management");
                    if (k != null)
                    {
                        if (k.GetValue("ExistingPageFiles") is string[] ex && ex.Any(s => !string.IsNullOrWhiteSpace(s)))
                            hasExistingReg = true;
                    }
                }
                catch { hasExistingReg = pageFileMb >= 1024; }

                missing = !hasExistingReg || pageFileMb < 1024;
                lowCommit = !missing && ((totalPhysMb <= 17408 && commitLimitMb < 28672) || commitLimitMb < 24576);

                double pfGb = pageFileMb / 1024.0;
                double commitGb = commitLimitMb / 1024.0;
                if (missing)
                {
                    summary = "Missing! (0 GB)";
                    heroMsg = "No Windows Paging File detected (causes OOM crashes/stalls) \u2014 click Fix Pagefile.";
                }
                else if (lowCommit)
                {
                    summary = string.Format(CultureInfo.InvariantCulture, "Low ({0:F0}G PF / {1:F0}G)", pfGb, commitGb);
                    heroMsg = string.Format(CultureInfo.InvariantCulture, "Low Windows Pagefile / Commit Limit ({0:F0} GB) \u2014 click Fix Pagefile (24-32 GB recommended).", commitGb);
                }
                else
                {
                    summary = string.Format(CultureInfo.InvariantCulture, "{0:F0}G PF / {1:F0}G OK", pfGb, commitGb);
                    heroMsg = "";
                }
                return;
            }

            // Linux: /proc/meminfo swap + commit limit
            double swapGb = pageFileMb / 1024.0;
            double totalCommitGb = commitLimitMb / 1024.0;
            missing = pageFileMb < 1024;
            lowCommit = !missing && ((totalPhysMb <= 17408 && commitLimitMb < 28672) || commitLimitMb < 24576);

            if (missing)
            {
                summary = "Missing! (0 GB)";
                heroMsg = "No Linux Swap detected (causes OOM crashes/stalls) \u2014 click Fix Swap.";
            }
            else if (lowCommit)
            {
                summary = string.Format(CultureInfo.InvariantCulture, "Low ({0:F0}G Swap / {1:F0}G)", swapGb, totalCommitGb);
                heroMsg = string.Format(CultureInfo.InvariantCulture, "Low Linux Swap / Commit Limit ({0:F0} GB) \u2014 click Fix Swap (24-32 GB total recommended).", totalCommitGb);
            }
            else
            {
                summary = string.Format(CultureInfo.InvariantCulture, "{0:F0}G Swap / {1:F0}G OK", swapGb, totalCommitGb);
                heroMsg = "";
            }
        }

        // ====================================================================
        // Process & Shell Launch Helpers
        // ====================================================================
        public static string ResolveLarpBinary(string larpRoot, bool isLegacyBin, string gameDir = null)
        {
            string relWin = isLegacyBin ? Path.Combine("bin", "legacy", "larp-legacy.exe") : Path.Combine("bin", "larp.exe");
            string relNative = isLegacyBin ? Path.Combine("bin", "legacy", "larp-legacy") : Path.Combine("bin", "larp");

            var roots = new List<string>();
            if (!string.IsNullOrWhiteSpace(gameDir)) roots.Add(gameDir);
            if (!string.IsNullOrWhiteSpace(larpRoot)) roots.Add(larpRoot);

            if (OperatingSystem.IsWindows())
            {
                foreach (string r in roots)
                {
                    string p = Path.Combine(r, relWin);
                    if (File.Exists(p)) return p;
                }
                return Path.Combine(larpRoot, relWin);
            }

            // On Linux: prefer native binary if present, else fall back to .exe (run via Wine/Proton)
            foreach (string r in roots)
            {
                string nativePath = Path.Combine(r, relNative);
                if (File.Exists(nativePath)) return nativePath;
            }
            foreach (string r in roots)
            {
                string exePath = Path.Combine(r, relWin);
                if (File.Exists(exePath)) return exePath;
            }
            return Path.Combine(larpRoot, relWin);
        }

        public static bool HasValidProtonBin(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            string d = dir.Trim().TrimEnd('\\', '/');
            return File.Exists(Path.Combine(d, "wine")) && File.Exists(Path.Combine(d, "wineserver"));
        }

        public static string ResolveProtonBinDir(string picked)
        {
            if (string.IsNullOrWhiteSpace(picked)) return null;
            string p = picked.Trim().TrimEnd('\\', '/');
            foreach (string candidate in new[]
            {
                p,
                Path.Combine(p, "files", "bin"),
                Path.Combine(p, "dist", "bin"),
                Path.Combine(p, "bin")
            })
            {
                if (HasValidProtonBin(candidate)) return candidate;
            }
            return null;
        }

        public static string AutoDetectProtonBinPath()
        {
            if (!OperatingSystem.IsLinux()) return "";
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrEmpty(home)) return "";

            var roots = new[]
            {
                Path.Combine(home, ".local", "share", "Steam", "steamapps", "common"),
                Path.Combine(home, ".steam", "steam", "steamapps", "common"),
                Path.Combine(home, ".steam", "root", "compatibilitytools.d"),
                Path.Combine(home, ".local", "share", "Steam", "compatibilitytools.d"),
                "/usr/share/steam/compatibilitytools.d"
            };

            var found = new List<string>();
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    foreach (string dir in Directory.GetDirectories(root))
                    {
                        string name = Path.GetFileName(dir);
                        if (!name.Contains("Proton", StringComparison.OrdinalIgnoreCase) && !root.EndsWith("compatibilitytools.d", StringComparison.Ordinal))
                            continue;
                        string bin = ResolveProtonBinDir(dir);
                        if (!string.IsNullOrEmpty(bin)) found.Add(bin);
                    }
                }
                catch { }
            }

            return found
                .OrderByDescending(p => p.Contains("Experimental", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(p => p, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault() ?? "";
        }

        public static bool HasValidProtonPrefix(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            string p = Path.GetFullPath(dir.Trim());
            if (p.Length > 1) p = p.TrimEnd('\\', '/');
            return p != "/" && Directory.Exists(p);
        }

        public static string ResolveProtonPrefixDir(string picked)
        {
            if (string.IsNullOrWhiteSpace(picked)) return null;
            string p = Path.GetFullPath(picked.Trim());
            if (p.Length > 1) p = p.TrimEnd('\\', '/');
            if (p == "/" || !Directory.Exists(p)) return null;

            string pfxSub = Path.Combine(p, "pfx");
            if (Directory.Exists(pfxSub) &&
                (Directory.Exists(Path.Combine(pfxSub, "drive_c")) || File.Exists(Path.Combine(pfxSub, "system.reg"))))
            {
                return pfxSub;
            }
            return p;
        }

        public static string AutoDetectProtonPrefixPath(string larpRoot = null)
        {
            if (!OperatingSystem.IsLinux()) return "";
            string envPrefix = Environment.GetEnvironmentVariable("WINEPREFIX");
            string resolvedEnv = ResolveProtonPrefixDir(envPrefix);
            if (!string.IsNullOrEmpty(resolvedEnv)) return resolvedEnv;

            if (!string.IsNullOrWhiteSpace(larpRoot))
            {
                string localPfx = Path.Combine(larpRoot, "pfx");
                if (HasValidProtonPrefix(localPfx)) return localPfx;
            }
            return "";
        }

        public static string FindLinuxWineRunner(string protonBinPath = null)
        {
            if (HasValidProtonBin(protonBinPath))
                return Path.Combine(protonBinPath.Trim().TrimEnd('\\', '/'), "wine");

            string envWine = Environment.GetEnvironmentVariable("LARP_WINE") ?? Environment.GetEnvironmentVariable("WINE");
            if (!string.IsNullOrWhiteSpace(envWine) && (File.Exists(envWine) || FindInPath(envWine) != null))
                return envWine.Trim();

            foreach (string candidate in new[] { "umu-run", "wine64", "wine" })
            {
                string found = FindInPath(candidate);
                if (found != null) return found;
            }
            return null;
        }

        public static string FindInPath(string exeName)
        {
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string full = Path.Combine(dir, exeName);
                if (File.Exists(full)) return full;
            }
            return null;
        }

        public static void OpenFolder(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                if (OperatingSystem.IsWindows())
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                else
                    Process.Start(new ProcessStartInfo("xdg-open", dir) { UseShellExecute = false });
            }
            catch { }
        }

        public static void OpenFileInEditor(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                if (OperatingSystem.IsWindows())
                    Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true });
                else
                    Process.Start(new ProcessStartInfo("xdg-open", path) { UseShellExecute = false });
            }
            catch { }
        }

        public static void OpenUrl(string url)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
                if (OperatingSystem.IsWindows())
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                else
                    Process.Start(new ProcessStartInfo("xdg-open", url) { UseShellExecute = false });
            }
            catch { }
        }

        public static void OpenDiskCleanup(string larpRoot)
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    string rootDrive = Path.GetPathRoot(Path.GetFullPath(larpRoot));
                    string driveLetter = (!string.IsNullOrEmpty(rootDrive) && char.IsLetter(rootDrive[0])) ? rootDrive[0].ToString() : "C";
                    Process.Start(new ProcessStartInfo("cleanmgr.exe", "/d " + driveLetter) { UseShellExecute = true });
                }
                else
                {
                    OpenFolder(larpRoot);
                }
            }
            catch
            {
                OpenFolder(larpRoot);
            }
        }

        public static IEnumerable<string> GetAutoImportSavesCandidates(string protonPrefixPath = null)
        {
            if (OperatingSystem.IsWindows())
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(appData))
                    yield return Path.Combine(appData, "larp", "data", "7952987A", "saves");
                yield break;
            }

            string xdgData = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (string.IsNullOrWhiteSpace(xdgData))
                xdgData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            yield return Path.Combine(xdgData, "larp", "data", "7952987A", "saves");

            string user = Environment.UserName;
            string resolvedCfgPrefix = ResolveProtonPrefixDir(protonPrefixPath);
            if (!string.IsNullOrEmpty(resolvedCfgPrefix))
            {
                yield return Path.Combine(resolvedCfgPrefix, "drive_c", "users", user, "AppData", "Local", "larp", "data", "7952987A", "saves");
                if (!string.Equals(user, "steamuser", StringComparison.OrdinalIgnoreCase))
                    yield return Path.Combine(resolvedCfgPrefix, "drive_c", "users", "steamuser", "AppData", "Local", "larp", "data", "7952987A", "saves");
            }

            string winePrefix = Environment.GetEnvironmentVariable("WINEPREFIX");
            if (!string.IsNullOrWhiteSpace(winePrefix))
            {
                yield return Path.Combine(winePrefix, "drive_c", "users", user, "AppData", "Local", "larp", "data", "7952987A", "saves");
                if (!string.Equals(user, "steamuser", StringComparison.OrdinalIgnoreCase))
                    yield return Path.Combine(winePrefix, "drive_c", "users", "steamuser", "AppData", "Local", "larp", "data", "7952987A", "saves");
            }

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home))
                yield return Path.Combine(home, ".wine", "drive_c", "users", user, "AppData", "Local", "larp", "data", "7952987A", "saves");
        }

        private static string RunCommandCapture(string fileName, string arguments, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using Process p = Process.Start(psi);
                if (p == null) return null;
                string stdout = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                }
                return p.ExitCode == 0 ? stdout : null;
            }
            catch { return null; }
        }
    }
}
