using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Primitives;
using AmerLauncher.Controls;
using AmerLauncher.Core;
using ToggleSwitch = AmerLauncher.Controls.ToggleSwitch;

namespace AmerLauncher
{
    public sealed partial class LauncherWindow
    {
        private void BuildLayout()
        {
            // 1. Top Navigation Bar
            var topInner = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                Margin = new Thickness(14, 0, 18, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var leftStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };

            _brandLogo = new AmerEmblemControl { Width = 70, Height = 70, EmblemCornerRadius = 15, Pal = _pal };

            _lblVersionCaption = new TextBlock
            {
                Text = "v" + AppVersion,
                FontSize = 15,
                FontWeight = FontWeight.Bold,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 14, 12),
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            _lblVersionCaption.PointerPressed += (_, e) => { if (e.GetCurrentPoint(_lblVersionCaption).Properties.IsLeftButtonPressed) e.Handled = true; };
            _lblVersionCaption.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) { e.Handled = true; OnCheckUpdateClicked(); } };

            _navPlay = new NavButton("play", "Play", 88);
            _navSetup = new NavButton("setup", "Setup", 106);
            _navSettings = new NavButton("settings", "Settings", 108);
            _navLogs = new NavButton("logs", "Logs", 90);

            _navPlay.Click += (_, _) => SwitchPage("Play");
            _navSetup.Click += (_, _) => { RefreshReadiness(); SwitchPage("Setup"); };
            _navSettings.Click += (_, _) => SwitchPage("Settings");
            _navLogs.Click += (_, _) => SwitchPage("Logs");

            var navStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _navPlay, _navSetup, _navSettings, _navLogs }
            };

            leftStack.Children.Add(_brandLogo);
            leftStack.Children.Add(_lblVersionCaption);
            leftStack.Children.Add(navStack);
            Grid.SetColumn(leftStack, 0);
            topInner.Children.Add(leftStack);

            _btnCheckUpdate = new AccentButton("Check Update") { Width = 116, Height = 30 };
            _btnCheckUpdate.Click += (_, _) => OnCheckUpdateClicked();
            _btnThemeToggle = new AccentButton("Theme: Dark") { Width = 108, Height = 30 };
            _btnThemeToggle.Click += (_, _) =>
            {
                _cfg.Theme = _pal.IsDark ? "light" : "dark";
                _pal = _cfg.Theme == "light" ? Palette.Light() : Palette.Dark();
                SaveConfigSilent();
                ApplyTheme();
            };

            var rightTopStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _btnCheckUpdate, _btnThemeToggle }
            };
            Grid.SetColumn(rightTopStack, 2);
            topInner.Children.Add(rightTopStack);

            _topAccentLine = new Border { Height = 2.5, VerticalAlignment = VerticalAlignment.Top };
            var topGrid = new Grid();
            topGrid.Children.Add(topInner);
            topGrid.Children.Add(_topAccentLine);

            _topBar = new Border
            {
                Height = 84,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = topGrid
            };

            // 2. Bottom Status Bar
            var bottomGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Margin = new Thickness(18, 0, 18, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            _lblFactsBar = new TextBlock
            {
                FontSize = 11.0,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            _mutedLabels.Add(_lblFactsBar);
            Grid.SetColumn(_lblFactsBar, 0);
            bottomGrid.Children.Add(_lblFactsBar);

            _lblReadinessPill = new TextBlock
            {
                Text = "\u25CF  Ready",
                FontSize = 11.2,
                FontWeight = FontWeight.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Tag = "status_ok"
            };
            _lblReadinessPill.PointerPressed += (_, e) => { if (e.GetCurrentPoint(_lblReadinessPill).Properties.IsLeftButtonPressed) e.Handled = true; };
            _lblReadinessPill.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) { e.Handled = true; RefreshReadiness(); SwitchPage("Setup"); } };
            Grid.SetColumn(_lblReadinessPill, 1);
            bottomGrid.Children.Add(_lblReadinessPill);

            _bottomBar = new Border
            {
                Height = 34,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Child = bottomGrid
            };

            // 3. Content Host + Pages
            _contentHost = new Grid { Margin = new Thickness(22, 16, 22, 16) };
            BuildPlayPage();
            BuildSetupPage();
            BuildSettingsPage();
            BuildLogsPage();

            _contentHost.Children.Add(_pagePlay);
            _contentHost.Children.Add(_pageSetup);
            _contentHost.Children.Add(_pageSettings);
            _contentHost.Children.Add(_pageLogs);

            var rootGrid = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,*,Auto")
            };
            Grid.SetRow(_topBar, 0);
            Grid.SetRow(_contentHost, 1);
            Grid.SetRow(_bottomBar, 2);
            rootGrid.Children.Add(_topBar);
            rootGrid.Children.Add(_contentHost);
            rootGrid.Children.Add(_bottomBar);

            Content = rootGrid;
        }

        private CardPanel MakeCard(bool topAccentBar)
        {
            var card = new CardPanel(topAccentBar) { Pal = _pal };
            _allCards.Add(card);
            return card;
        }

        private CardPanel MakeBentoTile(string title, string desc, Control ctrl, out TextBlock descLbl)
        {
            CardPanel tile = MakeCard(false);
            tile.Margin = new Thickness(6);
            tile.Padding = new Thickness(16, 12, 16, 12);

            var lblTitle = new TextBlock
            {
                Text = title,
                FontSize = 12.8,
                FontWeight = FontWeight.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _titleLabels.Add(lblTitle);

            descLbl = new TextBlock
            {
                Text = desc,
                FontSize = 10.8,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            };
            _mutedLabels.Add(descLbl);

            ctrl.HorizontalAlignment = HorizontalAlignment.Left;
            ctrl.VerticalAlignment = VerticalAlignment.Center;

            var grid = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,Auto,*")
            };
            Grid.SetRow(lblTitle, 0);
            Grid.SetRow(descLbl, 1);
            Grid.SetRow(ctrl, 2);
            grid.Children.Add(lblTitle);
            grid.Children.Add(descLbl);
            grid.Children.Add(ctrl);

            tile.CardContent = grid;
            return tile;
        }

        // ====================================================================
        // Page 1: PLAY
        // ====================================================================
        private void BuildPlayPage()
        {
            _pagePlay = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,10,*")
            };

            _cardHero = MakeCard(true);
            _cardHero.MinHeight = 88;
            _cardHero.Padding = new Thickness(20, 14, 18, 12);

            var heroGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto")
            };

            var leftHero = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = 4,
                Margin = new Thickness(0, 0, 16, 0)
            };

            var lblHero = new TextBlock
            {
                Text = "Grand Theft Auto VI",
                FontSize = 18.5,
                FontWeight = FontWeight.Bold
            };
            _titleLabels.Add(lblHero);

            _lblHeroStatus = new TextBlock
            {
                Text = "",
                FontSize = 11.4,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _mutedLabels.Add(_lblHeroStatus);

            _progPreload = new ProgressBar
            {
                Width = 280,
                Height = 7,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                IsVisible = false,
                VerticalAlignment = VerticalAlignment.Center
            };
            _lblPreloadStat = new TextBlock
            {
                Text = "",
                FontSize = 11.0,
                IsVisible = false,
                VerticalAlignment = VerticalAlignment.Center
            };
            _mutedLabels.Add(_lblPreloadStat);

            var progRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children = { _progPreload, _lblPreloadStat }
            };

            leftHero.Children.Add(lblHero);
            leftHero.Children.Add(_lblHeroStatus);
            leftHero.Children.Add(progRow);
            Grid.SetColumn(leftHero, 0);
            heroGrid.Children.Add(leftHero);

            _btnMissingFix = new AccentButton("Fix Setup") { Width = 142, Height = 34, IsVisible = false };
            _btnMissingFix.Click += (_, _) => HandleMissingFixClick();

            _btnPreload = new AccentButton("Fast Compile Shaders") { Width = 154, Height = 34 };
            _btnPreload.Click += (_, _) => LaunchGame(true);

            _btnPlay = new AccentButton("\u25B6   PLAY", true) { Width = 148, Height = 40 };
            _btnPlay.Click += (_, _) => LaunchGame(false);

            _btnStop = new AccentButton("\u25A0  STOP") { Width = 148, Height = 40, DangerStyle = true, IsVisible = false };
            _btnStop.Click += (_, _) => StopActiveProcess();

            var rightHero = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _btnMissingFix, _btnPreload, _btnPlay, _btnStop }
            };
            Grid.SetColumn(rightHero, 1);
            heroGrid.Children.Add(rightHero);
            _cardHero.CardContent = heroGrid;

            // 2x3 Bento Grid
            _bentoGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*"),
                RowDefinitions = new RowDefinitions("*,*,*")
            };

            List<string> resItems = new List<string>
                {
                    $"{_nativeRes.Width}x{_nativeRes.Height}",
                    "1920x1080", "2560x1440", "3440x1440", "3840x2160", "1664x936", "1280x720"
                }
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            _qRes = new ModernDropdown(resItems, 168, true);
            _qRt = new ToggleSwitch();
            _qFps = new SegmentedControl(new[] { "30", "40", "60", "Uncap" });
            _qConsole = new SegmentedControl(new[] { "Series S", "Series X" }, 154);
            _qUpscaler = new SegmentedControl(new[] { "dlss", "fsr", "xess", "dittosr", "off" }, 250);
            _qScale = new ModernDropdown(new[] { "0.50", "0.5333", "0.58", "0.667", "0.77", "1.00" }, 104, true);
            _qFg = new SegmentedControl(new[] { "off", "2x", "3x", "4x", "5x", "6x" }, 248);
            _qTex = new SegmentedControl(new[] { "full", "1 level down", "2 levels down" });
            _qOpt6Gb = new ToggleSwitch();
            _qOpt8Gb = new ToggleSwitch();
            _qFgBackend = new ModernDropdown(new[] { "Auto", "dlss", "dlss-mfg", "mvfg", "fsr", "xess", "ditto" }, 108);
            _qGpuMode = new ModernDropdown(new[] { "Auto", "Standard (RTX / RX 6000+)", "No-RT (GTX 16xx)", "Legacy (GTX 10xx)" }, 136);

            var lblRtCompact = new TextBlock { Text = "RT", FontSize = 12.8, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            _titleLabels.Add(lblRtCompact);
            _lblRtStatus = new TextBlock { Text = GetRtShortStatus(), FontSize = 11.8, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 124 };
            _titleLabels.Add(_lblRtStatus);
            var resRtBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { _qRes, lblRtCompact, _qRt, _lblRtStatus } };

            var fpsConsoleBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { _qFps, _qConsole } };
            var upBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { _qUpscaler, _qScale } };
            var fgBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { _qFg, _qFgBackend } };

            var lbl6GbCompact = new TextBlock { Text = "6GB", FontSize = 11.8, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
            _titleLabels.Add(lbl6GbCompact);
            var lbl8GbCompact = new TextBlock { Text = "8GB", FontSize = 11.8, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
            _titleLabels.Add(lbl8GbCompact);
            _lbl6GbStatus = new TextBlock { Text = Get6GbShortStatus(), FontSize = 10.8, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 82 };
            _titleLabels.Add(_lbl6GbStatus);
            var gpuOptBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { _qGpuMode, lbl6GbCompact, _qOpt6Gb, lbl8GbCompact, _qOpt8Gb, _lbl6GbStatus } };

            var t00 = MakeBentoTile("Resolution & Ray Tracing", GetRtSummaryDesc(), resRtBox, out _lblResRtDesc);
            var t10 = MakeBentoTile("Frame Rate Cap & Console", "Target FPS ceiling & Xbox profile (Series S / X)", fpsConsoleBox, out _);
            var t01 = MakeBentoTile("Upscaler & Render Scale", "0.50 Performance \u00B7 0.58 Balanced \u00B7 0.667 Quality", upBox, out _);
            var t11 = MakeBentoTile("Frame Generation", GetFgSummaryDesc(), fgBox, out _lblFgTileDesc);
            var t02 = MakeBentoTile("Texture Detail", "In-game texture mip level (full recommended)", _qTex, out _);
            var t12 = MakeBentoTile("GPU Mode & VRAM (6 / 8 GB)", GetGpuModeSummaryDesc(), gpuOptBox, out _lblGpuTileDesc);

            Grid.SetColumn(t00, 0); Grid.SetRow(t00, 0);
            Grid.SetColumn(t10, 1); Grid.SetRow(t10, 0);
            Grid.SetColumn(t01, 0); Grid.SetRow(t01, 1);
            Grid.SetColumn(t11, 1); Grid.SetRow(t11, 1);
            Grid.SetColumn(t02, 0); Grid.SetRow(t02, 2);
            Grid.SetColumn(t12, 1); Grid.SetRow(t12, 2);

            _bentoGrid.Children.Add(t00);
            _bentoGrid.Children.Add(t10);
            _bentoGrid.Children.Add(t01);
            _bentoGrid.Children.Add(t11);
            _bentoGrid.Children.Add(t02);
            _bentoGrid.Children.Add(t12);

            _qGpuMode.SelectedChanged += (_, _) => { if (!_loadingUi) ApplyGpuModeChange(_qGpuMode.SelectedValue, true); };
            _qRes.SelectedChanged += (_, _) => { if (!_loadingUi) { _cfg.Resolution = _qRes.SelectedValue; SaveConfigSilent(); } };
            _qFps.SelectedChanged += (_, _) => { if (!_loadingUi) { _cfg.FpsCap = _qFps.SelectedValue; SaveConfigSilent(); } };
            _qConsole.SelectedChanged += (_, _) =>
            {
                if (_loadingUi) return;
                _cfg.Console = string.Equals(_qConsole.SelectedValue, "Series X", StringComparison.OrdinalIgnoreCase) ? "series-x" : "series-s";
                _loadingUi = true;
                if (_segConsole != null) _segConsole.SelectedValue = _cfg.Console;
                _loadingUi = false;
                RefreshGpuTileDesc();
                SaveConfigSilent();
                RefreshReadiness();
            };
            _qUpscaler.SelectedChanged += (_, _) =>
            {
                if (_loadingUi) return;
                _cfg.Upscaler = _qUpscaler.SelectedValue;
                _segUpscaler.SelectedValue = _cfg.Upscaler;
                SaveConfigSilent();
                RefreshReadiness();
            };
            _qScale.SelectedChanged += (_, _) =>
            {
                if (_loadingUi) return;
                _cfg.UpscalerScale = _qScale.SelectedValue;
                _ddScale.SelectedValue = _cfg.UpscalerScale;
                RefreshGpuTileDesc();
                SaveConfigSilent();
            };
            _qFg.SelectedChanged += (_, _) =>
            {
                if (_loadingUi) return;
                _cfg.FrameGen = _qFg.SelectedValue;
                NormalizeFgBackend();
                RefreshFgBackendItems();
                _loadingUi = true;
                _ddFgGen.SelectedValue = _cfg.FrameGen;
                _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                _loadingUi = false;
                SaveConfigSilent();
                RefreshReadiness();
                if (IsMultiFg(_cfg.FrameGen)) NotifyMissingFgDlls();
            };
            _qFgBackend.SelectedChanged += (_, _) =>
            {
                if (_loadingUi) return;
                bool selDlss = string.Equals(_qFgBackend.SelectedValue, "dlss", StringComparison.OrdinalIgnoreCase);
                _cfg.FrameGenerator = (selDlss && IsMultiFg(_cfg.FrameGen)) ? "dlss-mfg" : _qFgBackend.SelectedValue;
                _loadingUi = true;
                _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                _loadingUi = false;
                SaveConfigSilent();
                RefreshReadiness();
                NotifyMissingFgDlls();
            };
            _qTex.SelectedChanged += (_, _) =>
            {
                if (_loadingUi) return;
                GameSettingsIni.SetSingleKey(GameSettingsIni.GetPath(_larpRoot), "texture_detail", _qTex.SelectedValue);
                LoadIniRows();
            };
            _qOpt6Gb.CheckedChanged += (_, _) => { if (!_loadingUi) ApplyVramToggle("6 GB", _qOpt6Gb.Checked); };
            _qOpt8Gb.CheckedChanged += (_, _) => { if (!_loadingUi) ApplyVramToggle("8 GB", _qOpt8Gb.Checked); };
            _qRt.CheckedChanged += (_, _) => { if (!_loadingUi) ApplyRayTracingToggle(_qRt.Checked); };

            Grid.SetRow(_cardHero, 0);
            Grid.SetRow(_bentoGrid, 2);
            _pagePlay.Children.Add(_cardHero);
            _pagePlay.Children.Add(_bentoGrid);
        }

        // ====================================================================
        // Page 2: PC SETUP
        // ====================================================================
        private void BuildSetupPage()
        {
            _pageSetup = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,14,*"),
                IsVisible = false
            };

            CardPanel topCard = MakeCard(true);
            topCard.MinHeight = 84;
            topCard.Padding = new Thickness(20, 14, 18, 14);

            var topGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var lblTitle = new TextBlock { Text = "PC Setup & Readiness", FontSize = 16, FontWeight = FontWeight.Bold };
            _titleLabels.Add(lblTitle);
            _lblSetupSummary = new TextBlock { Text = "Checking system configuration...", FontSize = 11.6, TextTrimming = TextTrimming.CharacterEllipsis };
            _mutedLabels.Add(_lblSetupSummary);

            var leftSetup = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Children = { lblTitle, _lblSetupSummary } };
            Grid.SetColumn(leftSetup, 0);
            topGrid.Children.Add(leftSetup);

            _btnFixAllSetup = new AccentButton("Fix Recommended", true) { Width = 168, Height = 34, VerticalAlignment = VerticalAlignment.Center };
            _btnFixAllSetup.Click += (_, _) => FixAllRecommendedSetup();
            Grid.SetColumn(_btnFixAllSetup, 1);
            topGrid.Children.Add(_btnFixAllSetup);
            topCard.CardContent = topGrid;

            CardPanel listCard = MakeCard(false);
            listCard.Padding = new Thickness(4);
            _setupRowsHost = MakeRowsHost(listCard);

            _lblGameDirVal = new TextBlock { Text = _gameDir, MaxWidth = 194, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblGameDirVal);
            var bBrowse = new AccentButton("Browse...") { Width = 88, Height = 30 };
            bBrowse.Click += (_, _) => BrowseGameFolder();
            var folderBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblGameDirVal, bBrowse } };

            _lblProtonBinVal = new TextBlock { Text = _cfg.ProtonBinPath, MaxWidth = 194, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblProtonBinVal);
            var bBrowseProton = new AccentButton("Browse...") { Width = 88, Height = 30 };
            bBrowseProton.Click += (_, _) => BrowseProtonBinFolder();
            var protonBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblProtonBinVal, bBrowseProton } };

            _lblProtonPfxVal = new TextBlock { Text = _cfg.ProtonPrefixPath, MaxWidth = 152, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblProtonPfxVal);
            var bBrowsePfx = new AccentButton("Browse...") { Width = 88, Height = 30 };
            bBrowsePfx.Click += (_, _) => BrowseProtonPrefixFolder();
            _btnClearPfx = new AccentButton("Clear") { Width = 64, Height = 30 };
            _btnClearPfx.Click += (_, _) => ClearProtonPrefixFolder();
            var pfxBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblProtonPfxVal, bBrowsePfx, _btnClearPfx } };

            _lblUpscalerRuntimeState = new TextBlock { Text = "", MaxWidth = 155, FontSize = 10.8, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblUpscalerRuntimeState);
            _btnDlDlss = new AccentButton("Download DLSS") { Width = 104, Height = 30 };
            _btnDlFsr = new AccentButton("Download FSR") { Width = 98, Height = 30 };
            _btnDlXess = new AccentButton("Download XeSS") { Width = 106, Height = 30 };
            _btnDlDlss.Click += (_, _) => PromptAndDownloadDlss();
            _btnDlFsr.Click += (_, _) => StartRuntimeDownload(false, false, true, false);
            _btnDlXess.Click += (_, _) => StartRuntimeDownload(false, false, false, true);
            var rtBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _lblUpscalerRuntimeState, _btnDlDlss, _btnDlFsr, _btnDlXess } };

            _lblMfgVal = new TextBlock { Text = "Checking...", MaxWidth = 134, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblMfgVal);
            _btnDlMfg = new AccentButton("Download MFG") { Width = 148, Height = 30 };
            _btnDlMfg.Click += (_, _) => StartRuntimeDownload(!HasDlssCore(), !HasDlssFg() || !HasStreamline(), false, false, true);
            var mfgBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblMfgVal, _btnDlMfg } };

            _lblGpuPrefVal = new TextBlock { Text = "Checking...", MaxWidth = 134, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblGpuPrefVal);
            var bGpuPref = new AccentButton("Set High-Perf GPU") { Width = 148, Height = 30 };
            bGpuPref.Click += (_, _) => ApplyWindowsHighPerfGpuPref();
            var gpuBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblGpuPrefVal, bGpuPref } };

            _lblNvHeapVal = new TextBlock { Text = "Checking...", MaxWidth = 134, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblNvHeapVal);
            _btnNvHeap = new AccentButton("Set Shader Heap") { Width = 148, Height = 30 };
            _btnNvHeap.Click += (_, _) => ApplyNvShaderHeap();
            var nvHeapBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblNvHeapVal, _btnNvHeap } };

            _lblPagefileVal = new TextBlock { Text = "Checking...", MaxWidth = 134, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblPagefileVal);
            _btnPagefile = new AccentButton(OperatingSystem.IsWindows() ? "Fix Pagefile" : "Fix Swap") { Width = 148, Height = 30 };
            _btnPagefile.Click += (_, _) => ApplyPagefileFix();
            var pagefileBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblPagefileVal, _btnPagefile } };

            _lblDiskVal = new TextBlock { Text = "Checking...", MaxWidth = 194, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblDiskVal);
            var bOpenRoot = new AccentButton("Open Folder") { Width = 88, Height = 30 };
            bOpenRoot.Click += (_, _) => PlatformApi.OpenFolder(_larpRoot);
            var diskBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblDiskVal, bOpenRoot } };

            _lblSavesVal = new TextBlock { Text = "", MaxWidth = 134, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblSavesVal);
            var bImportSaves = new AccentButton("Import Saves...") { Width = 148, Height = 30 };
            bImportSaves.Click += (_, _) => ImportSavesFromFolder();
            var savesBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblSavesVal, bImportSaves } };

            _lblCacheVal = new TextBlock { Text = "", MaxWidth = 134, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblCacheVal);
            var bClearCache = new AccentButton("Clear Shader Cache") { Width = 148, Height = 30 };
            bClearCache.Click += (_, _) => ClearCompiledShaderCache();
            var cacheBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblCacheVal, bClearCache } };

            _lblAdvUpdateVal = new TextBlock { Text = _pendingUpdate != null ? ("New: " + _pendingUpdate.TagName) : ("v" + AppVersion), MaxWidth = 134, FontSize = 11.2, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            _mutedLabels.Add(_lblAdvUpdateVal);
            _btnAdvCheckUpdate = new AccentButton(_pendingUpdate != null ? "Update Now" : "Check Update") { Width = 148, Height = 30 };
            _btnAdvCheckUpdate.Click += (_, _) => OnCheckUpdateClicked();
            var updateBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _lblAdvUpdateVal, _btnAdvCheckUpdate } };

            AddRow(_setupRowsHost, "Game Directory", "Folder containing game_scarlett_master.exe.", folderBox);
            if (OperatingSystem.IsLinux())
            {
                AddRow(_setupRowsHost, "Proton Bin Path", "Folder containing Proton wine & wineserver (sets WINESERVER + WINEDLLOVERRIDES).", protonBox);
                AddRow(_setupRowsHost, "Proton Prefix (PFX)", "Wine/Proton prefix folder (sets WINEPREFIX; leave empty for default).", pfxBox);
            }
            AddRow(_setupRowsHost, "Upscaler DLLs", "SHA-256 verified DLSS, FSR & XeSS DLLs in bin/.", rtBox);
            if (_gpu.IsNvidia && NeedsExternalMfg())
                AddRow(_setupRowsHost, "MFG Unlocker (RTX 30/20)", "SHA-256 verified Universal MFG Unlocker (bin/mfg/winmm.dll).", mfgBox);
            if (OperatingSystem.IsWindows())
                AddRow(_setupRowsHost, "Windows GPU Preference", "Force discrete GPU (High Performance) for AMER.", gpuBox);
            if (_gpu.IsNvidia && OperatingSystem.IsWindows())
                AddRow(_setupRowsHost, "NVIDIA Shader Heap", "Raise driver shader heap (1024+ MiB) to prevent 0x887A0005 crashes.", nvHeapBox);
            AddRow(_setupRowsHost,
                OperatingSystem.IsWindows() ? "Windows Pagefile" : "Linux Swap",
                "Virtual memory commit limit (>= 28 GB total recommended on <= 16 GB RAM).",
                pagefileBox);
            AddRow(_setupRowsHost, "Drive Space (Cache)", "Free space on AMER's drive for rolling streaming cache (>= 10 GB recommended).", diskBox);
            AddRow(_setupRowsHost, "Import Saves", "Copy saves from another install folder (auto-backups current saves).", savesBox);
            AddRow(_setupRowsHost, "Shader Cache", "Delete old compiled shaders & driver PSO blobs (keeps saves & settings).", cacheBox);
            AddRow(_setupRowsHost, "AMER Updates", "Check GitHub releases for new AMER builds (preserves saves & settings).", updateBox);

            Grid.SetRow(topCard, 0);
            Grid.SetRow(listCard, 2);
            _pageSetup.Children.Add(topCard);
            _pageSetup.Children.Add(listCard);
        }

        // ====================================================================
        // Page 3: SETTINGS
        // ====================================================================
        private void BuildSettingsPage()
        {
            _pageSettings = new Grid
            {
                RowDefinitions = new RowDefinitions("42,8,*"),
                IsVisible = false
            };

            var subBar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            _subBtnUp = new AccentButton("Display & Upscaling") { Width = 148, Height = 32 };
            _subBtnGfx = new AccentButton("Graphics") { Width = 98, Height = 32 };
            _subBtnCtrl = new AccentButton("Controls") { Width = 96, Height = 32 };
            _subBtnAdv = new AccentButton("Engine INI") { Width = 104, Height = 32 };

            _subBtnUp.Click += (_, _) => SwitchSettingsSub("up");
            _subBtnGfx.Click += (_, _) => { LoadIniRows(); SwitchSettingsSub("gfx"); };
            _subBtnCtrl.Click += (_, _) => SwitchSettingsSub("ctrl");
            _subBtnAdv.Click += (_, _) => { EnsureAdvancedBuilt(); LoadIniRows(); SwitchSettingsSub("adv"); };

            var tabsStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _subBtnUp, _subBtnGfx, _subBtnCtrl, _subBtnAdv }
            };
            Grid.SetColumn(tabsStack, 0);
            subBar.Children.Add(tabsStack);

            _lblAutoSaved = new TextBlock
            {
                Text = "\u25CF  Auto-saved",
                FontSize = 11.2,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_lblAutoSaved, 2);
            subBar.Children.Add(_lblAutoSaved);

            var host = new Grid();
            BuildSubUpscaling();
            BuildSubGraphics();
            BuildSubControls();
            BuildSubAdvanced();

            host.Children.Add(_subUp);
            host.Children.Add(_subGfx);
            host.Children.Add(_subCtrl);
            host.Children.Add(_subAdv);

            Grid.SetRow(subBar, 0);
            Grid.SetRow(host, 2);
            _pageSettings.Children.Add(subBar);
            _pageSettings.Children.Add(host);
        }

        private void BuildSubUpscaling()
        {
            CardPanel card = MakeCard(false);
            card.Padding = new Thickness(4);
            _upRowsHost = MakeRowsHost(card);

            _ddGpuMode = new ModernDropdown(new[] { "Auto", "Standard (RTX / RX 6000+)", "No-RT (GTX 16xx)", "Legacy (GTX 10xx)" }, 224);
            _segUpscaler = new SegmentedControl(new[] { "dlss", "fsr", "xess", "dittosr", "off" });
            _ddScale = new ModernDropdown(new[] { "0.333", "0.50", "0.5333", "0.58", "0.667", "0.77", "1.00" }, 155, true);
            _ddDlssPreset = new ModernDropdown(new[] { "M", "K", "L", "J", "E", "Default" }, 140);
            _ddFgGen = new ModernDropdown(new[] { "off", "2x", "3x", "4x", "5x", "6x" }, 140);
            _ddFgBackend = new ModernDropdown(new[] { "Auto", "dlss", "dlss-mfg", "mvfg", "fsr", "xess", "ditto" }, 155);
            _segReflex = new SegmentedControl(new[] { "Auto", "off", "on", "boost" });
            _ddSharpening = new ModernDropdown(new[] { "off", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1.0" }, 140);

            _segConsole = new SegmentedControl(new[] { "series-s", "series-x" });
            _segDisplayMode = new SegmentedControl(new[] { "borderless", "fullscreen", "windowed" });
            _segForceAf = new SegmentedControl(new[] { "16", "8", "4", "0" });
            _segAfterLaunch = new SegmentedControl(new[] { "minimize", "close", "keep" });
            _ddStreamBudget = new ModernDropdown(new[] { "Auto", "2048", "2560", "3072", "3584", "4096" }, 140, true);
            _tgOpt6Gb = new ToggleSwitch();
            _tgOpt8Gb = new ToggleSwitch();
            _tgRt = new ToggleSwitch();
            _tgSkipIntro = new ToggleSwitch();
            _tgHdr = new ToggleSwitch();
            _tgForce60 = new ToggleSwitch();
            _tgNoTearing = new ToggleSwitch();
            _tgTrainer = new ToggleSwitch();
            _tgStrictAlias = new ToggleSwitch();

            AddRow(_upRowsHost, "GPU Mode", "Auto picks Standard (RTX/RX 6000+), No-RT (GTX 16xx), or Legacy (GTX 10xx + meshemu).", _ddGpuMode);
            AddRow(_upRowsHost, "Ray Tracing", "ON: full DXR 1.1 ray tracing. OFF: No-RT mode (higher FPS, lighter lighting/reflection fidelity).", _tgRt);
            AddRow(_upRowsHost, "Upscaler", "NVIDIA DLSS, AMD FSR, Intel XeSS, DittoSR, or Off.", _segUpscaler);
            AddRow(_upRowsHost, "Render Scale", "0.50 Performance, 0.58 Balanced, 0.667 Quality, 1.00 Native.", _ddScale);
            AddRow(_upRowsHost, "DLSS Preset", "DLSS model preset (M for RTX 40/50, E recommended on RTX 20/30).", _ddDlssPreset);
            AddRow(_upRowsHost, "Frame Generation", "2x = standard FG, 3x-6x = Multi-Frame Gen (MVFG, DLSS MFG, or XeSS MFG Unlocker).", _ddFgGen);

            _upFgBackendRow = new SettingRowPanel("", "", "Frame Generator", "Auto: 2x=DLSS (RTX 40/50), 3x-6x=MVFG (any GPU), FSR elsewhere. dlss, dlss-mfg & xess (2x-6x) are unlocked for manual selection.");
            _upFgBackendRow.AttachControl(_ddFgBackend);
            _allRows.Add(_upFgBackendRow);
            _upRowsHost.Children.Add(_upFgBackendRow);

            AddRow(_upRowsHost, "NVIDIA Reflex", "Auto = ON with Frame Gen, OFF in Native (avoids frametime jitter).", _segReflex);
            AddRow(_upRowsHost, "Sharpening", "Post-upscale sharpening strength.", _ddSharpening);
            AddRow(_upRowsHost, "6 GB VRAM Optimization", "ON: Series S + Stream Budget Auto + scale <=0.50 + half-res UI + Tier-A (turns 8 GB OFF).", _tgOpt6Gb);
            AddRow(_upRowsHost, "8 GB VRAM Optimization", "ON: Series S + 6400 MB budget cap + zero kept-mips + scale <=0.58 (turns 6 GB OFF).", _tgOpt8Gb);
            AddRow(_upRowsHost, "Console Profile", "Emulated console target (Series S recommended on <= 6 GB VRAM).", _segConsole);
            AddRow(_upRowsHost, "Display Mode", "Borderless, fullscreen, or windowed.", _segDisplayMode);
            AddRow(_upRowsHost, "Anisotropic Filtering", "Texture sharpness at oblique angles (0 = default).", _segForceAf);
            AddRow(_upRowsHost, "HDR Output", "Enable HDR10 on HDR displays.", _tgHdr);
            AddRow(_upRowsHost, "Temporary 60 Hz", "Switch high-Hz display to 60 Hz while playing, auto-restore on exit.", _tgForce60);
            AddRow(_upRowsHost, "No Tearing (VSync)", "Disable DXGI tearing (LARP_NO_TEARING=1); eliminates mid-screen tear on 60 Hz.", _tgNoTearing);
            AddRow(_upRowsHost, "Skip Intro Video", "Boot straight to the title screen.", _tgSkipIntro);
            AddRow(_upRowsHost, "On Launch", "What AMER does after launching the game.", _segAfterLaunch);
            AddRow(_upRowsHost, "In-Game Trainer", "Enable trainer menu in F10 overlay.", _tgTrainer);
            AddRow(_upRowsHost, "Stream Budget (MB)", "Streaming memory limit (Auto adapts dynamically).", _ddStreamBudget);
            AddRow(_upRowsHost, "Water Halo Alias Fix", "Strict tiled memory aliasing for beach/water artifacts (uses more VRAM).", _tgStrictAlias);

            EventHandler sync = (s, _) =>
            {
                if (_loadingUi) return;
                _cfg.Upscaler = _segUpscaler.SelectedValue;
                _cfg.UpscalerScale = _ddScale.SelectedValue;
                _cfg.DlssPreset = _ddDlssPreset.SelectedValue;
                _cfg.FrameGen = _ddFgGen.SelectedValue;
                bool selDlss = string.Equals(_ddFgBackend.SelectedValue, "dlss", StringComparison.OrdinalIgnoreCase);
                _cfg.FrameGenerator = (selDlss && IsMultiFg(_cfg.FrameGen)) ? "dlss-mfg" : _ddFgBackend.SelectedValue;
                RefreshFgBackendItems();

                _cfg.Console = _segConsole.SelectedValue;
                _cfg.DisplayMode = _segDisplayMode.SelectedValue;
                _cfg.ForceAf = _segForceAf.SelectedValue;
                _cfg.AfterLaunch = _segAfterLaunch.SelectedValue;
                _cfg.StreamBudget = _ddStreamBudget.SelectedValue;
                _cfg.SkipIntro = _tgSkipIntro.Checked;
                _cfg.HdrOutput = _tgHdr.Checked;
                _cfg.Force60Hz = _tgForce60.Checked;
                _cfg.NoTearing = _tgNoTearing.Checked;
                _cfg.Trainer = _tgTrainer.Checked;
                _cfg.StrictTiledAlias = _tgStrictAlias.Checked;
                _cfg.Reflex = _segReflex.SelectedValue;
                _cfg.Sharpening = _ddSharpening.SelectedValue;

                _loadingUi = true;
                _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                _qUpscaler.SelectedValue = _cfg.Upscaler;
                _qScale.SelectedValue = _cfg.UpscalerScale;
                _qFg.SelectedValue = _cfg.FrameGen;
                if (_qConsole != null) _qConsole.SelectedValue = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
                _loadingUi = false;
                RefreshGpuTileDesc();

                SaveConfigSilent();
                RefreshReadiness();
                if (s == _ddFgBackend || (s == _ddFgGen && IsMultiFg(_cfg.FrameGen))) NotifyMissingFgDlls();
            };

            _ddGpuMode.SelectedChanged += (_, _) => { if (!_loadingUi) ApplyGpuModeChange(_ddGpuMode.SelectedValue, true); };
            _segUpscaler.SelectedChanged += sync;
            _ddScale.SelectedChanged += sync;
            _ddDlssPreset.SelectedChanged += sync;
            _ddFgGen.SelectedChanged += sync;
            _ddFgBackend.SelectedChanged += sync;
            _segReflex.SelectedChanged += sync;
            _ddSharpening.SelectedChanged += sync;
            _tgOpt6Gb.CheckedChanged += (_, _) => { if (!_loadingUi) ApplyVramToggle("6 GB", _tgOpt6Gb.Checked); };
            _tgOpt8Gb.CheckedChanged += (_, _) => { if (!_loadingUi) ApplyVramToggle("8 GB", _tgOpt8Gb.Checked); };
            _tgRt.CheckedChanged += (_, _) => { if (!_loadingUi) ApplyRayTracingToggle(_tgRt.Checked); };
            _segConsole.SelectedChanged += sync;
            _segDisplayMode.SelectedChanged += sync;
            _segForceAf.SelectedChanged += sync;
            _segAfterLaunch.SelectedChanged += sync;
            _ddStreamBudget.SelectedChanged += sync;
            _tgSkipIntro.CheckedChanged += sync;
            _tgHdr.CheckedChanged += sync;
            _tgForce60.CheckedChanged += sync;
            _tgNoTearing.CheckedChanged += sync;
            _tgTrainer.CheckedChanged += sync;
            _tgStrictAlias.CheckedChanged += sync;

            _subUp = card;
        }

        private void BuildSubGraphics()
        {
            CardPanel card = MakeCard(false);
            card.Padding = new Thickness(4);
            card.IsVisible = false;
            _gfxListHost = MakeRowsHost(card);
            foreach (SettingDef def in SettingsCatalog.MainGraphicsDefs)
            {
                SettingRowPanel row = CreateAutoSaveIniRow(def);
                _iniRows.Add(row);
                _allRows.Add(row);
                _gfxListHost.Children.Add(row);
            }
            _subGfx = card;
        }

        private void BuildSubControls()
        {
            CardPanel card = MakeCard(false);
            card.Padding = new Thickness(4);
            card.IsVisible = false;
            _ctrlRowsHost = MakeRowsHost(card);

            _segPrompts = new SegmentedControl(new[] { "auto", "playstation", "xbox", "keys" });
            _tgDualSense = new ToggleSwitch();
            var btnIni = new AccentButton("Edit controls.ini") { Width = 142, Height = 30 };
            btnIni.Click += (_, _) => OpenControlsIni();

            AddRow(_ctrlRowsHost, "Button Prompts", "Controller or keyboard button icons shown in-game.", _segPrompts);
            AddRow(_ctrlRowsHost, "DualSense Triggers & Haptics", "PS5 DualSense adaptive triggers and vibration. While ON, SDL pads (Switch Pro, generic) are not read; Xbox and DualSense/DS4 still work.", _tgDualSense);
            AddRow(_ctrlRowsHost, "Keybindings & Sensitivity", "Open controls.ini to customize mouse & keyboard keys.", btnIni);

            _segPrompts.SelectedChanged += (_, _) => { if (!_loadingUi) { _cfg.Prompts = _segPrompts.SelectedValue; SaveConfigSilent(); } };
            _tgDualSense.CheckedChanged += (_, _) => { if (!_loadingUi) { _cfg.DualSense = _tgDualSense.Checked; SaveConfigSilent(); } };

            _subCtrl = card;
        }

        private void BuildSubAdvanced()
        {
            var container = new Grid
            {
                RowDefinitions = new RowDefinitions("78,*"),
                IsVisible = false
            };

            var topBar = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Spacing = 8
            };

            _txtAdvSearch = new TextBox
            {
                Width = 310,
                Height = 30,
                Watermark = "Search engine settings...",
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _txtAdvSearch.TextChanged += (_, _) => FilterAdvanced();

            var bReset = new AccentButton("Reset Graphics") { Width = 116, Height = 32 };
            var bRestore = new AccentButton("Restore Backup") { Width = 120, Height = 32 };
            bReset.Click += (_, _) => ResetAllIniDefaults();
            bRestore.Click += (_, _) => RestoreIniBackup();

            var searchRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { _txtAdvSearch, bReset, bRestore }
            };

            var catRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6
            };
            foreach (string cat in new[] { "All", "Shadows", "Lighting", "World", "Textures", "Modified" })
            {
                string cap = cat;
                double bw = Math.Max(64, cat.Length * 7 + 22);
                var b = new AccentButton(cat, cat == "All") { Width = bw, Height = 28, Pal = _pal };
                b.Click += (_, _) =>
                {
                    _advFilter = cap;
                    foreach (var kv in _advCatButtons) kv.Value.Primary = (kv.Key == cap);
                    FilterAdvanced();
                };
                _advCatButtons[cat] = b;
                catRow.Children.Add(b);
            }

            topBar.Children.Add(searchRow);
            topBar.Children.Add(catRow);

            CardPanel card = MakeCard(false);
            card.Padding = new Thickness(4);
            _advListHost = MakeRowsHost(card);

            Grid.SetRow(topBar, 0);
            Grid.SetRow(card, 1);
            container.Children.Add(topBar);
            container.Children.Add(card);

            _subAdv = container;
        }

        private void EnsureAdvancedBuilt()
        {
            if (_advancedBuilt) return;
            _advancedBuilt = true;
            foreach (SettingDef def in SettingsCatalog.AdvancedGraphicsDefs)
            {
                SettingRowPanel row = CreateAutoSaveIniRow(def);
                row.Pal = _pal;
                _iniRows.Add(row);
                _allRows.Add(row);
                _advListHost.Children.Add(row);
            }
            ApplyPaletteToVisualTree(_advListHost);
        }

        private SettingRowPanel CreateAutoSaveIniRow(SettingDef def)
        {
            var row = new SettingRowPanel(def.Key, def.Category, def.Label, def.About) { Pal = _pal };
            bool useSeg = def.Choices.Length <= 5 && def.Choices.Sum(c => c.Length) <= 34;

            void Persist(string val)
            {
                if (_loadingUi) return;
                GameSettingsIni.SetSingleKey(GameSettingsIni.GetPath(_larpRoot), def.Key, val);
                if (def.Key.Equals("texture_detail", StringComparison.OrdinalIgnoreCase))
                    _qTex.SelectedValue = val == "default" ? "full" : val;
            }

            if (useSeg)
            {
                var seg = new SegmentedControl(def.Choices) { Pal = _pal };
                seg.SelectedChanged += (_, _) =>
                {
                    row.IsModified = !string.Equals(seg.SelectedValue, "default", StringComparison.OrdinalIgnoreCase);
                    Persist(seg.SelectedValue);
                };
                row.GetSettingValue = () => seg.SelectedValue;
                row.SetSettingValue = v =>
                {
                    seg.SelectedValue = string.IsNullOrEmpty(v) ? "default" : v;
                    row.IsModified = !string.Equals(seg.SelectedValue, "default", StringComparison.OrdinalIgnoreCase);
                };
                row.AttachControl(seg);
            }
            else
            {
                var dd = new ModernDropdown(def.Choices, 165) { Pal = _pal };
                dd.SelectedChanged += (_, _) =>
                {
                    row.IsModified = !string.Equals(dd.SelectedValue, "default", StringComparison.OrdinalIgnoreCase);
                    Persist(dd.SelectedValue);
                };
                row.GetSettingValue = () => dd.SelectedValue;
                row.SetSettingValue = v =>
                {
                    dd.SelectedValue = string.IsNullOrEmpty(v) ? "default" : v;
                    row.IsModified = !string.Equals(dd.SelectedValue, "default", StringComparison.OrdinalIgnoreCase);
                };
                row.AttachControl(dd);
            }
            return row;
        }

        private void FilterAdvanced()
        {
            if (!_advancedBuilt) return;
            string q = (_txtAdvSearch.Text ?? "").Trim().ToLowerInvariant();
            foreach (Control c in _advListHost.Children)
            {
                if (c is not SettingRowPanel row) continue;
                bool catOk = _advFilter == "All"
                    || (_advFilter == "Modified" && row.IsModified)
                    || string.Equals(row.Category, _advFilter, StringComparison.OrdinalIgnoreCase);
                bool txtOk = q.Length == 0
                    || row.TitleText.ToLowerInvariant().Contains(q)
                    || row.SettingKey.ToLowerInvariant().Contains(q)
                    || row.DescText.ToLowerInvariant().Contains(q);
                row.IsVisible = catOk && txtOk;
            }
        }

        // ====================================================================
        // Page 4: LOGS
        // ====================================================================
        private void BuildLogsPage()
        {
            _pageLogs = new Grid
            {
                RowDefinitions = new RowDefinitions("42,6,*"),
                IsVisible = false
            };

            var bClr = new AccentButton("Clear") { Width = 82, Height = 32 };
            var bCpy = new AccentButton("Copy") { Width = 82, Height = 32 };
            var bDir = new AccentButton("Open Logs Folder") { Width = 140, Height = 32 };

            bClr.Click += (_, _) =>
            {
                _consoleBuffer.Clear();
                _txtConsole.Text = "";
            };
            bCpy.Click += async (_, _) =>
            {
                string txt = _txtConsole.Text;
                if (!string.IsNullOrEmpty(txt) && Clipboard != null)
                    await Clipboard.SetTextAsync(txt);
            };
            bDir.Click += (_, _) => PlatformApi.OpenFolder(Path.Combine(_larpRoot, "logs"));

            var bar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { bClr, bCpy, bDir }
            };

            _txtConsole = new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                FontFamily = MonoFont,
                FontSize = 11.8
            };
            ScrollViewer.SetVerticalScrollBarVisibility(_txtConsole, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(_txtConsole, ScrollBarVisibility.Auto);

            Grid.SetRow(bar, 0);
            Grid.SetRow(_txtConsole, 2);
            _pageLogs.Children.Add(bar);
            _pageLogs.Children.Add(_txtConsole);
        }

        private StackPanel MakeRowsHost(CardPanel parent)
        {
            var stack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(0, 0, 6, 8)
            };
            var sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = stack
            };
            parent.CardContent = sv;
            return stack;
        }

        private void AddRow(StackPanel host, string title, string desc, Control rightCtrl, bool compact = false)
        {
            var row = new SettingRowPanel("", "", title, desc, compact) { Pal = _pal };
            row.AttachControl(rightCtrl);
            _allRows.Add(row);
            host.Children.Add(row);
        }
    }
}
