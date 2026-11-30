using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using KeyRemap.Core;
using KeyRemap.ViewModels;

namespace KeyRemap.Views
{
    /// <summary>
    /// Ghost keyboard with two keycaps showing one of the user's real remaps.
    /// While active and focused, loops through the remaps at 30 FPS using cached GPU glow textures.
    /// Automatically pauses animations and timers when the window enters background sleep.
    /// </summary>
    public partial class KeyRemapVisual : UserControl
    {
        public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
            nameof(IsActive), typeof(bool), typeof(KeyRemapVisual),
            new PropertyMetadata(false, (d, _) => ((KeyRemapVisual)d).Apply(animate: true)));

        public bool IsActive
        {
            get => (bool)GetValue(IsActiveProperty);
            set => SetValue(IsActiveProperty, value);
        }

        private const double CycleSeconds = 2.6;

        // Pre-built, frozen 30 FPS animations — zero heap allocation per cycle
        private static readonly DoubleAnimationUsingKeyFrames SrcShiftAnim = CreateFrozenFrames((0, 0), (4, 0.12), (4, 0.30), (0, 0.50));
        private static readonly DoubleAnimationUsingKeyFrames SrcRedAnim = CreateFrozenFrames((0, 0), (1, 0.12), (1, 0.90), (0, 1.50));
        private static readonly DoubleAnimationUsingKeyFrames ArrowRedAnim = CreateFrozenFrames((0, 0), (0, 0.25), (1, 0.50), (1, 1.10), (0, 1.70));
        private static readonly DoubleAnimationUsingKeyFrames TgtShiftAnim = CreateFrozenFrames((0, 0), (0, 0.60), (4, 0.74), (4, 0.92), (0, 1.12));
        private static readonly DoubleAnimationUsingKeyFrames TgtRedAnim = CreateFrozenFrames((0, 0), (0, 0.60), (1, 0.78), (1, 2.00), (0, 2.60));
        private static readonly CubicEase EaseOut = CreateFrozenEase();

        private readonly TranslateTransform _srcShift = new();
        private readonly TranslateTransform _tgtShift = new();
        private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(2900) };
        private Window? _hostWindow;
        private int _index;
        private int _version;

        public KeyRemapVisual()
        {
            InitializeComponent();

            BuildGhostKeys();
            SrcKey.RenderTransform = _srcShift;
            TgtKey.RenderTransform = _tgtShift;

            _timer.Tick += (_, _) => Cycle();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += (_, _) => SyncSleepState();
        }

        private static CubicEase CreateFrozenEase()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ease.Freeze();
            return ease;
        }

        private static DoubleAnimationUsingKeyFrames CreateFrozenFrames(params (double value, double seconds)[] frames)
        {
            var anim = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(CycleSeconds),
                FillBehavior = FillBehavior.Stop
            };
            Timeline.SetDesiredFrameRate(anim, 24);
            foreach (var (value, seconds) in frames)
            {
                anim.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds))));
            }
            anim.Freeze();
            return anim;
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

            AppState.Instance.PropertyChanged += OnStateChanged;
            UiSleepController.WindowAwakeChanged += OnWindowAwakeChanged;

            ShowPair(0);
            Apply(animate: false);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            AppState.Instance.PropertyChanged -= OnStateChanged;
            UiSleepController.WindowAwakeChanged -= OnWindowAwakeChanged;
            _hostWindow = null;

            _timer.Stop();
            StopMotion();
        }

        private void OnWindowAwakeChanged(object? sender, Window window)
        {
            if (ReferenceEquals(window, _hostWindow))
                SyncSleepState();
        }

        private void SyncSleepState()
        {
            if (Glow == null) return;

            if (!CanAnimate())
            {
                _version++;
                _timer.Stop();
                StopMotion();
                // Preserve crisp static crimson glow while sleeping (0 FPS)
                Glow.BeginAnimation(OpacityProperty, null);
                Glow.Opacity = IsActive ? 1 : 0;
                return;
            }

            if (IsActive && !_timer.IsEnabled)
            {
                Glow.BeginAnimation(OpacityProperty, null);
                Glow.Opacity = 1;
                Cycle();
                _timer.Start();
            }
        }

        private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (IsActive && CanAnimate()) return;
            if (e.PropertyName == nameof(AppState.Remaps) || e.PropertyName == nameof(AppState.CurrentLayout))
                ShowPair(0);
        }

        private void BuildGhostKeys()
        {
            const double size = 20, pitch = 26;
            for (int row = 0; row < 11; row++)
            {
                for (int col = 0; col < 10; col++)
                {
                    var key = new Rectangle
                    {
                        Width = size,
                        Height = size,
                        RadiusX = 5,
                        RadiusY = 5,
                        StrokeThickness = 1
                    };
                    key.SetResourceReference(Shape.StrokeProperty, "TextFillColorTertiaryBrush");
                    Canvas.SetLeft(key, col * pitch - 12 + (row % 2) * (pitch / 2));
                    Canvas.SetTop(key, row * pitch - 3);
                    GhostKeys.Children.Add(key);
                }
            }
        }

        private void ShowPair(int i)
        {
            var remaps = AppState.Instance.Remaps;
            if (remaps != null && remaps.Count > 0)
            {
                var entry = remaps[i % remaps.Count];
                SrcText.Text = entry.SourceKeyDisplay;
                TgtText.Text = entry.TargetKeyDisplay;
            }
            else
            {
                SrcText.Text = "A";
                TgtText.Text = "B";
            }
        }

        private void Apply(bool animate)
        {
            if (Glow == null) return;

            int version = ++_version;
            bool active = IsActive;
            bool canAnimate = CanAnimate();

            if (!canAnimate)
            {
                // Window is sleeping/hidden — update static appearance directly at 0 FPS
                _timer.Stop();
                StopMotion();
                Glow.BeginAnimation(OpacityProperty, null);
                Glow.Opacity = active ? 1 : 0;
                if (!active) ShowPair(0);
                return;
            }

            var fade = new DoubleAnimation(active ? 1 : 0, TimeSpan.FromMilliseconds(animate ? (active ? 380 : 300) : 0))
            {
                EasingFunction = EaseOut
            };
            Timeline.SetDesiredFrameRate(fade, 30);

            if (!active)
            {
                _timer.Stop();
                fade.Completed += (_, _) =>
                {
                    if (version != _version) return;
                    StopMotion();
                    ShowPair(0);
                };
            }

            Glow.BeginAnimation(OpacityProperty, fade);

            if (active)
            {
                _index = 0;
                Cycle();
                _timer.Start();
            }
            else if (!animate)
            {
                StopMotion();
            }
        }

        private void Cycle()
        {
            if (!CanAnimate() || !IsActive)
            {
                _timer.Stop();
                StopMotion();
                return;
            }

            ShowPair(_index++);

            _srcShift.BeginAnimation(TranslateTransform.YProperty, SrcShiftAnim);
            SrcRed.BeginAnimation(OpacityProperty, SrcRedAnim);
            ArrowRed.BeginAnimation(OpacityProperty, ArrowRedAnim);
            _tgtShift.BeginAnimation(TranslateTransform.YProperty, TgtShiftAnim);
            TgtRed.BeginAnimation(OpacityProperty, TgtRedAnim);
        }

        private void StopMotion()
        {
            _srcShift.BeginAnimation(TranslateTransform.YProperty, null);
            _tgtShift.BeginAnimation(TranslateTransform.YProperty, null);
            SrcRed.BeginAnimation(OpacityProperty, null);
            TgtRed.BeginAnimation(OpacityProperty, null);
            ArrowRed.BeginAnimation(OpacityProperty, null);
        }
    }
}
