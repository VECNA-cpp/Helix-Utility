using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using KeyRemap.Core;

namespace KeyRemap.Views
{
    /// <summary>
    /// Frame-rate independent critically-damped smooth scrolling for WPF ScrollViewers
    /// (including WPF-UI's DynamicScrollViewer). Automatically detaches from
    /// CompositionTarget.Rendering when settled or hidden so idle CPU stays at 0%.
    /// </summary>
    public static class SmoothScroll
    {
        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(SmoothScroll),
            new PropertyMetadata(true));

        public static bool GetIsEnabled(DependencyObject obj) => (bool)obj.GetValue(IsEnabledProperty);
        public static void SetIsEnabled(DependencyObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

        private static readonly ConditionalWeakTable<ScrollViewer, SmoothScrollAnimator> Animators = new();
        private static bool _registered;

        public static void Register()
        {
            if (_registered) return;
            _registered = true;

            EventManager.RegisterClassHandler(
                typeof(ScrollViewer),
                UIElement.PreviewMouseWheelEvent,
                new MouseWheelEventHandler(OnPreviewMouseWheel),
                handledEventsToo: false);
        }

        private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled || e.Delta == 0) return;
            if (sender is not ScrollViewer sv) return;
            if (!GetIsEnabled(sv) || sv.CanContentScroll) return;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            if (sv.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled) return;
            if (sv.ScrollableHeight <= 0.5) return;

            if (ShouldDeferToInnerScroll(e.OriginalSource as DependencyObject, sv, e.Delta))
                return;

            var animator = Animators.GetValue(sv, static viewer => new SmoothScrollAnimator(viewer));
            animator.AddWheelDelta(e.Delta);
            e.Handled = true;
        }

        private static bool ShouldDeferToInnerScroll(DependencyObject? source, ScrollViewer current, int delta)
        {
            var node = source;
            while (node != null && !ReferenceEquals(node, current))
            {
                if (node is Popup)
                    return true;

                if (node is ScrollViewer inner &&
                    inner.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled &&
                    inner.ScrollableHeight > 0.5)
                {
                    // Let logical/virtualized scroll viewers (e.g. ComboBox dropdowns) handle natively.
                    if (inner.CanContentScroll)
                        return true;

                    bool canScrollDown = delta < 0 && inner.VerticalOffset < inner.ScrollableHeight - 0.5;
                    bool canScrollUp = delta > 0 && inner.VerticalOffset > 0.5;
                    if (canScrollDown || canScrollUp)
                        return true;
                }

                node = GetParent(node);
            }

            return false;
        }

        private static DependencyObject? GetParent(DependencyObject node)
        {
            if (node is Visual || node is Visual3D)
            {
                var visualParent = VisualTreeHelper.GetParent(node);
                if (visualParent != null)
                    return visualParent;
            }

            return LogicalTreeHelper.GetParent(node);
        }

        private sealed class SmoothScrollAnimator
        {
            // Critically damped spring angular frequency (rad/s): crisp ~280 ms settle, zero overshoot.
            private const double Omega = 24.0;
            private const double PixelsPerLine = 32.0;
            private const double StopDistanceEpsilon = 0.25;
            private const double StopVelocityEpsilon = 4.0;

            private readonly ScrollViewer _sv;
            private bool _isAnimating;
            private double _currentOffset;
            private double _targetOffset;
            private double _velocity;
            private double _lastAppliedOffset;
            private double _appliedMin;
            private double _appliedMax;
            private long _lastTicks;
            private TimeSpan _lastRenderingTime = TimeSpan.MinValue;

            public SmoothScrollAnimator(ScrollViewer sv)
            {
                _sv = sv;
                _sv.ScrollChanged += OnScrollChanged;
                _sv.Unloaded += (_, _) => Stop();
                _sv.IsVisibleChanged += (_, _) => { if (!_sv.IsVisible) Stop(); };
                _sv.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => Stop()), true);
                _sv.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler(OnPreviewMouseDown), true);
                _sv.PreviewKeyDown += OnPreviewKeyDown;
            }

            public void AddWheelDelta(int delta)
            {
                double maxOffset = _sv.ScrollableHeight;
                if (maxOffset <= 0.5)
                {
                    Stop();
                    return;
                }

                double step = ComputeScrollStep(delta);

                if (!_isAnimating)
                {
                    _currentOffset = _sv.VerticalOffset;
                    _targetOffset = _currentOffset;
                    _velocity = 0.0;
                    _lastAppliedOffset = _currentOffset;
                    _appliedMin = _currentOffset;
                    _appliedMax = _currentOffset;
                }
                else
                {
                    // Instant crisp reversal when scrolling opposite to current motion.
                    double remaining = _targetOffset - _currentOffset;
                    if ((step > 0 && remaining < 0) || (step < 0 && remaining > 0))
                    {
                        _targetOffset = _currentOffset;
                        _velocity = 0.0;
                    }
                }

                double nextTarget = Math.Clamp(_targetOffset + step, 0.0, maxOffset);
                _targetOffset = nextTarget;

                // Ensure critical damping non-overshoot invariant: |v| <= Omega * |target - current|
                double maxSafeVelocity = Omega * Math.Abs(_targetOffset - _currentOffset);
                if (Math.Abs(_velocity) > maxSafeVelocity)
                    _velocity = Math.Sign(_velocity) * maxSafeVelocity;

                if (Math.Abs(_targetOffset - _currentOffset) < StopDistanceEpsilon &&
                    Math.Abs(_velocity) < StopVelocityEpsilon)
                {
                    Stop();
                    return;
                }

                Start();
            }

            private double ComputeScrollStep(int delta)
            {
                int wheelLines = SystemParameters.WheelScrollLines;
                double notches = -delta / 120.0; // Positive = scroll down, Negative = scroll up

                if (wheelLines < 0)
                {
                    // Windows "One screen at a time" setting
                    double pageStep = Math.Max(_sv.ViewportHeight * 0.85, PixelsPerLine * 3.0);
                    return notches * pageStep;
                }

                return notches * Math.Max(wheelLines, 1) * PixelsPerLine;
            }

            private void Start()
            {
                if (_isAnimating) return;
                _isAnimating = true;
                _lastTicks = Stopwatch.GetTimestamp();
                _lastRenderingTime = TimeSpan.MinValue;
                CompositionTarget.Rendering += OnRendering;
            }

            private void Stop()
            {
                if (!_isAnimating) return;
                _isAnimating = false;
                _velocity = 0.0;
                CompositionTarget.Rendering -= OnRendering;
            }

            private void OnRendering(object? sender, EventArgs e)
            {
                if (!_isAnimating || !_sv.IsLoaded || !_sv.IsVisible || !UiSleepController.IsAppAwake)
                {
                    Stop();
                    return;
                }

                if (e is RenderingEventArgs rea)
                {
                    if (rea.RenderingTime == _lastRenderingTime)
                        return;
                    _lastRenderingTime = rea.RenderingTime;
                }

                long now = Stopwatch.GetTimestamp();
                double dt = (now - _lastTicks) / (double)Stopwatch.Frequency;
                _lastTicks = now;

                if (dt <= 0.0) return;
                // Analytical critically-damped integration is unconditionally stable;
                // cap only extreme stalls so frame hitches stay real-time instead of slow-motion.
                if (dt > 0.25) dt = 0.25;

                double maxOffset = _sv.ScrollableHeight;
                if (_targetOffset > maxOffset)
                    _targetOffset = maxOffset;

                // Exact analytical critically-damped spring integration (frame-rate independent)
                double displacement = _currentOffset - _targetOffset;
                double exp = Math.Exp(-Omega * dt);
                double c2 = _velocity + Omega * displacement;

                double nextDisplacement = (displacement + c2 * dt) * exp;
                double nextVelocity = (_velocity - Omega * c2 * dt) * exp;
                double nextOffset = _targetOffset + nextDisplacement;

                bool hitBoundary = false;
                if (nextOffset <= 0.0)
                {
                    nextOffset = 0.0;
                    hitBoundary = true;
                }
                else if (nextOffset >= maxOffset)
                {
                    nextOffset = maxOffset;
                    hitBoundary = true;
                }

                if (hitBoundary ||
                    (Math.Abs(_targetOffset - nextOffset) < StopDistanceEpsilon &&
                     Math.Abs(nextVelocity) < StopVelocityEpsilon))
                {
                    double finalOffset = hitBoundary ? nextOffset : _targetOffset;
                    _currentOffset = finalOffset;
                    _velocity = 0.0;
                    ApplyOffset(finalOffset);
                    Stop();
                    return;
                }

                _currentOffset = nextOffset;
                _velocity = nextVelocity;
                ApplyOffset(nextOffset);
            }

            private void ApplyOffset(double offset)
            {
                _lastAppliedOffset = offset;
                if (offset < _appliedMin) _appliedMin = offset;
                if (offset > _appliedMax) _appliedMax = offset;
                _sv.ScrollToVerticalOffset(offset);
            }

            private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
            {
                if (!_isAnimating) return;

                if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
                {
                    double maxOffset = _sv.ScrollableHeight;
                    if (_targetOffset > maxOffset)
                        _targetOffset = maxOffset;
                    if (_currentOffset > maxOffset)
                    {
                        _currentOffset = maxOffset;
                        _velocity = 0.0;
                    }
                }

                if (e.VerticalChange != 0)
                {
                    if (e.VerticalOffset < _appliedMin - 2.0 || e.VerticalOffset > _appliedMax + 2.0)
                    {
                        // External programmatic scroll (e.g. navigation reset)
                        Stop();
                    }
                    else
                    {
                        _appliedMin = Math.Min(e.VerticalOffset, _lastAppliedOffset);
                        _appliedMax = Math.Max(e.VerticalOffset, _lastAppliedOffset);
                    }
                }
            }

            private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
            {
                if (!_isAnimating) return;
                if (IsInsideOwnScrollBar(e.OriginalSource as DependencyObject, _sv))
                    Stop();
            }

            private static bool IsInsideOwnScrollBar(DependencyObject? source, ScrollViewer owner)
            {
                var node = source;
                while (node != null && !ReferenceEquals(node, owner))
                {
                    if (node is ScrollBar)
                        return true;
                    if (node is ScrollViewer)
                        return false;
                    node = GetParent(node);
                }
                return false;
            }

            private void OnPreviewKeyDown(object sender, KeyEventArgs e)
            {
                if (!_isAnimating) return;
                if (e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End)
                    Stop();
            }
        }
    }
}
