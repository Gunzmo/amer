using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AmerLauncher.Core;

namespace AmerLauncher.Controls
{
    public sealed class NavButton : Control
    {
        private bool _active;
        private int _badgeCount;
        private bool _hover;
        private bool _pressed;

        public string Glyph { get; set; }
        public string Text { get; set; }
        public Palette Pal { get; set; }

        public bool Active
        {
            get => _active;
            set { if (_active != value) { _active = value; InvalidateVisual(); } }
        }

        public int BadgeCount
        {
            get => _badgeCount;
            set { if (_badgeCount != value) { _badgeCount = value; InvalidateVisual(); } }
        }

        public event EventHandler Click;

        public NavButton(string glyph, string text, double widthPx = 104)
        {
            Glyph = glyph;
            Text = text;
            Width = widthPx;
            Height = 38;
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
                Click?.Invoke(this, EventArgs.Empty);
            }
            base.OnPointerReleased(e);
        }

        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 1 || h <= 1) return;
            context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
            if (Pal == null) return;
            var pill = new Rect(1, 1, Math.Max(0, w - 2), Math.Max(0, h - 2));

            if (Active)
            {
                context.DrawRectangle(Pal.SurfaceBrush, null, pill, 6);
                context.DrawRectangle(Pal.AccentBrush, null, new Rect(10, h - 3.5, Math.Max(0, w - 20), 2.5), 1.2);
            }
            else if (_hover)
            {
                context.DrawRectangle(Pal.SurfaceHoverBrush, null, pill, 6);
            }

            Color tc = Active ? Pal.Fg : (_hover ? Pal.Fg : Pal.FgMuted);
            Color gc = Active ? Pal.Accent : (_hover ? Pal.Fg : Pal.FgSubtle);
            DrawVectorIcon(context, gc, h);

            double leftX = 33;
            double rightPad = BadgeCount > 0 ? 28 : 8;
            double availW = Math.Max(20, w - leftX - rightPad);

            var ft = new FormattedText(
                Text ?? "",
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, Active ? FontWeight.Bold : FontWeight.Normal),
                12.2,
                new SolidColorBrush(tc))
            {
                MaxTextWidth = availW,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };
            context.DrawText(ft, new Point(leftX, (h - ft.Height) * 0.5));

            if (BadgeCount > 0)
            {
                string bTxt = BadgeCount > 9 ? "9+" : BadgeCount.ToString(CultureInfo.InvariantCulture);
                double bw = 17, bh = 16;
                var br = new Rect(w - bw - 7, (h - bh) * 0.5, bw, bh);
                context.DrawRectangle(Pal.WarnBrush, null, br, bh * 0.5);

                var bft = new FormattedText(
                    bTxt,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold),
                    10.0,
                    new SolidColorBrush(Color.FromRgb(16, 14, 16)));
                context.DrawText(bft, new Point(br.X + (bw - bft.Width) * 0.5, br.Y + (bh - bft.Height) * 0.5));
            }
        }

        private void DrawVectorIcon(DrawingContext context, Color c, double h)
        {
            double cx = 19, cy = h * 0.5, s = 5.0;
            var brush = new SolidColorBrush(c);
            var pen = new Pen(brush, 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

            if (Glyph == "play")
            {
                var geo = new StreamGeometry();
                using (var gc = geo.Open())
                {
                    gc.BeginFigure(new Point(cx - s * 0.6, cy - s * 0.85), true);
                    gc.LineTo(new Point(cx + s * 0.9, cy));
                    gc.LineTo(new Point(cx - s * 0.6, cy + s * 0.85));
                    gc.EndFigure(true);
                }
                context.DrawGeometry(brush, null, geo);
            }
            else if (Glyph == "setup")
            {
                var shield = new StreamGeometry();
                using (var gc = shield.Open())
                {
                    gc.BeginFigure(new Point(cx, cy - s * 1.05), false);
                    gc.LineTo(new Point(cx + s * 0.88, cy - s * 0.65));
                    gc.LineTo(new Point(cx + s * 0.76, cy + s * 0.3));
                    gc.LineTo(new Point(cx, cy + s * 1.05));
                    gc.LineTo(new Point(cx - s * 0.76, cy + s * 0.3));
                    gc.LineTo(new Point(cx - s * 0.88, cy - s * 0.65));
                    gc.EndFigure(true);
                }
                context.DrawGeometry(null, pen, shield);

                var chk = new StreamGeometry();
                using (var gc = chk.Open())
                {
                    gc.BeginFigure(new Point(cx - s * 0.36, cy + s * 0.02), false);
                    gc.LineTo(new Point(cx - s * 0.08, cy + s * 0.34));
                    gc.LineTo(new Point(cx + s * 0.42, cy - s * 0.30));
                    gc.EndFigure(false);
                }
                context.DrawGeometry(null, pen, chk);
            }
            else if (Glyph == "settings")
            {
                context.DrawLine(pen, new Point(cx - s, cy - s * 0.42), new Point(cx + s, cy - s * 0.42));
                context.DrawLine(pen, new Point(cx - s, cy + s * 0.42), new Point(cx + s, cy + s * 0.42));
                double r = 2.0;
                context.DrawEllipse(brush, null, new Point(cx - s * 0.45, cy - s * 0.42), r, r);
                context.DrawEllipse(brush, null, new Point(cx + s * 0.38, cy + s * 0.42), r, r);
            }
            else
            {
                context.DrawRectangle(null, pen, new Rect(cx - s, cy - s * 0.78, s * 2, s * 1.56));
                var prompt = new StreamGeometry();
                using (var gc = prompt.Open())
                {
                    gc.BeginFigure(new Point(cx - s * 0.52, cy - s * 0.28), false);
                    gc.LineTo(new Point(cx - s * 0.14, cy));
                    gc.LineTo(new Point(cx - s * 0.52, cy + s * 0.28));
                    gc.EndFigure(false);
                }
                context.DrawGeometry(null, pen, prompt);
                context.DrawLine(pen, new Point(cx + s * 0.05, cy + s * 0.28), new Point(cx + s * 0.52, cy + s * 0.28));
            }
        }
    }
}
