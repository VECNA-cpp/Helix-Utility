using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using KeyRemap.Core;

namespace KeyRemap.Views
{
    /// <summary>
    /// Precision 3D orthographic double-helix visualization rendered in native WPF vector graphics.
    /// Strand A represents the Keyboard hook; Strand B represents the Mouse hook.
    /// Uses batched StreamGeometry polylines, a cached static axis layer, adaptive 20-30 FPS
    /// DispatcherTimer pacing (avoiding 60-240 Hz CompositionTarget.Rendering wakeups), and
    /// automatic UI sleep whenever the host window is unfocused, minimized, or hidden.
    /// </summary>
    public sealed class HelixArt : FrameworkElement
    {
        public static readonly DependencyProperty KeyboardActiveProperty = DependencyProperty.Register(
            nameof(KeyboardActive), typeof(bool), typeof(HelixArt),
            new FrameworkPropertyMetadata(false, OnModuleStateChanged));

        public static readonly DependencyProperty MouseActiveProperty = DependencyProperty.Register(
            nameof(MouseActive), typeof(bool), typeof(HelixArt),
            new FrameworkPropertyMetadata(false, OnModuleStateChanged));

        public bool KeyboardActive
        {
            get => (bool)GetValue(KeyboardActiveProperty);
            set => SetValue(KeyboardActiveProperty, value);
        }

        public bool MouseActive
        {
            get => (bool)GetValue(MouseActiveProperty);
            set => SetValue(MouseActiveProperty, value);
        }

        private const int ZLevels = 8;
        private const int FadeLevels = 6;
        private const int TintSteps = 20;
        private const double StrandStep = 6.0;
        private const double RungStep = 18.0;

        private static readonly TimeSpan IdleFrameInterval = TimeSpan.FromMilliseconds(55);   // ~18 FPS (0.36 px/frame at 0.28 rad/s — sub-pixel smooth)
        private static readonly TimeSpan ActiveFrameInterval = TimeSpan.FromMilliseconds(42); // ~24 FPS when active or transitioning

        private static readonly Color Crimson = Color.FromRgb(0xF0, 0x38, 0x4F);
        private static readonly Color CrimsonCrest = Color.FromRgb(0xFF, 0x9E, 0xAA);
        private static readonly Color NeutralBase = Color.FromRgb(0x9E, 0xA4, 0xB0);
        private static readonly Color NeutralCrest = Color.FromRgb(0xE2, 0xE6, 0xEE);

        private readonly Dictionary<int, Pen> _pens = new();
        private readonly Dictionary<int, Brush> _brushes = new();
        private readonly DispatcherTimer _timer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private Window? _hostWindow;
        private long _lastTicks;
        private double _phase = 0.65;
        private double _tintA;
        private double _tintB;
        private double _speed = 0.28;

        // Cached static coordinate axis + calibration ticks (rebuilt only on size change)
        private DrawingGroup? _axisDrawing;
        private double _axisW;
        private double _axisH;

        // Reusable sample buffers — zero per-frame array allocations
        private double[] _xs = Array.Empty<double>();
        private double[] _yA = Array.Empty<double>();
        private double[] _yB = Array.Empty<double>();
        private double[] _zA = Array.Empty<double>();
        private byte[] _fade = Array.Empty<byte>();
        private byte[] _zlA = Array.Empty<byte>();
        private byte[] _zlB = Array.Empty<byte>();

        // Reusable rung sample buffers (computed once per frame instead of 3x)
        private double[] _rX = Array.Empty<double>();
        private double[] _rYA = Array.Empty<double>();
        private double[] _rYB = Array.Empty<double>();
        private double[] _rZA = Array.Empty<double>();
        private byte[] _rFl = Array.Empty<byte>();

        public HelixArt()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;

            _timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = IdleFrameInterval
            };
            _timer.Tick += OnTick;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += (_, _) => UpdateRunState();
        }

        private static void OnModuleStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var art = (HelixArt)d;
            if (!art.ShouldAnimate())
            {
                // Keep frozen resting visual accurate while sleeping at 0 FPS
                art._tintA = art.KeyboardActive ? 1.0 : 0.0;
                art._tintB = art.MouseActive ? 1.0 : 0.0;
                art._speed = 0.28 + ((art.KeyboardActive ? 1.0 : 0.0) + (art.MouseActive ? 1.0 : 0.0)) * 0.22;
                art.InvalidateVisual();
                return;
            }

            art.UpdateTimerInterval();
            art.InvalidateVisual();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _hostWindow = Window.GetWindow(this);
            if (_hostWindow != null)
                UiSleepController.RegisterWindow(_hostWindow);

            UiSleepController.WindowAwakeChanged += OnWindowAwakeChanged;

            if (!ShouldAnimate())
            {
                _tintA = KeyboardActive ? 1.0 : 0.0;
                _tintB = MouseActive ? 1.0 : 0.0;
                _speed = 0.28 + ((KeyboardActive ? 1.0 : 0.0) + (MouseActive ? 1.0 : 0.0)) * 0.22;
            }

            UpdateRunState();
            InvalidateVisual();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            UiSleepController.WindowAwakeChanged -= OnWindowAwakeChanged;
            _hostWindow = null;
            StopTimer();
        }

        private void OnWindowAwakeChanged(object? sender, Window window)
        {
            if (ReferenceEquals(window, _hostWindow))
                UpdateRunState();
        }

        private bool ShouldAnimate()
        {
            return IsLoaded && IsVisible && UiSleepController.IsWindowAwake(_hostWindow);
        }

        private void UpdateRunState()
        {
            if (ShouldAnimate())
            {
                UpdateTimerInterval();
                if (!_timer.IsEnabled)
                {
                    _lastTicks = _clock.ElapsedTicks;
                    _timer.Start();
                }
            }
            else
            {
                StopTimer();
            }
        }

        private void StopTimer()
        {
            if (_timer.IsEnabled)
                _timer.Stop();
        }

        private void UpdateTimerInterval()
        {
            double targetA = KeyboardActive ? 1.0 : 0.0;
            double targetB = MouseActive ? 1.0 : 0.0;
            bool needsFastCadence =
                KeyboardActive ||
                MouseActive ||
                Math.Abs(_tintA - targetA) > 0.001 ||
                Math.Abs(_tintB - targetB) > 0.001;

            var desired = needsFastCadence ? ActiveFrameInterval : IdleFrameInterval;
            if (_timer.Interval != desired)
                _timer.Interval = desired;
        }

        private void OnTick(object? sender, EventArgs e)
        {
            if (!ShouldAnimate())
            {
                StopTimer();
                return;
            }

            long now = _clock.ElapsedTicks;
            double dt = (now - _lastTicks) / (double)Stopwatch.Frequency;
            _lastTicks = now;
            if (dt <= 0.0) return;
            if (dt > 0.1) dt = 0.1;

            double targetA = KeyboardActive ? 1.0 : 0.0;
            double targetB = MouseActive ? 1.0 : 0.0;
            _tintA = Approach(_tintA, targetA, dt / 0.55);
            _tintB = Approach(_tintB, targetB, dt / 0.55);

            double activeCount = (KeyboardActive ? 1.0 : 0.0) + (MouseActive ? 1.0 : 0.0);
            double targetSpeed = 0.28 + activeCount * 0.22;
            _speed = Approach(_speed, targetSpeed, dt * 0.8);

            _phase = (_phase + dt * _speed) % (Math.PI * 2.0);
            UpdateTimerInterval();
            InvalidateVisual();
        }

        private static double Approach(double value, double target, double step)
        {
            if (value < target) return Math.Min(target, value + step);
            if (value > target) return Math.Max(target, value - step);
            return value;
        }

        private static double Smooth(double a, double b, double x)
        {
            double t = Math.Clamp((x - a) / (b - a), 0.0, 1.0);
            return t * t * (3.0 - 2.0 * t);
        }

        private static Color Lerp(Color a, Color b, double t) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t));

        private Pen GetPen(int key, Color color, double alpha, double thickness, bool roundCaps)
        {
            if (_pens.TryGetValue(key, out var pen)) return pen;
            var brush = new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(alpha, 0.0, 1.0) * 255.0), color.R, color.G, color.B));
            brush.Freeze();
            var cap = roundCaps ? PenLineCap.Round : PenLineCap.Flat;
            pen = new Pen(brush, thickness)
            {
                StartLineCap = cap,
                EndLineCap = cap,
                LineJoin = roundCaps ? PenLineJoin.Round : PenLineJoin.Miter
            };
            pen.Freeze();
            _pens[key] = pen;
            return pen;
        }

        private Brush GetBrush(int key, Color color, double alpha)
        {
            if (_brushes.TryGetValue(key, out var brush)) return brush;
            var b = new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(alpha, 0.0, 1.0) * 255.0), color.R, color.G, color.B));
            b.Freeze();
            _brushes[key] = b;
            return b;
        }

        private void EnsureSampleBuffers(int n, int maxRungs)
        {
            if (_xs.Length < n)
            {
                _xs = new double[n];
                _yA = new double[n];
                _yB = new double[n];
                _zA = new double[n];
                _fade = new byte[n];
                _zlA = new byte[n];
                _zlB = new byte[n];
            }
            if (_rX.Length < maxRungs)
            {
                _rX = new double[maxRungs];
                _rYA = new double[maxRungs];
                _rYB = new double[maxRungs];
                _rZA = new double[maxRungs];
                _rFl = new byte[maxRungs];
            }
        }

        private DrawingGroup GetAxisDrawing(double w, double h, double cy)
        {
            if (_axisDrawing != null && Math.Abs(_axisW - w) < 0.5 && Math.Abs(_axisH - h) < 0.5)
                return _axisDrawing;

            var group = new DrawingGroup();
            using (var gdc = group.Open())
            {
                var axisPen = GetPen(900001, NeutralBase, 0.09, 1.0, roundCaps: false);
                gdc.DrawLine(axisPen, new Point(w * 0.06, cy), new Point(w * 0.94, cy));

                var tickPen = GetPen(900002, NeutralBase, 0.12, 1.0, roundCaps: false);
                var ticks = new StreamGeometry();
                using (var ctx = ticks.Open())
                {
                    for (double xt = 24; xt < w - 24; xt += 20)
                    {
                        ctx.BeginFigure(new Point(xt, cy - 2.5), isFilled: false, isClosed: false);
                        ctx.LineTo(new Point(xt, cy + 2.5), isStroked: true, isSmoothJoin: false);
                    }
                }
                ticks.Freeze();
                gdc.DrawGeometry(null, tickPen, ticks);
            }
            group.Freeze();

            _axisDrawing = group;
            _axisW = w;
            _axisH = h;
            return group;
        }

        private static Color StrandColor(double tint, double zf)
        {
            var baseCol = Lerp(NeutralBase, Crimson, tint);
            if (zf <= 0.65) return baseCol;
            var crestCol = Lerp(NeutralCrest, CrimsonCrest, tint);
            double crestMix = (zf - 0.65) / 0.35;
            return Lerp(baseCol, crestCol, crestMix * 0.65);
        }

        private void DrawStrandHalf(
            DrawingContext dc,
            int strand,
            bool front,
            int n,
            double[] ys,
            byte[] zLevels,
            double tint,
            int tq)
        {
            int i = 1;
            while (i < n)
            {
                double zm = (strand == 0 ? (_zA[i] + _zA[i - 1]) : -(_zA[i] + _zA[i - 1])) * 0.5;
                bool isFront = zm >= 0.0;
                byte fl = _fade[i];

                if (isFront != front || fl == 0)
                {
                    i++;
                    continue;
                }

                byte zl = zLevels[i];
                int start = i - 1;
                int end = i;

                // Merge consecutive segments sharing the exact same (ZLevel, FadeLevel) into one polyline
                while (end + 1 < n)
                {
                    int next = end + 1;
                    double nzm = (strand == 0 ? (_zA[next] + _zA[end]) : -(_zA[next] + _zA[end])) * 0.5;
                    if ((nzm >= 0.0) != front || _fade[next] != fl || zLevels[next] != zl)
                        break;
                    end = next;
                }

                double zf = zl / (double)(ZLevels - 1);
                double fadeF = fl / (double)(FadeLevels - 1);
                double alpha = (0.18 + 0.68 * zf) * (0.3 + 0.7 * fadeF) * (1.0 + 0.28 * tint);
                int key = ((strand * 16 + zl) * 16 + fl) * 32 + tq;
                var pen = GetPen(key, StrandColor(tint, zf), alpha, 1.05 + zf * 1.45 + 0.25 * tint, roundCaps: true);

                if (end == start + 1)
                {
                    dc.DrawLine(pen, new Point(_xs[start], ys[start]), new Point(_xs[end], ys[end]));
                }
                else
                {
                    var geom = new StreamGeometry();
                    using (var ctx = geom.Open())
                    {
                        ctx.BeginFigure(new Point(_xs[start], ys[start]), isFilled: false, isClosed: false);
                        for (int p = start + 1; p <= end; p++)
                        {
                            ctx.LineTo(new Point(_xs[p], ys[p]), isStroked: true, isSmoothJoin: true);
                        }
                    }
                    geom.Freeze();
                    dc.DrawGeometry(null, pen, geom);
                }

                i = end + 1;
            }
        }

        private void DrawStrandBloom(DrawingContext dc, int strand, int n, double[] ys, double tint, int tq)
        {
            if (tint < 0.03) return;

            var geom = new StreamGeometry();
            bool hasSegments = false;

            using (var ctx = geom.Open())
            {
                bool inFigure = false;
                for (int i = 1; i < n; i++)
                {
                    double zm = (strand == 0 ? (_zA[i] + _zA[i - 1]) : -(_zA[i] + _zA[i - 1])) * 0.5;
                    if (zm >= 0.05 && _fade[i] > 0)
                    {
                        if (!inFigure)
                        {
                            ctx.BeginFigure(new Point(_xs[i - 1], ys[i - 1]), isFilled: false, isClosed: false);
                            inFigure = true;
                            hasSegments = true;
                        }
                        ctx.LineTo(new Point(_xs[i], ys[i]), isStroked: true, isSmoothJoin: true);
                    }
                    else
                    {
                        inFigure = false;
                    }
                }
            }

            if (!hasSegments) return;
            geom.Freeze();

            int key = 100000 + strand * 64 + tq;
            var pen = GetPen(key, Crimson, 0.14 * tint, 10.2, roundCaps: true);
            dc.DrawGeometry(null, pen, geom);
        }

        private static void AddCircle(StreamGeometryContext ctx, double cx, double cy, double r)
        {
            var size = new Size(r, r);
            ctx.BeginFigure(new Point(cx - r, cy), isFilled: true, isClosed: true);
            ctx.ArcTo(new Point(cx + r, cy), size, 0.0, false, SweepDirection.Clockwise, isStroked: false, isSmoothJoin: false);
            ctx.ArcTo(new Point(cx - r, cy), size, 0.0, false, SweepDirection.Clockwise, isStroked: false, isSmoothJoin: false);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 40 || h < 40) return;

            double cy = h * 0.46;
            double amp = Math.Min(h * 0.30, 42.0);
            double k = 2.0 * Math.PI / 148.0;
            int n = (int)(w / StrandStep) + 1;
            int maxRungs = (int)(w / RungStep) + 1;
            EnsureSampleBuffers(n, maxRungs);

            int tqA = (int)Math.Round(_tintA * TintSteps);
            int tqB = (int)Math.Round(_tintB * TintSteps);
            double avgTint = (_tintA + _tintB) * 0.5;
            int tqAvg = (int)Math.Round(avgTint * TintSteps);

            // Sample both opposing strands in one pass (SinCos once per X)
            for (int i = 0; i < n; i++)
            {
                double x = i * StrandStep;
                double ang = k * x - _phase;
                var (sinA, cosA) = Math.SinCos(ang);

                _xs[i] = x;
                _yA[i] = cy + amp * sinA;
                _yB[i] = cy - amp * sinA;
                _zA[i] = cosA;

                if (i > 0)
                {
                    double mx = (x + _xs[i - 1]) * 0.5 / w;
                    double fade = Smooth(0.03, 0.16, mx) * (1.0 - Smooth(0.84, 0.97, mx));
                    _fade[i] = fade > 0.03 ? (byte)Math.Clamp((int)(fade * (FadeLevels - 1) + 0.5), 1, FadeLevels - 1) : (byte)0;

                    double zmA = (cosA + _zA[i - 1]) * 0.5;
                    _zlA[i] = (byte)Math.Clamp((int)((zmA + 1.0) * 0.5 * ZLevels), 0, ZLevels - 1);
                    _zlB[i] = (byte)Math.Clamp((int)((-zmA + 1.0) * 0.5 * ZLevels), 0, ZLevels - 1);
                }
            }

            // Sample all visible rungs once per frame (reused across back/center/front passes)
            int rungCount = 0;
            for (double xr = RungStep; xr < w - RungStep; xr += RungStep)
            {
                double u = xr / w;
                double fade = Smooth(0.04, 0.17, u) * (1.0 - Smooth(0.83, 0.96, u));
                if (fade <= 0.03) continue;

                double ang = k * xr - _phase;
                var (sinA, zA) = Math.SinCos(ang);
                _rX[rungCount] = xr;
                _rYA[rungCount] = cy + amp * sinA;
                _rYB[rungCount] = cy - amp * sinA;
                _rZA[rungCount] = zA;
                _rFl[rungCount] = (byte)Math.Clamp((int)(fade * (FadeLevels - 1) + 0.5), 1, FadeLevels - 1);
                rungCount++;
            }

            // ---- Layer 0: Cached static precision coordinate axis + calibration ticks ----
            dc.DrawDrawing(GetAxisDrawing(w, h, cy));

            // ---- Layer 1: Back strands (Z < 0) ----
            DrawStrandHalf(dc, 0, front: false, n, _yA, _zlA, _tintA, tqA);
            DrawStrandHalf(dc, 1, front: false, n, _yB, _zlB, _tintB, tqB);

            // ---- Layer 2: Back outer nodes, back half-rungs, axis midpoint dots, front half-rungs ----
            StreamGeometry? fullFadeMidDots = null;
            StreamGeometryContext? midCtx = null;

            for (int r = 0; r < rungCount; r++)
            {
                double xr = _rX[r];
                double yA = _rYA[r];
                double yB = _rYB[r];
                double zA = _rZA[r];
                byte fl = _rFl[r];
                double fadeF = fl / (double)(FadeLevels - 1);

                // Back outer node (whichever strand has Z < 0)
                if (zA < 0.0)
                    DrawOuterNode(dc, 0, xr, yA, zA, fl, fadeF, _tintA, tqA);
                else
                    DrawOuterNode(dc, 1, xr, yB, -zA, fl, fadeF, _tintB, tqB);

                if (Math.Abs(yA - yB) > 4.0)
                {
                    if (zA < 0.0)
                        DrawHalfRung(dc, 0, xr, yA, cy, zA, fl, fadeF, _tintA, tqA);
                    else
                        DrawHalfRung(dc, 1, xr, yB, cy, -zA, fl, fadeF, _tintB, tqB);

                    if (fl == FadeLevels - 1)
                    {
                        if (fullFadeMidDots == null)
                        {
                            fullFadeMidDots = new StreamGeometry();
                            midCtx = fullFadeMidDots.Open();
                        }
                        AddCircle(midCtx!, xr, cy, 1.15);
                    }
                    else
                    {
                        int key = 400000 + fl * 32 + tqAvg;
                        var cMid = Lerp(NeutralBase, Crimson, avgTint * 0.7);
                        var bMid = GetBrush(key, cMid, (0.20 + 0.18 * avgTint) * fadeF);
                        dc.DrawEllipse(bMid, null, new Point(xr, cy), 1.15, 1.15);
                    }
                }
            }

            if (fullFadeMidDots != null && midCtx != null)
            {
                midCtx.Close();
                fullFadeMidDots.Freeze();
                int key = 400000 + (FadeLevels - 1) * 32 + tqAvg;
                var cMid = Lerp(NeutralBase, Crimson, avgTint * 0.7);
                var bMid = GetBrush(key, cMid, 0.20 + 0.18 * avgTint);
                dc.DrawGeometry(bMid, null, fullFadeMidDots);
            }

            // Pass 2b: front half-rungs
            for (int r = 0; r < rungCount; r++)
            {
                double yA = _rYA[r];
                double yB = _rYB[r];
                if (Math.Abs(yA - yB) <= 4.0) continue;

                double xr = _rX[r];
                double zA = _rZA[r];
                byte fl = _rFl[r];
                double fadeF = fl / (double)(FadeLevels - 1);

                if (zA >= 0.0)
                    DrawHalfRung(dc, 0, xr, yA, cy, zA, fl, fadeF, _tintA, tqA);
                else
                    DrawHalfRung(dc, 1, xr, yB, cy, -zA, fl, fadeF, _tintB, tqB);
            }

            // ---- Layer 3: Atmospheric bloom + Front strands (Z >= 0) + Front outer nodes ----
            if (_tintA >= 0.03)
                DrawStrandBloom(dc, 0, n, _yA, _tintA, tqA);
            if (_tintB >= 0.03)
                DrawStrandBloom(dc, 1, n, _yB, _tintB, tqB);

            DrawStrandHalf(dc, 0, front: true, n, _yA, _zlA, _tintA, tqA);
            DrawStrandHalf(dc, 1, front: true, n, _yB, _zlB, _tintB, tqB);

            for (int r = 0; r < rungCount; r++)
            {
                double xr = _rX[r];
                double zA = _rZA[r];
                byte fl = _rFl[r];
                double fadeF = fl / (double)(FadeLevels - 1);

                if (zA >= 0.0)
                    DrawOuterNode(dc, 0, xr, _rYA[r], zA, fl, fadeF, _tintA, tqA);
                else
                    DrawOuterNode(dc, 1, xr, _rYB[r], -zA, fl, fadeF, _tintB, tqB);
            }
        }

        private void DrawHalfRung(
            DrawingContext dc,
            int strand,
            double xr,
            double yEnd,
            double midY,
            double z,
            byte fl,
            double fadeF,
            double tint,
            int tq)
        {
            byte zl = (byte)Math.Clamp((int)((z + 1.0) * 0.5 * ZLevels), 0, ZLevels - 1);
            double zf = zl / (double)(ZLevels - 1);
            int key = 200000 + ((strand * 16 + zl) * 16 + fl) * 32 + tq;
            double rungAlpha = (0.11 + 0.16 * zf + 0.14 * tint) * (0.35 + 0.65 * fadeF);
            var pen = GetPen(key, StrandColor(tint, zf), rungAlpha, 1.0 + 0.25 * zf, roundCaps: false);
            dc.DrawLine(pen, new Point(xr, yEnd), new Point(xr, midY));
        }

        private void DrawOuterNode(
            DrawingContext dc,
            int strand,
            double xr,
            double y,
            double z,
            byte fl,
            double fadeF,
            double tint,
            int tq)
        {
            byte zl = (byte)Math.Clamp((int)((z + 1.0) * 0.5 * ZLevels), 0, ZLevels - 1);
            double zf = zl / (double)(ZLevels - 1);
            double alpha = (0.18 + 0.68 * zf) * (0.3 + 0.7 * fadeF) * (1.0 + 0.28 * tint);
            int key = 300000 + ((strand * 16 + zl) * 16 + fl) * 32 + tq;
            var brush = GetBrush(key, StrandColor(tint, zf), Math.Min(1.0, alpha * 1.25));
            double r = 1.25 + zf * 1.25;
            dc.DrawEllipse(brush, null, new Point(xr, y), r, r);
        }
    }
}
