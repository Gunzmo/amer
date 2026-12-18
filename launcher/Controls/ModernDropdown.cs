using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AmerLauncher.Core;

namespace AmerLauncher.Controls
{
    public sealed class ModernDropdown : Control
    {
        public List<string> Items { get; }
        public bool AllowCustom { get; set; }
        private Palette _pal;
        private string _value = "";
        private bool _hover;
        private bool _pressed;
        private Popup _popup;

        public Palette Pal
        {
            get => _pal;
            set { _pal = value; InvalidateVisual(); }
        }

        public event EventHandler SelectedChanged;

        public string SelectedValue
        {
            get => _value;
            set
            {
                string next = value ?? "";
                if (_value != next) { _value = next; InvalidateVisual(); }
            }
        }

        public ModernDropdown(IEnumerable<string> items, double logicalW = 175, bool allowCustom = false)
        {
            Items = new List<string>(items);
            AllowCustom = allowCustom;
            _value = Items.Count > 0 ? Items[0] : "";
            Width = logicalW;
            Height = 30;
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
                OpenDropdownMenu();
            }
            base.OnPointerReleased(e);
        }

        private void OpenDropdownMenu()
        {
            if (_pal == null) return;
            if (_popup != null && _popup.IsOpen) { _popup.IsOpen = false; return; }

            var listPanel = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
            double menuW = Math.Max(Bounds.Width, 185);

            foreach (string opt in Items)
            {
                string captured = opt;
                bool isSel = string.Equals(opt, _value, StringComparison.OrdinalIgnoreCase);
                listPanel.Children.Add(MakeMenuItem(isSel ? ("\u25CF  " + opt) : ("    " + opt), isSel, () =>
                {
                    if (_popup != null) _popup.IsOpen = false;
                    if (_value != captured)
                    {
                        _value = captured;
                        InvalidateVisual();
                        SelectedChanged?.Invoke(this, EventArgs.Empty);
                    }
                }));
            }

            if (AllowCustom)
            {
                listPanel.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(6, 3),
                    Background = _pal.BorderBrush
                });
                listPanel.Children.Add(MakeMenuItem("    Custom...", false, async () =>
                {
                    if (_popup != null) _popup.IsOpen = false;
                    Window owner = TopLevel.GetTopLevel(this) as Window;
                    string entered = await ThemedDialog.ShowPromptAsync(owner, _pal, "Custom Value", _value);
                    if (!string.IsNullOrWhiteSpace(entered))
                    {
                        _value = entered.Trim();
                        InvalidateVisual();
                        SelectedChanged?.Invoke(this, EventArgs.Empty);
                    }
                }));
            }

            var scroll = new ScrollViewer
            {
                MaxHeight = 320,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = listPanel
            };

            var border = new Border
            {
                Width = menuW,
                Padding = new Thickness(4),
                CornerRadius = new CornerRadius(6),
                Background = _pal.BgElevatedBrush,
                BorderBrush = _pal.BorderStrongBrush,
                BorderThickness = new Thickness(1),
                Child = scroll
            };

            _popup = new Popup
            {
                PlacementTarget = this,
                Placement = PlacementMode.BottomEdgeAlignedLeft,
                VerticalOffset = 3,
                IsLightDismissEnabled = true,
                Child = border
            };
            LogicalChildren.Add(_popup);
            _popup.Closed += (_, _) => LogicalChildren.Remove(_popup);
            _popup.IsOpen = true;
        }

        private Control MakeMenuItem(string label, bool isSelected, Action onClick)
        {
            var tb = new TextBlock
            {
                Text = label,
                FontSize = 11.8,
                Foreground = isSelected ? _pal.AccentFgBrush : _pal.FgBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var itemBorder = new Border
            {
                Padding = new Thickness(8, 6),
                CornerRadius = new CornerRadius(4),
                Background = isSelected ? _pal.AccentBrush : Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = tb
            };
            itemBorder.PointerEntered += (_, _) =>
            {
                if (!isSelected) itemBorder.Background = _pal.SurfaceHoverBrush;
            };
            itemBorder.PointerExited += (_, _) =>
            {
                itemBorder.Background = isSelected ? _pal.AccentBrush : Brushes.Transparent;
            };
            itemBorder.PointerPressed += (_, ev) =>
            {
                if (ev.GetCurrentPoint(itemBorder).Properties.IsLeftButtonPressed) ev.Handled = true;
            };
            itemBorder.PointerReleased += (_, ev) =>
            {
                if (ev.InitialPressMouseButton == MouseButton.Left && new Rect(0, 0, itemBorder.Bounds.Width, itemBorder.Bounds.Height).Contains(ev.GetPosition(itemBorder)))
                {
                    ev.Handled = true;
                    onClick();
                }
            };
            return itemBorder;
        }

        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 1 || h <= 1) return;
            context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
            if (_pal == null) return;
            var r = new Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1));
            context.DrawRectangle(_hover ? _pal.SurfaceHoverBrush : _pal.SurfaceBrush, new Pen(_hover ? _pal.BorderStrongBrush : _pal.BorderBrush, 1), r, 6);

            var ft = new FormattedText(
                _value,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default),
                11.8,
                _pal.FgBrush)
            {
                MaxTextWidth = Math.Max(10, w - 30),
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };
            context.DrawText(ft, new Point(10, (h - ft.Height) * 0.5));

            double cx = w - 14.0, cy = h * 0.5;
            var pen = new Pen(_hover ? _pal.AccentBrush : _pal.FgMutedBrush, 1.6, lineCap: PenLineCap.Round);
            context.DrawLine(pen, new Point(cx - 4, cy - 2), new Point(cx, cy + 2.5));
            context.DrawLine(pen, new Point(cx, cy + 2.5), new Point(cx + 4, cy - 2));
        }
    }
}
