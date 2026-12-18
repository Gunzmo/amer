using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AmerLauncher.Core
{
    public static class AppUpdater
    {
        private const string ReleasesApiUrl = "https://api.github.com/repos/MorizBrasco/amer/releases/latest";
        private const string ReleasesPageUrl = "https://github.com/MorizBrasco/amer/releases";

        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AMER-Launcher/1.0");
            return client;
        }

        public sealed class ReleaseInfo
        {
            public string TagName = "";
            public string HtmlUrl = ReleasesPageUrl;
            public string Body = "";
            public string ZipUrl = "";
            public string ZipName = "";
            public long ZipSize = 0;
            public string ShaUrl = "";
        }

        public sealed class StagedUpdate
        {
            public string LarpRoot = "";
            public string ExePath = "";
            public string NewExePath = "";
            public string TempRoot = "";
        }

        public static void OpenReleasesPage() => PlatformApi.OpenUrl(ReleasesPageUrl);
        public static void OpenReleaseUrl(string url) => PlatformApi.OpenUrl(string.IsNullOrEmpty(url) ? ReleasesPageUrl : url);

        public static bool IsNewer(string remoteTag, string currentVersion)
        {
            if (!TryParseVersion(remoteTag, out Version r) || !TryParseVersion(currentVersion, out Version c)) return false;
            return r > c;
        }

        public static bool TryParseVersion(string raw, out Version ver)
        {
            ver = null;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s[1..];
            int dash = s.IndexOf('-');
            if (dash >= 0) s = s[..dash];
            string[] parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 4) return false;
            int[] nums = new int[4];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < 0) return false;
                nums[i] = n;
            }
            ver = new Version(nums[0], nums[1], nums[2], nums[3]);
            return true;
        }

        public static string SummarizeNotes(string body, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(body)) return "See GitHub release page for details.";
            var sb = new StringBuilder();
            foreach (string rawLine in body.Replace("\r\n", "\n").Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("```")) break;
                if (line.StartsWith("### SHA-256", StringComparison.OrdinalIgnoreCase)) break;
                line = Regex.Replace(line, @"^#{1,6}\s*", "");
                line = line.Replace("**", "").Replace("`", "");
                if (sb.Length + line.Length + 1 > maxChars)
                {
                    if (sb.Length == 0) sb.Append(line[..Math.Min(line.Length, maxChars)]);
                    sb.Append("\n...");
                    break;
                }
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
            }
            return sb.Length > 0 ? sb.ToString() : "See GitHub release page for details.";
        }

        public static ReleaseInfo FetchLatestRelease(string currentVersion)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, ReleasesApiUrl);
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            req.Headers.UserAgent.Clear();
            req.Headers.UserAgent.ParseAdd("AMER-Launcher/" + currentVersion);
            using HttpResponseMessage resp = Http.Send(req);
            resp.EnsureSuccessStatusCode();
            string json = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();

            if (MiniJson.Parse(json) is not Dictionary<string, object> root)
                throw new InvalidDataException("Invalid JSON response from GitHub.");

            var info = new ReleaseInfo
            {
                TagName = MiniJson.GetStr(root, "tag_name"),
                HtmlUrl = MiniJson.GetStr(root, "html_url"),
                Body = MiniJson.GetStr(root, "body")
            };
            if (string.IsNullOrEmpty(info.HtmlUrl)) info.HtmlUrl = ReleasesPageUrl;

            List<object> assets = MiniJson.GetList(root, "assets");
            if (assets != null)
            {
                foreach (object o in assets)
                {
                    if (o is not Dictionary<string, object> a) continue;
                    string name = MiniJson.GetStr(a, "name");
                    string url = MiniJson.GetStr(a, "browser_download_url");
                    long sz = MiniJson.GetLong(a, "size");
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url)) continue;

                    if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        info.ShaUrl = url;
                    }
                    else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                             (name.Contains("Win64", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(info.ZipUrl)))
                    {
                        info.ZipName = name;
                        info.ZipUrl = url;
                        info.ZipSize = sz;
                    }
                }
            }
            return info;
        }

        public static StagedUpdate DownloadAndStage(string larpRoot, ReleaseInfo rel, Action<int, string> report)
        {
            if (Process.GetProcessesByName("larp").Length > 0 || Process.GetProcessesByName("larp-legacy").Length > 0)
                throw new InvalidOperationException("AMER is currently running. Please close the game first.");

            string tempRoot = Path.Combine(Path.GetTempPath(), "amer-update-" + Guid.NewGuid().ToString("N"));
            string zipPath = Path.Combine(tempRoot, string.IsNullOrEmpty(rel.ZipName) ? "update.zip" : rel.ZipName);
            string extractDir = Path.Combine(tempRoot, "extracted");
            Directory.CreateDirectory(tempRoot);

            try
            {
                DownloadFile(rel.ZipUrl, zipPath, (p, detail) =>
                {
                    int pct = (int)Math.Round(p * 0.75);
                    report(pct, "Downloading " + rel.TagName + " " + detail);
                });

                if (!string.IsNullOrEmpty(rel.ShaUrl))
                {
                    report(77, "Verifying SHA-256...");
                    string shaText = DownloadString(rel.ShaUrl);
                    string expected = FindShaForAsset(shaText, rel.ZipName);
                    if (!string.IsNullOrEmpty(expected))
                    {
                        string actual = ComputeSha256(zipPath);
                        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"SHA-256 mismatch on {rel.ZipName}\nExpected: {expected}\nActual: {actual}");
                    }
                }

                report(82, "Extracting update package...");
                ZipFile.ExtractToDirectory(zipPath, extractDir);

                string bundleRoot = ResolveBundleRoot(extractDir);
                string newLarpExe = Path.Combine(bundleRoot, "bin", "larp.exe");
                string newLarpNative = Path.Combine(bundleRoot, "bin", "larp");
                if (!File.Exists(newLarpExe) && !File.Exists(newLarpNative))
                    throw new InvalidDataException("Downloaded archive is missing bin/larp.");

                report(90, "Installing updated binaries & shaders...");
                InstallBundlePreservingUserData(bundleRoot, larpRoot);

                string exePath = Environment.ProcessPath ?? "";
                string newLauncher = OperatingSystem.IsWindows()
                    ? Path.Combine(bundleRoot, "AmerLauncher.exe")
                    : (File.Exists(Path.Combine(bundleRoot, "AmerLauncher")) ? Path.Combine(bundleRoot, "AmerLauncher") : Path.Combine(bundleRoot, "AmerLauncher.exe"));

                string stagedLauncher = "";
                if (!string.IsNullOrEmpty(newLauncher) && File.Exists(newLauncher))
                {
                    stagedLauncher = Path.Combine(larpRoot, Path.GetFileName(newLauncher) + ".new");
                    File.Copy(newLauncher, stagedLauncher, true);
                }

                report(100, "Ready to restart.");
                return new StagedUpdate
                {
                    LarpRoot = larpRoot,
                    ExePath = exePath,
                    NewExePath = stagedLauncher,
                    TempRoot = tempRoot
                };
            }
            catch
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
                throw;
            }
        }

        public static void LaunchSwapperAndRestart(StagedUpdate staged)
        {
            if (string.IsNullOrEmpty(staged.NewExePath) || !File.Exists(staged.NewExePath))
            {
                try { if (Directory.Exists(staged.TempRoot)) Directory.Delete(staged.TempRoot, true); } catch { }
                return;
            }

            int pid = Environment.ProcessId;
            if (OperatingSystem.IsWindows())
            {
                string ps = string.Format(
                    "$ErrorActionPreference='SilentlyContinue'\r\n" +
                    "try {{ Wait-Process -Id {0} -Timeout 15 }} catch {{}}\r\n" +
                    "Start-Sleep -Milliseconds 300\r\n" +
                    "$exe = '{1}'\r\n" +
                    "$new = '{2}'\r\n" +
                    "$bak = $exe + '.bak'\r\n" +
                    "for ($i = 0; $i -lt 25; $i++) {{\r\n" +
                    "  try {{\r\n" +
                    "    if (Test-Path -LiteralPath $exe) {{ Copy-Item -LiteralPath $exe -Destination $bak -Force }}\r\n" +
                    "    Move-Item -LiteralPath $new -Destination $exe -Force\r\n" +
                    "    break\r\n" +
                    "  }} catch {{ Start-Sleep -Milliseconds 250 }}\r\n" +
                    "}}\r\n" +
                    "Remove-Item -LiteralPath '{3}' -Recurse -Force\r\n" +
                    "if (Test-Path -LiteralPath $exe) {{ Start-Process -FilePath $exe -WorkingDirectory '{4}' }}\r\n",
                    pid,
                    EscapePsSingle(staged.ExePath),
                    EscapePsSingle(staged.NewExePath),
                    EscapePsSingle(staged.TempRoot),
                    EscapePsSingle(staged.LarpRoot));

                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps));
                Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + encoded,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
            else
            {
                string script = string.Format(CultureInfo.InvariantCulture,
                    "while kill -0 {0} 2>/dev/null; do sleep 0.2; done\n" +
                    "cp -f \"{1}\" \"{1}.bak\" 2>/dev/null || true\n" +
                    "mv -f \"{2}\" \"{1}\"\n" +
                    "chmod +x \"{1}\"\n" +
                    "rm -rf \"{3}\"\n" +
                    "cd \"{4}\" && exec \"{1}\" &\n",
                    pid, staged.ExePath, staged.NewExePath, staged.TempRoot, staged.LarpRoot);
                string scriptPath = Path.Combine(staged.TempRoot, "swap.sh");
                File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
                Process.Start(new ProcessStartInfo("/bin/sh", $"\"{scriptPath}\"") { UseShellExecute = false, CreateNoWindow = true });
            }
        }

        private static string EscapePsSingle(string s) => (s ?? "").Replace("'", "''");

        private static string ResolveBundleRoot(string extractDir)
        {
            if (File.Exists(Path.Combine(extractDir, "AmerLauncher.exe")) || File.Exists(Path.Combine(extractDir, "AmerLauncher")))
                return extractDir;
            foreach (string sub in Directory.GetDirectories(extractDir))
            {
                if (File.Exists(Path.Combine(sub, "AmerLauncher.exe")) || File.Exists(Path.Combine(sub, "AmerLauncher")))
                    return sub;
            }
            return extractDir;
        }

        private static void InstallBundlePreservingUserData(string bundleRoot, string larpRoot)
        {
            foreach (string binRel in new[] { Path.Combine("bin", "larp.exe"), Path.Combine("bin", "legacy", "larp-legacy.exe") })
            {
                string dstBin = Path.Combine(larpRoot, binRel);
                if (File.Exists(dstBin))
                {
                    try { File.Copy(dstBin, dstBin + ".before-update.bak", true); } catch { }
                }
            }

            foreach (string srRel in new[] { Path.Combine("bin", "shader-replace"), Path.Combine("bin", "legacy", "shader-replace") })
            {
                string srcShaders = Path.Combine(bundleRoot, srRel);
                if (!Directory.Exists(srcShaders)) continue;
                string dstShaders = Path.Combine(larpRoot, srRel);
                Directory.CreateDirectory(dstShaders);
                foreach (string ext in new[] { "*.dxil", "*.views", "*.interface" })
                {
                    foreach (string oldFile in Directory.GetFiles(dstShaders, ext))
                    {
                        try { File.Delete(oldFile); } catch { }
                    }
                    foreach (string srcFile in Directory.GetFiles(srcShaders, ext))
                        File.Copy(srcFile, Path.Combine(dstShaders, Path.GetFileName(srcFile)), true);
                }
                string srcHeap = Path.Combine(srcShaders, "heap-2097152");
                if (Directory.Exists(srcHeap))
                {
                    string dstHeap = Path.Combine(dstShaders, "heap-2097152");
                    Directory.CreateDirectory(dstHeap);
                    foreach (string oldFile in Directory.GetFiles(dstHeap, "*.dxil"))
                    {
                        try { File.Delete(oldFile); } catch { }
                    }
                    foreach (string srcFile in Directory.GetFiles(srcHeap, "*.dxil"))
                        File.Copy(srcFile, Path.Combine(dstHeap, Path.GetFileName(srcFile)), true);
                }
            }

            CopyFilteredFiles(bundleRoot, bundleRoot, larpRoot);
            DeleteWarmManifests(larpRoot);
            try
            {
                foreach (string relStamp in new[]
                {
                    Path.Combine("cache", "shader-replace.stamp"),
                    Path.Combine("cache", "legacy", "shader-replace.stamp"),
                    Path.Combine("cache", "pipelines", "amer-preloaded.txt"),
                    Path.Combine("cache", "legacy", "pipelines", "amer-preloaded.txt")
                })
                {
                    string stampPath = Path.Combine(larpRoot, relStamp);
                    if (File.Exists(stampPath)) File.Delete(stampPath);
                }
                foreach (string relPipe in new[] { Path.Combine("cache", "pipelines"), Path.Combine("cache", "legacy", "pipelines") })
                {
                    string pipeDir = Path.Combine(larpRoot, relPipe);
                    if (Directory.Exists(pipeDir))
                        File.WriteAllText(Path.Combine(pipeDir, "amer-needs-preload.flag"), "update", new UTF8Encoding(false));
                }
            }
            catch { }
        }

        public static void DeleteWarmManifests(string larpRoot)
        {
            DeleteWarmManifestsInCacheDir(Path.Combine(larpRoot, "cache"));
            DeleteWarmManifestsInCacheDir(Path.Combine(larpRoot, "cache", "legacy"));
        }

        public static void DeleteWarmManifestsInCacheDir(string cacheDir)
        {
            if (string.IsNullOrEmpty(cacheDir) || !Directory.Exists(cacheDir)) return;
            foreach (string parent in new[] { cacheDir, Path.Combine(cacheDir, "pipelines") })
            {
                if (!Directory.Exists(parent)) continue;
                try
                {
                    foreach (string blobDir in Directory.GetDirectories(parent, "blobs-windows-*"))
                    {
                        string mf = Path.Combine(blobDir, "warm-manifest-v1.bin");
                        if (File.Exists(mf)) { try { File.Delete(mf); } catch { } }
                    }
                }
                catch { }
            }
        }

        private static void CopyFilteredFiles(string root, string currentDir, string larpRoot)
        {
            foreach (string file in Directory.GetFiles(currentDir))
            {
                string rel = Path.GetRelativePath(root, file);
                if (IsProtectedOrHandledRelPath(rel)) continue;
                string dst = Path.Combine(larpRoot, rel);
                string dstDir = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(dstDir)) Directory.CreateDirectory(dstDir);
                File.Copy(file, dst, true);
            }
            foreach (string dir in Directory.GetDirectories(currentDir))
            {
                string rel = Path.GetRelativePath(root, dir);
                if (IsProtectedOrHandledRelPath(rel + "/")) continue;
                CopyFilteredFiles(root, dir, larpRoot);
            }
        }

        private static bool IsProtectedOrHandledRelPath(string rel)
        {
            string norm = rel.Replace('\\', '/').TrimStart('/');
            if (norm.Equals("AmerLauncher.exe", StringComparison.OrdinalIgnoreCase) || norm.Equals("AmerLauncher", StringComparison.OrdinalIgnoreCase)) return true;
            if (norm.StartsWith("bin/shader-replace/", StringComparison.OrdinalIgnoreCase) || norm.Equals("bin/shader-replace", StringComparison.OrdinalIgnoreCase)) return true;
            if (norm.StartsWith("bin/legacy/shader-replace/", StringComparison.OrdinalIgnoreCase) || norm.Equals("bin/legacy/shader-replace", StringComparison.OrdinalIgnoreCase)) return true;
            if (norm.Equals("bin/legacy/d3d12.dll", StringComparison.OrdinalIgnoreCase)) return true;
            if (norm.StartsWith("data/", StringComparison.OrdinalIgnoreCase) || norm.Equals("data", StringComparison.OrdinalIgnoreCase)) return true;
            if (norm.StartsWith("logs/", StringComparison.OrdinalIgnoreCase) || norm.Equals("logs", StringComparison.OrdinalIgnoreCase)) return true;
            if (norm.StartsWith("mods/", StringComparison.OrdinalIgnoreCase) || norm.Equals("mods", StringComparison.OrdinalIgnoreCase)) return true;
            if (norm.StartsWith("cache/", StringComparison.OrdinalIgnoreCase) || norm.Equals("cache", StringComparison.OrdinalIgnoreCase)) return true;
            if (norm.StartsWith("bin/dlss/", StringComparison.OrdinalIgnoreCase) || norm.StartsWith("bin/fsr/", StringComparison.OrdinalIgnoreCase) || norm.StartsWith("bin/xess/", StringComparison.OrdinalIgnoreCase) || norm.StartsWith("bin/streamline/", StringComparison.OrdinalIgnoreCase) || norm.StartsWith("bin/mfg/", StringComparison.OrdinalIgnoreCase)) return true;
            if (norm.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || norm.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) || norm.Equals("game-dir.txt", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string FindShaForAsset(string shaSumsText, string fileName)
        {
            if (string.IsNullOrEmpty(shaSumsText) || string.IsNullOrEmpty(fileName)) return "";
            foreach (string raw in shaSumsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Match m = Regex.Match(raw.Trim(), @"^([0-9A-Fa-f]{64})\s+\*?(.+)$");
                if (!m.Success) continue;
                string name = Path.GetFileName(m.Groups[2].Value.Trim());
                if (string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase))
                    return m.Groups[1].Value;
            }
            return "";
        }

        private static string DownloadString(string url)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using HttpResponseMessage resp = Http.Send(req);
            resp.EnsureSuccessStatusCode();
            return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }

        private static void DownloadFile(string url, string destPath, Action<int, string> onProgress)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using HttpResponseMessage resp = Http.Send(req, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();

            long total = resp.Content.Headers.ContentLength ?? -1;
            using Stream input = resp.Content.ReadAsStream();
            using var output = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536);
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

        private static string ComputeSha256(string path)
        {
            using SHA256 sha = SHA256.Create();
            using FileStream fs = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
        }
    }
}
