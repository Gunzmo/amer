using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AmerLauncher.Core;

namespace AmerLauncher.Controls
{
    public sealed class SegmentedControl : Control
    {
        public string[] Items { get; }
        private Palette _pal;
        private int _selected;
        private int _hoverIdx = -1;
        private bool _pressed;

        public Palette Pal
        {
            get => _pal;
            set { _pal = value; InvalidateVisual(); }
        }

        public event EventHandler SelectedChanged;

        public string SelectedValue
        {
            get => (Items != null && _selected >= 0 && _selected < Items.Length) ? Items[_selected] : "";
            set
            {
                if (Items == null) return;
                for (int i = 0; i < Items.Length; i++)
                {
                    if (string.Equals(Items[i], value, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_selected != i) { _selected = i; InvalidateVisual(); }
                        return;
                    }
                }
            }
        }

        public SegmentedControl(string[] items, double? explicitWidth = null)
        {
            Items = items;
            Cursor = new Cursor(StandardCursorType.Hand);
            Height = 30;
            int totalW = 0;
            foreach (string it in items) totalW += Math.Max(46, it.Length * 8 + 20);
            Width = explicitWidth ?? Math.Min(355, Math.Max(136, totalW));
        }

        private int HitIndex(double mx)
        {
            if (Items == null || Items.Length == 0 || Bounds.Width <= 4) return -1;
            return Math.Max(0, Math.Min(Items.Length - 1, (int)((mx - 2.0) / ((Bounds.Width - 4.0) / Items.Length))));
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            int h = HitIndex(e.GetPosition(this).X);
            if (h != _hoverIdx) { _hoverIdx = h; InvalidateVisual(); }
            base.OnPointerMoved(e);
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            _hoverIdx = -1;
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
            Point pt = e.GetPosition(this);
            bool fire = _pressed && e.InitialPressMouseButton == MouseButton.Left && new Rect(0, 0, Bounds.Width, Bounds.Height).Contains(pt);
            _pressed = false;
            if (fire)
            {
                e.Handled = true;
                int idx = HitIndex(pt.X);
                if (idx >= 0 && idx != _selected)
                {
                    _selected = idx;
                    InvalidateVisual();
                    SelectedChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            base.OnPointerReleased(e);
        }

        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 1 || h <= 1) return;
            context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
            if (_pal == null || Items == null || Items.Length == 0) return;
            var outer = new Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1));
            context.DrawRectangle(_pal.SurfaceBrush, new Pen(_pal.BorderBrush, 1), outer, 6);

            double segW = Math.Max(1, (w - 6.0) / Items.Length);
            for (int i = 0; i < Items.Length; i++)
            {
                var sr = new Rect(3.0 + i * segW, 3.0, segW, Math.Max(0, h - 6.0));
                bool active = i == _selected;
                if (active)
                    context.DrawRectangle(_pal.AccentBrush, null, sr, 4.5);
                else if (i == _hoverIdx)
                    context.DrawRectangle(_pal.SurfaceHoverBrush, null, sr, 4.5);

                Color fg = active ? _pal.AccentFg : (i == _hoverIdx ? _pal.Fg : _pal.FgMuted);
                var ft = new FormattedText(
                    Items[i],
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    new Typeface(FontFamily.Default, FontStyle.Normal, active ? FontWeight.Bold : FontWeight.Normal),
                    11.0,
                    new SolidColorBrush(fg))
                {
                    MaxTextWidth = Math.Max(4, segW - 4),
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis
                };
                context.DrawText(ft, new Point(sr.X + (segW - ft.Width) * 0.5, sr.Y + (sr.Height - ft.Height) * 0.5));
            }
        }
    }
}
