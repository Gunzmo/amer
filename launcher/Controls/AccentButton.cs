using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AmerLauncher.Core;

namespace AmerLauncher.Controls
{
    public sealed class AccentButton : Control
    {
        private bool _primary;
        private bool _dangerStyle;
        private string _text = "";
        private Palette _pal;
        private bool _hover;
        private bool _down;

        public string Text
        {
            get => _text;
            set { if (_text != value) { _text = value ?? ""; InvalidateVisual(); } }
        }

        public bool Primary
        {
            get => _primary;
            set { if (_primary != value) { _primary = value; InvalidateVisual(); } }
        }

        public bool DangerStyle
        {
            get => _dangerStyle;
            set { if (_dangerStyle != value) { _dangerStyle = value; InvalidateVisual(); } }
        }

        public Palette Pal
        {
            get => _pal;
            set { _pal = value; InvalidateVisual(); }
        }

        public event EventHandler Click;

        public AccentButton(string text = "", bool primary = false)
        {
            _text = text ?? "";
            _primary = primary;
            Cursor = new Cursor(StandardCursorType.Hand);
            Focusable = true;
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == IsEnabledProperty)
                InvalidateVisual();
        }

        protected override void OnPointerEntered(PointerEventArgs e)
        {
            _hover = true;
            InvalidateVisual();
            base.OnPointerEntered(e);
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            _hover = false;
            _down = false;
            InvalidateVisual();
            base.OnPointerExited(e);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (IsEnabled && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _down = true;
                InvalidateVisual();
                e.Handled = true;
            }
            base.OnPointerPressed(e);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            bool fire = IsEnabled && _down && e.InitialPressMouseButton == MouseButton.Left && new Rect(0, 0, Bounds.Width, Bounds.Height).Contains(e.GetPosition(this));
            _down = false;
            InvalidateVisual();
            if (fire)
            {
                e.Handled = true;
                Click?.Invoke(this, EventArgs.Empty);
            }
            base.OnPointerReleased(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (IsEnabled && (e.Key == Key.Enter || e.Key == Key.Space))
            {
                Click?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 1 || h <= 1) return;
            context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
            if (_pal == null) return;

            var r = new Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1));
            Color fill, fg, border;
            if (!IsEnabled)
            {
                fill = _pal.Surface;
                fg = _pal.FgSubtle;
                border = _pal.Border;
            }
            else if (_primary)
            {
                fill = _down ? _pal.AccentDark : (_hover ? _pal.AccentHover : _pal.Accent);
                fg = _pal.AccentFg;
                border = _hover ? _pal.AccentLight : _pal.Accent;
            }
            else if (_dangerStyle)
            {
                fill = _hover ? Color.FromRgb(185, 28, 28) : Color.FromRgb(148, 24, 24);
                fg = Colors.White;
                border = fill;
            }
            else
            {
                fill = _hover ? _pal.SurfaceHover : _pal.Surface;
                fg = _pal.Fg;
                border = _hover ? _pal.BorderStrong : _pal.Border;
            }

            context.DrawRectangle(new SolidColorBrush(fill), new Pen(new SolidColorBrush(border), 1), r, 6);

            var ft = new FormattedText(
                _text,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, _primary ? FontWeight.Bold : FontWeight.Normal),
                _primary ? 12.8 : 11.8,
                new SolidColorBrush(fg))
            {
                MaxTextWidth = Math.Max(10, w - 12),
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };
            context.DrawText(ft, new Point((w - ft.Width) * 0.5, (h - ft.Height) * 0.5));
        }
    }
}
