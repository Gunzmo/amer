using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AmerLauncher.Core;

namespace AmerLauncher.Controls
{
    public enum DialogButtons
    {
        Ok,
        YesNo,
        YesNoCancel,
        RetryIgnoreCancel
    }

    public enum DialogChoice
    {
        None,
        Ok,
        Yes,
        No,
        Cancel,
        Retry,
        Ignore
    }

    public static class ThemedDialog
    {
        public static async Task<DialogChoice> ShowMessageAsync(
            Window owner,
            Palette pal,
            string title,
            string message,
            DialogButtons buttons = DialogButtons.Ok,
            string yesText = "Yes",
            string noText = "No",
            string cancelText = "Cancel",
            double width = 460)
        {
            DialogChoice result = DialogChoice.Cancel;
            var dlg = new Window
            {
                Title = title,
                Width = width,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = pal.BgElevatedBrush,
                Foreground = pal.FgBrush,
                RequestedThemeVariant = pal.IsDark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light
            };

            var root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(20, 18, 20, 18),
                Spacing = 16
            };

            var lbl = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.2,
                Foreground = pal.FgBrush,
                LineHeight = 18
            };
            root.Children.Add(lbl);

            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8
            };

            AccentButton AddBtn(string text, DialogChoice choice, bool primary = false, double w = 88)
            {
                var b = new AccentButton(text, primary) { Width = w, Height = 32, Pal = pal };
                b.Click += (_, _) => { result = choice; dlg.Close(); };
                btnRow.Children.Add(b);
                return b;
            }

            if (buttons == DialogButtons.Ok)
            {
                result = DialogChoice.Ok;
                AddBtn("OK", DialogChoice.Ok, true, 88);
            }
            else if (buttons == DialogButtons.YesNo)
            {
                result = DialogChoice.No;
                AddBtn(yesText, DialogChoice.Yes, true, 96);
                AddBtn(noText, DialogChoice.No, false, 96);
            }
            else if (buttons == DialogButtons.YesNoCancel)
            {
                result = DialogChoice.Cancel;
                AddBtn(yesText, DialogChoice.Yes, true, 108);
                AddBtn(noText, DialogChoice.No, false, 108);
                AddBtn(cancelText, DialogChoice.Cancel, false, 88);
            }
            else if (buttons == DialogButtons.RetryIgnoreCancel)
            {
                result = DialogChoice.Cancel;
                AddBtn("Check Again", DialogChoice.Retry, true, 118);
                AddBtn("Launch Anyway", DialogChoice.Ignore, false, 130);
                AddBtn("Cancel", DialogChoice.Cancel, false, 90);
            }

            root.Children.Add(btnRow);
            dlg.Content = new Border
            {
                BorderBrush = pal.BorderStrongBrush,
                BorderThickness = new Thickness(0, 2, 0, 0),
                Child = root
            };

            dlg.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { result = buttons == DialogButtons.Ok ? DialogChoice.Ok : DialogChoice.Cancel; dlg.Close(); }
            };

            if (owner != null) await dlg.ShowDialog(owner);
            else dlg.Show();
            return result;
        }

        public static async Task<string> ShowPromptAsync(Window owner, Palette pal, string title, string initialValue)
        {
            string result = null;
            var dlg = new Window
            {
                Title = title,
                Width = 320,
                Height = 132,
                CanResize = false,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = pal.BgElevatedBrush,
                Foreground = pal.FgBrush,
                RequestedThemeVariant = pal.IsDark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light
            };

            var tb = new TextBox
            {
                Text = initialValue ?? "",
                Height = 32,
                Background = pal.SurfaceBrush,
                Foreground = pal.FgBrush,
                BorderBrush = pal.BorderBrush,
                FontSize = 12.2
            };

            var btnApply = new AccentButton("Apply", true) { Width = 78, Height = 32, Pal = pal };
            var btnCancel = new AccentButton("Cancel", false) { Width = 78, Height = 32, Pal = pal };

            btnApply.Click += (_, _) => { result = tb.Text; dlg.Close(); };
            btnCancel.Click += (_, _) => { result = null; dlg.Close(); };
            tb.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { result = tb.Text; dlg.Close(); }
                else if (e.Key == Key.Escape) { result = null; dlg.Close(); }
            };

            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8
            };
            btnRow.Children.Add(btnApply);
            btnRow.Children.Add(btnCancel);

            dlg.Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 12,
                Children = { tb, btnRow }
            };

            dlg.Opened += (_, _) => { tb.Focus(); tb.SelectAll(); };
            if (owner != null) await dlg.ShowDialog(owner);
            return result;
        }
    }
}
