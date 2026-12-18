using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;

namespace AmerLauncher.Core
{
    public static class RuntimeDownloader
    {
        private sealed class FileItem
        {
            public string Url, SubDir, FileName, Sha256;
            public FileItem(string url, string subDir, string fileName, string sha256)
            {
                Url = url; SubDir = subDir; FileName = fileName; Sha256 = sha256;
            }
        }

        private sealed class ZipExtractItem
        {
            public string EntryPath, SubDir, FileName, Sha256;
            public ZipExtractItem(string entryPath, string subDir, string fileName, string sha256)
            {
                EntryPath = entryPath; SubDir = subDir; FileName = fileName; Sha256 = sha256;
            }
        }

        private const string DlssBase = "https://github.com/NVIDIA/DLSS/raw/9981c6350dc58c0ce21f024fd65e31e851c31689";
        private const string FsrBase = "https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/raw/7539ae8b6568ad29ed78a753404351daf3b5cca7/Kits/FidelityFX";
        private const string StreamlineUrl = "https://github.com/NVIDIA-RTX/Streamline/releases/download/v2.14.16/streamline-sdk-v2.14.16.zip";
        private const string StreamlineZipSha = "32041E51DB0CAB709A271B72A352281B690C2ABBD669A827809401A5DD23956B";
        private const string XessUrl = "https://github.com/intel/xess/releases/download/v3.0.2/XeSS_SDK_3.0.2.zip";
        private const string XessZipSha = "88B8A373F30E33F3558A77A93E634F11B8132FC3047EA1A8EDEEAD32B8471990";
        private const string MfgUnlockerUrl = "https://github.com/dashdogy/MFG-Unlocker/releases/download/v1.7.3/MFGUnlocker-v1.7.3.zip";
        private const string MfgUnlockerZipSha = "004A22747FD00AA0EA906B5D9A6F2F7EF35578631B7F3849DA73CBA811CD1222";

        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AMER-Launcher/1.0");
            return client;
        }

        private static readonly FileItem[] DlssItems =
        {
            new(DlssBase + "/lib/Windows_x86_64/rel/nvngx_dlss.dll", Path.Combine("bin", "dlss"), "nvngx_dlss.dll", "D00B5B0AB29C3CA101B70C3A5ECB3A01B7EF33766A3383A28A18623083E6123E"),
            new(DlssBase + "/LICENSE.txt", Path.Combine("bin", "dlss"), "LICENSE.txt", "D4216E39EBEF5F9B50A6712EBB37BEEB5379862A67733A9999C651F21592AAF0")
        };

        private static readonly FileItem[] FsrItems =
        {
            new(FsrBase + "/signedbin/amd_fidelityfx_loader_dx12.dll", Path.Combine("bin", "fsr"), "amd_fidelityfx_loader_dx12.dll", "E2191D3C0828BE45EB8AFFD4E3EC0378F2293ADC345B772A7170EDCF3B021ECB"),
            new(FsrBase + "/signedbin/amd_fidelityfx_upscaler_dx12.dll", Path.Combine("bin", "fsr"), "amd_fidelityfx_upscaler_dx12.dll", "AAD4FCCCCB29084A655F9A4F9F613BD22C8C03FB4A0F8840148CC6543B4CCACE"),
            new(FsrBase + "/signedbin/amd_fidelityfx_framegeneration_dx12.dll", Path.Combine("bin", "fsr"), "amd_fidelityfx_framegeneration_dx12.dll", "E6843252F58B0341A0D80F6A20BC0D840643EE95BC48C22CAC08745344577BB6"),
            new(FsrBase + "/docs/license.md", Path.Combine("bin", "fsr"), "LICENSE.md", "32357259B965D6A8001E9E508BA60EDA6034027C5923A7D226FFBAFF813C2BFB")
        };

        private static readonly ZipExtractItem[] StreamlineItems =
        {
            new("bin/x64/nvngx_dlssg.dll", Path.Combine("bin", "dlss"), "nvngx_dlssg.dll", "8D59D49B36410DD6B62FEF2503A5871D347415BD85D943FA0848563A95DD50C7"),
            new("bin/x64/sl.interposer.dll", Path.Combine("bin", "streamline"), "sl.interposer.dll", "B1D7395AEBD7B9722841D64DCF7433680020B6A8E421F851C16D5BA0C2182EDF"),
            new("bin/x64/sl.common.dll", Path.Combine("bin", "streamline"), "sl.common.dll", "38EEA3B4209AFC455636EA372B5933D65FCC13BECEC6C84D101DCFC4D8648F75"),
            new("bin/x64/sl.dlss_g.dll", Path.Combine("bin", "streamline"), "sl.dlss_g.dll", "3ED9538DF724993BEA8A050195A6A78B9C8C8A566D5B05ADE477AAB3C390E90F"),
            new("bin/x64/sl.reflex.dll", Path.Combine("bin", "streamline"), "sl.reflex.dll", "443577E869352436FF7EC8F4D9C90418D3E95368436CE219261E0F4F07A38122"),
            new("bin/x64/sl.pcl.dll", Path.Combine("bin", "streamline"), "sl.pcl.dll", "5698C38E722318681F215C9FE68E45B9BEDD51378ACC699D8EEE26E961E57770"),
            new("license.txt", Path.Combine("bin", "streamline"), "license.txt", "7B6F23E7D6F3AD6292F9308D2B42CDC3D82AE4E9B2ABB55F230279D83BEDD43D")
        };

        private static readonly ZipExtractItem[] XessItems =
        {
            new("bin/libxess.dll", Path.Combine("bin", "xess"), "libxess.dll", "251659DD84A3E84DE67C886A4186E01F3ECA49B00641906FE38BB6B807E5D5B7"),
            new("bin/libxess_fg.dll", Path.Combine("bin", "xess"), "libxess_fg.dll", "EC5E0C65E075570C6EDE72618BB666D0BE0C2E10B2EA9762C0FE8CB8E375AB27"),
            new("bin/libxell.dll", Path.Combine("bin", "xess"), "libxell.dll", "D2030DCD694FDA8F2EC7E044B13E6DB8F0B56D4BA9113A5EFAD334E3F3DED8C7"),
            new("LICENSE.txt", Path.Combine("bin", "xess"), "LICENSE.txt", "784BE42C39A4A4D03CF85D88E15E59D75828FCA773CE45B8DBFFFBD7EAF208DF")
        };

        private static readonly ZipExtractItem[] MfgUnlockerItems =
        {
            new("MFGUnlocker.dll", Path.Combine("bin", "mfg"), "winmm.dll", "AE31D1D40AD47C017E7A61C94B40EE828475EBC544BF4A84711C70B7FA46DB7C")
        };

        public static int Install(string larpRoot, bool dlssCore, bool dlssFg, bool fsr, bool xess, bool mfgUnlocker, Action<int, string> report)
        {
            int updated = 0;

            var directQueue = new List<FileItem>();
            if (dlssCore) directQueue.AddRange(DlssItems);
            if (fsr) directQueue.AddRange(FsrItems);

            var pendingDirect = new List<FileItem>();
            foreach (FileItem item in directQueue)
            {
                string dst = Path.Combine(larpRoot, item.SubDir, item.FileName);
                if (!MatchesSha256(dst, item.Sha256)) pendingDirect.Add(item);
            }

            var pendingZip = new List<ZipExtractItem>();
            if (dlssFg)
            {
                foreach (ZipExtractItem item in StreamlineItems)
                {
                    string dst = Path.Combine(larpRoot, item.SubDir, item.FileName);
                    if (!MatchesSha256(dst, item.Sha256)) pendingZip.Add(item);
                }
            }

            var pendingXess = new List<ZipExtractItem>();
            if (xess)
            {
                foreach (ZipExtractItem item in XessItems)
                {
                    string dst = Path.Combine(larpRoot, item.SubDir, item.FileName);
                    if (!MatchesSha256(dst, item.Sha256)) pendingXess.Add(item);
                }
            }

            var pendingMfg = new List<ZipExtractItem>();
            if (mfgUnlocker)
            {
                foreach (ZipExtractItem item in MfgUnlockerItems)
                {
                    string dst = Path.Combine(larpRoot, item.SubDir, item.FileName);
                    if (!MatchesSha256(dst, item.Sha256)) pendingMfg.Add(item);
                }
            }

            int totalSteps = pendingDirect.Count + (pendingZip.Count > 0 ? 1 : 0) + (pendingXess.Count > 0 ? 1 : 0) + (pendingMfg.Count > 0 ? 1 : 0);
            if (totalSteps == 0) { report(100, "All selected DLLs verified."); return 0; }

            int stepIdx = 0;
            foreach (FileItem item in pendingDirect)
            {
                string dstDir = Path.Combine(larpRoot, item.SubDir);
                Directory.CreateDirectory(dstDir);
                string dst = Path.Combine(dstDir, item.FileName);
                string tmp = dst + ".download.tmp";
                try
                {
                    int curStep = stepIdx;
                    DownloadAndVerify(item.Url, tmp, item.Sha256, (p, txt) =>
                    {
                        int overall = (int)Math.Round(((curStep + p / 100.0) / totalSteps) * 100.0);
                        report(overall, item.FileName + " " + txt);
                    });
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(tmp, dst);
                    updated++;
                }
                finally { SafeDelete(tmp); }
                stepIdx++;
            }

            if (pendingZip.Count > 0)
            {
                updated += ExtractZipPackage(larpRoot, StreamlineUrl, StreamlineZipSha, "amer-streamline-", "Streamline SDK", "Extracting Streamline & nvngx_dlssg.dll...", pendingZip, stepIdx, totalSteps, false, report);
                stepIdx++;
            }

            if (pendingXess.Count > 0)
            {
                updated += ExtractZipPackage(larpRoot, XessUrl, XessZipSha, "amer-xess-", "XeSS SDK 3.0.2", "Extracting Intel XeSS & XeLL DLLs...", pendingXess, stepIdx, totalSteps, true, report);
                stepIdx++;
            }

            if (pendingMfg.Count > 0)
            {
                updated += ExtractZipPackage(larpRoot, MfgUnlockerUrl, MfgUnlockerZipSha, "amer-mfg-", "MFG Unlocker v1.7.3", "Extracting Universal MFG Unlocker (winmm.dll)...", pendingMfg, stepIdx, totalSteps, true, report);
            }

            report(100, "Verified.");
            return updated;
        }

        private static int ExtractZipPackage(string larpRoot, string url, string zipSha, string tmpPrefix, string dlLabel, string extractLabel, List<ZipExtractItem> items, int stepIdx, int totalSteps, bool allowSuffixMatch, Action<int, string> report)
        {
            int updated = 0;
            string tmpZip = Path.Combine(Path.GetTempPath(), tmpPrefix + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                DownloadAndVerify(url, tmpZip, zipSha, (p, txt) =>
                {
                    int overall = (int)Math.Round(((stepIdx + p / 100.0) / totalSteps) * 100.0);
                    report(overall, dlLabel + " " + txt);
                });

                report(98, extractLabel);
                using ZipArchive zip = ZipFile.OpenRead(tmpZip);
                foreach (ZipExtractItem item in items)
                {
                    ZipArchiveEntry entry = zip.Entries.FirstOrDefault(e =>
                    {
                        string norm = e.FullName.Replace('\\', '/');
                        return string.Equals(norm, item.EntryPath, StringComparison.OrdinalIgnoreCase)
                            || (allowSuffixMatch && norm.EndsWith("/" + item.EntryPath, StringComparison.OrdinalIgnoreCase));
                    });
                    if (entry == null) throw new InvalidDataException("Missing archive entry: " + item.EntryPath);

                    string dstDir = Path.Combine(larpRoot, item.SubDir);
                    Directory.CreateDirectory(dstDir);
                    string dst = Path.Combine(dstDir, item.FileName);
                    string tmpFile = dst + ".extract.tmp";
                    try
                    {
                        entry.ExtractToFile(tmpFile, true);
                        string actual = ComputeSha256(tmpFile);
                        if (!string.Equals(actual, item.Sha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("SHA-256 mismatch for " + item.FileName);
                        if (File.Exists(dst)) File.Delete(dst);
                        File.Move(tmpFile, dst);
                        updated++;
                    }
                    finally { SafeDelete(tmpFile); }
                }
            }
            finally { SafeDelete(tmpZip); }
            return updated;
        }

        private static void DownloadAndVerify(string url, string destPath, string expectedSha256, Action<int, string> onProgress)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using HttpResponseMessage resp = Http.Send(req, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();

            long total = resp.Content.Headers.ContentLength ?? -1;
            using Stream input = resp.Content.ReadAsStream();
            using (var output = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
            {
                byte[] buf = new byte[65536];
                long received = 0;
                int lastPct = -1;
                long lastTick = 0;
                int read;
                while ((read = input.Read(buf, 0, buf.Length)) > 0)
                {
                    output.Write(buf, 0, read);
                    received += read;
                    long now = Environment.TickCount64;
                    int pct = total > 0 ? (int)Math.Min(99, (received * 100L) / total) : 50;
                    if (pct != lastPct || (now - lastTick) >= 150)
                    {
                        lastPct = pct;
                        lastTick = now;
                        string detail = total > 0
                            ? string.Format(CultureInfo.InvariantCulture, "({0:F1} / {1:F1} MB)", received / 1048576.0, total / 1048576.0)
                            : string.Format(CultureInfo.InvariantCulture, "({0:F1} MB)", received / 1048576.0);
                        onProgress(pct, detail);
                    }
                }
            }

            onProgress(99, "Verifying SHA-256...");
            string actual = ComputeSha256(destPath);
            if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"SHA-256 mismatch for {Path.GetFileName(destPath)}\nExpected: {expectedSha256}\nActual: {actual}");
        }

        private static bool MatchesSha256(string path, string expected)
        {
            if (!File.Exists(path)) return false;
            try { return string.Equals(ComputeSha256(path), expected, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private static string ComputeSha256(string path)
        {
            using SHA256 sha = SHA256.Create();
            using FileStream fs = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
        }

        private static void SafeDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
