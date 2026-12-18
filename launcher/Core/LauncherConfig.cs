using System;
using System.IO;
using System.Text;

namespace AmerLauncher.Core
{
    public sealed class LauncherConfig
    {
        public string Theme = "dark";
        public string GpuMode = "Auto";
        public string Console = "series-s";
        public string FpsCap = "30";
        public string Resolution = "Auto";
        public string DisplayMode = "borderless";
        public string Upscaler = "dlss";
        public string UpscalerScale = "0.50";
        public string DlssPreset = "M";
        public string FrameGen = "off";
        public string FrameGenerator = "Auto";
        public string Reflex = "Auto";
        public string Sharpening = "off";
        public string Prompts = "auto";
        public string ForceAf = "16";
        public string StreamBudget = "Auto";
        public string AfterLaunch = "minimize";
        public string ProtonBinPath = "";
        public string ProtonPrefixPath = "";

        public bool SkipIntro = true;
        public bool RayTracing = true;
        public string VramMode = "Auto";
        public bool Optimize6GbVram = false;
        public string Pre6GbConsole = "";
        public string Pre6GbStreamBudget = "";
        public string Pre6GbUpscalerScale = "";
        public bool Force60Hz = false;
        public bool NoTearing = false;
        public bool HdrOutput = false;
        public bool StrictTiledAlias = false;
        public bool DualSense = false;
        public bool Trainer = false;

        public static string NormalizeVramMode(string v)
        {
            if (string.Equals(v, "6 GB", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "6gb", StringComparison.OrdinalIgnoreCase)) return "6 GB";
            if (string.Equals(v, "8 GB", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "8gb", StringComparison.OrdinalIgnoreCase)) return "8 GB";
            if (string.Equals(v, "Off", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "0", StringComparison.OrdinalIgnoreCase)) return "Off";
            return "Auto";
        }

        public static LauncherConfig CreateAutoDefault(PlatformApi.GpuInfo gpu, PlatformApi.ScreenSize nativeRes)
        {
            var c = new LauncherConfig
            {
                Resolution = $"{nativeRes.Width}x{nativeRes.Height}"
            };

            if (gpu.IsNvidia && !gpu.IsGtx16 && !gpu.IsLegacyNoMesh)
            {
                c.Upscaler = "dlss";
                c.DlssPreset = gpu.IsNvidiaAdaOrNewer ? "M" : "E";
                c.Reflex = "Auto";
                c.FrameGenerator = "Auto";
            }
            else if (gpu.IsNvidia)
            {
                c.Upscaler = "fsr";
                c.DlssPreset = "Default";
                c.Reflex = "Auto";
                c.FrameGenerator = "Auto";
            }
            else
            {
                c.Upscaler = "fsr";
                c.DlssPreset = "Default";
                c.Reflex = "off";
                c.FrameGenerator = "fsr";
            }

            c.FpsCap = gpu.IsLowVram ? "30" : "60";
            c.UpscalerScale = gpu.IsLowVram ? "0.50" : (gpu.Is8GbVram ? "0.58" : "0.667");
            c.RayTracing = !gpu.IsGtx16 && !gpu.IsLegacyNoMesh;
            c.VramMode = "Auto";
            c.Optimize6GbVram = gpu.IsLowVram;
            return c;
        }

        public static LauncherConfig Load(string path, PlatformApi.GpuInfo gpu, PlatformApi.ScreenSize nativeRes)
        {
            var c = CreateAutoDefault(gpu, nativeRes);
            if (!File.Exists(path)) return c;
            bool hasVramMode = false;
            try
            {
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#') || line.StartsWith('[')) continue;
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string k = line[..idx].Trim().ToLowerInvariant();
                    string v = line[(idx + 1)..].Trim();
                    bool b = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    switch (k)
                    {
                        case "theme": c.Theme = v; break;
                        case "gpu_mode": c.GpuMode = NormalizeGpuModeConfig(v); break;
                        case "console": c.Console = v; break;
                        case "fps_cap":
                        case "target_fps":
                            if (v is "30" or "40" or "60") c.FpsCap = v;
                            else if (v.Equals("uncap", StringComparison.OrdinalIgnoreCase) || v is "0" or "240" or "1000") c.FpsCap = "Uncap";
                            break;
                        case "resolution": c.Resolution = v; break;
                        case "display_mode": c.DisplayMode = v; break;
                        case "upscaler": c.Upscaler = v; break;
                        case "upscaler_scale": c.UpscalerScale = v; break;
                        case "dlss_preset": c.DlssPreset = v; break;
                        case "frame_gen": c.FrameGen = (v is "off" or "2x" or "3x" or "4x" or "5x" or "6x") ? v : "off"; break;
                        case "frame_generator": c.FrameGenerator = v; break;
                        case "reflex": c.Reflex = v.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "Auto" : v.ToLowerInvariant(); break;
                        case "sharpening": c.Sharpening = v == "0" ? "off" : (v == "1" ? "0.5" : v); break;
                        case "prompts": c.Prompts = v; break;
                        case "force_af": c.ForceAf = v; break;
                        case "stream_budget": c.StreamBudget = v; break;
                        case "after_launch": c.AfterLaunch = v; break;
                        case "proton_bin_path": c.ProtonBinPath = v; break;
                        case "proton_prefix_path":
                        case "wineprefix":
                        case "pfx":
                            c.ProtonPrefixPath = v;
                            break;
                        case "skip_intro": c.SkipIntro = b; break;
                        case "ray_tracing": c.RayTracing = b; break;
                        case "vram_mode": c.VramMode = NormalizeVramMode(v); hasVramMode = true; break;
                        case "optimize_6gb_vram": c.Optimize6GbVram = b; break;
                        case "pre6gb_console": c.Pre6GbConsole = v; break;
                        case "pre6gb_stream_budget": c.Pre6GbStreamBudget = v; break;
                        case "pre6gb_upscaler_scale": c.Pre6GbUpscalerScale = v; break;
                        case "force_60hz": c.Force60Hz = b; break;
                        case "no_tearing": c.NoTearing = b; break;
                        case "hdr_output": c.HdrOutput = b; break;
                        case "strict_tiled_alias": c.StrictTiledAlias = b; break;
                        case "dualsense": c.DualSense = b; break;
                        case "trainer": c.Trainer = b; break;
                    }
                }
                if (!hasVramMode)
                {
                    c.VramMode = c.Optimize6GbVram ? "6 GB" : ((gpu.IsLowVram || gpu.Is8GbVram) ? "Auto" : "Off");
                }
            }
            catch { }
            if (OperatingSystem.IsLinux() && !PlatformApi.HasValidProtonBin(c.ProtonBinPath))
            {
                string detected = PlatformApi.AutoDetectProtonBinPath();
                if (!string.IsNullOrEmpty(detected)) c.ProtonBinPath = detected;
            }
            if (OperatingSystem.IsLinux() && string.IsNullOrWhiteSpace(c.ProtonPrefixPath))
            {
                string detectedPfx = PlatformApi.AutoDetectProtonPrefixPath(Path.GetDirectoryName(path));
                if (!string.IsNullOrEmpty(detectedPfx)) c.ProtonPrefixPath = detectedPfx;
            }
            return c;
        }

        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("; AMER Launcher Config");
            sb.AppendLine("[launcher]");
            sb.AppendLine("theme = " + Theme);
            sb.AppendLine("gpu_mode = " + GpuMode);
            sb.AppendLine("console = " + Console);
            sb.AppendLine("fps_cap = " + FpsCap);
            sb.AppendLine("resolution = " + Resolution);
            sb.AppendLine("display_mode = " + DisplayMode);
            sb.AppendLine("upscaler = " + Upscaler);
            sb.AppendLine("upscaler_scale = " + UpscalerScale);
            sb.AppendLine("dlss_preset = " + DlssPreset);
            sb.AppendLine("frame_gen = " + FrameGen);
            sb.AppendLine("frame_generator = " + FrameGenerator);
            sb.AppendLine("reflex = " + Reflex);
            sb.AppendLine("sharpening = " + Sharpening);
            sb.AppendLine("prompts = " + Prompts);
            sb.AppendLine("force_af = " + ForceAf);
            sb.AppendLine("stream_budget = " + StreamBudget);
            sb.AppendLine("after_launch = " + AfterLaunch);
            sb.AppendLine("proton_bin_path = " + ProtonBinPath);
            sb.AppendLine("proton_prefix_path = " + ProtonPrefixPath);
            sb.AppendLine("skip_intro = " + (SkipIntro ? "1" : "0"));
            sb.AppendLine("ray_tracing = " + (RayTracing ? "1" : "0"));
            sb.AppendLine("vram_mode = " + VramMode);
            sb.AppendLine("optimize_6gb_vram = " + (Optimize6GbVram ? "1" : "0"));
            sb.AppendLine("pre6gb_console = " + Pre6GbConsole);
            sb.AppendLine("pre6gb_stream_budget = " + Pre6GbStreamBudget);
            sb.AppendLine("pre6gb_upscaler_scale = " + Pre6GbUpscalerScale);
            sb.AppendLine("force_60hz = " + (Force60Hz ? "1" : "0"));
            sb.AppendLine("no_tearing = " + (NoTearing ? "1" : "0"));
            sb.AppendLine("hdr_output = " + (HdrOutput ? "1" : "0"));
            sb.AppendLine("strict_tiled_alias = " + (StrictTiledAlias ? "1" : "0"));
            sb.AppendLine("dualsense = " + (DualSense ? "1" : "0"));
            sb.AppendLine("trainer = " + (Trainer ? "1" : "0"));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static string NormalizeGpuModeConfig(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Auto";
            if (raw.StartsWith("Standard", StringComparison.OrdinalIgnoreCase)) return "Standard (RTX / RX 6000+)";
            if (raw.StartsWith("No-RT", StringComparison.OrdinalIgnoreCase) || raw.Equals("nort", StringComparison.OrdinalIgnoreCase)) return "No-RT (GTX 16xx)";
            if (raw.StartsWith("Legacy", StringComparison.OrdinalIgnoreCase)) return "Legacy (GTX 10xx)";
            return "Auto";
        }
    }
}
