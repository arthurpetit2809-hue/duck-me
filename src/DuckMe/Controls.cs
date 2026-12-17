using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DuckMe
{
    static class Pal
    {
        public static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }
        public static Pen P(string hex, double w) { var p = new Pen(B(hex), w); p.Freeze(); return p; }
        public static readonly Brush Frame = B("#5A5A5A");
        public static readonly Brush BarBg = B("#1B1B1B");
        public static readonly Brush Green = B("#4FD84F");
        public static readonly Brush GreenDark = B("#2F8F2F");
        public static readonly Brush Yellow = B("#C8C62E");
        public static readonly Brush Red = B("#E8453C");
        public static readonly Brush Orange = B("#F0A000");
        public static readonly Brush Marker = B("#C9C9C9");
        public static readonly Brush MarkerDim = B("#5C5C5C");
        public static readonly Brush Shade = B("#553A78C8");
        public static readonly Brush Text = B("#BDBDBD");
        public static readonly Pen ThreshPen = P("#FF3B3B", 2);
        public static readonly Pen ThreshPenDim = P("#663B3B", 2);
        public static readonly Pen TickPen = P("#6A6A6A", 1);
        public static readonly Pen FramePen = P("#5A5A5A", 1);
        public static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    }

    /// <summary>Vumètre stéréo avec seuil réglable (triangle à droite).</summary>
    public class LevelMeter : FrameworkElement
    {
        public const double MinDb = -60, MaxDb = 6;

        public bool HasThreshold { get; set; } = true;
        public bool ThresholdEnabled { get; set; } = true;
        public bool ShadeBelow { get; set; }
        public double DefaultThreshold { get; set; } = -40;
        double _thr = -40;
        public double Threshold { get => _thr; set { _thr = Math.Clamp(value, MinDb, 0); InvalidateVisual(); } }
        public event Action<double> ThresholdChanged;

        double _dl = -90, _dr = -90, _pl = -90, _pr = -90, _plT, _prT;

        public LevelMeter()
        {
            Width = 64;
            Cursor = Cursors.SizeNS;
            Focusable = false;
        }

        static double ToDb(float v) => v <= 0.00001f ? -90 : 20 * Math.Log10(v);

        /// <summary>Met à jour les niveaux (linéaires 0..1). dt en secondes.</summary>
        public void Push(float l, float r, double dt)
        {
            Upd(ref _dl, ref _pl, ref _plT, ToDb(l), dt);
            Upd(ref _dr, ref _pr, ref _prT, ToDb(r), dt);
            InvalidateVisual();
        }

        static void Upd(ref double disp, ref double peak, ref double peakT, double db, double dt)
        {
            disp = db > disp ? db : Math.Max(db, disp - 26 * dt);
            if (db >= peak) { peak = db; peakT = 1.2; }
            else { peakT -= dt; if (peakT <= 0) peak = Math.Max(db, peak - 20 * dt); }
        }

        Rect BarsRect => new Rect(6, 4, 30, Math.Max(10, ActualHeight - 8));
        double Y(double db, Rect r) => r.Bottom - (Math.Clamp(db, MinDb, MaxDb) - MinDb) / (MaxDb - MinDb) * r.Height;

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            var r = BarsRect;
            dc.DrawRectangle(Pal.BarBg, Pal.FramePen, r);
            double bw = (r.Width - 6) / 2;
            DrawBar(dc, new Rect(r.Left + 2, r.Top + 1, bw, r.Height - 2), _dl, _pl);
            DrawBar(dc, new Rect(r.Left + 4 + bw, r.Top + 1, bw, r.Height - 2), _dr, _pr);

            // repères 0 dB et -12 dB
            foreach (var t in new[] { 0.0, -12.0 })
            {
                double y = Y(t, r);
                dc.DrawLine(Pal.TickPen, new Point(r.Left + 2, y), new Point(r.Left + 7, y));
                dc.DrawLine(Pal.TickPen, new Point(r.Right - 7, y), new Point(r.Right - 2, y));
            }

            if (HasThreshold)
            {
                double y = Y(_thr, r);
                if (ShadeBelow && ThresholdEnabled)
                    dc.DrawRectangle(Pal.Shade, null, new Rect(r.Left + 1, y, r.Width - 2, Math.Max(0, r.Bottom - 1 - y)));
                dc.DrawLine(ThresholdEnabled ? Pal.ThreshPen : Pal.ThreshPenDim, new Point(r.Left + 1, y), new Point(r.Right - 1, y));
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(r.Right + 4, y), true, true);
                    c.LineTo(new Point(r.Right + 22, y - 11), true, false);
                    c.LineTo(new Point(r.Right + 22, y + 11), true, false);
                }
                g.Freeze();
                dc.DrawGeometry(ThresholdEnabled ? Pal.Marker : Pal.MarkerDim, null, g);
            }
        }

        void DrawBar(DrawingContext dc, Rect b, double db, double peak)
        {
            if (db > MinDb)
            {
                double top = Y(db, b);
                double yYellow = Y(-12, b), yRed = Y(0, b);
                // vert
                double gTop = Math.Max(top, yYellow);
                dc.DrawRectangle(Pal.Green, null, new Rect(b.Left, gTop, b.Width, b.Bottom - gTop));
                if (top < yYellow)
                {
                    double yTop = Math.Max(top, yRed);
                    dc.DrawRectangle(Pal.Yellow, null, new Rect(b.Left, yTop, b.Width, yYellow - yTop));
                }
                if (top < yRed) dc.DrawRectangle(Pal.Red, null, new Rect(b.Left, top, b.Width, yRed - top));
            }
            if (peak > MinDb)
            {
                double py = Y(peak, b);
                dc.DrawRectangle(peak > 0 ? Pal.Red : Pal.Yellow, null, new Rect(b.Left, py - 1, b.Width, 2));
            }
        }

        // ---------------------------------------------------------------- souris
        bool _drag; double _dragY, _dragStart;

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!HasThreshold) return;
            if (e.ClickCount == 2) { Set(DefaultThreshold); e.Handled = true; return; }
            _drag = true; _dragY = e.GetPosition(this).Y; _dragStart = _thr;
            CaptureMouse(); e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_drag) return;
            double dy = e.GetPosition(this).Y - _dragY;
            var r = BarsRect;
            double dbPerPx = (MaxDb - MinDb) / r.Height;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) dbPerPx *= 0.1;
            // en mode précis on repart du point courant pour éviter les sauts
            Set(Math.Round(_dragStart - dy * dbPerPx, 1));
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { _dragStart = _thr; _dragY = e.GetPosition(this).Y; }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_drag) { _drag = false; ReleaseMouseCapture(); }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (!HasThreshold) return;
            double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.5;
            Set(Math.Round(_thr + Math.Sign(e.Delta) * step, 1));
            e.Handled = true;
        }

        void Set(double v)
        {
            v = Math.Clamp(v, MinDb, 0);
            if (Math.Abs(v - _thr) < 0.0001) return;
            Threshold = v;
            ThresholdChanged?.Invoke(v);
        }
    }

    /// <summary>Vumètre de réduction de gain (orange, du haut vers le bas) avec un curseur de limite max.</summary>
    public class GrMeter : FrameworkElement
    {
        public const double RangeDb = 40;          // curseur tout en bas = pas de limite
        double _gr;
        double _limit = RangeDb;
        public bool Dimmed { get; set; }
        public bool ShowLimit { get; set; } = true;
        public double Limit { get => _limit; set { _limit = Math.Clamp(value, 0.5, RangeDb); InvalidateVisual(); } }
        public bool HasLimit => _limit < RangeDb - 0.01;
        public event Action<double> LimitChanged;

        static readonly Pen LimitPen = Pal.P("#FFD27A", 2);

        public GrMeter() { Width = 54; Cursor = Cursors.SizeNS; }

        public void Push(double gr)
        {
            _gr = gr;
            InvalidateVisual();
        }

        Rect Bar => new Rect(0, 4, 30, Math.Max(10, ActualHeight - 8));

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            var r = Bar;
            dc.DrawRectangle(Pal.BarBg, Pal.FramePen, r);
            double frac = _gr >= Engine.MuteDb - 0.5 ? 1 : Math.Clamp(_gr / RangeDb, 0, 1);
            if (frac > 0.002)
            {
                var b = new Rect(r.Left + 3, r.Top + 1, r.Width - 6, (r.Height - 2) * frac);
                dc.PushOpacity(Dimmed ? 0.35 : 1);
                dc.DrawRectangle(Pal.Orange, null, b);
                dc.Pop();
            }
            foreach (var t in new[] { 10.0, 20.0, 30.0 })
            {
                double y = r.Top + r.Height * t / RangeDb;
                dc.DrawLine(Pal.TickPen, new Point(r.Left + 2, y), new Point(r.Left + 6, y));
                dc.DrawLine(Pal.TickPen, new Point(r.Right - 6, y), new Point(r.Right - 2, y));
            }
            if (!ShowLimit) return;
            double ly = r.Top + r.Height * _limit / RangeDb;
            if (HasLimit) dc.DrawLine(LimitPen, new Point(r.Left + 1, ly), new Point(r.Right - 1, ly));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(r.Right + 4, ly), true, true);
                c.LineTo(new Point(r.Right + 22, ly - 11), true, false);
                c.LineTo(new Point(r.Right + 22, ly + 11), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(HasLimit ? Pal.Marker : Pal.MarkerDim, null, g);
        }

        bool _drag; double _dragY, _dragStart;
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!ShowLimit) return;
            if (e.ClickCount == 2) { Set(RangeDb); e.Handled = true; return; }
            _drag = true; _dragY = e.GetPosition(this).Y; _dragStart = _limit; CaptureMouse(); e.Handled = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_drag) return;
            double dy = e.GetPosition(this).Y - _dragY;
            double dbPerPx = RangeDb / Bar.Height;
            bool fine = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (fine) dbPerPx *= 0.1;
            Set(Math.Round(_dragStart + dy * dbPerPx, 1));
            if (fine) { _dragStart = _limit; _dragY = e.GetPosition(this).Y; }
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (_drag) { _drag = false; ReleaseMouseCapture(); } }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (!ShowLimit) return;
            double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.5;
            Set(Math.Round(_limit - Math.Sign(e.Delta) * step, 1)); e.Handled = true;
        }
        void Set(double v)
        {
            v = Math.Clamp(v, 0.5, RangeDb);
            if (Math.Abs(v - _limit) < 0.0001) return;
            Limit = v; LimitChanged?.Invoke(v);
        }
    }

    /// <summary>Bouton rotatif façon Ableton dans une tuile grise claire.</summary>
    public class Knob : FrameworkElement
    {
        public string Label { get; set; } = "";
        public double Min { get; set; } = 0;
        public double Max { get; set; } = 100;
        public double Default { get; set; } = 50;
        public bool Log { get; set; }
        public Func<double, string> Format { get; set; } = v => v.ToString("0");
        double _v = 50;
        public double Value { get => _v; set { _v = Math.Clamp(value, Min, Max); InvalidateVisual(); } }
        public event Action<double> ValueChanged;

        static readonly Brush Tile = Pal.B("#D2D2D2");
        static readonly Brush TileText = Pal.B("#262626");
        static readonly Pen Track = Pal.P("#9C9C9C", 3);
        static readonly Pen Arc = Pal.P("#24A9E1", 3);
        static readonly Pen Needle = Pal.P("#262626", 2.5);

        public Knob()
        {
            Width = 88; Height = 90;
            Cursor = Cursors.SizeNS;
        }

        double Norm(double v) => Log ? Math.Log(v / Min) / Math.Log(Max / Min) : (v - Min) / (Max - Min);
        double FromNorm(double n) { n = Math.Clamp(n, 0, 1); return Log ? Min * Math.Pow(Max / Min, n) : Min + n * (Max - Min); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Tile, null, new Rect(0, 0, w, h));
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var lab = new FormattedText(Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Pal.Face, 15, TileText, dpi);
            dc.DrawText(lab, new Point((w - lab.Width) / 2, 3));
            var val = new FormattedText(Format(_v), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Pal.Face, 14, TileText, dpi);
            dc.DrawText(val, new Point((w - val.Width) / 2, h - val.Height - 3));

            var c = new Point(w / 2, 47);
            double rad = 17;
            DrawArc(dc, c, rad, 0, 1, Track);
            double n = Norm(_v);
            if (n > 0.001) DrawArc(dc, c, rad, 0, n, Arc);
            double ang = (135 + 270 * n) * Math.PI / 180;
            dc.DrawLine(Needle, c, new Point(c.X + Math.Cos(ang) * (rad + 1), c.Y + Math.Sin(ang) * (rad + 1)));
        }

        static void DrawArc(DrawingContext dc, Point c, double r, double n0, double n1, Pen pen)
        {
            double a0 = (135 + 270 * n0) * Math.PI / 180, a1 = (135 + 270 * n1) * Math.PI / 180;
            var p0 = new Point(c.X + Math.Cos(a0) * r, c.Y + Math.Sin(a0) * r);
            var p1 = new Point(c.X + Math.Cos(a1) * r, c.Y + Math.Sin(a1) * r);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(p0, false, false);
                ctx.ArcTo(p1, new Size(r, r), 0, (n1 - n0) * 270 > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        bool _drag; double _lastY;

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { Set(Default); e.Handled = true; return; }
            _drag = true; _lastY = e.GetPosition(this).Y;
            CaptureMouse(); e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_drag) return;
            double y = e.GetPosition(this).Y;
            double dy = _lastY - y; _lastY = y;
            double px = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 1500 : 180;
            Set(FromNorm(Norm(_v) + dy / px));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_drag) { _drag = false; ReleaseMouseCapture(); }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.002 : 0.02;
            Set(FromNorm(Norm(_v) + Math.Sign(e.Delta) * step));
            e.Handled = true;
        }

        void Set(double v)
        {
            v = Math.Clamp(v, Min, Max);
            if (Math.Abs(v - _v) < 1e-9) return;
            Value = v;
            ValueChanged?.Invoke(v);
        }
    }

    /// <summary>
    /// Petit graphe de forme de courbe sous Attack / Release : il montre le niveau de la musique duckée
    /// pendant la durée réglée. Glisser vers le haut / le bas courbe la ligne (comme Alt+glisser dans Ableton).
    /// </summary>
    public class CurveEditor : FrameworkElement
    {
        public bool IsAttack { get; set; } = true;
        double _bend;
        public double Bend { get => _bend; set { _bend = Math.Clamp(value, -1, 1); InvalidateVisual(); } }
        public event Action<double> BendChanged;

        static readonly Brush Tile = Pal.B("#D2D2D2");
        static readonly Brush Fill = Pal.B("#5524A9E1");
        static readonly Pen Line = Pal.P("#1E7FB0", 2);
        static readonly Pen Grid = Pal.P("#B4B4B4", 1);
        static readonly Brush Handle = Pal.B("#262626");

        public CurveEditor() { Width = 88; Height = 52; Cursor = Cursors.SizeNS; }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Tile, null, new Rect(0, 0, w, h));
            var r = new Rect(8, 7, w - 16, h - 14);
            dc.DrawLine(Grid, new Point(r.Left, r.Top), new Point(r.Right, r.Top));
            dc.DrawLine(Grid, new Point(r.Left, r.Bottom), new Point(r.Right, r.Bottom));

            // niveau : l'attaque descend (haut -> bas), le release remonte (bas -> haut)
            Point P(double x)
            {
                double g = GrRamp.Shape(x, _bend, IsAttack);
                double level = IsAttack ? 1 - g : g;   // 1 = niveau normal, 0 = niveau duck
                return new Point(r.Left + x * r.Width, r.Bottom - level * r.Height);
            }
            var line = new StreamGeometry();
            var area = new StreamGeometry();
            using (var c = line.Open())
            using (var a = area.Open())
            {
                c.BeginFigure(P(0), false, false);
                a.BeginFigure(new Point(r.Left, r.Bottom), true, true);
                a.LineTo(P(0), false, false);
                for (int i = 1; i <= 40; i++) { var p = P(i / 40.0); c.LineTo(p, true, true); a.LineTo(p, false, false); }
                a.LineTo(new Point(r.Right, r.Bottom), false, false);
            }
            line.Freeze(); area.Freeze();
            dc.DrawGeometry(Fill, null, area);
            dc.DrawGeometry(null, Line, line);
            dc.DrawEllipse(Handle, null, P(0.5), 3.5, 3.5);
        }

        bool _drag; double _lastY;
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { Set(0); e.Handled = true; return; }
            _drag = true; _lastY = e.GetPosition(this).Y; CaptureMouse(); e.Handled = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_drag) return;
            double y = e.GetPosition(this).Y, dy = _lastY - y; _lastY = y;
            double px = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 600 : 70;
            Set(_bend + dy / px);
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (_drag) { _drag = false; ReleaseMouseCapture(); } }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.01 : 0.05;
            Set(_bend + Math.Sign(e.Delta) * step); e.Handled = true;
        }
        void Set(double v)
        {
            v = Math.Round(Math.Clamp(v, -1, 1), 3);
            if (Math.Abs(v) < 0.02) v = 0;   // aimante la ligne droite
            if (Math.Abs(v - _bend) < 1e-9) return;
            Bend = v; BendChanged?.Invoke(v);
        }
    }
}
