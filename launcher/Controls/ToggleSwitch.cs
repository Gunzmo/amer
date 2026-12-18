using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AmerLauncher.Core;

namespace AmerLauncher.Controls
{
    public sealed class ToggleSwitch : Control
    {
        private bool _checked;
        private bool _hover;
        private bool _pressed;
        private Palette _pal;

        public Palette Pal
        {
            get => _pal;
            set { _pal = value; InvalidateVisual(); }
        }

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    InvalidateVisual();
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public ToggleSwitch()
        {
            Width = 46;
            Height = 24;
            Cursor = new Cursor(StandardCursorType.Hand);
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
            _pressed = false;
            InvalidateVisual();
            base.OnPointerExited(e);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _pressed = true;
                e.Handled = true;
            }
            base.OnPointerPressed(e);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            bool fire = _pressed && e.InitialPressMouseButton == MouseButton.Left && new Rect(0, 0, Bounds.Width, Bounds.Height).Contains(e.GetPosition(this));
            _pressed = false;
            if (fire)
            {
                e.Handled = true;
                Checked = !Checked;
            }
            base.OnPointerReleased(e);
        }

        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 1 || h <= 1) return;
            context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
            if (_pal == null) return;
            var track = new Rect(1, 1, Math.Max(0, w - 2), Math.Max(0, h - 2));
            double rad = track.Height / 2.0;

            Color bg = _checked ? (_hover ? _pal.AccentHover : _pal.Accent) : (_hover ? _pal.SurfaceHover : _pal.Surface);
            Color bd = _checked ? bg : (_hover ? _pal.BorderStrong : _pal.Border);

            context.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(bd), 1), track, rad);

            double pad = 3.5;
            double thumbR = (track.Height - pad * 2) * 0.5;
            double cx = _checked ? (track.Right - pad - thumbR) : (track.Left + pad + thumbR);
            double cy = track.Top + track.Height * 0.5;
            context.DrawEllipse(new SolidColorBrush(_checked ? _pal.AccentFg : _pal.FgMuted), null, new Point(cx, cy), thumbR, thumbR);
        }
    }
}
