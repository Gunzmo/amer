using System;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AmerLauncher.Core;

namespace AmerLauncher.Controls
{
    public sealed class AmerEmblemControl : Control
    {
        private static Bitmap _cachedLogo;
        private static bool _logoLoaded;

        public Palette Pal { get; set; }
        public double EmblemCornerRadius { get; set; } = 15;

        private static Bitmap GetAmerLogo()
        {
            if (!_logoLoaded)
            {
                _logoLoaded = true;
                try
                {
                    using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("amer_logo.png");
                    if (s != null) _cachedLogo = new Bitmap(s);
                }
                catch { }
            }
            return _cachedLogo;
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            Rect bounds = new(0, 0, Bounds.Width, Bounds.Height);
            if (bounds.Width <= 1 || bounds.Height <= 1) return;

            Bitmap logo = GetAmerLogo();
            if (logo != null)
            {
                context.DrawImage(logo, bounds);
                return;
            }

            double w = bounds.Width, h = bounds.Height, s = Math.Min(w, h);
            double cx = w * 0.50;
            double rad = EmblemCornerRadius;
            var rr = new RoundedRect(bounds, rad);

            using (context.PushClip(rr))
            {
                // 1. Brushed carbon-obsidian backdrop + deep ruby studio backlight glow
                var bgBrush = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromRgb(32, 26, 31), 0),
                        new GradientStop(Color.FromRgb(11, 10, 12), 1)
                    }
                };
                context.FillRectangle(bgBrush, bounds);

                var glowBrush = new RadialGradientBrush
                {
                    Center = new RelativePoint(0.5, 0.44, RelativeUnit.Relative),
                    GradientOrigin = new RelativePoint(0.5, 0.44, RelativeUnit.Relative),
                    RadiusX = new RelativeScalar(0.58, RelativeUnit.Relative),
                    RadiusY = new RelativeScalar(0.54, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(82, 212, 28, 60), 0),
                        new GradientStop(Color.FromArgb(0, 11, 10, 12), 1)
                    }
                };
                context.DrawEllipse(glowBrush, null, new Point(cx, s * 0.46), s * 0.58, s * 0.54);

                // Subtle metallic ruby inner squircle ring
                double inset = s * 0.085;
                var innerRect = new Rect(inset, inset, w - inset * 2, h - inset * 2);
                var innerPen = new Pen(new SolidColorBrush(Color.FromArgb(48, 224, 72, 102)), Math.Max(0.8, s * 0.014));
                context.DrawRectangle(null, innerPen, innerRect, Math.Max(2, rad * 0.72));

                // 2. Soft floor reflection shadow under wine glass pedestal
                context.DrawEllipse(
                    new SolidColorBrush(Color.FromArgb(115, 0, 0, 0)),
                    null,
                    new Point(cx, s * 0.8375),
                    s * 0.19,
                    s * 0.0325);

                // 3. Crystal pedestal base & slender stem
                var baseGrad = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromRgb(220, 216, 222), 0),
                        new GradientStop(Color.FromRgb(132, 122, 134), 1)
                    }
                };
                context.DrawEllipse(baseGrad, null, new Point(cx, s * 0.813), s * 0.165, s * 0.028);

                var baseRimPen = new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 245, 248)), Math.Max(0.9, s * 0.014));
                var baseRimGeo = new StreamGeometry();
                using (var gc = baseRimGeo.Open())
                {
                    gc.BeginFigure(new Point(cx - s * 0.16, s * 0.808), false);
                    gc.ArcTo(new Point(cx + s * 0.16, s * 0.808), new Size(s * 0.165, s * 0.028), 0, false, SweepDirection.Clockwise);
                }
                context.DrawGeometry(null, baseRimPen, baseRimGeo);

                double stemW = Math.Max(1.8, s * 0.044);
                var stemGrad = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromRgb(242, 236, 240), 0),
                        new GradientStop(Color.FromRgb(138, 126, 136), 1)
                    }
                };
                context.FillRectangle(stemGrad, new Rect(cx - stemW * 0.5, s * 0.575, stemW, s * 0.232));

                // 4. Sculpted Bordeaux tulip glass bowl
                double rimY = s * 0.185;
                double rimHalf = s * 0.175;
                double botY = s * 0.595;

                var bowlGeo = new PathGeometry();
                var fig = new PathFigure { StartPoint = new Point(cx - rimHalf, rimY), IsClosed = true, IsFilled = true };
                fig.Segments!.Add(new LineSegment { Point = new Point(cx + rimHalf, rimY) });
                fig.Segments.Add(new BezierSegment
                {
                    Point1 = new Point(cx + s * 0.245, s * 0.375),
                    Point2 = new Point(cx + s * 0.210, s * 0.560),
                    Point3 = new Point(cx, botY)
                });
                fig.Segments.Add(new BezierSegment
                {
                    Point1 = new Point(cx - s * 0.210, s * 0.560),
                    Point2 = new Point(cx - s * 0.245, s * 0.375),
                    Point3 = new Point(cx - rimHalf, rimY)
                });
                bowlGeo.Figures!.Add(fig);

                var crystalBg = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(36, 255, 250, 252), 0),
                        new GradientStop(Color.FromArgb(14, 190, 175, 185), 1)
                    }
                };
                context.DrawGeometry(crystalBg, null, bowlGeo);

                // 5. Rich ruby-garnet wine liquid clipped inside bowl
                using (context.PushGeometryClip(bowlGeo))
                {
                    double liqY = s * 0.375;
                    var wineGrad = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromRgb(236, 44, 78), 0.0),
                            new GradientStop(Color.FromRgb(182, 18, 46), 0.45),
                            new GradientStop(Color.FromRgb(84, 6, 22), 1.0)
                        }
                    };
                    context.FillRectangle(wineGrad, new Rect(cx - s * 0.28, liqY, s * 0.56, botY - liqY + s * 0.04));

                    // Glistening ruby meniscus oval
                    var menRect = new Rect(cx - s * 0.205, liqY - s * 0.030, s * 0.410, s * 0.062);
                    var menGrad = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromRgb(255, 118, 142), 0),
                            new GradientStop(Color.FromRgb(172, 18, 46), 1)
                        }
                    };
                    context.DrawEllipse(menGrad, null, menRect.Center, menRect.Width * 0.5, menRect.Height * 0.5);

                    var menRim = new Pen(new SolidColorBrush(Color.FromArgb(165, 255, 198, 208)), Math.Max(0.8, s * 0.012));
                    context.DrawEllipse(null, menRim, menRect.Center, menRect.Width * 0.5, menRect.Height * 0.5);

                    // Luminous ruby core glow inside lower bowl
                    var coreGlow = new RadialGradientBrush
                    {
                        Center = new RelativePoint(0.45, 0.5, RelativeUnit.Relative),
                        GradientOrigin = new RelativePoint(0.45, 0.5, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(110, 255, 92, 120), 0),
                            new GradientStop(Color.FromArgb(0, 180, 16, 44), 1)
                        }
                    };
                    context.DrawEllipse(coreGlow, null, new Point(cx - s * 0.02, s * 0.50), s * 0.11, s * 0.07);

                    // Left crystal specular highlight
                    var glintGeo = new PathGeometry();
                    var gFig = new PathFigure { StartPoint = new Point(cx - s * 0.140, s * 0.240), IsClosed = false, IsFilled = false };
                    gFig.Segments!.Add(new BezierSegment
                    {
                        Point1 = new Point(cx - s * 0.185, s * 0.355),
                        Point2 = new Point(cx - s * 0.172, s * 0.465),
                        Point3 = new Point(cx - s * 0.105, s * 0.535)
                    });
                    glintGeo.Figures!.Add(gFig);
                    var glintPen = new Pen(new SolidColorBrush(Color.FromArgb(155, 255, 248, 250)), Math.Max(1.3, s * 0.026), lineCap: PenLineCap.Round);
                    context.DrawGeometry(null, glintPen, glintGeo);
                }

                // Crisp crystal bowl outline + subtle top rim ellipse
                var bowlPen = new Pen(new SolidColorBrush(Color.FromArgb(185, 242, 232, 238)), Math.Max(1.0, s * 0.020));
                context.DrawGeometry(null, bowlPen, bowlGeo);

                var rimHi = new Pen(new SolidColorBrush(Color.FromArgb(200, 255, 246, 250)), Math.Max(0.9, s * 0.015));
                context.DrawEllipse(null, rimHi, new Point(cx, rimY), rimHalf, s * 0.022);
            }

            Color borderColor = Pal != null && !Pal.IsDark ? Pal.BorderStrong : Color.FromRgb(128, 48, 66);
            context.DrawRectangle(null, new Pen(new SolidColorBrush(borderColor), 1.2), bounds, rad);
        }
    }
}
