using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AmerLauncher.Controls;
using AmerLauncher.Core;

namespace AmerLauncher
{
    public sealed partial class LauncherWindow
    {
        // ====================================================================
        // Mode / VRAM / FrameGen / INI Helpers
        // ====================================================================
        private void NormalizeFgBackend()
        {
            if (string.Equals(_cfg.FrameGenerator, "dlss", StringComparison.OrdinalIgnoreCase) && IsMultiFg(_cfg.FrameGen))
                _cfg.FrameGenerator = "dlss-mfg";
        }

        private static bool IsMultiFg(string frameGen) => frameGen is "3x" or "4x" or "5x" or "6x";

        private static string[] FgBackendItemsFor(string frameGen)
        {
            if (frameGen == "2x") return new[] { "Auto", "dlss", "dlss-mfg", "fsr", "xess", "mvfg", "ditto" };
            if (IsMultiFg(frameGen)) return new[] { "dlss-mfg", "xess", "mvfg" };
            return new[] { "Auto", "dlss", "dlss-mfg", "mvfg", "fsr", "xess", "ditto" };
        }

        private async void NotifyMissingFgDlls()
        {
            string fb = EffectiveFgBackend();
            if (fb == "dlss-mfg" && NeedsExternalMfg() && (!HasExternalMfgDll() || !HasDlssFg() || !HasStreamline()))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Frame Generation",
                    "DLSS MFG on RTX 30/20 needs bin/mfg/winmm.dll + Streamline DLLs.\nUse the \"Download MFG Unlocker\" button on the Play page (1-click auto-install), or pick mvfg / fsr / xess.");
                return;
            }
            if ((fb == "dlss" || fb == "dlss-mfg") && !HasDlssFg())
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Frame Generation",
                    $"Frame generator \"{fb}\" needs bin/dlss/nvngx_dlssg.dll, which is missing.\nUse the \"Download DLSS FG\" button on the Play page, or pick mvfg (no extra files).");
                return;
            }
            if (fb == "xess" && !HasXessFg())
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Frame Generation",
                    "Frame generator \"xess\" needs bin/xess/libxess_fg.dll and libxell.dll, which are missing.\nUse the \"Download XeSS\" button on the Play page or Setup page.");
            }
        }

        private void RefreshFgBackendItems()
        {
            string[] items = FgBackendItemsFor(_cfg.FrameGen);
            if (!items.Any(x => string.Equals(x, _cfg.FrameGenerator, StringComparison.OrdinalIgnoreCase)))
                _cfg.FrameGenerator = IsMultiFg(_cfg.FrameGen) ? (_gpu.IsNvidiaAdaOrNewer ? "dlss-mfg" : "mvfg") : "Auto";
            foreach (ModernDropdown dd in new[] { _qFgBackend, _ddFgBackend })
            {
                if (dd == null) continue;
                dd.Items.Clear();
                dd.Items.AddRange(items);
                dd.SelectedValue = _cfg.FrameGenerator;
                dd.InvalidateVisual();
            }
        }

        private bool IsDlssMfg() => string.Equals(_cfg.FrameGenerator, "dlss-mfg", StringComparison.OrdinalIgnoreCase);

        private string RawBaseGpuMode()
        {
            string v = string.IsNullOrEmpty(_cfg.GpuMode) ? "Auto" : _cfg.GpuMode;
            if (string.Equals(v, "Auto", StringComparison.OrdinalIgnoreCase)) v = _gpu.RecommendedGpuMode;
            if (v.StartsWith("Legacy", StringComparison.OrdinalIgnoreCase)) return "Legacy";
            if (v.StartsWith("No-RT", StringComparison.OrdinalIgnoreCase)) return "No-RT";
            return "Standard";
        }

        private string EffectiveGpuMode()
        {
            string baseMode = RawBaseGpuMode();
            if (baseMode == "Standard" && !_cfg.RayTracing) return "No-RT";
            return baseMode;
        }

        private bool IsEffectiveRtOn() => EffectiveGpuMode() == "Standard";

        private string GetRtSummaryDesc() => IsEffectiveRtOn()
            ? "Output size \u00B7 RT ON (Full DXR lighting)"
            : "Output size \u00B7 RT OFF (Ambient stand-in, higher FPS)";

        private string GetRtShortStatus()
        {
            if (IsEffectiveRtOn()) return "ON (Full RT)";
            string baseMode = RawBaseGpuMode();
            if (baseMode == "Legacy") return "OFF (Legacy)";
            if (baseMode == "No-RT") return "OFF (No-RT)";
            return "OFF (Ambient)";
        }

        private void SyncRtControls()
        {
            bool rtOn = IsEffectiveRtOn();
            if (_qRt != null) _qRt.Checked = rtOn;
            if (_tgRt != null) _tgRt.Checked = rtOn;
            if (_lblRtStatus != null) _lblRtStatus.Text = GetRtShortStatus();
            if (_lblResRtDesc != null) _lblResRtDesc.Text = GetRtSummaryDesc();
        }

        private string GetGpuModeSummaryDesc()
        {
            string eff = EffectiveGpuMode();
            string prefix = string.Equals(_cfg.GpuMode, "Auto", StringComparison.OrdinalIgnoreCase) ? "Auto \u2192 " : "";
            string opt = Get6GbSummary();
            if (eff == "Legacy") return opt + " \u00B7 " + prefix + "meshemu + No-RT (GTX 10xx)";
            if (eff == "No-RT") return opt + " \u00B7 " + prefix + (!_cfg.RayTracing && RawBaseGpuMode() == "Standard" ? "RT OFF (No-RT + Ambient)" : "No-RT + Ambient (GTX 16xx)");
            return opt + " \u00B7 " + prefix + "Full RT + Mesh";
        }

        private static double ParseScale(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0.0;

        private string EffectiveVramMode()
        {
            if (string.Equals(_cfg.VramMode, "6 GB", StringComparison.OrdinalIgnoreCase)) return "6 GB";
            if (string.Equals(_cfg.VramMode, "8 GB", StringComparison.OrdinalIgnoreCase)) return "8 GB";
            if (string.Equals(_cfg.VramMode, "Off", StringComparison.OrdinalIgnoreCase)) return "Off";
            return _gpu.RecommendedVramMode;
        }

        private bool Is6GbPackageIntact()
        {
            double sc = ParseScale(_cfg.UpscalerScale);
            return string.Equals(_cfg.Console, "series-s", StringComparison.OrdinalIgnoreCase)
                && string.Equals(_cfg.StreamBudget, "Auto", StringComparison.OrdinalIgnoreCase)
                && sc > 0.0 && sc <= 0.5001;
        }

        private bool Is8GbPackageIntact()
        {
            double sc = ParseScale(_cfg.UpscalerScale);
            return string.Equals(_cfg.Console, "series-s", StringComparison.OrdinalIgnoreCase)
                && string.Equals(_cfg.StreamBudget, "Auto", StringComparison.OrdinalIgnoreCase)
                && sc > 0.0 && sc <= 0.5801;
        }

        private string Get6GbSummary()
        {
            string eff = EffectiveVramMode();
            string autoTag = string.Equals(_cfg.VramMode, "Auto", StringComparison.OrdinalIgnoreCase) ? "Auto \u2192 " : "";
            if (eff == "Off") return autoTag + "VRAM Opt OFF";
            string scale = string.IsNullOrEmpty(_cfg.UpscalerScale) ? "?" : _cfg.UpscalerScale;
            string cons = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
            if (eff == "8 GB")
            {
                string s8 = autoTag + "8 GB: " + cons + " \u00B7 6400M \u00B7 " + scale;
                return Is8GbPackageIntact() ? s8 : s8 + " (custom)";
            }
            string s6 = autoTag + "6 GB: " + cons + " \u00B7 Stream " + _cfg.StreamBudget + " \u00B7 " + scale;
            return Is6GbPackageIntact() ? s6 : s6 + " (custom)";
        }

        private string Get6GbShortStatus()
        {
            string eff = EffectiveVramMode();
            if (eff == "Off") return "OFF";
            string cons = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
            string scale = string.IsNullOrEmpty(_cfg.UpscalerScale) ? "?" : _cfg.UpscalerScale;
            if (eff == "8 GB")
                return cons + " \u00B7 6400M\nScale " + scale + (Is8GbPackageIntact() ? "" : " *");
            return cons + " \u00B7 " + _cfg.StreamBudget + "\nScale " + scale + (Is6GbPackageIntact() ? "" : " *");
        }

        private void RefreshGpuTileDesc()
        {
            if (_lblGpuTileDesc != null) _lblGpuTileDesc.Text = GetGpuModeSummaryDesc();
            if (_lbl6GbStatus != null) _lbl6GbStatus.Text = Get6GbShortStatus();
            if (_lblRtStatus != null) _lblRtStatus.Text = GetRtShortStatus();
            if (_lblResRtDesc != null) _lblResRtDesc.Text = GetRtSummaryDesc();
        }

        private async void ApplyRayTracingToggle(bool enabled)
        {
            bool warnNoDxr = false;
            _loadingUi = true;
            try
            {
                if (enabled)
                {
                    if (_gpu.IsGtx16 || _gpu.IsLegacyNoMesh)
                    {
                        _cfg.RayTracing = false;
                        warnNoDxr = true;
                    }
                    else
                    {
                        _cfg.RayTracing = true;
                        if (RawBaseGpuMode() != "Standard")
                        {
                            _cfg.GpuMode = "Auto";
                            if (_qGpuMode != null) _qGpuMode.SelectedValue = _cfg.GpuMode;
                            if (_ddGpuMode != null) _ddGpuMode.SelectedValue = _cfg.GpuMode;
                        }
                    }
                }
                else
                {
                    _cfg.RayTracing = false;
                }
                SyncRtControls();
                RefreshGpuTileDesc();
            }
            finally { _loadingUi = false; }

            if (warnNoDxr)
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Ray Tracing",
                    $"Hardware Ray Tracing requires a DXR 1.1 GPU (RTX 20xx+ or Radeon RX 6000+).\nDetected GPU: {_gpu.Name}.");
            }
            SaveConfigSilent();
            RefreshReadiness();
        }

        private void ApplyGpuModeChange(string mode, bool fromUser)
        {
            _loadingUi = true;
            try
            {
                _cfg.GpuMode = string.IsNullOrEmpty(mode) ? "Auto" : mode;
                if (fromUser && mode != null && mode.StartsWith("Standard", StringComparison.OrdinalIgnoreCase))
                    _cfg.RayTracing = true;
                if (_qGpuMode != null) _qGpuMode.SelectedValue = _cfg.GpuMode;
                if (_ddGpuMode != null) _ddGpuMode.SelectedValue = _cfg.GpuMode;
                SyncRtControls();
                RefreshGpuTileDesc();
                if (fromUser && (_gpu.IsGtx16 || _gpu.IsLegacyNoMesh) && string.Equals(_cfg.Upscaler, "dlss", StringComparison.OrdinalIgnoreCase))
                {
                    _cfg.Upscaler = "fsr";
                    if (_qUpscaler != null) _qUpscaler.SelectedValue = "fsr";
                    if (_segUpscaler != null) _segUpscaler.SelectedValue = "fsr";
                }
            }
            finally { _loadingUi = false; }
            SaveConfigSilent();
            RefreshReadiness();
        }

        private string GetFgSummaryDesc()
        {
            if (_cfg.FrameGen == "off") return "Off (Native FPS).";
            string b = EffectiveFgBackend();
            if (b == "dlss-mfg")
            {
                if (!NeedsExternalMfg()) return $"Active: DLSS FG {_cfg.FrameGen} + built-in MFG Unlocker.";
                return HasExternalMfgDll()
                    ? $"Active: DLSS FG {_cfg.FrameGen} + Universal MFG Unlocker (winmm.dll)."
                    : $"DLSS FG {_cfg.FrameGen} (RTX 30/20) \u2014 click Download MFG Unlocker.";
            }
            if (b == "xess")
                return IsMultiFg(_cfg.FrameGen)
                    ? $"Active: XeSS FG {_cfg.FrameGen} + built-in XeSS MFG Unlocker (XeLL)."
                    : "Active: XeSS FG 2x (XeLL latency reduction).";
            if (IsMultiFg(_cfg.FrameGen))
                return $"Active: {b.ToUpperInvariant()} {_cfg.FrameGen} (any GPU).";
            return $"Active: {(b == "dlss" ? "DLSS FG" : b.ToUpperInvariant())} 2x.";
        }

        private void PopulateControls()
        {
            _loadingUi = true;
            try
            {
                NormalizeFgBackend();
                RefreshFgBackendItems();
                string res = (_cfg.Resolution == "Auto" || string.IsNullOrEmpty(_cfg.Resolution))
                    ? $"{_nativeRes.Width}x{_nativeRes.Height}" : _cfg.Resolution;
                _qRes.SelectedValue = res;
                _qFps.SelectedValue = _cfg.FpsCap;
                if (_qConsole != null) _qConsole.SelectedValue = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
                _qUpscaler.SelectedValue = _cfg.Upscaler;
                _qScale.SelectedValue = _cfg.UpscalerScale;
                _qFg.SelectedValue = (_cfg.FrameGen == "2x" || IsMultiFg(_cfg.FrameGen)) ? _cfg.FrameGen : "off";
                _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                string effVramSync = EffectiveVramMode();
                _qOpt6Gb.Checked = effVramSync == "6 GB";
                _qOpt8Gb.Checked = effVramSync == "8 GB";
                if (_qGpuMode != null) _qGpuMode.SelectedValue = _cfg.GpuMode;
                if (_ddGpuMode != null) _ddGpuMode.SelectedValue = _cfg.GpuMode;
                SyncRtControls();
                RefreshGpuTileDesc();

                _segUpscaler.SelectedValue = _cfg.Upscaler;
                _ddScale.SelectedValue = _cfg.UpscalerScale;
                _ddDlssPreset.SelectedValue = _cfg.DlssPreset;
                _ddFgGen.SelectedValue = _cfg.FrameGen;
                _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                _segReflex.SelectedValue = _cfg.Reflex;
                _ddSharpening.SelectedValue = _cfg.Sharpening;

                _tgOpt6Gb.Checked = effVramSync == "6 GB";
                _tgOpt8Gb.Checked = effVramSync == "8 GB";
                _segConsole.SelectedValue = _cfg.Console;
                _segDisplayMode.SelectedValue = _cfg.DisplayMode;
                _segForceAf.SelectedValue = _cfg.ForceAf;
                _segAfterLaunch.SelectedValue = _cfg.AfterLaunch;
                _ddStreamBudget.SelectedValue = _cfg.StreamBudget;
                _tgSkipIntro.Checked = _cfg.SkipIntro;
                _tgHdr.Checked = _cfg.HdrOutput;
                _tgForce60.Checked = _cfg.Force60Hz;
                _tgNoTearing.Checked = _cfg.NoTearing;
                _tgTrainer.Checked = _cfg.Trainer;
                _tgStrictAlias.Checked = _cfg.StrictTiledAlias;

                _segPrompts.SelectedValue = _cfg.Prompts;
                _tgDualSense.Checked = _cfg.DualSense;
            }
            finally { _loadingUi = false; }
        }

        private void LoadIniRows()
        {
            _loadingUi = true;
            try
            {
                Dictionary<string, string> map = GameSettingsIni.Load(GameSettingsIni.GetPath(_larpRoot));
                foreach (SettingRowPanel row in _iniRows)
                    row.SetSettingValue(map.TryGetValue(row.SettingKey, out string v) ? v : "default");
                _qTex.SelectedValue = map.TryGetValue("texture_detail", out string texVal) ? texVal : "full";
            }
            finally { _loadingUi = false; }
        }

        private void ResetAllIniDefaults()
        {
            var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (SettingDef d in SettingsCatalog.MainGraphicsDefs.Concat(SettingsCatalog.AdvancedGraphicsDefs))
                updates[d.Key] = "default";
            GameSettingsIni.Save(GameSettingsIni.GetPath(_larpRoot), updates);
            LoadIniRows();
        }

        private async void RestoreIniBackup()
        {
            string ini = GameSettingsIni.GetPath(_larpRoot), bak = ini + ".launcher.bak";
            if (!File.Exists(bak))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "No backup exists yet.");
                return;
            }
            File.Copy(bak, ini, true);
            LoadIniRows();
        }

        private void ApplyVramToggle(string tier, bool enabled) => ApplyVramModeChange(enabled ? tier : "Off");

        private void ApplyVramModeChange(string mode)
        {
            _loadingUi = true;
            try
            {
                string prevEff = EffectiveVramMode();
                _cfg.VramMode = LauncherConfig.NormalizeVramMode(mode);
                string newEff = EffectiveVramMode();
                _cfg.Optimize6GbVram = newEff == "6 GB";
                if (newEff != "Off" && prevEff == "Off")
                {
                    _cfg.Pre6GbConsole = _cfg.Console;
                    _cfg.Pre6GbStreamBudget = _cfg.StreamBudget;
                    _cfg.Pre6GbUpscalerScale = _cfg.UpscalerScale;
                }
                if (newEff == "6 GB")
                {
                    _cfg.Console = "series-s";
                    _cfg.StreamBudget = "Auto";
                    double sc = ParseScale(_cfg.UpscalerScale);
                    if (sc <= 0.0 || sc > 0.5001) _cfg.UpscalerScale = "0.50";
                }
                else if (newEff == "8 GB")
                {
                    _cfg.Console = "series-s";
                    _cfg.StreamBudget = "Auto";
                    double sc = ParseScale(_cfg.UpscalerScale);
                    if (sc <= 0.0 || sc > 0.5801) _cfg.UpscalerScale = "0.58";
                }
                else if (prevEff != "Off")
                {
                    if (!string.IsNullOrEmpty(_cfg.Pre6GbConsole)) _cfg.Console = _cfg.Pre6GbConsole;
                    if (!string.IsNullOrEmpty(_cfg.Pre6GbStreamBudget)) _cfg.StreamBudget = _cfg.Pre6GbStreamBudget;
                    if (!string.IsNullOrEmpty(_cfg.Pre6GbUpscalerScale)) _cfg.UpscalerScale = _cfg.Pre6GbUpscalerScale;
                    _cfg.Pre6GbConsole = "";
                    _cfg.Pre6GbStreamBudget = "";
                    _cfg.Pre6GbUpscalerScale = "";
                }
                if (_qOpt6Gb != null) _qOpt6Gb.Checked = newEff == "6 GB";
                if (_qOpt8Gb != null) _qOpt8Gb.Checked = newEff == "8 GB";
                if (_tgOpt6Gb != null) _tgOpt6Gb.Checked = newEff == "6 GB";
                if (_tgOpt8Gb != null) _tgOpt8Gb.Checked = newEff == "8 GB";
                if (_qConsole != null) _qConsole.SelectedValue = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
                if (_segConsole != null) _segConsole.SelectedValue = _cfg.Console;
                if (_ddStreamBudget != null) _ddStreamBudget.SelectedValue = _cfg.StreamBudget;
                if (_qScale != null) _qScale.SelectedValue = _cfg.UpscalerScale;
                if (_ddScale != null) _ddScale.SelectedValue = _cfg.UpscalerScale;
                RefreshGpuTileDesc();
            }
            finally { _loadingUi = false; }
            SaveConfigSilent();
            RefreshReadiness();
        }

        // ====================================================================
        // Readiness & System Checks
        // ====================================================================
        private string ResolveBinFile(params string[] relParts)
        {
            string rel = Path.Combine(relParts);
            if (!string.IsNullOrWhiteSpace(_gameDir))
            {
                string gp = Path.Combine(_gameDir, "bin", rel);
                if (File.Exists(gp)) return gp;
            }
            string lp = Path.Combine(_larpRoot, "bin", rel);
            return File.Exists(lp) ? lp : null;
        }

        private string ResolveBinSubdir(string sub = null)
        {
            string gameCandidate = string.IsNullOrWhiteSpace(_gameDir)
                ? null
                : (string.IsNullOrEmpty(sub) ? Path.Combine(_gameDir, "bin") : Path.Combine(_gameDir, "bin", sub));
            string rootCandidate = string.IsNullOrEmpty(sub) ? Path.Combine(_larpRoot, "bin") : Path.Combine(_larpRoot, "bin", sub);

            if (!string.IsNullOrEmpty(gameCandidate) && HasAnyFile(gameCandidate)) return gameCandidate;
            if (HasAnyFile(rootCandidate)) return rootCandidate;
            if (!string.IsNullOrEmpty(gameCandidate) && Directory.Exists(gameCandidate)) return gameCandidate;
            return rootCandidate;
        }

        private string GetBinTargetRoot()
        {
            if (!string.IsNullOrWhiteSpace(_gameDir) && Directory.Exists(_gameDir))
            {
                bool gameHasLarp = File.Exists(Path.Combine(_gameDir, "bin", "larp.exe"))
                    || File.Exists(Path.Combine(_gameDir, "bin", "larp"))
                    || File.Exists(Path.Combine(_gameDir, "bin", "legacy", "larp-legacy.exe"))
                    || File.Exists(Path.Combine(_gameDir, "bin", "legacy", "larp-legacy"));
                bool rootHasLarp = File.Exists(Path.Combine(_larpRoot, "bin", "larp.exe"))
                    || File.Exists(Path.Combine(_larpRoot, "bin", "larp"))
                    || File.Exists(Path.Combine(_larpRoot, "bin", "legacy", "larp-legacy.exe"))
                    || File.Exists(Path.Combine(_larpRoot, "bin", "legacy", "larp-legacy"));
                if (gameHasLarp || !rootHasLarp) return _gameDir;
            }
            return _larpRoot;
        }

        private void EnsureGameDirs()
        {
            if (string.IsNullOrWhiteSpace(_gameDir) || !Directory.Exists(_gameDir)) return;
            foreach (string sub in new[] { "bin", "mods" })
            {
                try { Directory.CreateDirectory(Path.Combine(_gameDir, sub)); } catch { }
            }
        }

        private bool HasDlssCore() => ResolveBinFile("dlss", "nvngx_dlss.dll") != null;
        private bool HasDlssFg() => ResolveBinFile("dlss", "nvngx_dlssg.dll") != null;
        private bool HasStreamline() => ResolveBinFile("streamline", "sl.interposer.dll") != null && ResolveBinFile("streamline", "sl.dlss_g.dll") != null;
        private bool HasFsr() => ResolveBinFile("fsr", "amd_fidelityfx_loader_dx12.dll") != null
            && ResolveBinFile("fsr", "amd_fidelityfx_upscaler_dx12.dll") != null
            && ResolveBinFile("fsr", "amd_fidelityfx_framegeneration_dx12.dll") != null;
        private bool HasXessCore() => ResolveBinFile("xess", "libxess.dll") != null;
        private bool HasXessFg() => ResolveBinFile("xess", "libxess_fg.dll") != null && ResolveBinFile("xess", "libxell.dll") != null;
        private bool HasExternalMfgDll() => ResolveBinFile("mfg", "winmm.dll") != null
            || ResolveBinFile("mfg", "MFGUnlocker.dll") != null
            || File.Exists(Path.Combine(_larpRoot, "mfg", "winmm.dll"))
            || ResolveBinFile("winmm.dll") != null;
        private bool NeedsExternalMfg() => !_gpu.IsNvidiaAdaOrNewer;

        private string EffectiveFgBackend()
        {
            if (_cfg.FrameGen == "off") return "off";
            if (IsDlssMfg()) return "dlss-mfg";
            if (!string.Equals(_cfg.FrameGenerator, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(_cfg.FrameGenerator, "dlss", StringComparison.OrdinalIgnoreCase) && _cfg.FrameGen != "2x")
                    return "dlss-mfg";
                return _cfg.FrameGenerator;
            }
            if (_gpu.IsNvidia)
            {
                if (_cfg.FrameGen == "2x") return _gpu.IsNvidiaAdaOrNewer ? "dlss" : "fsr";
                return "mvfg";
            }
            return _cfg.FrameGen == "2x" ? "fsr" : "mvfg";
        }

        private void SetSetupStatusTag(TextBlock lbl, bool? hasIssue)
        {
            if (lbl == null) return;
            if (!hasIssue.HasValue) { lbl.Tag = null; lbl.Foreground = _pal.FgMutedBrush; return; }
            lbl.Tag = hasIssue.Value ? "status_warn" : "status_ok";
            lbl.Foreground = hasIssue.Value ? _pal.WarnBrush : _pal.OkBrush;
        }

        private void RefreshReadiness()
        {
            PlatformApi.MemoryStatus ms = PlatformApi.GetMemoryStatus();
            double freeRamGb = ms.AvailPhys / (1024.0 * 1024.0 * 1024.0);
            _lblFactsBar.Text = string.Format(CultureInfo.InvariantCulture,
                "{0} ({1:F1} GB)  \u00B7  {2} Threads  \u00B7  {3}x{4} {5}Hz  \u00B7  {6:F1} GB RAM free  \u00B7  {7}",
                _gpu.Name.Replace("NVIDIA GeForce ", ""), _gpu.VramGB, _logicalCores, _nativeRes.Width, _nativeRes.Height, _nativeHz, freeRamGb, _larpRoot);

            if (_lblFgTileDesc != null) _lblFgTileDesc.Text = GetFgSummaryDesc();
            RefreshGpuTileDesc();

            string effMode = EffectiveGpuMode();
            bool isLegacyBin = effMode != "Standard";
            string larpExe = PlatformApi.ResolveLarpBinary(_larpRoot, isLegacyBin, _gameDir);
            bool hasExe = File.Exists(larpExe);
            bool hasMeshemu = effMode != "Legacy" || ResolveBinFile("legacy", "meshemu", "d3d12.dll") != null;
            bool hasGame = !string.IsNullOrEmpty(_gameDir) && File.Exists(Path.Combine(_gameDir, "game_scarlett_master.exe"));
            if (hasGame) EnsureGameDirs();
            bool hasDlss = HasDlssCore();
            bool hasDlssFg = HasDlssFg();
            bool hasStreamline = HasStreamline();
            bool hasFsr = HasFsr();
            bool hasXess = HasXessCore();
            bool hasXessFg = HasXessFg();
            bool hasMfg = HasExternalMfgDll();
            bool hasGpuPref = !OperatingSystem.IsWindows() || (hasExe && PlatformApi.HasHighPerfGpuPref(larpExe));

            bool isWindowsExeOnLinux = OperatingSystem.IsLinux() && (!hasExe || larpExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            bool hasProtonBin = !OperatingSystem.IsLinux() || PlatformApi.HasValidProtonBin(_cfg.ProtonBinPath);
            bool hasConfiguredPfx = !string.IsNullOrWhiteSpace(_cfg.ProtonPrefixPath);
            bool validConfiguredPfx = !hasConfiguredPfx || PlatformApi.HasValidProtonPrefix(_cfg.ProtonPrefixPath);

            if (_lblGameDirVal != null) _lblGameDirVal.Text = hasGame ? _gameDir : "Not set";
            if (_lblProtonBinVal != null) _lblProtonBinVal.Text = PlatformApi.HasValidProtonBin(_cfg.ProtonBinPath) ? _cfg.ProtonBinPath : "Not set";
            if (_lblProtonPfxVal != null)
            {
                if (!hasConfiguredPfx)
                {
                    string envPfx = Environment.GetEnvironmentVariable("WINEPREFIX");
                    _lblProtonPfxVal.Text = string.IsNullOrWhiteSpace(envPfx) ? "Default (~/.wine)" : $"Env ({envPfx})";
                }
                else
                {
                    _lblProtonPfxVal.Text = validConfiguredPfx ? _cfg.ProtonPrefixPath : (_cfg.ProtonPrefixPath + " (Missing)");
                }
            }
            if (_btnClearPfx != null) _btnClearPfx.IsEnabled = hasConfiguredPfx;
            if (_lblGpuPrefVal != null) _lblGpuPrefVal.Text = hasGpuPref ? "High-Perf (OK)" : "Default (Not set)";
            if (_lblMfgVal != null) _lblMfgVal.Text = hasMfg ? "Installed (OK)" : "Not installed";
            if (_lblUpscalerRuntimeState != null)
            {
                _lblUpscalerRuntimeState.Text = string.Format("DLSS {0} \u00B7 FSR {1} \u00B7 XeSS {2}",
                    hasDlss ? (hasDlssFg ? "OK" : "NoFG") : "No",
                    hasFsr ? "OK" : "No",
                    (hasXess && hasXessFg) ? "OK" : (hasXess ? "NoFG" : "No"));
            }
            if (_lblNvHeapVal != null)
            {
                _lblNvHeapVal.Text = (!_gpu.IsNvidia || !OperatingSystem.IsWindows()) ? "N/A"
                    : (_nvShaderHeapMb.HasValue
                        ? (_nvShaderHeapMb.Value >= 1024 ? _nvShaderHeapMb.Value + " MiB (OK)" : _nvShaderHeapMb.Value + " MiB (Default)")
                        : "Checking...");
            }
            if (_lblSavesVal != null)
                _lblSavesVal.Text = HasAnyFile(Path.Combine(_larpRoot, "data", "7952987A", "saves")) ? "Saves present" : "Empty";

            string cacheSubDir = isLegacyBin ? Path.Combine("cache", "legacy") : "cache";
            bool warmCache = HasWarmPipelineCache(cacheSubDir);
            bool needsPreload = hasExe && (!warmCache || HasNeedsPreloadFlag(cacheSubDir) || NeedsExePreload(larpExe, cacheSubDir));
            if (_lblCacheVal != null)
                _lblCacheVal.Text = needsPreload ? (warmCache ? "Update needed" : "Not compiled") : "Ready (Warm)";

            PlatformApi.QueryVirtualMemoryStatus(out bool pfMissing, out bool pfLowCommit, out _, out _, out _, out string pfSummary, out string pfHeroMsg);
            if (_lblPagefileVal != null) _lblPagefileVal.Text = pfSummary;

            long freeDiskGb = GetFreeDiskGb(_larpRoot);
            _lastCheckedFreeDiskGb = freeDiskGb;
            double freeDiskExact = GetFreeDiskGbExact(_larpRoot);
            int dstorageCapPreview = ComputeDstorageCapGb(freeDiskGb);
            bool lowDiskCrit = freeDiskGb < 6;
            bool lowDiskSubopt = !lowDiskCrit && freeDiskGb < 10;
            if (!lowDiskCrit && !lowDiskSubopt) _diskSuboptPrompted = false;
            SyncDiskWatchTimer(lowDiskCrit || lowDiskSubopt);
            string rootDriveLabel = Path.GetPathRoot(Path.GetFullPath(_larpRoot));
            if (_lblDiskVal != null)
            {
                _lblDiskVal.Text = lowDiskCrit
                    ? string.Format(CultureInfo.InvariantCulture, "{0:F1} GB (Low \u2014 Free 10+ GB)", freeDiskExact)
                    : (lowDiskSubopt
                        ? string.Format(CultureInfo.InvariantCulture, "{0:F1} GB (Tight \u2014 Free 10+ GB)", freeDiskExact)
                        : string.Format(CultureInfo.InvariantCulture, "{0:F1} GB (OK \u00B7 {1} GB cache)", freeDiskExact, dstorageCapPreview));
            }

            string fgBack = EffectiveFgBackend();
            bool needDlss = string.Equals(_cfg.Upscaler, "dlss", StringComparison.OrdinalIgnoreCase) && !hasDlss;
            bool needFsr = (string.Equals(_cfg.Upscaler, "fsr", StringComparison.OrdinalIgnoreCase) || fgBack == "fsr") && !hasFsr;
            bool needMfg = fgBack == "dlss-mfg" && NeedsExternalMfg() && !hasMfg;
            bool needFgDll = (fgBack == "dlss" || fgBack == "dlss-mfg") && (!hasDlssFg || (fgBack == "dlss-mfg" && NeedsExternalMfg() && !hasStreamline));
            bool needXess = string.Equals(_cfg.Upscaler, "xess", StringComparison.OrdinalIgnoreCase) && !hasXess;
            bool needXessFg = string.Equals(fgBack, "xess", StringComparison.OrdinalIgnoreCase) && !hasXessFg;
            bool needNvHeap = OperatingSystem.IsWindows() && _gpu.IsNvidia && _nvShaderHeapMb.HasValue && _nvShaderHeapMb.Value < 1024;
            bool needProtonBin = isWindowsExeOnLinux && !hasProtonBin;
            bool needProtonPfx = isWindowsExeOnLinux && hasConfiguredPfx && !validConfiguredPfx;

            var issueNames = new List<string>();
            if (!hasGame) issueNames.Add("Game Folder");
            if (needProtonBin) issueNames.Add("Proton Bin Path");
            if (needProtonPfx) issueNames.Add("Proton Prefix (PFX)");
            if (needDlss || needFsr || needFgDll || needXess || needXessFg || needMfg)
                issueNames.Add(needDlss ? "DLSS DLL" : (needMfg ? "MFG Unlocker (winmm.dll)" : (needFgDll ? "DLSS FG DLL" : (needFsr ? "FSR DLLs" : "XeSS DLLs"))));
            if (!hasGpuPref && OperatingSystem.IsWindows()) issueNames.Add("High-Perf GPU");
            if (needNvHeap) issueNames.Add("NVIDIA Shader Heap");
            if (pfMissing || pfLowCommit) issueNames.Add(OperatingSystem.IsWindows() ? "Windows Pagefile" : "Linux Swap");
            if (lowDiskCrit || lowDiskSubopt) issueNames.Add("Low Disk Space");
            if (needsPreload) issueNames.Add("Compile Shaders");
            int issues = issueNames.Count;

            SetSetupStatusTag(_lblGameDirVal, !hasGame);
            SetSetupStatusTag(_lblProtonBinVal, OperatingSystem.IsLinux() ? !hasProtonBin : null);
            SetSetupStatusTag(_lblProtonPfxVal, OperatingSystem.IsLinux() ? (hasConfiguredPfx ? !validConfiguredPfx : null) : null);
            SetSetupStatusTag(_lblUpscalerRuntimeState, needDlss || needFsr || needFgDll || needXess || needXessFg);
            SetSetupStatusTag(_lblMfgVal, needMfg ? true : (hasMfg ? false : null));
            SetSetupStatusTag(_lblGpuPrefVal, OperatingSystem.IsWindows() ? !hasGpuPref : null);
            SetSetupStatusTag(_lblNvHeapVal, OperatingSystem.IsWindows() && _gpu.IsNvidia && _nvShaderHeapMb.HasValue ? needNvHeap : null);
            SetSetupStatusTag(_lblPagefileVal, pfMissing || pfLowCommit);
            SetSetupStatusTag(_lblDiskVal, lowDiskCrit || lowDiskSubopt);
            SetSetupStatusTag(_lblCacheVal, hasExe ? needsPreload : null);

            if (_navSetup != null && _navSetup.BadgeCount != issues) _navSetup.BadgeCount = issues;
            if (_lblSetupSummary != null)
                _lblSetupSummary.Text = issues == 0
                    ? "All recommended checks passed."
                    : $"{issues} setup item(s) need attention: {string.Join(", ", issueNames)}.";
            if (_btnFixAllSetup != null) _btnFixAllSetup.IsEnabled = issues > 0 && !_downloadingRuntimes;

            string tipText = issues == 0
                ? "All recommended setup checks passed."
                : "Needs attention:\n- " + string.Join("\n- ", issueNames) + "\n\nClick to open Setup.";
            if (_navSetup != null) ToolTip.SetTip(_navSetup, tipText);
            if (_lblReadinessPill != null)
            {
                _lblReadinessPill.Text = issues == 0
                    ? "\u25CF  Ready"
                    : $"\u25CF  Setup ({issues}): {issueNames[0]}{(issues > 1 ? " +" + (issues - 1) : "")}";
                _lblReadinessPill.Tag = issues == 0 ? "status_ok" : "status_warn";
                _lblReadinessPill.Foreground = issues == 0 ? _pal.OkBrush : _pal.WarnBrush;
                ToolTip.SetTip(_lblReadinessPill, tipText);
            }

            _missingAction = "";
            if (!hasGame) { _missingAction = "game"; _btnMissingFix.Text = "Select Game Folder"; }
            else if (needProtonBin) { _missingAction = "proton_bin"; _btnMissingFix.Text = "Select Proton Bin"; }
            else if (needProtonPfx) { _missingAction = "proton_pfx"; _btnMissingFix.Text = "Select Proton PFX"; }
            else if (needDlss) { _missingAction = "dlss"; _btnMissingFix.Text = "Download DLSS"; }
            else if (string.Equals(_cfg.Upscaler, "fsr", StringComparison.OrdinalIgnoreCase) && !hasFsr) { _missingAction = "fsr"; _btnMissingFix.Text = "Download FSR"; }
            else if (needXess || needXessFg) { _missingAction = "xess"; _btnMissingFix.Text = "Download XeSS"; }
            else if (needMfg) { _missingAction = "mfg_unlocker"; _btnMissingFix.Text = "Download MFG Unlocker"; }
            else if (needFgDll) { _missingAction = "dlss_fg"; _btnMissingFix.Text = "Download DLSS FG"; }
            else if (fgBack == "fsr" && !hasFsr) { _missingAction = "fsr"; _btnMissingFix.Text = "Download FSR"; }
            else if (pfMissing) { _missingAction = "pagefile_missing"; _btnMissingFix.Text = OperatingSystem.IsWindows() ? "Fix Pagefile" : "Fix Swap"; }
            else if (needNvHeap) { _missingAction = "nv_heap"; _btnMissingFix.Text = "Fix Shader Heap"; }
            else if (pfLowCommit) { _missingAction = "pagefile_low"; _btnMissingFix.Text = OperatingSystem.IsWindows() ? "Fix Pagefile" : "Fix Swap"; }
            else if (!hasGpuPref && OperatingSystem.IsWindows()) { _missingAction = "gpu_pref"; _btnMissingFix.Text = "Set High-Perf GPU"; }
            else if (lowDiskCrit || lowDiskSubopt) { _missingAction = "disk_low"; _btnMissingFix.Text = "Clean Disk Space"; }
            else if (needsPreload) { _missingAction = "preload"; }

            bool busy = _downloadingRuntimes || (_activeProc != null && !_activeProc.HasExited);
            _btnMissingFix.IsVisible = !busy && !string.IsNullOrEmpty(_missingAction) && _missingAction != "preload";

            if (busy) return;
            if (!hasExe) _lblHeroStatus.Text = $"Missing {(isLegacyBin ? "bin/legacy/larp-legacy" : "bin/larp")} in {_larpRoot}";
            else if (!hasMeshemu) _lblHeroStatus.Text = "Missing bin/legacy/meshemu/d3d12.dll for Legacy GPU mode.";
            else if (_missingAction == "game") _lblHeroStatus.Text = "Select your GTA VI game folder to get started.";
            else if (_missingAction == "proton_bin") _lblHeroStatus.Text = "Select your Proton bin folder (containing wine & wineserver).";
            else if (_missingAction == "proton_pfx") _lblHeroStatus.Text = "Configured Proton prefix (PFX) folder does not exist \u2014 select or clear it.";
            else if (_missingAction == "dlss") _lblHeroStatus.Text = "DLSS files are missing \u2014 click Download DLSS.";
            else if (_missingAction == "fsr") _lblHeroStatus.Text = "FSR files are missing \u2014 click Download FSR.";
            else if (_missingAction == "xess") _lblHeroStatus.Text = "XeSS files are missing \u2014 click Download XeSS.";
            else if (_missingAction == "mfg_unlocker") _lblHeroStatus.Text = "RTX 30/20 DLSS MFG needs MFG Unlocker \u2014 click Download MFG Unlocker.";
            else if (_missingAction == "dlss_fg") _lblHeroStatus.Text = "Frame Gen files are missing \u2014 click " + _btnMissingFix.Text + ".";
            else if (pfMissing || pfLowCommit) _lblHeroStatus.Text = pfHeroMsg;
            else if (_missingAction == "nv_heap") _lblHeroStatus.Text = "NVIDIA Shader Cache limit is too low (512 MB) \u2014 click Fix Shader Heap.";
            else if (_missingAction == "gpu_pref") _lblHeroStatus.Text = "High-Performance GPU is not set yet \u2014 click Set High-Perf GPU.";
            else if (_missingAction == "disk_low")
                _lblHeroStatus.Text = lowDiskCrit
                    ? string.Format(CultureInfo.InvariantCulture, "Disk {0} is low ({1:F1} GB free). Free 10+ GB to enable streaming cache.", rootDriveLabel, freeDiskExact)
                    : string.Format(CultureInfo.InvariantCulture, "Disk {0} is tight ({1:F1} GB free). Free 10+ GB for smoother streaming.", rootDriveLabel, freeDiskExact);
            else if (_missingAction == "preload")
                _lblHeroStatus.Text = warmCache
                    ? "New update detected \u2014 click Fast Compile Shaders before playing."
                    : "Shaders are not compiled yet \u2014 click Fast Compile Shaders before playing.";
            else if (_pendingUpdate != null) _lblHeroStatus.Text = "Update available: AMER " + _pendingUpdate.TagName + " \u2014 click Check Update in the top bar.";
            else _lblHeroStatus.Text = _importedSaveNotice;
        }

        private void SyncDiskWatchTimer(bool needWatch)
        {
            if (!needWatch) { StopDiskWatchTimer(); return; }
            if (_diskWatchTimer != null) return;
            _diskWatchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
            _diskWatchTimer.Tick += (_, _) =>
            {
                if (_isClosed) return;
                if (GetFreeDiskGb(_larpRoot) != _lastCheckedFreeDiskGb) RefreshReadiness();
            };
            _diskWatchTimer.Start();
        }

        private void StopDiskWatchTimer()
        {
            if (_diskWatchTimer == null) return;
            _diskWatchTimer.Stop();
            _diskWatchTimer = null;
        }

        private void FixAllRecommendedSetup()
        {
            if (_downloadingRuntimes) return;
            string larpExe = PlatformApi.ResolveLarpBinary(_larpRoot, false, _gameDir);
            string legacyExe = PlatformApi.ResolveLarpBinary(_larpRoot, true, _gameDir);
            bool hasGame = !string.IsNullOrEmpty(_gameDir) && File.Exists(Path.Combine(_gameDir, "game_scarlett_master.exe"));
            if (!hasGame) { BrowseGameFolder(); return; }
            if (OperatingSystem.IsWindows())
            {
                if (File.Exists(larpExe) && !PlatformApi.HasHighPerfGpuPref(larpExe)) PlatformApi.EnsureHighPerfGpuSilent(larpExe);
                if (File.Exists(legacyExe) && !PlatformApi.HasHighPerfGpuPref(legacyExe)) PlatformApi.EnsureHighPerfGpuSilent(legacyExe);
                if (_gpu.IsNvidia && _nvShaderHeapMb.HasValue && _nvShaderHeapMb.Value < 1024) ApplyNvShaderHeap();
            }
            PlatformApi.QueryVirtualMemoryStatus(out bool pfMissing, out bool pfLowCommit, out _, out _, out _, out _, out _);
            if (pfMissing || pfLowCommit) ApplyPagefileFix();
            RefreshReadiness();
            if (_missingAction == "proton_bin") { BrowseProtonBinFolder(); return; }
            if (_missingAction == "proton_pfx") { BrowseProtonPrefixFolder(); return; }
            if (_missingAction is "dlss" or "dlss_fg" or "mfg_unlocker" or "fsr" or "xess" or "disk_low") HandleMissingFixClick();
        }

        private void HandleMissingFixClick()
        {
            if (_missingAction == "game") { BrowseGameFolder(); return; }
            if (_missingAction == "proton_bin") { BrowseProtonBinFolder(); return; }
            if (_missingAction == "proton_pfx") { BrowseProtonPrefixFolder(); return; }
            if (_missingAction == "dlss") { PromptAndDownloadDlss(); return; }
            if (_missingAction == "mfg_unlocker") { StartRuntimeDownload(!HasDlssCore(), !HasDlssFg() || !HasStreamline(), false, false, true); return; }
            if (_missingAction == "dlss_fg") { StartRuntimeDownload(!HasDlssCore(), true, false, false, EffectiveFgBackend() == "dlss-mfg" && NeedsExternalMfg() && !HasExternalMfgDll()); return; }
            if (_missingAction == "fsr") { StartRuntimeDownload(false, false, true, false); return; }
            if (_missingAction == "xess") { StartRuntimeDownload(false, false, false, true); return; }
            if (_missingAction == "nv_heap") { ApplyNvShaderHeap(); return; }
            if (_missingAction is "pagefile_missing" or "pagefile_low") { ApplyPagefileFix(); return; }
            if (_missingAction == "gpu_pref") { ApplyWindowsHighPerfGpuPref(); return; }
            if (_missingAction == "disk_low") { PlatformApi.OpenDiskCleanup(_larpRoot); return; }
            if (_missingAction == "preload") { LaunchGame(true); }
        }

        private async void PromptAndDownloadDlss()
        {
            if (_downloadingRuntimes) return;
            bool needFg = !HasDlssFg() || !HasStreamline();
            if (!needFg) { StartRuntimeDownload(true, false, false); return; }
            DialogChoice dr = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Download DLSS",
                "Include NVIDIA DLSS Frame Generation (Streamline SDK 2.14.16)?\n\n" +
                "Yes = DLSS + Frame Generation (~319 MB total)\n" +
                "No = DLSS Upscaler only (~56 MB)",
                DialogButtons.YesNoCancel);
            if (dr == DialogChoice.Cancel) return;
            bool includeFg = dr == DialogChoice.Yes;
            StartRuntimeDownload(true, includeFg, false, false, includeFg && NeedsExternalMfg() && !HasExternalMfgDll());
        }

        // ====================================================================
        // Launch Engine
        // ====================================================================
        private async void LaunchGame(bool precompile)
        {
            if (_downloadingRuntimes || (_activeProc != null && !_activeProc.HasExited)) return;

            string effMode = EffectiveGpuMode();
            bool isLegacyBin = effMode != "Standard";
            string larpExe = PlatformApi.ResolveLarpBinary(_larpRoot, isLegacyBin, _gameDir);
            if (!File.Exists(larpExe))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", $"{(isLegacyBin ? "bin/legacy/larp-legacy" : "bin/larp")} not found in {_larpRoot} or {_gameDir}");
                return;
            }

            bool isWindowsExeOnLinux = OperatingSystem.IsLinux() && larpExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            string wineRunner = isWindowsExeOnLinux ? PlatformApi.FindLinuxWineRunner(_cfg.ProtonBinPath) : null;
            if (isWindowsExeOnLinux && string.IsNullOrEmpty(wineRunner))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Linux Runner Required",
                    $"Found Windows binary {Path.GetFileName(larpExe)}, but no Proton/Wine runner was configured or found.\n\n" +
                    "Set your Proton Bin Path in Setup (folder containing wine & wineserver), or set LARP_WINE=/path/to/wine.");
                return;
            }

            string legacyDir = Path.GetDirectoryName(PlatformApi.ResolveLarpBinary(_larpRoot, true, _gameDir));
            string legacyD3d12 = Path.Combine(legacyDir, "d3d12.dll");
            if (effMode == "Legacy")
            {
                string meshProxy = ResolveBinFile("legacy", "meshemu", "d3d12.dll");
                if (string.IsNullOrEmpty(meshProxy))
                {
                    await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Legacy GPU Mode", "Legacy GPU mode requires bin/legacy/meshemu/d3d12.dll, which was not found.");
                    return;
                }
                try { File.Copy(meshProxy, legacyD3d12, true); }
                catch (Exception ex)
                {
                    await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Legacy GPU Mode", "Failed to activate mesh-shader proxy bin/legacy/d3d12.dll:\n" + ex.Message);
                    return;
                }
            }
            else if (effMode == "No-RT" && File.Exists(legacyD3d12))
            {
                try { File.Delete(legacyD3d12); }
                catch (Exception ex)
                {
                    await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 No-RT GPU Mode", "Failed to clear bin/legacy/d3d12.dll for No-RT GPU mode:\n" + ex.Message);
                    return;
                }
            }

            string gameExe = string.IsNullOrEmpty(_gameDir) ? "" : Path.Combine(_gameDir, "game_scarlett_master.exe");
            if (!File.Exists(gameExe)) { BrowseGameFolder(); return; }
            EnsureGameDirs();

            RefreshReadiness();
            if (!precompile && _missingAction is "dlss" or "fsr" or "dlss_fg" or "xess")
            {
                string missingVendor = _missingAction == "fsr" ? "AMD FSR" : (_missingAction == "xess" ? "Intel XeSS" : "NVIDIA DLSS");
                DialogChoice dr = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER",
                    $"Required {missingVendor} DLLs are missing in bin/.\nDownload official SHA-256 verified DLLs now?",
                    DialogButtons.YesNoCancel, "Download Now", "Launch Anyway", "Cancel");
                if (dr == DialogChoice.Cancel) return;
                if (dr == DialogChoice.Yes) { HandleMissingFixClick(); return; }
            }
            else if (!precompile && _missingAction == "nv_heap" && OperatingSystem.IsWindows())
            {
                DialogChoice dr = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 NVIDIA Shader Heap",
                    "NVIDIA Shader Heap is at the 512 MiB driver default, which can cause 0x887A0005 Device Lost crashes.\nRaise it for AMER now (1 Admin UAC prompt)?",
                    DialogButtons.YesNoCancel, "Fix Now", "Launch Anyway", "Cancel");
                if (dr == DialogChoice.Cancel) return;
                if (dr == DialogChoice.Yes) ApplyNvShaderHeap();
            }
            else if (!precompile && (_missingAction == "pagefile_missing" || (_missingAction == "pagefile_low" && !_pagefilePrompted)))
            {
                bool isMissing = _missingAction == "pagefile_missing";
                _pagefilePrompted = true;
                PlatformApi.MemoryStatus msCheck = PlatformApi.GetMemoryStatus();
                long physMb = (long)(msCheck.TotalPhys >> 20);
                long commitMb = (long)(msCheck.TotalPageFile >> 20);
                if (isMissing || physMb <= 13312)
                {
                    string vmName = OperatingSystem.IsWindows() ? "Windows Paging File" : "Linux Swap";
                    string vmAction = OperatingSystem.IsWindows() ? "Fix Pagefile" : "Fix Swap";
                    string vmPrompt = OperatingSystem.IsWindows()
                        ? $"Configure a 24\u201332 GB Windows Paging File now (1 Admin UAC prompt; restart required afterwards)?"
                        : $"Configure a 16\u201324 GB Linux swapfile now (1 admin password prompt)?";
                    DialogChoice dr = await ThemedDialog.ShowMessageAsync(this, _pal, $"AMER \u2014 {vmName}",
                        (isMissing
                            ? $"No {vmName} is active. AMER needs virtual memory commit headroom and can crash or freeze without it.\n\n"
                            : string.Format(CultureInfo.InvariantCulture, "Your PC has {0:F1} GB RAM and a {1:F1} GB virtual memory commit limit. Low commit headroom (< 28 GB) can cause shader-compile stalls or OOM.\n\n", physMb / 1024.0, commitMb / 1024.0)) +
                        vmPrompt,
                        DialogButtons.YesNoCancel, vmAction, "Launch Anyway", "Cancel");
                    if (dr == DialogChoice.Cancel) return;
                    if (dr == DialogChoice.Yes) ApplyPagefileFix();
                }
            }

            string cacheSubDir = isLegacyBin ? Path.Combine("cache", "legacy") : "cache";
            string srDir = ResolveShaderReplaceDir(isLegacyBin);
            InvalidateWarmManifestIfShaderReplaceChanged(srDir, cacheSubDir);
            bool needExePre = NeedsExePreload(larpExe, cacheSubDir);
            if (!precompile && (!HasWarmPipelineCache(cacheSubDir) || HasNeedsPreloadFlag(cacheSubDir) || needExePre))
            {
                DialogChoice drShader = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Compile Shaders",
                    (needExePre ? "A new update was detected \u2014 shaders should be compiled first.\n\n" : "Shaders are not compiled yet.\n\n") +
                    "Playing without compiling can cause heavy stuttering.\n" +
                    "Compiling runs in the background, then the game starts automatically.",
                    DialogButtons.YesNoCancel, "Compile & Play", "Play Anyway", "Back");
                if (drShader == DialogChoice.Cancel) return;
                if (drShader == DialogChoice.Yes)
                {
                    LaunchGame(true);
                    if (_activeKind == "preload" && _activeProc != null) _playAfterPreload = true;
                    return;
                }
            }

            if (!await CheckFreeRamBeforeLaunchAsync(precompile)) return;

            long freeGbPre = GetFreeDiskGb(_larpRoot);
            if (!precompile && freeGbPre < 6)
            {
                double freeExactPre = GetFreeDiskGbExact(_larpRoot);
                string rootDrive = Path.GetPathRoot(Path.GetFullPath(_larpRoot));
                DialogChoice drDisk = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Low Disk Space",
                    string.Format(CultureInfo.InvariantCulture,
                        "Drive {0} only has {1:F1} GB free.\n\nStreaming cache is OFF, which can cause stuttering.\nFree up at least 10 GB for smooth gameplay.",
                        rootDrive, freeExactPre),
                    DialogButtons.YesNoCancel, "Play Anyway", "Clean Disk Space", "Back");
                if (drDisk == DialogChoice.No) { PlatformApi.OpenDiskCleanup(_larpRoot); return; }
                if (drDisk != DialogChoice.Yes) return;
            }
            else if (!precompile && freeGbPre < 10 && !_diskSuboptPrompted)
            {
                _diskSuboptPrompted = true;
                double freeExactPre = GetFreeDiskGbExact(_larpRoot);
                string rootDrive = Path.GetPathRoot(Path.GetFullPath(_larpRoot));
                int capPre = ComputeDstorageCapGb(freeGbPre);
                DialogChoice drDisk = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Low Disk Space",
                    string.Format(CultureInfo.InvariantCulture,
                        "Drive {0} only has {1:F1} GB free.\n\nStreaming cache is limited to {2} GB.\nFree up at least 10 GB for smoother city loading.",
                        rootDrive, freeExactPre, capPre),
                    DialogButtons.YesNoCancel, "Play Anyway", "Clean Disk Space", "Back");
                if (drDisk == DialogChoice.No) { PlatformApi.OpenDiskCleanup(_larpRoot); return; }
                if (drDisk != DialogChoice.Yes) return;
            }

            foreach (string sub in new[] { cacheSubDir, Path.Combine(cacheSubDir, "pipelines"), "data", "logs", "mods" })
                Directory.CreateDirectory(Path.Combine(_larpRoot, sub));

            PlatformApi.EnsureHighPerfGpuSilent(larpExe);
            EnsurePipelineSeedAndSync(cacheSubDir);
            TrimDrawnPipelines(cacheSubDir);

            var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (isWindowsExeOnLinux)
            {
                string protonBinDir = PlatformApi.HasValidProtonBin(_cfg.ProtonBinPath)
                    ? _cfg.ProtonBinPath.Trim().TrimEnd('\\', '/')
                    : Path.GetDirectoryName(wineRunner);
                if (!string.IsNullOrEmpty(protonBinDir) && Directory.Exists(protonBinDir))
                {
                    string wineserverPath = Path.Combine(protonBinDir, "wineserver");
                    if (File.Exists(wineserverPath)) env["WINESERVER"] = wineserverPath;
                    string curPath = Environment.GetEnvironmentVariable("PATH") ?? "";
                    env["PATH"] = string.IsNullOrEmpty(curPath) ? protonBinDir : (protonBinDir + Path.PathSeparator + curPath);
                }
                if (!string.IsNullOrWhiteSpace(_cfg.ProtonPrefixPath))
                {
                    string pfxDir = PlatformApi.ResolveProtonPrefixDir(_cfg.ProtonPrefixPath) ?? _cfg.ProtonPrefixPath.Trim();
                    Directory.CreateDirectory(pfxDir);
                    env["WINEPREFIX"] = pfxDir;
                }
                env["WINEDLLOVERRIDES"] = "d3d12,d3d12core,dxgi,d3dcompiler_47,dstorage,dstoragecore,libstdc++-6=n;amd_fidelityfx_loader_dx12,amd_fidelityfx_upscaler_dx12,amd_fidelityfx_framegeneration_dx12=n,b";
            }
            var args = new List<string>();
            string res = (_cfg.Resolution == "Auto" || string.IsNullOrEmpty(_cfg.Resolution))
                ? $"{_nativeRes.Width}x{_nativeRes.Height}" : _cfg.Resolution;

            string FmtPath(string p) => isWindowsExeOnLinux && p.StartsWith('/') ? "Z:" + p.Replace('/', '\\') : p;

            env["LARP_GAME_DIR"] = FmtPath(_gameDir);
            env["LARP_CACHE_DIR"] = FmtPath(Path.Combine(_larpRoot, cacheSubDir));
            env["LARP_DATA_DIR"] = FmtPath(Path.Combine(_larpRoot, "data"));
            env["LARP_DLSS_PATH"] = FmtPath(ResolveBinSubdir("dlss"));
            env["LARP_FSR_PATH"] = FmtPath(ResolveBinSubdir("fsr"));
            env["LARP_STREAMLINE_DIR"] = FmtPath(ResolveBinSubdir("streamline"));
            env["LARP_SDL_PATH"] = FmtPath(ResolveBinSubdir());
            if (Directory.Exists(srDir)) env["LARP_SHADER_REPLACE"] = FmtPath(srDir);
            env["LARP_RESOLUTION"] = res;

            long freeGb = GetFreeDiskGb(_larpRoot);
            int dstorageCap = ComputeDstorageCapGb(freeGb);
            env["MIMALLOC_PURGE_DELAY"] = "10";
            env["LARP_DSTORAGE_CACHE_GB"] = dstorageCap.ToString(CultureInfo.InvariantCulture);
            env["LARP_DSTORAGE_WORKERS"] = Math.Max(2, Math.Min(4, _logicalCores / 3)).ToString(CultureInfo.InvariantCulture);
            env["LARP_DSTORAGE_STAGING_MB"] = "32";
            env["LARP_KEEP_WORLD_LOAD"] = "1";
            env["LARP_XMA_PRIORITY"] = "1";
            env["LARP_TITLE_WATCHDOG"] = "0";
            env["LARP_SEND_AS_PREPARED"] = "0";
            env["LARP_HOST_FLOAT"] = "1";
            env["LARP_DRIVER_CACHE_QUIET"] = "1";
            env["LARP_ASYNC_RESIDENT"] = "1";

            string effVram = EffectiveVramMode();
            if (effVram == "6 GB") { env["LARP_TIER_A_TUNE"] = "1"; env["LARP_UI_HALF"] = "1"; }
            else if (effVram == "8 GB") { env["LARP_UI_HALF"] = "0"; env["LARP_KEPT_MIPS_MB"] = "0"; }
            else env["LARP_UI_HALF"] = "0";

            if (_cfg.StrictTiledAlias) env["LARP_TILED_STRICT_ALIAS"] = "1";
            if (_cfg.HdrOutput) env["LARP_HDR"] = "1";
            if (_cfg.NoTearing) env["LARP_NO_TEARING"] = "1";
            if (_cfg.Trainer) env["LARP_TRAINER"] = "1";
            if (int.TryParse(_cfg.ForceAf, out int af) && af > 0) env["LARP_FORCE_AF"] = af.ToString(CultureInfo.InvariantCulture);

            env["LARP_PROMPTS"] = _cfg.Prompts;
            if (!_cfg.DualSense) { env["LARP_DUALSENSE"] = "0"; env["LARP_DS_TRIGGERS"] = "0"; env["LARP_DS_HAPTICS"] = "0"; }
            else
            {
                env["LARP_DS_TRIGGERS"] = "1";
                env["LARP_DS_HAPTICS"] = "1";
                string sdlOff = Path.Combine(GetBinTargetRoot(), "bin", "sdl-off");
                try { Directory.CreateDirectory(sdlOff); string stray = Path.Combine(sdlOff, "SDL3.dll"); if (File.Exists(stray)) File.Delete(stray); } catch { }
                env["LARP_SDL_PATH"] = FmtPath(sdlOff);
            }

            env["LARP_DISPLAY_MODE"] = _cfg.DisplayMode;
            if (_cfg.DisplayMode == "borderless") env["LARP_BORDERLESS_EXACT"] = "1";
            env["LARP_UPSCALER"] = _cfg.Upscaler;
            env["LARP_XESS_PATH"] = FmtPath(ResolveBinSubdir("xess"));
            env["LARP_DITTOSR_PATH"] = FmtPath(ResolveBinSubdir("dittosr"));
            env["LARP_SHARPENING"] = _cfg.Sharpening == "off" ? "0" : _cfg.Sharpening;

            string effReflex = "off";
            if (_gpu.IsNvidia)
            {
                effReflex = string.Equals(_cfg.Reflex, "Auto", StringComparison.OrdinalIgnoreCase)
                    ? (_cfg.FrameGen != "off" ? "on" : "off")
                    : _cfg.Reflex;
            }
            env["LARP_REFLEX"] = effReflex;
            if (_cfg.Upscaler == "dlss" && _cfg.DlssPreset != "Default") env["LARP_DLSS_PRESET"] = _cfg.DlssPreset;
            if (_cfg.Upscaler != "off") env["LARP_UPSCALER_SCALE"] = _cfg.UpscalerScale;
            else if (_cfg.UpscalerScale != "1.00") env["LARP_RENDER_SCALE"] = _cfg.UpscalerScale;

            if (isLegacyBin)
            {
                env["LARP_RT_MISS"] = "1";
                env["LARP_AMBIENT"] = "0.65";
                env["LARP_AMBIENT_MOST"] = "2.0";
                env["LARP_AMBIENT_CALM"] = "0.70";
                env["LARP_AMBIENT_ONCE"] = "0";
                env["LARP_AMBIENT_ASIDE"] = "1";
                env["LARP_RAYMISS_KEEP"] = "0";
                env["LARP_SKIP_PIPELINES"] = "f22a76fcb967ee59,b58eb3ca6ee46427,f607780aa8e502d0,3592426e3e9142d8,6d7fe7745ab9c6d8";
                env["LARP_AMBIENT_SPECULAR"] = "0.25,0";
                env["LARP_AMBIENT_SPECULAR_BOUND"] = "1";
                env["LARP_AMBIENT_REFLECTION"] = "0.35";
                env["LARP_AMBIENT_CHROMA_SCRUB"] = "1";
                env["LARP_AMBIENT_AIR"] = "0.8";
            }

            env["LARP_FRAME_RATE"] = string.Equals(_cfg.FpsCap, "Uncap", StringComparison.OrdinalIgnoreCase) ? "240" : _cfg.FpsCap;
            env["LARP_FRAME_GENERATION"] = _cfg.FrameGen;
            if (_cfg.FrameGen != "off")
            {
                string fgBack = EffectiveFgBackend();
                env["LARP_FRAME_GENERATOR"] = fgBack;
                env["LARP_PRESENT_QUEUE"] = "1";
                if (fgBack == "mvfg") env["LARP_FG_TURN_RESET"] = "8";
                if (string.Equals(fgBack, "xess", StringComparison.OrdinalIgnoreCase))
                {
                    env["LARP_XESS_FG"] = _cfg.FrameGen.TrimEnd('x', 'X');
                    if (_cfg.FrameGen != "2x") env["LARP_MFG_UNLOCKER"] = "1";
                }
                if (_cfg.FrameGen != "2x" && (fgBack == "dlss" || fgBack == "dlss-mfg")) env["LARP_MFG_UNLOCKER"] = "1";
                if (fgBack == "dlss-mfg")
                {
                    env["LARP_FRAME_GENERATOR"] = "dlss";
                    env["LARP_MFG_UNLOCKER"] = "1";
                    if (effReflex == "off") env["LARP_REFLEX"] = "on";
                    if (NeedsExternalMfg() && HasExternalMfgDll())
                    {
                        string slSrcDir = ResolveBinSubdir("streamline");
                        string dlssDir = ResolveBinSubdir("dlss");
                        foreach (string dll in new[] { "sl.interposer.dll", "sl.common.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll" })
                        {
                            string srcDll = Path.Combine(slSrcDir, dll);
                            string dstDll = Path.Combine(dlssDir, dll);
                            try { Directory.CreateDirectory(dlssDir); if (File.Exists(srcDll) && !File.Exists(dstDll)) File.Copy(srcDll, dstDll, false); } catch { }
                        }
                        env["LARP_STREAMLINE_DIR"] = FmtPath(dlssDir);
                        env["LARP_FG_BACKEND"] = "streamline";
                    }
                }
            }
            else { env["LARP_PRESENT_QUEUE"] = _gpu.IsNvidia ? "1" : "0"; }

            args.Add("run");
            args.Add("\"" + FmtPath(gameExe) + "\"");
            args.Add("--console");
            args.Add(_cfg.Console);
            args.Add("--execute");
            if (effVram == "8 GB") { args.Add("--card-budget"); args.Add("6400"); }
            if (_cfg.StreamBudget != "Auto" && int.TryParse(_cfg.StreamBudget, out int streamMb) && streamMb > 0)
            { args.Add("--stream-budget"); args.Add(streamMb.ToString(CultureInfo.InvariantCulture)); }
            if (_cfg.SkipIntro) { args.Add("--"); args.Add("-skipToIIS"); }

            _playAfterPreload = false;
            _preloadTotal = 0;
            _activeCacheSubDir = cacheSubDir;
            _activeExePath = larpExe;
            _preloadFlagPath = Path.Combine(_larpRoot, cacheSubDir, "pipelines", "amer-needs-preload.flag");

            if (precompile)
            {
                env["LARP_PRELOAD"] = "1";
                env["LARP_CORES"] = "free";
                env["LARP_PIPELINE_HOLD_PRIORITY"] = "normal";
                PlatformApi.MemoryStatus msPre = PlatformApi.GetMemoryStatus();
                long ramGb = (long)(msPre.TotalPhys >> 30);
                long availCommitGb = (long)(msPre.AvailPageFile >> 30);
                double freePhysGb = msPre.AvailPhys / (1024.0 * 1024.0 * 1024.0);
                int maxPreload = ramGb <= 12
                    ? ((availCommitGb >= 14 && freePhysGb >= 6.0) ? 6 : 4)
                    : (ramGb <= 16 ? ((availCommitGb >= 12 && freePhysGb >= 6.5) ? 12 : 8) : 16);
                env["LARP_PRELOAD_THREADS"] = Math.Max(2, Math.Min(maxPreload, Math.Max(2, _logicalCores - 2))).ToString(CultureInfo.InvariantCulture);
            }

            string argLine = string.Join(" ", args);
            string logDir = Path.Combine(_larpRoot, "logs");
            _activeLogPath = Path.Combine(logDir, "play.log");
            _activeArchivePath = Path.Combine(logDir, $"play-{DateTime.Now:yyyyMMdd-HHmmss}.log");

            string launchFileName = isWindowsExeOnLinux ? wineRunner : larpExe;
            string launchArgs = isWindowsExeOnLinux ? $"\"{larpExe}\" {argLine}" : argLine;

            bool useTemp60 = _cfg.Force60Hz && !precompile;
            if (_cfg.AfterLaunch == "close" && !precompile && !useTemp60)
            {
                ProcessStartInfo dpsi;
                if (OperatingSystem.IsWindows())
                {
                    dpsi = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c \"\"{launchFileName}\" {launchArgs} > \"{_activeLogPath}\" 2>&1\"",
                        WorkingDirectory = _larpRoot,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                }
                else
                {
                    dpsi = new ProcessStartInfo
                    {
                        FileName = "/bin/sh",
                        Arguments = $"-c '\"{launchFileName}\" {launchArgs} > \"{_activeLogPath}\" 2>&1 &'",
                        WorkingDirectory = _larpRoot,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                }
                ScrubAndSetEnv(dpsi, env);
                Process.Start(dpsi);
                ShutdownApp();
                return;
            }

            _switchedTo60 = false;
            if (useTemp60)
            {
                _origHz = PlatformApi.GetCurrentHz();
                if (_origHz > 65 && PlatformApi.SetTempHz(60)) _switchedTo60 = true;
            }

            try
            {
                _consoleBuffer.Clear();
                _txtConsole.Text = "";
                _logWriter = new StreamWriter(_activeLogPath, false, new UTF8Encoding(false)) { AutoFlush = true };
                var psi = new ProcessStartInfo
                {
                    FileName = launchFileName,
                    Arguments = launchArgs,
                    WorkingDirectory = _larpRoot,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                ScrubAndSetEnv(psi, env);

                _activeKind = precompile ? "preload" : "play";
                _activeProc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                _activeProc.OutputDataReceived += OnProcessOutput;
                _activeProc.ErrorDataReceived += OnProcessOutput;
                _activeProc.Exited += OnProcessExited;
                _activeProc.Start();
                _activeProc.BeginOutputReadLine();
                _activeProc.BeginErrorReadLine();

                SetRunningUiState(true, precompile);
                if (precompile) StartHidingPreloadWindow();
                if (_cfg.AfterLaunch == "minimize" && !precompile) { WindowState = WindowState.Minimized; PlatformApi.TrimWorkingSet(); }
            }
            catch (Exception ex)
            {
                RestoreDisplayIfSwitched();
                CloseLogWriter();
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Failed to launch:\n" + ex.Message);
            }
        }

        private static void ScrubAndSetEnv(ProcessStartInfo psi, Dictionary<string, string> env)
        {
            var rm = psi.Environment.Keys
                .Where(k => k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) || k.Equals("MIMALLOC_PURGE_DELAY", StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (string k in rm) psi.Environment.Remove(k);
            foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;
        }

        private static readonly Regex RxPreloadQueued = new(@"earlier runs are queued.*?\bqueued=(\d+)", RegexOptions.Compiled);
        private static readonly Regex RxPreloadBeingMade = new(@"\((\d+) being made\)", RegexOptions.Compiled);

        private void OnProcessOutput(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            string line = e.Data;
            lock (_logLock) { if (_logWriter != null) { try { _logWriter.WriteLine(line); } catch { } } }
            if (_isClosed) return;

            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed) return;
                _consoleBuffer.AppendLine(line);
                if (_consoleBuffer.Length > 180000)
                    _consoleBuffer.Remove(0, _consoleBuffer.Length - 90000);
                _txtConsole.Text = _consoleBuffer.ToString();
                _txtConsole.CaretIndex = _txtConsole.Text.Length;

                if (_activeKind == "preload")
                {
                    Match q = RxPreloadQueued.Match(line);
                    if (q.Success && long.TryParse(q.Groups[1].Value, out long nq) && nq > 0) _preloadTotal = nq;
                    Match b = RxPreloadBeingMade.Match(line);
                    if (b.Success && long.TryParse(b.Groups[1].Value, out long nb))
                    {
                        if (nb > _preloadTotal) _preloadTotal = nb;
                        if (_preloadTotal > 0)
                        {
                            long done = Math.Max(0, _preloadTotal - nb);
                            int pct = (int)Math.Max(0, Math.Min(100, (done * 100L) / _preloadTotal));
                            _progPreload.IsIndeterminate = false;
                            _progPreload.Value = pct;
                            _lblPreloadStat.Text = $"{done:N0} / {_preloadTotal:N0} ({pct}%)";
                        }
                    }
                }
            });
        }

        private void OnProcessExited(object sender, EventArgs e)
        {
            int code = -1;
            try { if (_activeProc != null) code = _activeProc.ExitCode; } catch { }
            CloseLogWriter();
            try { if (File.Exists(_activeLogPath) && !string.IsNullOrEmpty(_activeArchivePath)) File.Copy(_activeLogPath, _activeArchivePath, true); } catch { }
            RestoreDisplayIfSwitched();
            if (_isClosed) return;

            string endedKind = _activeKind;
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed) return;
                StopHidingPreloadWindow();
                bool preloadOk = endedKind == "preload" && code == 0;
                bool clearFlag = preloadOk || (endedKind == "play" && !string.IsNullOrEmpty(_activeCacheSubDir) && HasWarmPipelineCache(_activeCacheSubDir));
                if (clearFlag)
                {
                    if (!string.IsNullOrEmpty(_preloadFlagPath)) { try { if (File.Exists(_preloadFlagPath)) File.Delete(_preloadFlagPath); } catch { } }
                    if (!string.IsNullOrEmpty(_activeExePath) && !string.IsNullOrEmpty(_activeCacheSubDir))
                        SaveExePreloadStamp(_activeExePath, _activeCacheSubDir);
                }
                bool playNext = preloadOk && _playAfterPreload;
                _playAfterPreload = false; _preloadFlagPath = null; _activeCacheSubDir = null; _activeExePath = null;
                Process endedProc = _activeProc;
                _activeProc = null;
                try { endedProc?.Dispose(); } catch { }
                SetRunningUiState(false, false);
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                RefreshReadiness();
                if (code != 0) _lblHeroStatus.Text = $"Exited with code {code} (see Logs)";
                if (playNext) LaunchGame(false);
            });
        }

        private void SetRunningUiState(bool running, bool precompile)
        {
            _btnPlay.IsEnabled = !running;
            _btnPlay.IsVisible = !running;
            _btnPreload.IsEnabled = !running;
            _btnStop.IsVisible = running;
            _progPreload.IsVisible = running && precompile;
            _lblPreloadStat.IsVisible = running && precompile;
            if (running)
            {
                _progPreload.IsIndeterminate = precompile;
                _progPreload.Value = 0;
                _lblPreloadStat.Text = precompile ? "Preparing..." : "";
                _lblHeroStatus.Text = precompile ? "Compiling shaders in background..." : "Running...";
            }
            else
            {
                _progPreload.IsIndeterminate = false;
                _progPreload.Value = 0;
            }
        }

        private void StartHidingPreloadWindow()
        {
            StopHidingPreloadWindow();
            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _hideTimer.Tick += (_, _) =>
            {
                try
                {
                    if (_activeProc == null || _activeProc.HasExited || _activeKind != "preload") { StopHidingPreloadWindow(); return; }
                    PlatformApi.HideProcessWindows(_activeProc.Id);
                }
                catch { }
            };
            _hideTimer.Start();
        }

        private void StopHidingPreloadWindow()
        {
            if (_hideTimer == null) return;
            _hideTimer.Stop();
            _hideTimer = null;
        }

        private bool HasNeedsPreloadFlag(string cacheSubDir)
        {
            try { return File.Exists(Path.Combine(_larpRoot, cacheSubDir, "pipelines", "amer-needs-preload.flag")); }
            catch { return false; }
        }

        private static string ComputeExeStamp(string exePath)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return "";
                var fi = new FileInfo(exePath);
                return string.Format(CultureInfo.InvariantCulture, "{0}|{1}", fi.Length, fi.LastWriteTimeUtc.Ticks);
            }
            catch { return ""; }
        }

        private bool NeedsExePreload(string exePath, string cacheSubDir)
        {
            try
            {
                string current = ComputeExeStamp(exePath);
                if (string.IsNullOrEmpty(current)) return false;
                string stampPath = Path.Combine(_larpRoot, cacheSubDir, "exe-preload.stamp");
                if (!File.Exists(stampPath))
                {
                    if (HasWarmPipelineCache(cacheSubDir)) SaveExePreloadStamp(exePath, cacheSubDir);
                    return false;
                }
                string prev = File.ReadAllText(stampPath, Encoding.UTF8).Trim();
                return !string.Equals(prev, current, StringComparison.Ordinal);
            }
            catch { return false; }
        }

        private void SaveExePreloadStamp(string exePath, string cacheSubDir)
        {
            try
            {
                string current = ComputeExeStamp(exePath);
                if (string.IsNullOrEmpty(current)) return;
                string cacheDir = Path.Combine(_larpRoot, cacheSubDir);
                Directory.CreateDirectory(cacheDir);
                File.WriteAllText(Path.Combine(cacheDir, "exe-preload.stamp"), current, new UTF8Encoding(false));
            }
            catch { }
        }

        private void StopActiveProcess() { _playAfterPreload = false; try { if (_activeProc != null && !_activeProc.HasExited) _activeProc.Kill(); } catch { } }
        private void CloseLogWriter() { lock (_logLock) { if (_logWriter != null) { try { _logWriter.Flush(); _logWriter.Dispose(); } catch { } _logWriter = null; } } }
        private void RestoreDisplayIfSwitched() { if (!_switchedTo60) return; _switchedTo60 = false; try { if (_origHz > 0) PlatformApi.SetTempHz((uint)_origHz); else PlatformApi.RestoreDefaultHz(); } catch { } }

        private async void ApplyWindowsHighPerfGpuPref()
        {
            if (!OperatingSystem.IsWindows()) return;
            PlatformApi.EnsureHighPerfGpuSilent(PlatformApi.ResolveLarpBinary(_larpRoot, false, _gameDir));
            string legacyExe = PlatformApi.ResolveLarpBinary(_larpRoot, true, _gameDir);
            if (File.Exists(legacyExe)) PlatformApi.EnsureHighPerfGpuSilent(legacyExe);
            RefreshReadiness();
            await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Windows High-Performance GPU preference applied for AMER binaries.");
        }

        private void StartNvHeapCheckAsync()
        {
            if (!_gpu.IsNvidia || !OperatingSystem.IsWindows()) return;
            var t = new Thread(() =>
            {
                int? mb = QueryNvShaderHeapSync();
                if (_isClosed) return;
                Dispatcher.UIThread.Post(() =>
                {
                    if (_isClosed) return;
                    _nvShaderHeapMb = mb;
                    RefreshReadiness();
                });
            }) { IsBackground = true };
            t.Start();
        }

        private int? QueryNvShaderHeapSync()
        {
            if (!OperatingSystem.IsWindows()) return null;
            string larpExe = PlatformApi.ResolveLarpBinary(_larpRoot, false, _gameDir);
            if (!_gpu.IsNvidia || !File.Exists(larpExe)) return null;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = larpExe,
                    Arguments = "nv-profile",
                    WorkingDirectory = _larpRoot,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using Process p = Process.Start(psi);
                if (p == null) return null;
                string stdout = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);
                Match m = Regex.Match(stdout, @"shader heap\s+(\d+)\s+MiB", RegexOptions.IgnoreCase);
                if (m.Success && int.TryParse(m.Groups[1].Value, out int parsed)) return parsed;
                if (stdout.Contains("not set", StringComparison.OrdinalIgnoreCase) || stdout.Contains("512 MiB", StringComparison.OrdinalIgnoreCase))
                    return 512;
            }
            catch { }
            return null;
        }

        private async void ApplyNvShaderHeap()
        {
            if (!_gpu.IsNvidia || !OperatingSystem.IsWindows()) return;
            string larpExe = PlatformApi.ResolveLarpBinary(_larpRoot, false, _gameDir);
            if (!File.Exists(larpExe)) { await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "bin/larp.exe not found."); return; }

            int targetMb = _gpu.IsMidOrLowVram ? 1024 : 2048;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = larpExe,
                    Arguments = "nv-profile --mb " + targetMb.ToString(CultureInfo.InvariantCulture),
                    WorkingDirectory = _larpRoot,
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using Process p = Process.Start(psi);
                p?.WaitForExit(15000);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return;
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Failed to set NVIDIA Shader Heap:\n" + ex.Message);
                return;
            }
            catch (Exception ex)
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Failed to set NVIDIA Shader Heap:\n" + ex.Message);
                return;
            }

            _nvShaderHeapMb = QueryNvShaderHeapSync();
            RefreshReadiness();
            if (_nvShaderHeapMb.HasValue && _nvShaderHeapMb.Value >= 1024)
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", $"NVIDIA Shader Heap set to {_nvShaderHeapMb.Value} MiB for AMER.");
            else
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "NVIDIA Shader Heap was not updated. Please ensure you accepted the Administrator prompt.");
        }

        private bool HasWarmPipelineCache(string cacheSubDir)
        {
            try
            {
                string pipeDir = Path.Combine(_larpRoot, cacheSubDir, "pipelines");
                if (!Directory.Exists(pipeDir)) return false;
                if (!File.Exists(Path.Combine(pipeDir, "created-pipelines.bin"))) return false;
                foreach (string blobDir in Directory.EnumerateDirectories(pipeDir, "blobs-*"))
                {
                    string mf = Path.Combine(blobDir, "warm-manifest-v1.bin");
                    if (File.Exists(mf) && new FileInfo(mf).Length > 0) return true;
                    if (Directory.EnumerateDirectories(blobDir).Take(16).Count() >= 16) return true;
                }
            }
            catch { }
            return false;
        }

        private async System.Threading.Tasks.Task<bool> CheckFreeRamBeforeLaunchAsync(bool precompile)
        {
            while (true)
            {
                PlatformApi.MemoryStatus ms = PlatformApi.GetMemoryStatus();
                double totalPhysGb = ms.TotalPhys / (1024.0 * 1024.0 * 1024.0);
                double freeRamGb = ms.AvailPhys / (1024.0 * 1024.0 * 1024.0);
                double availCommitGb = ms.AvailPageFile / (1024.0 * 1024.0 * 1024.0);

                bool isSmallRam = totalPhysGb <= 13.0;
                double minFreeRamGb = precompile ? (isSmallRam ? 6.5 : 10.0) : (isSmallRam ? 6.0 : 9.0);
                double minAvailCommitGb = precompile ? (isSmallRam ? 12.0 : 14.0) : 10.0;

                if (freeRamGb >= minFreeRamGb && availCommitGb >= minAvailCommitGb)
                    return true;

                string topApps = GetTopMemoryAppsText(5);
                string actionName = precompile ? "Compile Shaders" : "Play GTA VI";
                string msg = string.Format(
                    CultureInfo.InvariantCulture,
                    "Free system memory is low before {0}:\n" +
                    "  \u2022  Free RAM: {1:F1} / {2:F1} GB  (recommended >= {3:F1} GB)\n" +
                    "  \u2022  Available commit: {4:F1} GB  (recommended >= {5:F1} GB)\n\n" +
                    "Low free RAM can trigger heavy paging, shader-compile slowdowns, or stutters.\n\n" +
                    "Heaviest running apps (close these first if possible):\n{6}",
                    actionName, freeRamGb, totalPhysGb, minFreeRamGb, availCommitGb, minAvailCommitGb, topApps);

                DialogChoice dr = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Low Free RAM Warning", msg, DialogButtons.RetryIgnoreCancel, width: 510);
                if (dr == DialogChoice.Ignore) return true;
                if (dr != DialogChoice.Retry) return false;
                RefreshReadiness();
            }
        }

        private static string GetTopMemoryAppsText(int maxItems)
        {
            var sys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Idle", "System", "Registry", "Memory Compression", "smss", "csrss",
                "wininit", "services", "lsass", "svchost", "dwm", "fontdrvhost",
                "sihost", "ctfmon", "taskhostw", "SearchIndexer", "SecurityHealthService",
                "MsMpEng", "NisSrv", "audiodg", "spoolsv", "WmiPrvSE", "AmerLauncher",
                "systemd", "kthreadd", "kworker", "Xorg", "Xwayland", "gnome-shell", "kwin_wayland"
            };
            var memByName = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var countByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        string name = p.ProcessName;
                        if (string.IsNullOrEmpty(name) || sys.Contains(name)) continue;
                        long ws = p.WorkingSet64;
                        if (ws <= 0) continue;
                        memByName[name] = (memByName.TryGetValue(name, out long prevMem) ? prevMem : 0L) + ws;
                        countByName[name] = (countByName.TryGetValue(name, out int prevCnt) ? prevCnt : 0) + 1;
                    }
                    catch { }
                    finally { try { p.Dispose(); } catch { } }
                }
            }
            catch { }

            var top = memByName.Where(kv => kv.Value >= (100L << 20)).OrderByDescending(kv => kv.Value).Take(maxItems).ToList();
            if (top.Count == 0) return "  (No large background apps detected above 100 MB)";

            var sb = new StringBuilder();
            for (int i = 0; i < top.Count; i++)
            {
                string n = top[i].Key;
                double mb = top[i].Value / (1024.0 * 1024.0);
                int cnt = countByName.TryGetValue(n, out int c) ? c : 1;
                if (i > 0) sb.AppendLine();
                sb.Append(cnt > 1
                    ? string.Format(CultureInfo.InvariantCulture, "  \u2022  {0} ({1} proc): {2:N0} MB", n, cnt, mb)
                    : string.Format(CultureInfo.InvariantCulture, "  \u2022  {0}: {1:N0} MB", n, mb));
            }
            return sb.ToString();
        }

        private async void ApplyPagefileFix()
        {
            if (!OperatingSystem.IsWindows())
            {
                await ApplyLinuxSwapFixAsync();
                return;
            }

            DriveInfo bestDrive = null;
            try
            {
                string larpDriveRoot = Path.GetPathRoot(_larpRoot) ?? "";
                var fixedDrives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList();
                bestDrive = fixedDrives.FirstOrDefault(d => string.Equals(d.Name, larpDriveRoot, StringComparison.OrdinalIgnoreCase) && d.AvailableFreeSpace >= 38L * 1024 * 1024 * 1024)
                    ?? fixedDrives.OrderByDescending(d => d.AvailableFreeSpace).FirstOrDefault();
            }
            catch { }

            if (bestDrive == null)
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Could not detect a ready local drive for pagefile.sys.");
                return;
            }

            long freeGb = bestDrive.AvailableFreeSpace / (1024L * 1024L * 1024L);
            int initMb = freeGb >= 40 ? 24576 : (freeGb >= 28 ? 16384 : 0);
            int maxMb = freeGb >= 40 ? 32768 : (freeGb >= 28 ? 24576 : 0);
            if (initMb == 0)
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Windows Paging File",
                    $"Drive {bestDrive.Name} only has {freeGb} GB free (at least 28 GB free is recommended for a 16-24 GB pagefile).");
                return;
            }

            string pfPath = bestDrive.Name.TrimEnd('\\') + "\\pagefile.sys";
            DialogChoice confirm = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Fix Windows Paging File",
                $"Configure Windows Paging File on {pfPath} ({initMb}\u2013{maxMb} MB; {freeGb} GB free)?\n\nRequires 1 Administrator UAC prompt and a Windows restart afterwards to take effect.",
                DialogButtons.YesNo);
            if (confirm != DialogChoice.Yes) return;

            string psScript = string.Format(CultureInfo.InvariantCulture,
                "$ErrorActionPreference='Stop'; " +
                "$cs=Get-CimInstance Win32_ComputerSystem; " +
                "if($cs.AutomaticManagedPagefile){{ Set-CimInstance -InputObject $cs -Property @{{AutomaticManagedPagefile=$false}} }}; " +
                "Get-CimInstance Win32_PageFileSetting -ErrorAction SilentlyContinue | Remove-CimInstance -ErrorAction SilentlyContinue; " +
                "New-CimInstance -ClassName Win32_PageFileSetting -Property @{{Name='{0}';InitialSize={1};MaximumSize={2}}} | Out-Null",
                pfPath.Replace("'", "''"), initMb, maxMb);
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using Process p = Process.Start(psi);
                p?.WaitForExit(20000);
                if (p == null || p.ExitCode != 0)
                {
                    await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", $"Windows Paging File update did not complete (exit code {(p != null ? p.ExitCode.ToString(CultureInfo.InvariantCulture) : "?")}).");
                    return;
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return;
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Failed to configure Windows Paging File:\n" + ex.Message);
                return;
            }
            catch (Exception ex)
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Failed to configure Windows Paging File:\n" + ex.Message);
                return;
            }

            RefreshReadiness();
            await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Restart Recommended",
                $"Windows Paging File configured ({pfPath}: {initMb}\u2013{maxMb} MB).\nPlease restart Windows so the new virtual memory commit limit becomes active.");
        }

        private async System.Threading.Tasks.Task ApplyLinuxSwapFixAsync()
        {
            long freeGb = GetFreeDiskGb("/");
            int swapGb = freeGb >= 40 ? 24 : (freeGb >= 28 ? 16 : 0);
            if (swapGb == 0)
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Linux Swap",
                    $"Root filesystem (/) only has {freeGb} GB free (at least 28 GB free is recommended for a 16\u201324 GB swapfile).");
                return;
            }

            string swapPath = File.Exists("/swapfile") ? "/swapfile-amer" : "/swapfile";
            DialogChoice confirm = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Fix Linux Swap",
                $"Create and activate a {swapGb} GB Linux swapfile at {swapPath} ({freeGb} GB free on /)?\n\n" +
                "Requires 1 administrator password prompt (pkexec) and persists across reboots in /etc/fstab.",
                DialogButtons.YesNo);
            if (confirm != DialogChoice.Yes) return;

            string pkexec = PlatformApi.FindInPath("pkexec");
            string script =
                $"set -e; " +
                $"SWAP='{swapPath}'; " +
                $"FSTYPE=$(stat -f -c %T / 2>/dev/null || echo ''); " +
                $"if [ \"$FSTYPE\" = \"btrfs\" ]; then rm -f \"$SWAP\"; truncate -s 0 \"$SWAP\"; chattr +C \"$SWAP\" 2>/dev/null || true; fi; " +
                $"fallocate -l {swapGb}G \"$SWAP\" 2>/dev/null || dd if=/dev/zero of=\"$SWAP\" bs=1M count={swapGb * 1024} status=none; " +
                $"chmod 600 \"$SWAP\"; " +
                $"mkswap \"$SWAP\"; " +
                $"swapon \"$SWAP\"; " +
                $"grep -qF \"$SWAP\" /etc/fstab || printf '%s\\tnone\\tswap\\tsw\\t0\\t0\\n' \"$SWAP\" >> /etc/fstab";

            if (string.IsNullOrEmpty(pkexec))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Linux Swap",
                    $"pkexec was not found. Run this as root in a terminal:\n\nsudo sh -c '{script}'", width: 540);
                return;
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = pkexec,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                };
                psi.ArgumentList.Add("sh");
                psi.ArgumentList.Add("-c");
                psi.ArgumentList.Add(script);

                using Process p = Process.Start(psi);
                if (p == null)
                {
                    await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Failed to start pkexec.");
                    return;
                }
                string stderr = await p.StandardError.ReadToEndAsync();
                await p.WaitForExitAsync();
                if (p.ExitCode == 126 || p.ExitCode == 127) return; // Dismissed / cancelled auth
                if (p.ExitCode != 0)
                {
                    await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Linux Swap",
                        $"Swap setup failed (exit code {p.ExitCode}):\n{stderr.Trim()}");
                    return;
                }
            }
            catch (Exception ex)
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Linux Swap", "Failed to configure Linux swap:\n" + ex.Message);
                return;
            }

            RefreshReadiness();
            await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Linux Swap Active",
                $"Linux swapfile configured and activated ({swapPath}: {swapGb} GB).");
        }

        // ====================================================================
        // Pipeline Seed, Cache, Disk, Folder Pickers, Saves, Updates
        // ====================================================================
        private static List<string> ReadEmbeddedGzipLines(string resourceName)
        {
            var lines = new List<string>();
            try
            {
                using Stream raw = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
                if (raw == null) return lines;
                using var gz = new GZipStream(raw, CompressionMode.Decompress);
                using var sr = new StreamReader(gz, Encoding.UTF8);
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    string t = line.Trim();
                    if (t.Length == 32) lines.Add(t);
                }
            }
            catch { }
            return lines;
        }

        private void MergePipelineKeyFile(string targetPath, string siblingPath, string embeddedResourceName, int maxEntries)
        {
            try
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var merged = new List<string>();
                int initialCount = 0;

                if (File.Exists(targetPath))
                {
                    foreach (string rawLine in File.ReadAllLines(targetPath, Encoding.UTF8))
                    {
                        string t = rawLine.Trim();
                        if (t.Length > 0 && seen.Add(t)) { merged.Add(t); initialCount++; }
                    }
                }
                if (!string.IsNullOrEmpty(siblingPath) && File.Exists(siblingPath))
                {
                    foreach (string rawLine in File.ReadAllLines(siblingPath, Encoding.UTF8))
                    {
                        if (merged.Count >= maxEntries) break;
                        string t = rawLine.Trim();
                        if (t.Length > 0 && seen.Add(t)) merged.Add(t);
                    }
                }
                if (merged.Count < maxEntries)
                {
                    foreach (string hash in ReadEmbeddedGzipLines(embeddedResourceName))
                    {
                        if (merged.Count >= maxEntries) break;
                        if (seen.Add(hash)) merged.Add(hash);
                    }
                }
                if (merged.Count > initialCount || (!File.Exists(targetPath) && merged.Count > 0))
                {
                    string dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllLines(targetPath, merged, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private void EnsurePipelineSeedAndSync(string cacheSubDir)
        {
            string siblingSubDir = string.Equals(cacheSubDir, Path.Combine("cache", "legacy"), StringComparison.OrdinalIgnoreCase)
                ? "cache" : Path.Combine("cache", "legacy");
            string targetDir = Path.Combine(_larpRoot, cacheSubDir, "pipelines");
            string siblingDir = Path.Combine(_larpRoot, siblingSubDir, "pipelines");
            MergePipelineKeyFile(Path.Combine(targetDir, "drawn-pipelines.txt"), Path.Combine(siblingDir, "drawn-pipelines.txt"), "amer_seed_drawn.txt.gz", 8192);
            MergePipelineKeyFile(Path.Combine(targetDir, "quad-pipelines.txt"), Path.Combine(siblingDir, "quad-pipelines.txt"), "amer_seed_quad.txt.gz", 4096);
        }

        private void TrimDrawnPipelines(string cacheSubDir)
        {
            string f = Path.Combine(_larpRoot, cacheSubDir, "pipelines", "drawn-pipelines.txt");
            if (!File.Exists(f)) return;
            try
            {
                string[] raw = File.ReadAllLines(f, Encoding.UTF8).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
                if (raw.Length <= 8192) return;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var kept = new List<string>(8192);
                int head = Math.Min(2048, raw.Length);
                for (int i = 0; i < head; i++) if (seen.Add(raw[i])) kept.Add(raw[i]);
                var tail = new List<string>();
                for (int i = raw.Length - 1; i >= head && (kept.Count + tail.Count) < 8192; i--) if (seen.Add(raw[i])) tail.Add(raw[i]);
                tail.Reverse(); kept.AddRange(tail);
                File.WriteAllLines(f, kept, new UTF8Encoding(false));
            }
            catch { }
        }

        private static string ComputeShaderReplaceStamp(string srDir)
        {
            if (!Directory.Exists(srDir)) return "none";
            try
            {
                string[] files = Directory.GetFiles(srDir)
                    .Where(f => f.EndsWith(".dxil", StringComparison.OrdinalIgnoreCase)
                        || f.EndsWith(".views", StringComparison.OrdinalIgnoreCase)
                        || f.EndsWith(".interface", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                var sb = new StringBuilder();
                foreach (string f in files)
                {
                    var fi = new FileInfo(f);
                    sb.Append(fi.Name).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks).Append(';');
                }
                using SHA256 sha = SHA256.Create();
                return files.Length.ToString(CultureInfo.InvariantCulture) + ":" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "");
            }
            catch { return "err"; }
        }

        private string ResolveShaderReplaceDir(bool isLegacyBin)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(_gameDir))
            {
                if (isLegacyBin)
                {
                    candidates.Add(Path.Combine(_gameDir, "legacy", "shader-replace"));
                    candidates.Add(Path.Combine(_gameDir, "bin", "legacy", "shader-replace"));
                }
                candidates.Add(Path.Combine(_gameDir, "shader-replace"));
                candidates.Add(Path.Combine(_gameDir, "bin", "shader-replace"));
            }
            candidates.Add(Path.Combine(_larpRoot, isLegacyBin ? Path.Combine("bin", "legacy", "shader-replace") : Path.Combine("bin", "shader-replace")));
            candidates.Add(Path.Combine(_larpRoot, "shader-replace"));

            foreach (string dir in candidates)
            {
                if (Directory.Exists(dir)) return dir;
            }
            return candidates[0];
        }

        private void InvalidateWarmManifestIfShaderReplaceChanged(string srDir, string cacheSubDir)
        {
            string cacheDir = Path.Combine(_larpRoot, cacheSubDir);
            string stampPath = Path.Combine(cacheDir, "shader-replace.stamp");
            string current = ComputeShaderReplaceStamp(srDir);
            try
            {
                Directory.CreateDirectory(cacheDir);
                if (!File.Exists(stampPath)) { File.WriteAllText(stampPath, current, new UTF8Encoding(false)); return; }
                string prev = File.ReadAllText(stampPath, Encoding.UTF8).Trim();
                if (!string.Equals(prev, current, StringComparison.Ordinal))
                {
                    AppUpdater.DeleteWarmManifestsInCacheDir(cacheDir);
                    string pipeDir = Path.Combine(cacheDir, "pipelines");
                    if (Directory.Exists(pipeDir))
                    {
                        try { File.WriteAllText(Path.Combine(pipeDir, "amer-needs-preload.flag"), current, new UTF8Encoding(false)); } catch { }
                    }
                    File.WriteAllText(stampPath, current, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private static long DeleteDirSafe(string dir)
        {
            if (!Directory.Exists(dir)) return 0;
            long freed = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { freed += new FileInfo(f).Length; } catch { }
                }
                Directory.Delete(dir, true);
            }
            catch { }
            return freed;
        }

        private static bool IsGameProcessRunning() =>
            Process.GetProcessesByName("larp").Length > 0 || Process.GetProcessesByName("larp-legacy").Length > 0;

        private async void ClearCompiledShaderCache()
        {
            if ((_activeProc != null && !_activeProc.HasExited) || IsGameProcessRunning())
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Please close the game before clearing the shader cache.");
                return;
            }
            DialogChoice dr = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Clear Shader Cache",
                "Clear compiled shader cache & driver pipeline blobs?\n\n" +
                "Deletes: cache/shaders/ and blobs-windows-* (warm-manifest) in Standard & Legacy caches.\n" +
                "Preserves: saves (data/), settings.ini, DirectStorage cache, and pipeline list.\n\n" +
                "Run 'Compile Shaders' once after clearing for smooth gameplay.",
                DialogButtons.YesNo);
            if (dr != DialogChoice.Yes) return;

            long freedBytes = 0;
            foreach (string relCache in new[] { "cache", Path.Combine("cache", "legacy") })
            {
                string cacheDir = Path.Combine(_larpRoot, relCache);
                if (!Directory.Exists(cacheDir)) continue;
                string shadersDir = Path.Combine(cacheDir, "shaders");
                freedBytes += DeleteDirSafe(shadersDir);
                Directory.CreateDirectory(shadersDir);

                foreach (string parent in new[] { cacheDir, Path.Combine(cacheDir, "pipelines") })
                {
                    if (!Directory.Exists(parent)) continue;
                    try
                    {
                        foreach (string blobDir in Directory.GetDirectories(parent, "blobs-windows-*"))
                            freedBytes += DeleteDirSafe(blobDir);
                    }
                    catch { }
                }
                try
                {
                    foreach (string sName in new[] { "shader-replace.stamp", "exe-preload.stamp" })
                    {
                        string stampPath = Path.Combine(cacheDir, sName);
                        if (File.Exists(stampPath)) File.Delete(stampPath);
                    }
                    foreach (string mfName in new[] { "amer-preloaded.txt", "amer-needs-preload.flag" })
                    {
                        string mfPath = Path.Combine(cacheDir, "pipelines", mfName);
                        if (File.Exists(mfPath)) File.Delete(mfPath);
                    }
                }
                catch { }
            }

            RefreshReadiness();
            double mb = freedBytes / (1024.0 * 1024.0);
            string sizeStr = mb >= 1024.0 ? $"{mb / 1024.0:F2} GB" : $"{mb:F1} MB";
            await ThemedDialog.ShowMessageAsync(this, _pal, "AMER",
                $"Cleared {sizeStr} of compiled shader & pipeline cache.\nClick 'Compile Shaders' before pressing PLAY.");
        }

        private static int ComputeDstorageCapGb(long freeGb)
        {
            PlatformApi.MemoryStatus ms = PlatformApi.GetMemoryStatus();
            double totalRamGb = ms.TotalPhys / (1024.0 * 1024.0 * 1024.0);
            int diskCap = freeGb >= 22 ? 12 : freeGb >= 14 ? 6 : freeGb >= 10 ? 4 : freeGb >= 6 ? 2 : 0;
            int ramCap = totalRamGb > 18.0 ? 12 : totalRamGb > 13.0 ? 6 : totalRamGb > 10.0 ? 4 : 2;
            return Math.Min(diskCap, ramCap);
        }

        private static long GetFreeDiskGb(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)) ?? "/").AvailableFreeSpace / (1024L * 1024L * 1024L); }
            catch { return 0; }
        }

        private static double GetFreeDiskGbExact(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)) ?? "/").AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0); }
            catch { return 0.0; }
        }

        private async void BrowseGameFolder()
        {
            IStorageFolder suggested = null;
            if (!string.IsNullOrEmpty(_gameDir) && Directory.Exists(_gameDir))
                suggested = await StorageProvider.TryGetFolderFromPathAsync(_gameDir);

            IReadOnlyList<IStorageFolder> pickedList = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select folder containing game_scarlett_master.exe",
                AllowMultiple = false,
                SuggestedStartLocation = suggested
            });
            if (pickedList == null || pickedList.Count == 0) return;
            string picked = pickedList[0].Path.LocalPath.TrimEnd('\\', '/');
            if (!File.Exists(Path.Combine(picked, "game_scarlett_master.exe")))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "game_scarlett_master.exe was not found in that folder.");
                return;
            }
            _gameDir = picked;
            EnsureGameDirs();
            if (_lblGameDirVal != null) _lblGameDirVal.Text = _gameDir;
            try { File.WriteAllText(Path.Combine(_larpRoot, "game-dir.txt"), _gameDir + Environment.NewLine, new UTF8Encoding(false)); } catch { }
            RefreshReadiness();
        }

        private async void BrowseProtonBinFolder()
        {
            IStorageFolder suggested = null;
            if (!string.IsNullOrEmpty(_cfg.ProtonBinPath) && Directory.Exists(_cfg.ProtonBinPath))
                suggested = await StorageProvider.TryGetFolderFromPathAsync(_cfg.ProtonBinPath);

            IReadOnlyList<IStorageFolder> pickedList = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select Proton bin folder (containing wine and wineserver)",
                AllowMultiple = false,
                SuggestedStartLocation = suggested
            });
            if (pickedList == null || pickedList.Count == 0) return;

            string picked = pickedList[0].Path.LocalPath.TrimEnd('\\', '/');
            string resolved = PlatformApi.ResolveProtonBinDir(picked);
            if (string.IsNullOrEmpty(resolved))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Proton Bin Path",
                    "Could not find both 'wine' and 'wineserver' in that folder (or its files/bin subfolder).");
                return;
            }
            _cfg.ProtonBinPath = resolved;
            if (_lblProtonBinVal != null) _lblProtonBinVal.Text = _cfg.ProtonBinPath;
            SaveConfigSilent();
            RefreshReadiness();
        }

        private async void BrowseProtonPrefixFolder()
        {
            IStorageFolder suggested = null;
            if (!string.IsNullOrEmpty(_cfg.ProtonPrefixPath) && Directory.Exists(_cfg.ProtonPrefixPath))
                suggested = await StorageProvider.TryGetFolderFromPathAsync(_cfg.ProtonPrefixPath);

            IReadOnlyList<IStorageFolder> pickedList = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select Proton prefix (PFX) or compatdata folder",
                AllowMultiple = false,
                SuggestedStartLocation = suggested
            });
            if (pickedList == null || pickedList.Count == 0) return;

            string picked = pickedList[0].Path.LocalPath.TrimEnd('\\', '/');
            string resolved = PlatformApi.ResolveProtonPrefixDir(picked);
            if (string.IsNullOrEmpty(resolved))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Proton Prefix (PFX)",
                    "Selected folder is not a valid prefix directory.");
                return;
            }
            _cfg.ProtonPrefixPath = resolved;
            SaveConfigSilent();
            RefreshReadiness();
        }

        private void ClearProtonPrefixFolder()
        {
            if (string.IsNullOrWhiteSpace(_cfg.ProtonPrefixPath)) return;
            _cfg.ProtonPrefixPath = "";
            SaveConfigSilent();
            RefreshReadiness();
        }

        private static bool HasAnyFile(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            try { return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any(); }
            catch { return false; }
        }

        private static void CopyDirectory(string srcDir, string dstDir)
        {
            Directory.CreateDirectory(dstDir);
            foreach (string file in Directory.GetFiles(srcDir))
                File.Copy(file, Path.Combine(dstDir, Path.GetFileName(file)), true);
            foreach (string sub in Directory.GetDirectories(srcDir))
                CopyDirectory(sub, Path.Combine(dstDir, Path.GetFileName(sub)));
        }

        private static string ResolveSavesFolder(string picked)
        {
            string[] candidates =
            {
                Path.Combine(picked, "data", "7952987A", "saves"),
                Path.Combine(picked, "7952987A", "saves"),
                Path.Combine(picked, "saves"),
                picked
            };
            foreach (string c in candidates)
            {
                if (HasAnyFile(c))
                {
                    if (c.Equals(picked, StringComparison.OrdinalIgnoreCase))
                    {
                        string leaf = Path.GetFileName(c.TrimEnd('\\', '/')) ?? "";
                        if (!leaf.Equals("saves", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(Path.Combine(c, "0009000000000001")))
                            continue;
                    }
                    return c;
                }
            }
            return null;
        }

        private void TryAutoImportAppDataSaves()
        {
            try
            {
                string localSaves = Path.Combine(_larpRoot, "data", "7952987A", "saves");
                if (HasAnyFile(localSaves)) return;
                foreach (string srcSaves in PlatformApi.GetAutoImportSavesCandidates(_cfg.ProtonPrefixPath))
                {
                    if (!HasAnyFile(srcSaves)) continue;
                    if (string.Equals(Path.GetFullPath(srcSaves).TrimEnd('\\', '/'), Path.GetFullPath(localSaves).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                        continue;
                    CopyDirectory(srcSaves, localSaves);
                    _importedSaveNotice = "Existing saves imported automatically.";
                    return;
                }
            }
            catch { }
        }

        private async void ImportSavesFromFolder()
        {
            IReadOnlyList<IStorageFolder> pickedList = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select an existing install, data, or saves folder",
                AllowMultiple = false
            });
            if (pickedList == null || pickedList.Count == 0) return;

            string picked = pickedList[0].Path.LocalPath.TrimEnd('\\', '/');
            string srcSaves = ResolveSavesFolder(picked);
            if (string.IsNullOrEmpty(srcSaves))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "No valid save files (7952987A/saves) were found in that folder.");
                return;
            }
            string localSaves = Path.Combine(_larpRoot, "data", "7952987A", "saves");
            if (string.Equals(Path.GetFullPath(srcSaves).TrimEnd('\\', '/'), Path.GetFullPath(localSaves).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "That is already AMER's active saves folder.");
                return;
            }
            try
            {
                string backupNote = "";
                if (HasAnyFile(localSaves))
                {
                    string bak = Path.Combine(_larpRoot, "data", "7952987A", $"saves.before-import-{DateTime.Now:yyyyMMdd-HHmmss}.bak");
                    CopyDirectory(localSaves, bak);
                    backupNote = "\nPrevious saves backed up to:\n" + bak;
                }
                CopyDirectory(srcSaves, localSaves);
                RefreshReadiness();
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Saves imported successfully from:\n" + srcSaves + backupNote);
            }
            catch (Exception ex)
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Failed to import saves:\n" + ex.Message);
            }
        }

        private void OpenControlsIni()
        {
            string p = Path.Combine(_larpRoot, "controls.ini");
            if (!File.Exists(p))
            {
                string ex = Path.Combine(_larpRoot, "controls.example.ini");
                if (File.Exists(ex)) File.Copy(ex, p);
            }
            if (File.Exists(p)) PlatformApi.OpenFileInEditor(p);
        }

        // ====================================================================
        // Official Upscaler Runtime Downloader & App Updater
        // ====================================================================
        private void SetDownloadUiState(bool active, string statusText)
        {
            _downloadingRuntimes = active;
            _btnPlay.IsEnabled = !active;
            _btnPreload.IsEnabled = !active;
            if (_btnDlDlss != null) _btnDlDlss.IsEnabled = !active;
            if (_btnDlFsr != null) _btnDlFsr.IsEnabled = !active;
            if (_btnDlXess != null) _btnDlXess.IsEnabled = !active;
            if (_btnDlMfg != null) _btnDlMfg.IsEnabled = !active;
            if (_btnFixAllSetup != null && active) _btnFixAllSetup.IsEnabled = false;
            if (_btnCheckUpdate != null) _btnCheckUpdate.IsEnabled = !active;
            if (_btnAdvCheckUpdate != null) _btnAdvCheckUpdate.IsEnabled = !active;
            _progPreload.IsVisible = active;
            _lblPreloadStat.IsVisible = active;
            if (active)
            {
                _btnMissingFix.IsVisible = false;
                _progPreload.IsIndeterminate = false;
                _progPreload.Value = 0;
                _lblPreloadStat.Text = "0%";
                _lblHeroStatus.Text = statusText;
                SwitchPage("Play");
            }
            else
            {
                RefreshReadiness();
            }
        }

        private async void OnCheckUpdateClicked()
        {
            if (_downloadingRuntimes || _checkingUpdates) return;
            if (_activeProc != null && !_activeProc.HasExited)
            {
                await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Please close the running game before checking/installing updates.");
                return;
            }
            if (_pendingUpdate != null && AppUpdater.IsNewer(_pendingUpdate.TagName, AppVersion))
            {
                PromptAndInstallUpdate(_pendingUpdate);
                return;
            }
            CheckForUpdatesAsync(true);
        }

        private void CheckForUpdatesAsync(bool interactive)
        {
            if (_checkingUpdates || _downloadingRuntimes) return;
            _checkingUpdates = true;
            if (_btnCheckUpdate != null) _btnCheckUpdate.Text = "Checking...";
            if (_btnAdvCheckUpdate != null) _btnAdvCheckUpdate.Text = "Checking...";
            if (_lblAdvUpdateVal != null) _lblAdvUpdateVal.Text = "Checking...";

            var t = new Thread(() =>
            {
                AppUpdater.ReleaseInfo rel = null;
                string err = null;
                try { rel = AppUpdater.FetchLatestRelease(AppVersion); }
                catch (Exception ex) { err = ex.Message; }

                if (_isClosed) return;
                Dispatcher.UIThread.Post(async () =>
                {
                    if (_isClosed) return;
                    _checkingUpdates = false;
                    if (err != null)
                    {
                        UpdateCheckUiLabels(null);
                        if (interactive)
                        {
                            DialogChoice dr = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Check Update",
                                $"Could not check GitHub releases:\n{err}\n\nOpen the GitHub Releases page in your browser?",
                                DialogButtons.YesNo);
                            if (dr == DialogChoice.Yes) AppUpdater.OpenReleasesPage();
                        }
                        return;
                    }

                    bool newer = rel != null && AppUpdater.IsNewer(rel.TagName, AppVersion);
                    _pendingUpdate = newer ? rel : null;
                    UpdateCheckUiLabels(rel);
                    RefreshReadiness();

                    if (interactive)
                    {
                        if (newer) PromptAndInstallUpdate(rel);
                        else
                        {
                            string latestLabel = rel != null && !string.IsNullOrEmpty(rel.TagName) ? rel.TagName : ("v" + AppVersion);
                            await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Up to Date",
                                $"You are up to date.\n\nInstalled: v{AppVersion}\nLatest GitHub Release: {latestLabel}");
                        }
                    }
                });
            }) { IsBackground = true };
            t.Start();
        }

        private void UpdateCheckUiLabels(AppUpdater.ReleaseInfo rel)
        {
            bool newer = _pendingUpdate != null && AppUpdater.IsNewer(_pendingUpdate.TagName, AppVersion);
            if (_btnCheckUpdate != null)
            {
                _btnCheckUpdate.Text = newer ? ("Update: " + _pendingUpdate.TagName) : "Check Update";
                _btnCheckUpdate.Primary = newer;
            }
            if (_btnAdvCheckUpdate != null)
            {
                _btnAdvCheckUpdate.Text = newer ? "Update Now" : "Check Update";
                _btnAdvCheckUpdate.Primary = newer;
            }
            if (_lblAdvUpdateVal != null)
            {
                if (newer) _lblAdvUpdateVal.Text = "New: " + _pendingUpdate.TagName;
                else if (rel != null && !string.IsNullOrEmpty(rel.TagName)) _lblAdvUpdateVal.Text = "Up to date (" + rel.TagName + ")";
                else _lblAdvUpdateVal.Text = "v" + AppVersion;
            }
            if (_lblVersionCaption != null)
            {
                if (newer)
                {
                    if (_updateBlinkTimer == null)
                    {
                        _updateBlinkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(520) };
                        _updateBlinkTimer.Tick += (_, _) =>
                        {
                            if (_isClosed || _lblVersionCaption == null) return;
                            _updateBlinkPhase = !_updateBlinkPhase;
                            _lblVersionCaption.Foreground = _updateBlinkPhase
                                ? new Avalonia.Media.SolidColorBrush(_pal.BrandGoldBright)
                                : new Avalonia.Media.SolidColorBrush(_pal.BrandGoldDim);
                        };
                    }
                    if (!_updateBlinkTimer.IsEnabled) { _updateBlinkPhase = true; _updateBlinkTimer.Start(); }
                }
                else
                {
                    _updateBlinkTimer?.Stop();
                    _lblVersionCaption.Foreground = _pal.BrandGoldBrush;
                }
            }
        }

        private async void PromptAndInstallUpdate(AppUpdater.ReleaseInfo rel)
        {
            if (rel == null || _downloadingRuntimes) return;
            string notes = AppUpdater.SummarizeNotes(rel.Body, 450);
            string sizeInfo = rel.ZipSize > 0 ? string.Format(CultureInfo.InvariantCulture, " ({0:F1} MB)", rel.ZipSize / 1048576.0) : "";
            bool hasZip = !string.IsNullOrEmpty(rel.ZipUrl);

            if (!hasZip)
            {
                DialogChoice openDr = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Update Available",
                    $"AMER {rel.TagName} is available (installed: v{AppVersion}).\n\n{notes}\n\nOpen the GitHub release page to download?",
                    DialogButtons.YesNo);
                if (openDr == DialogChoice.Yes) AppUpdater.OpenReleaseUrl(rel.HtmlUrl);
                return;
            }

            DialogChoice dr = await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Update Available",
                $"AMER {rel.TagName}{sizeInfo} is available (installed: v{AppVersion}).\n\n{notes}\n\n" +
                "Yes = Download, SHA-256 verify & auto-update now (saves & settings preserved)\n" +
                "No = Open GitHub release page in browser",
                DialogButtons.YesNoCancel);

            if (dr == DialogChoice.No) { AppUpdater.OpenReleaseUrl(rel.HtmlUrl); return; }
            if (dr != DialogChoice.Yes) return;
            StartAppUpdateDownload(rel);
        }

        private void StartAppUpdateDownload(AppUpdater.ReleaseInfo rel)
        {
            if (_downloadingRuntimes || (_activeProc != null && !_activeProc.HasExited)) return;
            SetDownloadUiState(true, "Downloading AMER " + rel.TagName + "...");
            var t = new Thread(() =>
            {
                string err = null;
                AppUpdater.StagedUpdate staged = null;
                try
                {
                    staged = AppUpdater.DownloadAndStage(_larpRoot, rel, (pct, msg) =>
                    {
                        if (_isClosed) return;
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (_isClosed) return;
                            int clamped = Math.Max(0, Math.Min(100, pct));
                            _progPreload.Value = clamped;
                            _lblPreloadStat.Text = clamped + "%";
                            _lblHeroStatus.Text = msg;
                        });
                    });
                }
                catch (Exception ex) { err = ex.Message; }

                if (_isClosed) return;
                Dispatcher.UIThread.Post(async () =>
                {
                    if (_isClosed) return;
                    if (err != null)
                    {
                        SetDownloadUiState(false, "");
                        await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Update", "Update failed:\n" + err);
                        return;
                    }
                    _lblHeroStatus.Text = "Restarting AMER to finish update...";
                    try
                    {
                        AppUpdater.LaunchSwapperAndRestart(staged);
                        ShutdownApp();
                    }
                    catch (Exception ex)
                    {
                        SetDownloadUiState(false, "");
                        await ThemedDialog.ShowMessageAsync(this, _pal, "AMER \u2014 Update", "Update files were prepared, but launcher restart failed:\n" + ex.Message);
                    }
                });
            }) { IsBackground = true };
            t.Start();
        }

        private void StartRuntimeDownload(bool dlssCore, bool dlssFg, bool fsr, bool xess = false, bool mfgUnlocker = false)
        {
            if (_downloadingRuntimes || (_activeProc != null && !_activeProc.HasExited)) return;
            SetDownloadUiState(true, "Preparing download...");
            var t = new Thread(() =>
            {
                string err = null;
                int installed = 0;
                try
                {
                    installed = RuntimeDownloader.Install(GetBinTargetRoot(), dlssCore, dlssFg, fsr, xess, mfgUnlocker, (pct, msg) =>
                    {
                        if (_isClosed) return;
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (_isClosed) return;
                            int clamped = Math.Max(0, Math.Min(100, pct));
                            _progPreload.Value = clamped;
                            _lblPreloadStat.Text = clamped + "%";
                            _lblHeroStatus.Text = msg;
                        });
                    });
                }
                catch (Exception ex) { err = ex.Message; }

                if (_isClosed) return;
                Dispatcher.UIThread.Post(async () =>
                {
                    if (_isClosed) return;
                    SetDownloadUiState(false, "");
                    if (err != null)
                    {
                        await ThemedDialog.ShowMessageAsync(this, _pal, "AMER", "Download failed:\n" + err);
                    }
                    else
                    {
                        _lblHeroStatus.Text = installed > 0
                            ? $"Installed and verified {installed} upscaler file(s)."
                            : "All selected upscaler DLLs are already verified.";
                        await ThemedDialog.ShowMessageAsync(this, _pal, "AMER",
                            installed > 0
                                ? $"Downloaded and SHA-256 verified {installed} file(s) into bin/."
                                : "All selected upscaler DLLs are already present and SHA-256 verified.");
                    }
                });
            }) { IsBackground = true };
            t.Start();
        }
    }
}
