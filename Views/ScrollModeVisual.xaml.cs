using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KeyRemap.Core;

namespace KeyRemap.Views
{
    /// <summary>
    /// Line-art mouse that glows in brand crimson while Scroll Mode is active,
    /// with a gently turning wheel and chevrons showing scroll direction.
    /// Uses cached GPU glow layers, frozen 30 FPS animations, and automatically pauses all
    /// looping animations when Helix enters background sleep (even if Scroll Mode is toggled
    /// via triple-click while using another app).
    /// </summary>
    public partial class ScrollModeVisual : UserControl
    {
        public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
            nameof(IsActive), typeof(bool), typeof(ScrollModeVisual),
            new PropertyMetadata(false, (d, _) => ((ScrollModeVisual)d).Apply(animate: true)));

        public bool IsActive
        {
            get => (bool)GetValue(IsActiveProperty);
            set => SetValue(IsActiveProperty, value);
        }

        private static readonly CubicEase CubicOut = CreateFrozenCubicEase();
        private static readonly DoubleAnimation WheelLoopAnim = CreateWheelLoopAnim();
        private static readonly DoubleAnimation ChevUpShiftAnim = CreateChevronShiftAnim(8, -8, TimeSpan.Zero);
        private static readonly DoubleAnimation ChevDownShiftAnim = CreateChevronShiftAnim(-8, 8, TimeSpan.FromMilliseconds(800));
        private static readonly DoubleAnimationUsingKeyFrames ChevUpFadeAnim = CreateChevronFadeAnim(TimeSpan.Zero);
        private static readonly DoubleAnimationUsingKeyFrames ChevDownFadeAnim = CreateChevronFadeAnim(TimeSpan.FromMilliseconds(800));

        private readonly TranslateTransform _wheelShift = new();
        private readonly TranslateTransform _upShift = new();
        private readonly TranslateTransform _downShift = new();
        private Window? _hostWindow;
        private bool _loopsRunning;
        private int _version;

        public ScrollModeVisual()
        {
            InitializeComponent();

            WheelHost.RenderTransform = _wheelShift;
            ChevUp.RenderTransform = _upShift;
            ChevDown.RenderTransform = _downShift;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += (_, _) => SyncSleepState();
        }

        private static CubicEase CreateFrozenCubicEase()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ease.Freeze();
            return ease;
        }

        private static DoubleAnimation CreateWheelLoopAnim()
        {
            var sine = new SineEase { EasingMode = EasingMode.EaseInOut };
            sine.Freeze();
            var anim = new DoubleAnimation(-4, 4, TimeSpan.FromMilliseconds(650))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = sine
            };
            Timeline.SetDesiredFrameRate(anim, 24);
            anim.Freeze();
            return anim;
        }

        private static DoubleAnimation CreateChevronShiftAnim(double from, double to, TimeSpan delay)
        {
            var anim = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(1600))
            {
                BeginTime = delay,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = CubicOut
            };
            Timeline.SetDesiredFrameRate(anim, 24);
            anim.Freeze();
            return anim;
        }

        private static DoubleAnimationUsingKeyFrames CreateChevronFadeAnim(TimeSpan delay)
        {
            var fade = new DoubleAnimationUsingKeyFrames
            {
                BeginTime = delay,
                Duration = TimeSpan.FromMilliseconds(1600),
                RepeatBehavior = RepeatBehavior.Forever
            };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromPercent(0.3)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
            Timeline.SetDesiredFrameRate(fade, 24);
            fade.Freeze();
            return fade;
        }

        private bool CanAnimate()
        {
            return IsLoaded && IsVisible && UiSleepController.IsWindowAwake(_hostWindow);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _hostWindow = Window.GetWindow(this);
            if (_hostWindow != null)
                UiSleepController.RegisterWindow(_hostWindow);

            UiSleepController.WindowAwakeChanged += OnWindowAwakeChanged;
            Apply(animate: false);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            UiSleepController.WindowAwakeChanged -= OnWindowAwakeChanged;
            _hostWindow = null;
            StopLoops();
        }

        private void OnWindowAwakeChanged(object? sender, Window window)
        {
            if (ReferenceEquals(window, _hostWindow))
                SyncSleepState();
        }

        private void SyncSleepState()
        {
            if (Glow == null || ActiveLayer == null || WheelRed == null) return;

            if (!CanAnimate())
            {
                _version++;
                StopLoops();
                // Keep static crimson glow state accurate at 0 FPS
                SnapStaticState(IsActive ? 1.0 : 0.0);
                return;
            }

            if (IsActive && !_loopsRunning)
            {
                SnapStaticState(1.0);
                StartLoops();
            }
        }

        private void SnapStaticState(double target)
        {
            Glow.BeginAnimation(OpacityProperty, null);
            ActiveLayer.BeginAnimation(OpacityProperty, null);
            WheelRed.BeginAnimation(OpacityProperty, null);
            Glow.Opacity = target;
            ActiveLayer.Opacity = target;
            WheelRed.Opacity = target;
        }

        private void Apply(bool animate)
        {
            if (Glow == null || ActiveLayer == null || WheelRed == null) return;

            int version = ++_version;
            bool active = IsActive;
            double target = active ? 1 : 0;

            if (!CanAnimate())
            {
                // Window is sleeping/hidden (e.g. user triple-clicked in another app) — zero animation ticks!
                StopLoops();
                SnapStaticState(target);
                return;
            }

            var duration = TimeSpan.FromMilliseconds(animate ? (active ? 380 : 300) : 0);

            UIElement[] layers = { Glow, ActiveLayer, WheelRed };
            for (int i = 0; i < layers.Length; i++)
            {
                var fade = new DoubleAnimation(target, duration)
                {
                    EasingFunction = CubicOut
                };
                Timeline.SetDesiredFrameRate(fade, 30);

                // Stop the looping motion only once the fade-out has finished.
                if (i == 0 && !active)
                {
                    fade.Completed += (_, _) => { if (version == _version) StopLoops(); };
                }

                layers[i].BeginAnimation(OpacityProperty, fade);
            }

            if (active) StartLoops();
            else if (!animate) StopLoops();
        }

        private void StartLoops()
        {
            if (_loopsRunning) return;
            _loopsRunning = true;

            _wheelShift.BeginAnimation(TranslateTransform.YProperty, WheelLoopAnim);
            _upShift.BeginAnimation(TranslateTransform.YProperty, ChevUpShiftAnim);
            ChevUp.BeginAnimation(OpacityProperty, ChevUpFadeAnim);
            _downShift.BeginAnimation(TranslateTransform.YProperty, ChevDownShiftAnim);
            ChevDown.BeginAnimation(OpacityProperty, ChevDownFadeAnim);
        }

        private void StopLoops()
        {
            if (!_loopsRunning) return;
            _loopsRunning = false;

            _wheelShift.BeginAnimation(TranslateTransform.YProperty, null);
            _upShift.BeginAnimation(TranslateTransform.YProperty, null);
            _downShift.BeginAnimation(TranslateTransform.YProperty, null);
            ChevUp.BeginAnimation(OpacityProperty, null);
            ChevDown.BeginAnimation(OpacityProperty, null);
        }
    }
}
