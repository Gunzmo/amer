using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using AmerLauncher.Core;

namespace AmerLauncher.Controls
{
    public sealed class CardPanel : Border
    {
        private Palette _pal;
        private bool _topAccentBar;
        private readonly Border _accentStripe;
        private readonly ContentPresenter _presenter;

        public Palette Pal
        {
            get => _pal;
            set { _pal = value; ApplyPalette(); }
        }

        public bool TopAccentBar
        {
            get => _topAccentBar;
            set { _topAccentBar = value; _accentStripe.IsVisible = value; }
        }

        public Control CardContent
        {
            get => _presenter.Content as Control;
            set => _presenter.Content = value;
        }

        public CardPanel(bool topAccentBar = false)
        {
            _topAccentBar = topAccentBar;
            CornerRadius = new CornerRadius(8);
            BorderThickness = new Thickness(1);
            ClipToBounds = true;

            _accentStripe = new Border
            {
                Height = 2.5,
                IsVisible = topAccentBar,
                IsHitTestVisible = false,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top
            };
            _presenter = new ContentPresenter();

            var panel = new Grid();
            panel.Children.Add(_presenter);
            panel.Children.Add(_accentStripe);
            Child = panel;
        }

        public void ApplyPalette()
        {
            if (_pal == null) return;
            Background = _pal.BgElevatedBrush;
            BorderBrush = _pal.BorderBrush;
            _accentStripe.Background = _pal.AccentBrush;
        }
    }

    public sealed class SettingRowPanel : Border
    {
        public string SettingKey { get; }
        public string Category { get; }
        public string TitleText { get; }
        public string DescText { get; }
        public Control RightControl { get; private set; }
        public System.Func<string> GetSettingValue { get; set; }
        public System.Action<string> SetSettingValue { get; set; }

        private Palette _pal;
        private bool _isModified;
        private readonly Border _dot;
        private readonly TextBlock _lblTitle;
        private readonly TextBlock _lblDesc;
        private readonly Border _divider;
        private readonly Grid _grid;

        public bool IsModified
        {
            get => _isModified;
            set { _isModified = value; _dot.IsVisible = value; }
        }

        public Palette Pal
        {
            get => _pal;
            set { _pal = value; ApplyPalette(); }
        }

        public SettingRowPanel(string key, string category, string title, string desc, bool compact = false)
        {
            SettingKey = key;
            Category = category;
            TitleText = title;
            DescText = desc;
            MinHeight = compact ? 48 : 54;

            _grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Margin = new Thickness(16, compact ? 5 : 7, 16, compact ? 5 : 7)
            };

            var textStack = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Vertical,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Spacing = 2,
                Margin = new Thickness(0, 0, 14, 0)
            };

            var titleRow = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };

            _dot = new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                IsVisible = false,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };

            _lblTitle = new TextBlock
            {
                Text = title,
                FontSize = 12.2,
                FontWeight = FontWeight.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };

            titleRow.Children.Add(_dot);
            titleRow.Children.Add(_lblTitle);
            textStack.Children.Add(titleRow);

            _lblDesc = new TextBlock
            {
                Text = desc ?? "",
                FontSize = 10.8,
                TextTrimming = TextTrimming.CharacterEllipsis,
                IsVisible = !string.IsNullOrEmpty(desc)
            };
            if (!string.IsNullOrEmpty(desc)) textStack.Children.Add(_lblDesc);

            Grid.SetColumn(textStack, 0);
            _grid.Children.Add(textStack);

            _divider = new Border
            {
                Height = 1,
                Margin = new Thickness(16, 0, 16, 0),
                IsHitTestVisible = false,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom
            };

            var outer = new Grid();
            outer.Children.Add(_grid);
            outer.Children.Add(_divider);
            Child = outer;
        }

        public void AttachControl(Control ctrl)
        {
            RightControl = ctrl;
            ctrl.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            Grid.SetColumn(ctrl, 1);
            _grid.Children.Add(ctrl);
        }

        public void ApplyPalette()
        {
            if (_pal == null) return;
            Background = _pal.BgElevatedBrush;
            _dot.Background = _pal.AccentBrush;
            _lblTitle.Foreground = _pal.FgBrush;
            _lblDesc.Foreground = _pal.FgMutedBrush;
            _divider.Background = _pal.BorderBrush;
        }
    }
}
