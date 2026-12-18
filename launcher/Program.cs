using System;
using System.Globalization;
using System.Linq;
using AmerLauncher.Core;
using Avalonia;

namespace AmerLauncher
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args != null && args.Any(a =>
                string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine("AmerLauncher options:");
                Console.WriteLine("  --play       Start the game immediately");
                Console.WriteLine("  --preload    Compile shaders immediately");
                Console.WriteLine("  --diag       Print detected hardware, paths, and config");
                Console.WriteLine("  --help, -h   Show this help message");
                return;
            }

            if (args != null && args.Contains("--diag", StringComparer.OrdinalIgnoreCase))
            {
                RunDiagnostics();
                return;
            }

            if (args != null && args.Contains("--verify-ui", StringComparer.OrdinalIgnoreCase))
            {
                BuildAvaloniaApp().Start(AppMainVerifyUi, args);
                return;
            }

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        private static void AppMainVerifyUi(Application app, string[] args)
        {
            var win = new LauncherWindow();
            win.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Avalonia.Threading.DispatcherTimer.RunOnce(async () =>
            {
                Console.Write(await win.VerifyUiHitTestingAsync());
                win.Close();
                Environment.Exit(0);
            }, TimeSpan.FromMilliseconds(350));
            var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(5));
            Avalonia.Threading.Dispatcher.UIThread.MainLoop(cts.Token);
        }

        private static void RunDiagnostics()
        {
            var gpu = PlatformApi.DetectPrimaryGpu();
            var ms = PlatformApi.GetMemoryStatus();
            var res = PlatformApi.GetCurrentResolution();
            int hz = PlatformApi.GetCurrentHz();
            string root = LauncherWindow.ResolveLarpRoot();
            var cfg = LauncherConfig.Load(System.IO.Path.Combine(root, "launcher-config.ini"), gpu, res);

            Console.WriteLine($"OS        : {Environment.OSVersion}");
            Console.WriteLine($"Root      : {root}");
            Console.WriteLine($"GPU       : {gpu.Name} (Vendor=0x{gpu.VendorId:X4}, VRAM={gpu.VramGB:F2} GB)");
            Console.WriteLine($"GPU Mode  : {gpu.RecommendedGpuMode}, VRAM Mode={gpu.RecommendedVramMode}");
            Console.WriteLine($"RAM       : {ms.AvailPhys / (1024.0 * 1024 * 1024):F1} / {ms.TotalPhys / (1024.0 * 1024 * 1024):F1} GB");
            Console.WriteLine($"Display   : {res.Width}x{res.Height} @ {hz}Hz");
            Console.WriteLine($"AutoCfg   : Upscaler={cfg.Upscaler}, Scale={cfg.UpscalerScale}, FpsCap={cfg.FpsCap}, RT={cfg.RayTracing}");
            Console.WriteLine($"ProtonBin : {(string.IsNullOrEmpty(cfg.ProtonBinPath) ? "(not found)" : cfg.ProtonBinPath)}");
            Console.WriteLine($"ProtonPfx : {(string.IsNullOrEmpty(cfg.ProtonPrefixPath) ? "(default)" : cfg.ProtonPrefixPath)}");
            Console.WriteLine($"Wine      : {PlatformApi.FindLinuxWineRunner(cfg.ProtonBinPath) ?? "(not found)"}");
        }

        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();
    }
}
