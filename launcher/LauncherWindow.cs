using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using AmerLauncher.Controls;
using AmerLauncher.Core;
using ToggleSwitch = AmerLauncher.Controls.ToggleSwitch;

namespace AmerLauncher
{
    public sealed partial class LauncherWindow : Window
    {
        private const string AppVersion = "5.2.8.1";
        private static readonly FontFamily MonoFont = new("JetBrains Mono, Cascadia Mono, Consolas, Liberation Mono, DejaVu Sans Mono, monospace");

        private readonly string _larpRoot;
        private readonly string _configPath;
        private readonly PlatformApi.GpuInfo _gpu;
        private readonly PlatformApi.ScreenSize _nativeRes;
        private readonly int _nativeHz;
        private readonly int _logicalCores;

        private LauncherConfig _cfg;
        private Palette _pal;
        private string _gameDir = "";
        private bool _loadingUi;
        private bool _advancedBuilt;
        private string _advFilter = "All";
        private string _currentPage = "Play";
        private string _currentSubTab = "up";

        private Process _activeProc;
        private string _activeKind = "";
        private DispatcherTimer _hideTimer;
        private long _preloadTotal;
        private bool _playAfterPreload;
        private string _preloadFlagPath, _activeCacheSubDir, _activeExePath;
        private bool _downloadingRuntimes;
        private bool _checkingUpdates;
        private AppUpdater.ReleaseInfo _pendingUpdate;
        private string _missingAction = "";
        private int? _nvShaderHeapMb;
        private bool _pagefilePrompted;
        private bool _diskSuboptPrompted;
        private DispatcherTimer _diskWatchTimer;
        private long _lastCheckedFreeDiskGb = -1;
        private bool _switchedTo60;
        private int _origHz;
        private StreamWriter _logWriter;
        private string _activeLogPath, _activeArchivePath;
        private readonly object _logLock = new();
        private readonly StringBuilder _consoleBuffer = new();
        private bool _isClosed;

        // Top Bar & Bottom Status Bar
        private Border _topBar, _topAccentLine, _bottomBar;
        private Grid _contentHost;
        private AmerEmblemControl _brandLogo;
        private TextBlock _lblVersionCaption;
        private DispatcherTimer _updateBlinkTimer;
        private bool _updateBlinkPhase;
        private NavButton _navPlay, _navSetup, _navSettings, _navLogs;
        private AccentButton _btnThemeToggle, _btnCheckUpdate;
        private TextBlock _lblFactsBar, _lblReadinessPill;

        // Pages
        private Grid _pagePlay, _pageSetup, _pageSettings, _pageLogs;

        // Play Page
        private CardPanel _cardHero;
        private Grid _bentoGrid;
        private TextBlock _lblHeroStatus, _lblPreloadStat, _lblFgTileDesc;
        private AccentButton _btnPlay, _btnStop, _btnPreload, _btnMissingFix;
        private ProgressBar _progPreload;

        // Quick Settings on Play
        private ModernDropdown _qRes, _qScale, _qFgBackend, _qGpuMode;
        private SegmentedControl _qFps, _qConsole, _qUpscaler, _qFg, _qTex;
        private ToggleSwitch _qOpt6Gb, _qOpt8Gb, _qRt;
        private TextBlock _lblGpuTileDesc, _lblResRtDesc, _lblRtStatus, _lbl6GbStatus;

        // PC Setup Page
        private TextBlock _lblSetupSummary, _lblGpuPrefVal, _lblSavesVal, _lblCacheVal, _lblMfgVal;
        private AccentButton _btnFixAllSetup, _btnDlMfg;
        private StackPanel _setupRowsHost;

        // Settings Sub-tabs
        private AccentButton _subBtnGfx, _subBtnUp, _subBtnCtrl, _subBtnAdv;
        private Control _subGfx, _subUp, _subCtrl, _subAdv;
        private TextBlock _lblAutoSaved;
        private StackPanel _upRowsHost, _gfxListHost, _ctrlRowsHost, _advListHost;

        // Display & Upscaling Controls
        private ModernDropdown _ddGpuMode, _ddScale, _ddDlssPreset, _ddFgGen, _ddFgBackend, _ddSharpening, _ddStreamBudget;
        private SegmentedControl _segUpscaler, _segReflex, _segConsole, _segDisplayMode, _segForceAf, _segAfterLaunch;
        private AccentButton _btnDlDlss, _btnDlFsr, _btnDlXess;
        private TextBlock _lblUpscalerRuntimeState;
        private SettingRowPanel _upFgBackendRow;

        // Controls
        private SegmentedControl _segPrompts;
        private ToggleSwitch _tgDualSense;

        // Engine INI & Setup labels
        private TextBox _txtAdvSearch;
        private readonly List<SettingRowPanel> _iniRows = new();
        private readonly List<SettingRowPanel> _allRows = new();
        private readonly List<CardPanel> _allCards = new();
        private readonly Dictionary<string, AccentButton> _advCatButtons = new();
        private ToggleSwitch _tgOpt6Gb, _tgOpt8Gb, _tgRt, _tgSkipIntro, _tgHdr, _tgForce60, _tgNoTearing, _tgTrainer, _tgStrictAlias;
        private TextBlock _lblGameDirVal, _lblProtonBinVal, _lblProtonPfxVal, _lblNvHeapVal, _lblPagefileVal, _lblDiskVal, _lblAdvUpdateVal;
        private AccentButton _btnClearPfx, _btnNvHeap, _btnPagefile, _btnAdvCheckUpdate;

        // Logs
        private TextBox _txtConsole;

        private readonly List<TextBlock> _mutedLabels = new();
        private readonly List<TextBlock> _titleLabels = new();
        private string _importedSaveNotice = "";

        public LauncherWindow() : this(false, false) { }

        public LauncherWindow(bool autoPlay, bool autoPreload)
        {
            _larpRoot = ResolveLarpRoot();
            _configPath = Path.Combine(_larpRoot, "launcher-config.ini");
            _gpu = PlatformApi.DetectPrimaryGpu();
            _nativeRes = PlatformApi.GetCurrentResolution(GetAvaloniaPrimarySize());
            _nativeHz = PlatformApi.GetCurrentHz();
            _logicalCores = Environment.ProcessorCount;

            _cfg = LauncherConfig.Load(_configPath, _gpu, _nativeRes);
            _pal = _cfg.Theme == "light" ? Palette.Light() : Palette.Dark();
            _gameDir = LoadGameDir();
            TryAutoImportAppDataSaves();

            Title = "AMER";
            Width = 980;
            Height = 620;
            MinWidth = 900;
            MinHeight = 570;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            TryLoadWindowIcon();

            BuildLayout();
            PopulateControls();
            LoadIniRows();
            RefreshReadiness();
            ApplyTheme();
            SwitchPage("Play");

            Opened += (_, _) =>
            {
                _btnPlay.Focus();
                StartNvHeapCheckAsync();
                if (autoPlay || autoPreload)
                    Dispatcher.UIThread.Post(() => LaunchGame(autoPreload));
                else
                    CheckForUpdatesAsync(false);
            };
            Activated += (_, _) =>
            {
                if (GetFreeDiskGb(_larpRoot) != _lastCheckedFreeDiskGb) RefreshReadiness();
            };
            Closing += (_, _) =>
            {
                _isClosed = true;
                StopHidingPreloadWindow();
                StopDiskWatchTimer();
                if (_updateBlinkTimer != null)
                {
                    _updateBlinkTimer.Stop();
                    _updateBlinkTimer = null;
                }
                if (_activeKind == "preload" && _activeProc != null)
                {
                    try { if (!_activeProc.HasExited) StopActiveProcess(); } catch { }
                }
                RestoreDisplayIfSwitched();
                CloseLogWriter();
            };
        }

        private PlatformApi.ScreenSize? GetAvaloniaPrimarySize()
        {
            try
            {
                var p = Screens?.Primary;
                if (p != null && p.Bounds.Width > 0 && p.Bounds.Height > 0)
                    return new PlatformApi.ScreenSize(p.Bounds.Width, p.Bounds.Height);
            }
            catch { }
            return null;
        }

        private void TryLoadWindowIcon()
        {
            try
            {
                using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("amer.ico");
                if (s != null) Icon = new WindowIcon(s);
            }
            catch { }
        }

        public static string ResolveLarpRoot()
        {
            string resolved = TryResolveLarpRoot();
            if (!string.IsNullOrEmpty(resolved)) return resolved;
            string baseDir = AppContext.BaseDirectory;
            if (!string.IsNullOrWhiteSpace(baseDir))
                return Path.GetFullPath(baseDir.TrimEnd('\\', '/'));
            return Environment.CurrentDirectory;
        }

        public static string TryResolveLarpRoot()
        {
            var candidates = new List<string>();
            string envRoot = Environment.GetEnvironmentVariable("LARP_ROOT");
            if (!string.IsNullOrWhiteSpace(envRoot))
                candidates.Add(envRoot.Trim());

            string baseDir = AppContext.BaseDirectory;
            if (!string.IsNullOrWhiteSpace(baseDir))
            {
                string normalized = Path.GetFullPath(baseDir.TrimEnd('\\', '/'));
                candidates.Add(normalized);
                DirectoryInfo parent = Directory.GetParent(normalized);
                if (parent != null) candidates.Add(parent.FullName);
            }

            foreach (string root in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (File.Exists(Path.Combine(root, "bin", "larp.exe")) ||
                    File.Exists(Path.Combine(root, "bin", "larp")) ||
                    File.Exists(Path.Combine(root, "bin", "legacy", "larp-legacy.exe")) ||
                    File.Exists(Path.Combine(root, "bin", "legacy", "larp-legacy")))
                {
                    return root;
                }
            }
            return null;
        }

        private string LoadGameDir()
        {
            string f = Path.Combine(_larpRoot, "game-dir.txt");
            if (!File.Exists(f)) return "";
            try
            {
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    string t = line.Trim().Trim('"').TrimEnd('\\', '/');
                    if (t.Length > 0) return t;
                }
            }
            catch { }
            return "";
        }

        private void SwitchPage(string name)
        {
            _currentPage = name;
            _pagePlay.IsVisible = name == "Play";
            _pageSetup.IsVisible = name == "Setup";
            _pageSettings.IsVisible = name == "Settings";
            _pageLogs.IsVisible = name == "Logs";
            _navPlay.Active = name == "Play";
            _navSetup.Active = name == "Setup";
            _navSettings.Active = name == "Settings";
            _navLogs.Active = name == "Logs";
            if (name == "Settings") SwitchSettingsSub(_currentSubTab);
        }

        private void SwitchSettingsSub(string sub)
        {
            _currentSubTab = sub;
            _subUp.IsVisible = sub == "up";
            _subGfx.IsVisible = sub == "gfx";
            _subCtrl.IsVisible = sub == "ctrl";
            _subAdv.IsVisible = sub == "adv";
            _subBtnUp.Primary = sub == "up";
            _subBtnGfx.Primary = sub == "gfx";
            _subBtnCtrl.Primary = sub == "ctrl";
            _subBtnAdv.Primary = sub == "adv";
        }

        private void ApplyTheme()
        {
            if (Application.Current != null)
                Application.Current.RequestedThemeVariant = _pal.IsDark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
            RequestedThemeVariant = _pal.IsDark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;

            Background = _pal.BgBrush;
            Foreground = _pal.FgBrush;

            _topBar.Background = _pal.BgElevatedBrush;
            _topBar.BorderBrush = _pal.BorderBrush;
            _topAccentLine.Background = _pal.AccentBrush;
            _bottomBar.Background = _pal.BgElevatedBrush;
            _bottomBar.BorderBrush = _pal.BorderBrush;
            _contentHost.Background = _pal.BgBrush;
            _brandLogo.Pal = _pal;
            _brandLogo.InvalidateVisual();

            _btnThemeToggle.Text = _pal.IsDark ? "Theme: Dark" : "Theme: Light";

            foreach (NavButton nb in new[] { _navPlay, _navSetup, _navSettings, _navLogs })
            {
                nb.Pal = _pal;
                nb.InvalidateVisual();
            }
            foreach (CardPanel card in _allCards)
            {
                card.Pal = _pal;
            }
            foreach (SettingRowPanel row in _allRows)
            {
                row.Pal = _pal;
            }
            foreach (TextBlock tb in _titleLabels)
            {
                tb.Foreground = _pal.FgBrush;
            }
            foreach (TextBlock tb in _mutedLabels)
            {
                if (tb.Tag as string == "status_ok") tb.Foreground = _pal.OkBrush;
                else if (tb.Tag as string == "status_warn") tb.Foreground = _pal.WarnBrush;
                else tb.Foreground = _pal.FgMutedBrush;
            }

            if (_lblVersionCaption != null) _lblVersionCaption.Foreground = _pal.BrandGoldBrush;
            if (_lblAutoSaved != null) _lblAutoSaved.Foreground = _pal.OkBrush;
            if (_lblReadinessPill != null)
                _lblReadinessPill.Foreground = (_lblReadinessPill.Tag as string == "status_warn") ? _pal.WarnBrush : _pal.OkBrush;

            if (_txtAdvSearch != null)
            {
                _txtAdvSearch.Background = _pal.SurfaceBrush;
                _txtAdvSearch.Foreground = _pal.FgBrush;
                _txtAdvSearch.BorderBrush = _pal.BorderBrush;
            }
            if (_txtConsole != null)
            {
                _txtConsole.Background = _pal.SurfaceBrush;
                _txtConsole.Foreground = _pal.FgBrush;
                _txtConsole.BorderBrush = _pal.BorderBrush;
            }
            if (_progPreload != null)
            {
                _progPreload.Foreground = _pal.AccentBrush;
                _progPreload.Background = _pal.SurfaceBrush;
            }

            ApplyPaletteToVisualTree(this);
        }

        private void ApplyPaletteToVisualTree(Control root)
        {
            if (root is AccentButton ab) ab.Pal = _pal;
            else if (root is ToggleSwitch ts) ts.Pal = _pal;
            else if (root is SegmentedControl sc) sc.Pal = _pal;
            else if (root is ModernDropdown md) md.Pal = _pal;

            if (root is CardPanel card && card.CardContent != null)
            {
                ApplyPaletteToVisualTree(card.CardContent);
            }
            else if (root is Panel p)
            {
                foreach (Control child in p.Children) ApplyPaletteToVisualTree(child);
            }
            else if (root is Decorator d && d.Child is Control dc)
            {
                ApplyPaletteToVisualTree(dc);
            }
            else if (root is Avalonia.Controls.Presenters.ContentPresenter cp && cp.Content is Control cpc)
            {
                ApplyPaletteToVisualTree(cpc);
            }
            else if (root is ContentControl cc && cc.Content is Control ccc)
            {
                ApplyPaletteToVisualTree(ccc);
            }
        }

        private void SaveConfigSilent()
        {
            try { _cfg.Save(_configPath); } catch { }
        }

        private static void ShutdownApp()
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.Shutdown();
        }

        public async System.Threading.Tasks.Task<string> VerifyUiHitTestingAsync()
        {
            var sb = new System.Text.StringBuilder();
            void CheckCtrl(string name, Control c)
            {
                Point? pt = c.TranslatePoint(new Point(c.Bounds.Width * 0.5, c.Bounds.Height * 0.5), this);
                if (!pt.HasValue) { sb.AppendLine($"FAIL {name}: no TranslatePoint"); return; }
                var hit = Avalonia.Input.InputExtensions.InputHitTest(this, pt.Value);
                bool ok = ReferenceEquals(hit, c);
                string hitInfo = hit == null ? "null" : $"{hit.GetType().Name}(parent={((hit as Visual)?.Parent?.GetType().Name ?? "null")})";
                sb.AppendLine($"{(ok ? "OK  " : "FAIL")} {name}: bounds={c.Bounds.Width:0}x{c.Bounds.Height:0} vis={c.IsEffectivelyVisible} en={c.IsEffectivelyEnabled} at ({pt.Value.X:0},{pt.Value.Y:0}) hit={hitInfo}");
            }

            CheckCtrl("NavPlay", _navPlay);
            CheckCtrl("NavSetup", _navSetup);
            CheckCtrl("NavSettings", _navSettings);
            CheckCtrl("NavLogs", _navLogs);
            CheckCtrl("BtnCheckUpdate", _btnCheckUpdate);
            CheckCtrl("BtnThemeToggle", _btnThemeToggle);
            CheckCtrl("BtnPlay", _btnPlay);
            CheckCtrl("BtnPreload", _btnPreload);
            CheckCtrl("QRes", _qRes);
            CheckCtrl("QRt", _qRt);
            CheckCtrl("QFps", _qFps);
            CheckCtrl("QUpscaler", _qUpscaler);
            CheckCtrl("QGpuMode", _qGpuMode);
            CheckCtrl("QOpt6Gb", _qOpt6Gb);

            SwitchPage("Setup");
            await System.Threading.Tasks.Task.Delay(300);
            CheckCtrl("BtnFixAllSetup", _btnFixAllSetup);
            CheckCtrl("BtnDlDlss", _btnDlDlss);

            SwitchPage("Settings");
            await System.Threading.Tasks.Task.Delay(300);
            CheckCtrl("SubBtnUp", _subBtnUp);
            CheckCtrl("SubBtnGfx", _subBtnGfx);
            CheckCtrl("SegUpscaler", _segUpscaler);

            SwitchPage("Logs");
            await System.Threading.Tasks.Task.Delay(300);
            CheckCtrl("TxtConsole", _txtConsole);

            SwitchPage("Play");
            return sb.ToString();
        }
    }
}
