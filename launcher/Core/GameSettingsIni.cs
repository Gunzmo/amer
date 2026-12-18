using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AmerLauncher.Core
{
    public static class GameSettingsIni
    {
        public static string GetPath(string larpRoot) => Path.Combine(larpRoot, "data", "7952987A", "settings.ini");

        public static Dictionary<string, string> Load(string iniPath)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(iniPath)) return map;
            try
            {
                foreach (string raw in File.ReadAllLines(iniPath, Encoding.UTF8))
                {
                    string t = raw.Trim();
                    if (t.Length == 0 || t.StartsWith(';') || t.StartsWith('#') || t.StartsWith('[')) continue;
                    int eq = t.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = t[..eq].Trim();
                    string v = t[(eq + 1)..];
                    int cmt = v.IndexOfAny(new[] { ';', '#' });
                    if (cmt >= 0) v = v[..cmt];
                    v = v.Trim();
                    if (SettingsCatalog.RenamedKeys.TryGetValue(k, out string renamed)) k = renamed;
                    if (k.Length > 0 && v.Length > 0) map[k] = v;
                }
            }
            catch { }
            return map;
        }

        public static void SetSingleKey(string iniPath, string key, string value)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { key, value } };
            Save(iniPath, dict);
        }

        public static void Save(string iniPath, Dictionary<string, string> updates)
        {
            string dir = Path.GetDirectoryName(iniPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string bakPath = iniPath + ".launcher.bak";
            if (File.Exists(iniPath) && !File.Exists(bakPath))
                File.Copy(iniPath, bakPath, false);

            var picSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "language", "resolution", "frame_rate", "upscaler", "upscaler_mode", "upscaler_sharpening",
                "hud_placement", "hud_scale", "exposure", "frame_generation", "frame_generator", "reflex",
                "texture_detail", "nvapi_cvv", "first_person", "scaling_mode", "taa", "motion_blur",
                "motion_blur_limit", "motion_blur_scale", "gamma", "sync_interval"
            };

            Dictionary<string, string> merged = Load(iniPath);
            foreach (var kv in updates)
            {
                if (string.IsNullOrEmpty(kv.Value) || kv.Value.Equals("default", StringComparison.OrdinalIgnoreCase))
                    merged.Remove(kv.Key);
                else
                    merged[kv.Key] = kv.Value;
            }

            var sb = new StringBuilder();
            sb.AppendLine("; Managed by AMER Launcher");
            sb.AppendLine("[picture]");
            foreach (var kv in merged.Where(p => picSet.Contains(p.Key))) sb.AppendLine(kv.Key + " = " + kv.Value);
            sb.AppendLine();
            sb.AppendLine("[untested]");
            foreach (var kv in merged.Where(p => !picSet.Contains(p.Key))) sb.AppendLine(kv.Key + " = " + kv.Value);
            File.WriteAllText(iniPath, sb.ToString(), new UTF8Encoding(false));
        }
    }
}
