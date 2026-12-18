using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace AmerLauncher
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                bool autoPlay = desktop.Args != null && desktop.Args.Any(a =>
                    string.Equals(a, "--play", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "-play", StringComparison.OrdinalIgnoreCase));
                bool autoPreload = !autoPlay && desktop.Args != null && desktop.Args.Any(a =>
                    string.Equals(a, "--preload", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--compile", StringComparison.OrdinalIgnoreCase));
                desktop.MainWindow = new LauncherWindow(autoPlay, autoPreload);
            }

            base.OnFrameworkInitializationCompleted();
        }
    }
}
