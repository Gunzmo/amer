using Avalonia.Media;

namespace AmerLauncher.Core
{
    public sealed class Palette
    {
        public bool IsDark { get; init; }
        public Color Bg { get; init; }
        public Color BgElevated { get; init; }
        public Color Surface { get; init; }
        public Color SurfaceHover { get; init; }
        public Color Border { get; init; }
        public Color BorderStrong { get; init; }
        public Color Fg { get; init; }
        public Color FgMuted { get; init; }
        public Color FgSubtle { get; init; }
        public Color Accent { get; init; }
        public Color AccentHover { get; init; }
        public Color AccentLight { get; init; }
        public Color AccentDark { get; init; }
        public Color AccentFg { get; init; }
        public Color Ok { get; init; }
        public Color Warn { get; init; }
        public Color Danger { get; init; }
        public Color BrandGold { get; init; }
        public Color BrandGoldBright { get; init; }
        public Color BrandGoldDim { get; init; }

        public IBrush BgBrush => new SolidColorBrush(Bg);
        public IBrush BgElevatedBrush => new SolidColorBrush(BgElevated);
        public IBrush SurfaceBrush => new SolidColorBrush(Surface);
        public IBrush SurfaceHoverBrush => new SolidColorBrush(SurfaceHover);
        public IBrush BorderBrush => new SolidColorBrush(Border);
        public IBrush BorderStrongBrush => new SolidColorBrush(BorderStrong);
        public IBrush FgBrush => new SolidColorBrush(Fg);
        public IBrush FgMutedBrush => new SolidColorBrush(FgMuted);
        public IBrush FgSubtleBrush => new SolidColorBrush(FgSubtle);
        public IBrush AccentBrush => new SolidColorBrush(Accent);
        public IBrush AccentHoverBrush => new SolidColorBrush(AccentHover);
        public IBrush AccentLightBrush => new SolidColorBrush(AccentLight);
        public IBrush AccentDarkBrush => new SolidColorBrush(AccentDark);
        public IBrush AccentFgBrush => new SolidColorBrush(AccentFg);
        public IBrush OkBrush => new SolidColorBrush(Ok);
        public IBrush WarnBrush => new SolidColorBrush(Warn);
        public IBrush DangerBrush => new SolidColorBrush(Danger);
        public IBrush BrandGoldBrush => new SolidColorBrush(BrandGold);

        public static Palette Dark() => new()
        {
            IsDark = true,
            Bg = Color.FromRgb(11, 10, 12),
            BgElevated = Color.FromRgb(20, 18, 22),
            Surface = Color.FromRgb(29, 25, 32),
            SurfaceHover = Color.FromRgb(40, 34, 44),
            Border = Color.FromRgb(43, 35, 42),
            BorderStrong = Color.FromRgb(106, 42, 58),
            Fg = Color.FromRgb(248, 246, 248),
            FgMuted = Color.FromRgb(168, 156, 164),
            FgSubtle = Color.FromRgb(108, 96, 106),
            Accent = Color.FromRgb(200, 30, 58),
            AccentHover = Color.FromRgb(223, 43, 73),
            AccentLight = Color.FromRgb(244, 92, 118),
            AccentDark = Color.FromRgb(156, 20, 44),
            AccentFg = Color.FromRgb(255, 255, 255),
            Ok = Color.FromRgb(74, 222, 128),
            Warn = Color.FromRgb(251, 191, 36),
            Danger = Color.FromRgb(239, 68, 68),
            BrandGold = Color.FromRgb(245, 206, 84),
            BrandGoldBright = Color.FromRgb(255, 224, 102),
            BrandGoldDim = Color.FromRgb(128, 96, 26)
        };

        public static Palette Light() => new()
        {
            IsDark = false,
            Bg = Color.FromRgb(247, 245, 245),
            BgElevated = Color.FromRgb(255, 255, 255),
            Surface = Color.FromRgb(239, 234, 235),
            SurfaceHover = Color.FromRgb(230, 222, 224),
            Border = Color.FromRgb(224, 214, 217),
            BorderStrong = Color.FromRgb(196, 148, 160),
            Fg = Color.FromRgb(22, 18, 20),
            FgMuted = Color.FromRgb(102, 88, 94),
            FgSubtle = Color.FromRgb(148, 134, 140),
            Accent = Color.FromRgb(166, 24, 48),
            AccentHover = Color.FromRgb(142, 18, 40),
            AccentLight = Color.FromRgb(198, 42, 68),
            AccentDark = Color.FromRgb(128, 15, 35),
            AccentFg = Color.FromRgb(255, 255, 255),
            Ok = Color.FromRgb(22, 163, 74),
            Warn = Color.FromRgb(180, 118, 8),
            Danger = Color.FromRgb(220, 38, 38),
            BrandGold = Color.FromRgb(184, 134, 11),
            BrandGoldBright = Color.FromRgb(212, 152, 12),
            BrandGoldDim = Color.FromRgb(130, 96, 24)
        };
    }
}
