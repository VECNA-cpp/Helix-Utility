using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using KeyRemap.Models;
using Path = System.Windows.Shapes.Path;

namespace KeyRemap.Views
{
    public enum KeyboardSelectionPhase
    {
        Idle,
        PickingSource,
        PickingTarget
    }

    /// <summary>
    /// Interactive CNC-styled physical mechanical keyboard control with dual-legend
    /// mapped keycaps, physical press travel animations, Standard TKL / Full All Keys
    /// modes, and live vector cubic Bezier signal routing arcs.
    /// </summary>
    public partial class VisualKeyboardControl : UserControl
    {
        #region Dependency Properties

        public static readonly DependencyProperty RemapsProperty = DependencyProperty.Register(
            nameof(Remaps),
            typeof(IEnumerable<RemapEntry>),
            typeof(VisualKeyboardControl),
            new PropertyMetadata(null, OnRemapsChanged));

        public static readonly DependencyProperty SelectedSourceKeyProperty = DependencyProperty.Register(
            nameof(SelectedSourceKey),
            typeof(Key?),
            typeof(VisualKeyboardControl),
            new PropertyMetadata(null, OnVisualStatePropertyChanged));

        public static readonly DependencyProperty SelectedTargetKeyProperty = DependencyProperty.Register(
            nameof(SelectedTargetKey),
            typeof(Key?),
            typeof(VisualKeyboardControl),
            new PropertyMetadata(null, OnVisualStatePropertyChanged));

        public static readonly DependencyProperty HighlightedPairSourceKeyProperty = DependencyProperty.Register(
            nameof(HighlightedPairSourceKey),
            typeof(Key?),
            typeof(VisualKeyboardControl),
            new PropertyMetadata(null, OnVisualStatePropertyChanged));

        public static readonly DependencyProperty SelectionPhaseProperty = DependencyProperty.Register(
            nameof(SelectionPhase),
            typeof(KeyboardSelectionPhase),
            typeof(VisualKeyboardControl),
            new PropertyMetadata(KeyboardSelectionPhase.PickingSource, OnVisualStatePropertyChanged));

        public static readonly DependencyProperty ShowAllKeysProperty = DependencyProperty.Register(
            nameof(ShowAllKeys),
            typeof(bool),
            typeof(VisualKeyboardControl),
            new PropertyMetadata(false, OnShowAllKeysChanged));

        public IEnumerable<RemapEntry>? Remaps
        {
            get => (IEnumerable<RemapEntry>?)GetValue(RemapsProperty);
            set => SetValue(RemapsProperty, value);
        }

        public Key? SelectedSourceKey
        {
            get => (Key?)GetValue(SelectedSourceKeyProperty);
            set => SetValue(SelectedSourceKeyProperty, value);
        }

        public Key? SelectedTargetKey
        {
            get => (Key?)GetValue(SelectedTargetKeyProperty);
            set => SetValue(SelectedTargetKeyProperty, value);
        }

        public Key? HighlightedPairSourceKey
        {
            get => (Key?)GetValue(HighlightedPairSourceKeyProperty);
            set => SetValue(HighlightedPairSourceKeyProperty, value);
        }

        public KeyboardSelectionPhase SelectionPhase
        {
            get => (KeyboardSelectionPhase)GetValue(SelectionPhaseProperty);
            set => SetValue(SelectionPhaseProperty, value);
        }

        public bool ShowAllKeys
        {
            get => (bool)GetValue(ShowAllKeysProperty);
            set => SetValue(ShowAllKeysProperty, value);
        }

        #endregion

        #region Events

        public event EventHandler<Key>? KeyClicked;
        public event EventHandler<Key?>? KeyHovered;

        #endregion

        #region Cached Brushes & State

        private sealed class KeyCapVisual
        {
            public required KeyCapSpec Spec { get; init; }
            public required Rect Bounds { get; init; }
            public required Button HostButton { get; init; }
            public required Border ActiveHalo { get; init; }
            public required Border OuterSkirt { get; init; }
            public required Border TopCap { get; init; }
            public required TranslateTransform CapTranslate { get; init; }
            public required Border MappedAccentBar { get; init; }
            public required Border FlashOverlay { get; init; }
            public required FrameworkElement UnmappedLegendHost { get; init; }
            public required TextBlock PrimaryLegend { get; init; }
            public required Grid MappedDualGrid { get; init; }
            public required TextBlock MappedSourceText { get; init; }
            public required TextBlock MappedTargetText { get; init; }
            public required string FullKeyName { get; init; }
            public Border? HomingBar { get; init; }
            public int LastVisualMask = -1;
            public Key LastMappedTarget = Key.None;
        }

        private readonly Dictionary<Key, List<KeyCapVisual>> _keyVisuals = new();
        private readonly Dictionary<Key, Key> _remapLookup = new();
        private readonly List<RemapEntry> _subscribedEntries = new();
        private INotifyCollectionChanged? _subscribedCollection;

        private KeyCapVisual? _hoveredVisual;
        private Key? _hoveredKey;
        private Size _stageSize;

        // Hardware indicator LEDs on the CNC status strip
        private Ellipse? _ledMapped;
        private Ellipse? _ledPicking;
        private Ellipse? _ledMode;

        // Cached resource brushes
        private readonly Brush _wellFillBrush;
        private readonly Brush _wellStrokeBrush;
        private readonly Brush _dividerGrooveBrush;
        private readonly Brush _dividerHighlightBrush;
        private readonly Brush _deckLabelBrush;

        private readonly Brush _alphaCapBrush;
        private readonly Brush _modCapBrush;
        private readonly Brush _extCapBrush;
        private readonly Brush _hoverCapBrush;
        private readonly Brush _mappedCapBrush;
        private readonly Brush _mappedHoverCapBrush;
        private readonly Brush _selectedSourceCapBrush;
        private readonly Brush _activeTargetCapBrush;

        private readonly Brush _skirtDefaultBrush;
        private readonly Brush _skirtMappedBrush;
        private readonly Brush _skirtActiveBrush;

        private readonly Brush _borderAlphaBrush;
        private readonly Brush _borderModBrush;
        private readonly Brush _borderHoverBrush;
        private readonly Brush _borderMappedBrush;
        private readonly Brush _borderActiveBrush;
        private readonly Brush _borderActiveHaloBrush;

        private readonly Brush _topRimAlphaBrush;
        private readonly Brush _topRimModBrush;
        private readonly Brush _topRimHoverBrush;
        private readonly Brush _topRimMappedBrush;
        private readonly Brush _topRimActiveBrush;

        private readonly Brush _legendPrimaryBrush;
        private readonly Brush _legendSecondaryBrush;
        private readonly Brush _legendMutedBrush;
        private readonly Brush _legendSpaceBrush;
        private readonly Brush _legendWhiteBrush;
        private readonly Brush _crimsonBrush;
        private readonly Brush _crimsonSoftEdgeBrush;
        private readonly Brush _homingBarBrush;

        private readonly Brush _arcCasingBrush;
        private readonly Brush _arcStrokeBrush;
        private readonly Brush _arcReferenceStrokeBrush;
        private readonly Brush _arcOriginFillBrush;

        private readonly Style _keyCapButtonStyle;

        private static readonly Brush LedOffBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x34)));
        private static readonly Brush LedSilverBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x98, 0x9F, 0xAE)));
        private static readonly Brush StatusStripFillBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x18)));
        private static readonly Brush StatusStripBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x2C)));
        private static readonly Brush StatusTitleBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x7A, 0x80, 0x8E)));
        private static readonly Brush StatusSubBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x52, 0x56, 0x64)));
        private static readonly Brush FlashFillBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x28, 0xF0, 0x38, 0x4F)));
        private static readonly FontFamily KeyLegendFont = new("Segoe UI Variable Text, Segoe UI");
        private static readonly FontFamily DeckMicroFont = new("Segoe UI Variable Text, Segoe UI");
        private static readonly DoubleCollection ReferenceDash = FreezeDash(4.5, 3.5);
        private static readonly Thickness BorderThin = new(1.0);
        private static readonly Thickness BorderMedium = new(1.25);
        private static readonly Thickness BorderActive = new(1.5);

        #endregion

        public VisualKeyboardControl()
        {
            InitializeComponent();

            _wellFillBrush = (Brush)Resources["WellFillBrush"];
            _wellStrokeBrush = (Brush)Resources["WellStrokeBrush"];
            _dividerGrooveBrush = (Brush)Resources["DividerGrooveBrush"];
            _dividerHighlightBrush = (Brush)Resources["DividerHighlightBrush"];
            _deckLabelBrush = (Brush)Resources["DeckLabelBrush"];

            _alphaCapBrush = (Brush)Resources["AlphaCapBrush"];
            _modCapBrush = (Brush)Resources["ModCapBrush"];
            _extCapBrush = (Brush)Resources["ExtCapBrush"];
            _hoverCapBrush = (Brush)Resources["HoverCapBrush"];
            _mappedCapBrush = (Brush)Resources["MappedCapBrush"];
            _mappedHoverCapBrush = (Brush)Resources["MappedHoverCapBrush"];
            _selectedSourceCapBrush = (Brush)Resources["SelectedSourceCapBrush"];
            _activeTargetCapBrush = (Brush)Resources["ActiveTargetCapBrush"];

            _skirtDefaultBrush = (Brush)Resources["SkirtDefaultBrush"];
            _skirtMappedBrush = (Brush)Resources["SkirtMappedBrush"];
            _skirtActiveBrush = (Brush)Resources["SkirtActiveBrush"];

            _borderAlphaBrush = (Brush)Resources["BorderAlphaBrush"];
            _borderModBrush = (Brush)Resources["BorderModBrush"];
            _borderHoverBrush = (Brush)Resources["BorderHoverBrush"];
            _borderMappedBrush = (Brush)Resources["BorderMappedBrush"];
            _borderActiveBrush = (Brush)Resources["BorderActiveBrush"];
            _borderActiveHaloBrush = (Brush)Resources["BorderActiveHaloBrush"];

            _topRimAlphaBrush = (Brush)Resources["TopRimAlphaBrush"];
            _topRimModBrush = (Brush)Resources["TopRimModBrush"];
            _topRimHoverBrush = (Brush)Resources["TopRimHoverBrush"];
            _topRimMappedBrush = (Brush)Resources["TopRimMappedBrush"];
            _topRimActiveBrush = (Brush)Resources["TopRimActiveBrush"];

            _legendPrimaryBrush = (Brush)Resources["LegendPrimaryBrush"];
            _legendSecondaryBrush = (Brush)Resources["LegendSecondaryBrush"];
            _legendMutedBrush = (Brush)Resources["LegendMutedBrush"];
            _legendSpaceBrush = (Brush)Resources["LegendSpaceBrush"];
            _legendWhiteBrush = (Brush)Resources["LegendWhiteBrush"];
            _crimsonBrush = (Brush)Resources["CrimsonBrush"];
            _crimsonSoftEdgeBrush = (Brush)Resources["CrimsonSoftEdgeBrush"];
            _homingBarBrush = (Brush)Resources["HomingBarBrush"];

            _arcCasingBrush = (Brush)Resources["ArcCasingBrush"];
            _arcStrokeBrush = (Brush)Resources["ArcStrokeBrush"];
            _arcReferenceStrokeBrush = (Brush)Resources["ArcReferenceStrokeBrush"];
            _arcOriginFillBrush = (Brush)Resources["ArcOriginFillBrush"];

            _keyCapButtonStyle = (Style)Resources["KeyCapButtonStyle"];

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            SizeChanged += OnControlSizeChanged;

            RebuildBoard();
        }

        #region Public Methods

        public void RefreshMappings()
        {
            SyncRemapLookup();
            UpdateAllKeycapVisuals();
            UpdateStatusLeds();
            RedrawSignalArcs();
        }

        public void FlashPhysicalKey(Key key)
        {
            if (key == Key.None) return;
            if (!_keyVisuals.TryGetValue(key, out var visuals)) return;

            foreach (var visual in visuals)
            {
                var pressAnim = new DoubleAnimationUsingKeyFrames
                {
                    Duration = TimeSpan.FromMilliseconds(220),
                    FillBehavior = FillBehavior.Stop
                };
                pressAnim.KeyFrames.Add(new EasingDoubleKeyFrame(2.1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(55)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
                pressAnim.KeyFrames.Add(new LinearDoubleKeyFrame(2.1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(115))));
                pressAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
                visual.CapTranslate.BeginAnimation(TranslateTransform.YProperty, pressAnim);

                var flashAnim = new DoubleAnimationUsingKeyFrames
                {
                    Duration = TimeSpan.FromMilliseconds(300),
                    FillBehavior = FillBehavior.Stop
                };
                flashAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(45))));
                flashAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
                visual.FlashOverlay.BeginAnimation(OpacityProperty, flashAnim);
            }
        }

        #endregion

        #region Property Callbacks & Lifecycle

        private static void OnRemapsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (VisualKeyboardControl)d;
            control.AttachRemapSubscriptions(e.NewValue as IEnumerable<RemapEntry>);
            control.RefreshMappings();
        }

        private static void OnVisualStatePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (VisualKeyboardControl)d;
            control.UpdateAllKeycapVisuals();
            control.UpdateStatusLeds();
            control.RedrawSignalArcs();
        }

        private static void OnShowAllKeysChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (VisualKeyboardControl)d;
            control.RebuildBoard();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            AttachRemapSubscriptions(Remaps);
            RefreshMappings();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            DetachRemapSubscriptions();
        }

        private void OnControlSizeChanged(object sender, SizeChangedEventArgs e)
        {
            RedrawSignalArcs();
        }

        private void AttachRemapSubscriptions(IEnumerable<RemapEntry>? source)
        {
            DetachRemapSubscriptions();

            if (source is INotifyCollectionChanged notifyCollection)
            {
                _subscribedCollection = notifyCollection;
                _subscribedCollection.CollectionChanged += OnRemapsCollectionChanged;
            }

            if (source != null)
            {
                foreach (var entry in source)
                {
                    if (entry == null) continue;
                    entry.PropertyChanged += OnRemapEntryPropertyChanged;
                    _subscribedEntries.Add(entry);
                }
            }
        }

        private void DetachRemapSubscriptions()
        {
            if (_subscribedCollection != null)
            {
                _subscribedCollection.CollectionChanged -= OnRemapsCollectionChanged;
                _subscribedCollection = null;
            }

            foreach (var entry in _subscribedEntries)
            {
                entry.PropertyChanged -= OnRemapEntryPropertyChanged;
            }
            _subscribedEntries.Clear();
        }

        private void OnRemapsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            AttachRemapSubscriptions(Remaps);
            RefreshMappings();
        }

        private void OnRemapEntryPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            RefreshMappings();
        }

        #endregion

        #region Board & Chassis Construction

        private void RebuildBoard()
        {
            bool showAll = ShowAllKeys;
            _stageSize = KeyboardLayoutData.GetStageSize(showAll);

            BoardStage.Width = _stageSize.Width;
            BoardStage.Height = _stageSize.Height;

            ChassisCanvas.Width = _stageSize.Width;
            ChassisCanvas.Height = _stageSize.Height;
            KeysCanvas.Width = _stageSize.Width;
            KeysCanvas.Height = _stageSize.Height;
            ArcCanvas.Width = _stageSize.Width;
            ArcCanvas.Height = _stageSize.Height;

            ChassisCanvas.Children.Clear();
            KeysCanvas.Children.Clear();
            ArcCanvas.Children.Clear();
            _keyVisuals.Clear();
            _hoveredVisual = null;
            _hoveredKey = null;

            BuildChassis(showAll);
            BuildKeycaps(showAll);
            RefreshMappings();
        }

        private void BuildChassis(bool showAll)
        {
            // Discrete recessed switch-plate wells
            foreach (var well in KeyboardLayoutData.PlateWells)
            {
                if (well.AllKeysOnly && !showAll) continue;

                var rect = KeyboardLayoutData.GetWellRect(well.X, well.Y, well.Width, well.Height);
                var wellBorder = new Border
                {
                    Width = rect.Width,
                    Height = rect.Height,
                    CornerRadius = new CornerRadius(7),
                    Background = _wellFillBrush,
                    BorderBrush = _wellStrokeBrush,
                    BorderThickness = new Thickness(1)
                };
                Canvas.SetLeft(wellBorder, rect.Left);
                Canvas.SetTop(wellBorder, rect.Top);
                ChassisCanvas.Children.Add(wellBorder);
            }

            // Inverted-T precision CNC arrow pocket
            ChassisCanvas.Children.Add(BuildInvertedTArrowWell());

            // Machined Helix hardware badge & indicator LED strip:
            // Lives in Nav Row 0 in Standard TKL mode, or Numpad Row 0 in Full All Keys mode.
            Rect badgeRect = showAll
                ? KeyboardLayoutData.GetKeyRect(new KeyCapSpec(Key.None, string.Empty, 19.0, KeyboardLayoutData.Row0Y, 4.0, KeyboardLayoutData.Row0H))
                : KeyboardLayoutData.GetKeyRect(new KeyCapSpec(Key.None, string.Empty, 15.5, KeyboardLayoutData.Row0Y, 3.0, KeyboardLayoutData.Row0H));

            var statusStrip = BuildHardwareStatusStrip(badgeRect, showAll);
            Canvas.SetLeft(statusStrip, badgeRect.Left);
            Canvas.SetTop(statusStrip, badgeRect.Top);
            ChassisCanvas.Children.Add(statusStrip);

            if (!showAll) return;

            // Machined horizontal groove separating main keyboard from Extended & Media deck
            double grooveLeft = KeyboardLayoutData.ChassisPaddingX - KeyboardLayoutData.WellPad;
            double grooveWidth = KeyboardLayoutData.AllKeysWidthUnits * KeyboardLayoutData.UnitSize
                                 - KeyboardLayoutData.KeyGap + KeyboardLayoutData.WellPad * 2;
            double grooveY = KeyboardLayoutData.ChassisPaddingTop
                             + KeyboardLayoutData.ExtendedDividerYUnits * KeyboardLayoutData.UnitSize;

            var topShadowLine = new Rectangle
            {
                Width = grooveWidth,
                Height = 1,
                Fill = _dividerHighlightBrush
            };
            Canvas.SetLeft(topShadowLine, grooveLeft);
            Canvas.SetTop(topShadowLine, grooveY);
            ChassisCanvas.Children.Add(topShadowLine);

            var bottomGrooveLine = new Rectangle
            {
                Width = grooveWidth,
                Height = 1,
                Fill = _dividerGrooveBrush
            };
            Canvas.SetLeft(bottomGrooveLine, grooveLeft);
            Canvas.SetTop(bottomGrooveLine, grooveY + 1);
            ChassisCanvas.Children.Add(bottomGrooveLine);

            // Subtle engraved micro-labels for Extended & Media sections
            foreach (var label in KeyboardLayoutData.DeckLabels)
            {
                var tb = new TextBlock
                {
                    Text = label.Text,
                    FontFamily = DeckMicroFont,
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _deckLabelBrush
                };
                Canvas.SetLeft(tb, KeyboardLayoutData.ChassisPaddingX + label.X * KeyboardLayoutData.UnitSize + 1);
                Canvas.SetTop(tb, KeyboardLayoutData.ChassisPaddingTop + label.Y * KeyboardLayoutData.UnitSize);
                ChassisCanvas.Children.Add(tb);
            }
        }

        private Path BuildInvertedTArrowWell()
        {
            var up = KeyboardLayoutData.GetWellRect(16.5, KeyboardLayoutData.Row4Y, 1.0, 1.0);
            var bot = KeyboardLayoutData.GetWellRect(15.5, KeyboardLayoutData.Row5Y, 3.0, 1.0);

            double ux0 = up.Left;
            double uy0 = up.Top;
            double ux1 = up.Right;

            double bx0 = bot.Left;
            double by0 = bot.Top;
            double bx1 = bot.Right;
            double by1 = bot.Bottom;

            const double r = 7.0;
            const double ir = 4.0;

            var figure = new PathFigure
            {
                StartPoint = new Point(ux0 + r, uy0),
                IsClosed = true,
                IsFilled = true
            };

            figure.Segments.Add(new LineSegment(new Point(ux1 - r, uy0), true));
            figure.Segments.Add(new ArcSegment(new Point(ux1, uy0 + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(new Point(ux1, by0 - ir), true));
            figure.Segments.Add(new ArcSegment(new Point(ux1 + ir, by0), new Size(ir, ir), 0, false, SweepDirection.Counterclockwise, true));
            figure.Segments.Add(new LineSegment(new Point(bx1 - r, by0), true));
            figure.Segments.Add(new ArcSegment(new Point(bx1, by0 + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(new Point(bx1, by1 - r), true));
            figure.Segments.Add(new ArcSegment(new Point(bx1 - r, by1), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(new Point(bx0 + r, by1), true));
            figure.Segments.Add(new ArcSegment(new Point(bx0, by1 - r), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(new Point(bx0, by0 + r), true));
            figure.Segments.Add(new ArcSegment(new Point(bx0 + r, by0), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(new Point(ux0 - ir, by0), true));
            figure.Segments.Add(new ArcSegment(new Point(ux0, by0 - ir), new Size(ir, ir), 0, false, SweepDirection.Counterclockwise, true));
            figure.Segments.Add(new LineSegment(new Point(ux0, uy0 + r), true));
            figure.Segments.Add(new ArcSegment(new Point(ux0 + r, uy0), new Size(r, r), 0, false, SweepDirection.Clockwise, true));

            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            geometry.Freeze();

            return new Path
            {
                Data = geometry,
                Fill = _wellFillBrush,
                Stroke = _wellStrokeBrush,
                StrokeThickness = 1
            };
        }

        private Border BuildHardwareStatusStrip(Rect bounds, bool showAll)
        {
            var grid = new Grid { Margin = new Thickness(11, 0, 11, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var labelPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            labelPanel.Children.Add(new TextBlock
            {
                Text = "HELIX",
                FontFamily = DeckMicroFont,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = StatusTitleBrush
            });
            labelPanel.Children.Add(new TextBlock
            {
                Text = showAll ? "  ·  FULL" : "  ·  TKL",
                FontFamily = DeckMicroFont,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = StatusSubBrush
            });
            Grid.SetColumn(labelPanel, 0);
            grid.Children.Add(labelPanel);

            var ledPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _ledMapped = CreateStatusLed(0);
            _ledPicking = CreateStatusLed(6);
            _ledMode = CreateStatusLed(6);

            ledPanel.Children.Add(_ledMapped);
            ledPanel.Children.Add(_ledPicking);
            ledPanel.Children.Add(_ledMode);
            Grid.SetColumn(ledPanel, 1);
            grid.Children.Add(ledPanel);

            return new Border
            {
                Width = bounds.Width,
                Height = bounds.Height,
                CornerRadius = new CornerRadius(5.5),
                Background = StatusStripFillBrush,
                BorderBrush = StatusStripBorderBrush,
                BorderThickness = new Thickness(1),
                Child = grid
            };
        }

        private static Ellipse CreateStatusLed(double leftMargin)
        {
            return new Ellipse
            {
                Width = 5,
                Height = 5,
                Margin = new Thickness(leftMargin, 0, 0, 0),
                Fill = LedOffBrush
            };
        }

        private void BuildKeycaps(bool showAll)
        {
            foreach (var spec in KeyboardLayoutData.Keys)
            {
                if (spec.AllKeysOnly && !showAll) continue;

                var visual = CreateKeyCapVisual(spec);
                if (!_keyVisuals.TryGetValue(spec.Key, out var list))
                {
                    list = new List<KeyCapVisual>(1);
                    _keyVisuals[spec.Key] = list;
                }
                list.Add(visual);

                Canvas.SetLeft(visual.HostButton, visual.Bounds.Left);
                Canvas.SetTop(visual.HostButton, visual.Bounds.Top);
                KeysCanvas.Children.Add(visual.HostButton);
            }
        }

        private KeyCapVisual CreateKeyCapVisual(KeyCapSpec spec)
        {
            var rect = KeyboardLayoutData.GetKeyRect(spec);
            bool isCompactHeight = rect.Height < 43.0;

            var capTranslate = new TranslateTransform(0, 0);

            var mappedAccentBar = new Border
            {
                Height = 2,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(4, 0, 4, 0),
                CornerRadius = new CornerRadius(1),
                Background = _crimsonSoftEdgeBrush,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };

            var primaryLegend = new TextBlock
            {
                Text = spec.Legend,
                FontFamily = KeyLegendFont,
                FontSize = ResolvePrimaryFontSize(spec),
                FontWeight = spec.Kind == KeyCapKind.Space ? FontWeights.Medium : FontWeights.SemiBold,
                Foreground = ResolveDefaultLegendBrush(spec.Kind),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };

            var unmappedLegendHost = new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Margin = new Thickness(4.5, 2, 4.5, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = primaryLegend,
                IsHitTestVisible = false
            };

            Border? homingBar = null;
            if (spec.HasHomingBar)
            {
                homingBar = new Border
                {
                    Width = 10,
                    Height = 1.5,
                    CornerRadius = new CornerRadius(0.75),
                    Background = _homingBarBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 5.5),
                    IsHitTestVisible = false
                };
            }

            var mappedSourceText = new TextBlock
            {
                Text = spec.Legend,
                FontFamily = KeyLegendFont,
                FontSize = isCompactHeight ? 8.5 : 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _legendMutedBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(5, 2, 4, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var mappedTargetText = new TextBlock
            {
                FontFamily = KeyLegendFont,
                FontSize = isCompactHeight ? 11.5 : 13.0,
                FontWeight = FontWeights.Bold,
                Foreground = _legendWhiteBrush,
                VerticalAlignment = VerticalAlignment.Center
            };

            var mappedArrow = new TextBlock
            {
                Text = "→",
                FontFamily = KeyLegendFont,
                FontSize = isCompactHeight ? 9.5 : 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = _crimsonBrush,
                Margin = new Thickness(0, 0, 1.5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var targetRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            targetRow.Children.Add(mappedArrow);
            targetRow.Children.Add(mappedTargetText);

            var targetViewbox = new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(4, 0, 5, 4.0),
                MaxHeight = isCompactHeight ? 16.5 : 21.0,
                Child = targetRow
            };

            var mappedDualGrid = new Grid
            {
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            mappedDualGrid.Children.Add(mappedSourceText);
            mappedDualGrid.Children.Add(targetViewbox);

            var flashOverlay = new Border
            {
                CornerRadius = new CornerRadius(5),
                BorderBrush = _crimsonBrush,
                BorderThickness = new Thickness(1.5),
                Background = FlashFillBrush,
                Opacity = 0,
                IsHitTestVisible = false
            };

            var capContentGrid = new Grid();
            capContentGrid.Children.Add(unmappedLegendHost);
            if (homingBar != null)
            {
                capContentGrid.Children.Add(homingBar);
            }
            capContentGrid.Children.Add(mappedDualGrid);
            capContentGrid.Children.Add(mappedAccentBar);
            capContentGrid.Children.Add(flashOverlay);

            var topCap = new Border
            {
                Margin = new Thickness(0, 0, 0, 2.5),
                CornerRadius = new CornerRadius(5.5),
                BorderThickness = new Thickness(0, 1, 0, 0),
                RenderTransform = capTranslate,
                Child = capContentGrid
            };

            var outerSkirt = new Border
            {
                CornerRadius = new CornerRadius(6.5),
                BorderThickness = new Thickness(1),
                Child = topCap
            };

            var activeHalo = new Border
            {
                Margin = new Thickness(-2),
                CornerRadius = new CornerRadius(8.5),
                BorderBrush = _borderActiveHaloBrush,
                BorderThickness = new Thickness(1.5),
                Opacity = 0,
                IsHitTestVisible = false
            };

            var rootGrid = new Grid();
            rootGrid.Children.Add(activeHalo);
            rootGrid.Children.Add(outerSkirt);

            string fullKeyName = KeyDisplay.Format(spec.Key);
            var button = new Button
            {
                Style = _keyCapButtonStyle,
                Width = rect.Width,
                Height = rect.Height,
                Tag = spec.Key,
                ToolTip = fullKeyName,
                Content = rootGrid
            };
            AutomationProperties.SetName(button, fullKeyName);

            var visual = new KeyCapVisual
            {
                Spec = spec,
                Bounds = rect,
                HostButton = button,
                ActiveHalo = activeHalo,
                OuterSkirt = outerSkirt,
                TopCap = topCap,
                CapTranslate = capTranslate,
                MappedAccentBar = mappedAccentBar,
                FlashOverlay = flashOverlay,
                UnmappedLegendHost = unmappedLegendHost,
                PrimaryLegend = primaryLegend,
                MappedDualGrid = mappedDualGrid,
                MappedSourceText = mappedSourceText,
                MappedTargetText = mappedTargetText,
                FullKeyName = fullKeyName,
                HomingBar = homingBar
            };

            button.PreviewMouseLeftButtonDown += (_, _) => AnimateCapTravel(visual, 2.0, 45);
            button.PreviewMouseLeftButtonUp += (_, _) => AnimateCapTravel(visual, 0.0, 110);
            button.Click += (_, _) => KeyClicked?.Invoke(this, spec.Key);
            button.MouseEnter += (_, _) => HandleKeyMouseEnter(visual);
            button.MouseLeave += (_, _) => HandleKeyMouseLeave(visual);

            return visual;
        }

        private static double ResolvePrimaryFontSize(KeyCapSpec spec)
        {
            if (spec.Kind == KeyCapKind.Space) return 11.5;

            if (spec.Legend.Length == 1)
            {
                return spec.Kind == KeyCapKind.Nav ? 16.0 : 15.0;
            }

            if (spec.Kind == KeyCapKind.Extended || spec.Kind == KeyCapKind.Media)
            {
                return spec.Width <= 1.05 ? 11.0 : 12.0;
            }

            if (spec.Kind == KeyCapKind.Function || spec.Kind == KeyCapKind.Nav)
            {
                return spec.Legend.Length >= 4 ? 11.0 : 12.0;
            }

            return 12.5;
        }

        private Brush ResolveDefaultLegendBrush(KeyCapKind kind)
        {
            return kind switch
            {
                KeyCapKind.Alpha => _legendPrimaryBrush,
                KeyCapKind.Space => _legendSpaceBrush,
                _ => _legendSecondaryBrush
            };
        }

        private Brush ResolveDefaultCapBrush(KeyCapKind kind)
        {
            return kind switch
            {
                KeyCapKind.Alpha => _alphaCapBrush,
                KeyCapKind.Extended or KeyCapKind.Media => _extCapBrush,
                _ => _modCapBrush
            };
        }

        private static void AnimateCapTravel(KeyCapVisual visual, double targetY, double durationMs)
        {
            var anim = new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            visual.CapTranslate.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        #endregion

        #region Hover, State Styling & Status LEDs

        private void HandleKeyMouseEnter(KeyCapVisual visual)
        {
            _hoveredVisual = visual;
            _hoveredKey = visual.Spec.Key;
            UpdateAllKeycapVisuals();
            RedrawSignalArcs();
            KeyHovered?.Invoke(this, visual.Spec.Key);
        }

        private void HandleKeyMouseLeave(KeyCapVisual visual)
        {
            AnimateCapTravel(visual, 0.0, 110);

            if (_hoveredVisual == visual)
            {
                _hoveredVisual = null;
                _hoveredKey = null;
                UpdateAllKeycapVisuals();
                RedrawSignalArcs();
                KeyHovered?.Invoke(this, null);
            }
        }

        private void SyncRemapLookup()
        {
            _remapLookup.Clear();
            var remaps = Remaps;
            if (remaps == null) return;

            foreach (var entry in remaps)
            {
                if (entry == null || entry.SourceKey == Key.None || entry.TargetKey == Key.None)
                    continue;
                _remapLookup[entry.SourceKey] = entry.TargetKey;
            }
        }

        private void ResolveActivePair(out Key? arcSource, out Key? arcTarget, out bool isReferenceOnly)
        {
            arcSource = null;
            arcTarget = null;
            isReferenceOnly = false;

            Key? selectedSource = SelectedSourceKey;
            Key? selectedTarget = SelectedTargetKey;

            // Priority 1: Active source selected during remap composition
            if (selectedSource.HasValue && selectedSource.Value != Key.None)
            {
                if (SelectionPhase == KeyboardSelectionPhase.PickingTarget
                    && _hoveredKey.HasValue
                    && _hoveredKey.Value != Key.None
                    && _hoveredKey.Value != selectedSource.Value)
                {
                    arcSource = selectedSource.Value;
                    arcTarget = _hoveredKey.Value;
                    return;
                }

                if (selectedTarget.HasValue
                    && selectedTarget.Value != Key.None
                    && selectedTarget.Value != selectedSource.Value)
                {
                    arcSource = selectedSource.Value;
                    arcTarget = selectedTarget.Value;
                    return;
                }

                if (_remapLookup.TryGetValue(selectedSource.Value, out var existingTarget)
                    && existingTarget != selectedSource.Value)
                {
                    arcSource = selectedSource.Value;
                    arcTarget = existingTarget;
                    isReferenceOnly = true;
                    return;
                }

                return;
            }

            // Priority 2: External highlighted pair (e.g. hovering a remap chip in the bottom dock)
            Key? highlighted = HighlightedPairSourceKey;
            if (highlighted.HasValue
                && highlighted.Value != Key.None
                && _remapLookup.TryGetValue(highlighted.Value, out var highlightedTarget)
                && highlightedTarget != highlighted.Value)
            {
                arcSource = highlighted.Value;
                arcTarget = highlightedTarget;
                return;
            }

            // Priority 3: Hovering an already-mapped key on the board
            if (_hoveredKey.HasValue
                && _remapLookup.TryGetValue(_hoveredKey.Value, out var hoveredTarget)
                && hoveredTarget != _hoveredKey.Value)
            {
                arcSource = _hoveredKey.Value;
                arcTarget = hoveredTarget;
            }
        }

        private void UpdateAllKeycapVisuals()
        {
            ResolveActivePair(out var arcSource, out var arcTarget, out bool isReferenceOnly);

            Key? selectedSource = SelectedSourceKey;
            Key? highlightedSource = HighlightedPairSourceKey;

            foreach (var kvp in _keyVisuals)
            {
                Key key = kvp.Key;
                bool isMapped = _remapLookup.TryGetValue(key, out Key mappedTarget);
                bool isSelectedSource = selectedSource.HasValue && selectedSource.Value == key;
                bool isHighlightedSource = !isSelectedSource && arcSource.HasValue && arcSource.Value == key;
                bool isActiveTarget = arcTarget.HasValue && arcTarget.Value == key && !isReferenceOnly;
                bool isReferenceTarget = arcTarget.HasValue && arcTarget.Value == key && isReferenceOnly;

                bool isHighlightedChip = isMapped && highlightedSource.HasValue && highlightedSource.Value == key;
                Key effectiveTarget = isMapped ? mappedTarget : Key.None;
                int baseMask =
                    (isMapped ? 1 : 0) |
                    (isSelectedSource ? 2 : 0) |
                    (isHighlightedSource ? 4 : 0) |
                    (isActiveTarget ? 8 : 0) |
                    (isReferenceTarget ? 16 : 0) |
                    (isHighlightedChip ? 64 : 0);

                foreach (var visual in kvp.Value)
                {
                    bool isHovered = _hoveredVisual == visual;
                    int mask = baseMask | (isHovered ? 32 : 0);
                    if (visual.LastVisualMask == mask && visual.LastMappedTarget == effectiveTarget)
                        continue;

                    bool mappingChanged = visual.LastVisualMask == -1 ||
                                          ((visual.LastVisualMask & 1) != (mask & 1)) ||
                                          visual.LastMappedTarget != effectiveTarget;
                    visual.LastVisualMask = mask;
                    visual.LastMappedTarget = effectiveTarget;

                    // Dual legend & tooltip (only update when mapping state actually changes)
                    if (mappingChanged)
                    {
                        if (isMapped)
                        {
                            visual.UnmappedLegendHost.Visibility = Visibility.Collapsed;
                            visual.MappedDualGrid.Visibility = Visibility.Visible;
                            visual.MappedTargetText.Text = KeyboardLayoutData.ShortLegend(mappedTarget);
                            visual.MappedAccentBar.Visibility = Visibility.Visible;
                            if (visual.HomingBar != null) visual.HomingBar.Visibility = Visibility.Collapsed;
                            visual.HostButton.ToolTip = $"{visual.FullKeyName}  →  {KeyDisplay.Format(mappedTarget)}";
                        }
                        else
                        {
                            visual.UnmappedLegendHost.Visibility = Visibility.Visible;
                            visual.MappedDualGrid.Visibility = Visibility.Collapsed;
                            visual.MappedAccentBar.Visibility = Visibility.Collapsed;
                            if (visual.HomingBar != null) visual.HomingBar.Visibility = Visibility.Visible;
                            visual.HostButton.ToolTip = visual.FullKeyName;
                        }
                    }

                    // Surface, skirt, borders, and crisp active frame
                    if (isSelectedSource || isHighlightedSource)
                    {
                        visual.ActiveHalo.Opacity = 1.0;
                        visual.OuterSkirt.Background = _skirtActiveBrush;
                        visual.OuterSkirt.BorderBrush = _borderActiveBrush;
                        visual.OuterSkirt.BorderThickness = BorderActive;
                        visual.TopCap.Background = _selectedSourceCapBrush;
                        visual.TopCap.BorderBrush = _topRimActiveBrush;
                        visual.PrimaryLegend.Foreground = _legendWhiteBrush;
                        visual.MappedSourceText.Foreground = _legendSecondaryBrush;
                    }
                    else if (isActiveTarget)
                    {
                        visual.ActiveHalo.Opacity = 0.85;
                        visual.OuterSkirt.Background = _skirtActiveBrush;
                        visual.OuterSkirt.BorderBrush = _borderActiveBrush;
                        visual.OuterSkirt.BorderThickness = BorderActive;
                        visual.TopCap.Background = _activeTargetCapBrush;
                        visual.TopCap.BorderBrush = _topRimActiveBrush;
                        visual.PrimaryLegend.Foreground = _legendWhiteBrush;
                        visual.MappedSourceText.Foreground = _legendSecondaryBrush;
                    }
                    else if (isReferenceTarget)
                    {
                        visual.ActiveHalo.Opacity = 0.0;
                        visual.OuterSkirt.Background = _skirtMappedBrush;
                        visual.OuterSkirt.BorderBrush = _borderMappedBrush;
                        visual.OuterSkirt.BorderThickness = BorderMedium;
                        visual.TopCap.Background = isMapped ? _mappedCapBrush : _activeTargetCapBrush;
                        visual.TopCap.BorderBrush = _topRimMappedBrush;
                        visual.PrimaryLegend.Foreground = _legendPrimaryBrush;
                        visual.MappedSourceText.Foreground = _legendMutedBrush;
                    }
                    else if (isMapped)
                    {
                        visual.ActiveHalo.Opacity = isHighlightedChip ? 0.8 : 0.0;
                        visual.OuterSkirt.Background = _skirtMappedBrush;
                        visual.OuterSkirt.BorderBrush = isHovered || isHighlightedChip ? _borderActiveBrush : _borderMappedBrush;
                        visual.OuterSkirt.BorderThickness = isHovered ? BorderMedium : BorderThin;
                        visual.TopCap.Background = isHovered ? _mappedHoverCapBrush : _mappedCapBrush;
                        visual.TopCap.BorderBrush = isHovered ? _topRimActiveBrush : _topRimMappedBrush;
                        visual.PrimaryLegend.Foreground = _legendPrimaryBrush;
                        visual.MappedSourceText.Foreground = _legendMutedBrush;
                    }
                    else if (isHovered)
                    {
                        visual.ActiveHalo.Opacity = 0.0;
                        visual.OuterSkirt.Background = _skirtDefaultBrush;
                        visual.OuterSkirt.BorderBrush = _borderHoverBrush;
                        visual.OuterSkirt.BorderThickness = BorderThin;
                        visual.TopCap.Background = _hoverCapBrush;
                        visual.TopCap.BorderBrush = _topRimHoverBrush;
                        visual.PrimaryLegend.Foreground = _legendWhiteBrush;
                    }
                    else
                    {
                        bool isAlpha = visual.Spec.Kind == KeyCapKind.Alpha;
                        visual.ActiveHalo.Opacity = 0.0;
                        visual.OuterSkirt.Background = _skirtDefaultBrush;
                        visual.OuterSkirt.BorderBrush = isAlpha ? _borderAlphaBrush : _borderModBrush;
                        visual.OuterSkirt.BorderThickness = BorderThin;
                        visual.TopCap.Background = ResolveDefaultCapBrush(visual.Spec.Kind);
                        visual.TopCap.BorderBrush = isAlpha ? _topRimAlphaBrush : _topRimModBrush;
                        visual.PrimaryLegend.Foreground = ResolveDefaultLegendBrush(visual.Spec.Kind);
                    }
                }
            }
        }

        private void UpdateStatusLeds()
        {
            if (_ledMapped != null)
            {
                _ledMapped.Fill = _remapLookup.Count > 0 ? _crimsonBrush : LedOffBrush;
            }
            if (_ledPicking != null)
            {
                _ledPicking.Fill = SelectionPhase == KeyboardSelectionPhase.PickingTarget ? _crimsonBrush : LedOffBrush;
            }
            if (_ledMode != null)
            {
                _ledMode.Fill = ShowAllKeys ? LedSilverBrush : LedOffBrush;
            }
        }

        #endregion

        #region Vector Bezier Signal Arcs

        private void RedrawSignalArcs()
        {
            ArcCanvas.Children.Clear();

            ResolveActivePair(out var sourceKey, out var targetKey, out bool isReferenceOnly);
            if (!sourceKey.HasValue || !targetKey.HasValue || sourceKey.Value == targetKey.Value)
                return;

            if (!TryResolveKeyBounds(sourceKey.Value, preferHovered: true, out var srcRect))
                return;
            if (!TryResolveKeyBounds(targetKey.Value, preferHovered: true, out var tgtRect))
                return;

            DrawSignalArc(srcRect, tgtRect, isReferenceOnly);
        }

        private bool TryResolveKeyBounds(Key key, bool preferHovered, out Rect bounds)
        {
            if (preferHovered && _hoveredVisual != null && _hoveredVisual.Spec.Key == key)
            {
                bounds = _hoveredVisual.Bounds;
                return true;
            }

            if (_keyVisuals.TryGetValue(key, out var list) && list.Count > 0)
            {
                foreach (var v in list)
                {
                    if (!v.Spec.IsSecondaryInstance)
                    {
                        bounds = v.Bounds;
                        return true;
                    }
                }
                bounds = list[0].Bounds;
                return true;
            }

            bounds = default;
            return false;
        }

        private void DrawSignalArc(Rect srcRect, Rect tgtRect, bool isReferenceOnly)
        {
            Point c0 = new(srcRect.Left + srcRect.Width * 0.5, srcRect.Top + srcRect.Height * 0.5);
            Point c1 = new(tgtRect.Left + tgtRect.Width * 0.5, tgtRect.Top + tgtRect.Height * 0.5);

            Vector delta = c1 - c0;
            double dist = delta.Length;
            if (dist < 1.0) return;

            Vector unit = delta / dist;

            // Choose perpendicular arch normal:
            // Prefer arching upward over the deck like modular patch cables; flip downward
            // only near the top F-row edge, or laterally when keys are vertically aligned.
            Vector normal;
            if (Math.Abs(unit.X) < 0.24)
            {
                double midX = (c0.X + c1.X) * 0.5;
                normal = midX > _stageSize.Width * 0.78 ? new Vector(-1, 0) : new Vector(1, 0);
            }
            else
            {
                Vector perpA = new(-unit.Y, unit.X);
                Vector perpB = new(unit.Y, -unit.X);
                bool nearTopEdge = Math.Min(c0.Y, c1.Y) < 76.0;
                normal = nearTopEdge
                    ? (perpA.Y >= perpB.Y ? perpA : perpB)
                    : (perpA.Y <= perpB.Y ? perpA : perpB);
            }

            double lift = Math.Clamp(dist * 0.28, 42.0, 96.0);
            double alongFactor = dist < 120.0 ? 0.14 : 0.22;

            Point cp1 = ClampToStage(c0 + normal * (lift * 1.12) + unit * (dist * alongFactor));
            Point cp2 = ClampToStage(c1 + normal * (lift * 1.12) - unit * (dist * alongFactor));

            Point pStart = AnchorOnInnerRim(srcRect, c0, cp1, inset: 5.5);
            Point pEnd = AnchorOnInnerRim(tgtRect, c1, cp2, inset: 5.0);

            Vector endTangent = pEnd - cp2;
            if (endTangent.Length < 1e-3) endTangent = pEnd - pStart;
            endTangent.Normalize();

            // Terminate the stroke cleanly inside the chevron notch so rounded caps never blunt the tip
            Point strokeEnd = pEnd - endTangent * 7.2;

            var curveGeometry = new PathGeometry();
            var curveFigure = new PathFigure { StartPoint = pStart, IsClosed = false, IsFilled = false };
            curveFigure.Segments.Add(new BezierSegment(cp1, cp2, strokeEnd, isStroked: true));
            curveGeometry.Figures.Add(curveFigure);
            curveGeometry.Freeze();

            // Contrast casing underneath so signal lines stay razor-sharp crossing keycap borders
            var casingPath = new Path
            {
                Data = curveGeometry,
                Stroke = _arcCasingBrush,
                StrokeThickness = isReferenceOnly ? 4.2 : 5.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            ArcCanvas.Children.Add(casingPath);

            // Primary crimson vector path
            var signalPath = new Path
            {
                Data = curveGeometry,
                Stroke = isReferenceOnly ? _arcReferenceStrokeBrush : _arcStrokeBrush,
                StrokeThickness = isReferenceOnly ? 1.8 : 2.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            if (isReferenceOnly)
            {
                signalPath.StrokeDashArray = ReferenceDash;
            }
            ArcCanvas.Children.Add(signalPath);

            // Precision origin pin at source keycap rim
            const double outerNodeDiameter = 8.5;
            var originRing = new Ellipse
            {
                Width = outerNodeDiameter,
                Height = outerNodeDiameter,
                Fill = _arcOriginFillBrush,
                Stroke = isReferenceOnly ? _arcReferenceStrokeBrush : _arcStrokeBrush,
                StrokeThickness = 2.0
            };
            Canvas.SetLeft(originRing, pStart.X - outerNodeDiameter * 0.5);
            Canvas.SetTop(originRing, pStart.Y - outerNodeDiameter * 0.5);
            ArcCanvas.Children.Add(originRing);

            const double innerDotDiameter = 3.0;
            var originDot = new Ellipse
            {
                Width = innerDotDiameter,
                Height = innerDotDiameter,
                Fill = isReferenceOnly ? _arcReferenceStrokeBrush : _arcStrokeBrush
            };
            Canvas.SetLeft(originDot, pStart.X - innerDotDiameter * 0.5);
            Canvas.SetTop(originDot, pStart.Y - innerDotDiameter * 0.5);
            ArcCanvas.Children.Add(originDot);

            // Sharp geometric chevron arrowhead at target keycap rim
            Vector perp = new(-endTangent.Y, endTangent.X);
            Point tip = pEnd;
            Point leftWing = pEnd - endTangent * 10.5 + perp * 4.8;
            Point notch = pEnd - endTangent * 7.8;
            Point rightWing = pEnd - endTangent * 10.5 - perp * 4.8;

            var arrowFigure = new PathFigure { StartPoint = tip, IsClosed = true, IsFilled = true };
            arrowFigure.Segments.Add(new LineSegment(leftWing, true));
            arrowFigure.Segments.Add(new LineSegment(notch, true));
            arrowFigure.Segments.Add(new LineSegment(rightWing, true));

            var arrowGeometry = new PathGeometry();
            arrowGeometry.Figures.Add(arrowFigure);
            arrowGeometry.Freeze();

            var arrowPath = new Path
            {
                Data = arrowGeometry,
                Fill = isReferenceOnly ? _arcReferenceStrokeBrush : _arcStrokeBrush,
                Stroke = _arcCasingBrush,
                StrokeThickness = 1.0,
                StrokeLineJoin = PenLineJoin.Round
            };
            ArcCanvas.Children.Add(arrowPath);
        }

        private Point ClampToStage(Point pt)
        {
            const double margin = 12.0;
            double maxX = Math.Max(margin, _stageSize.Width - margin);
            double maxY = Math.Max(margin, _stageSize.Height - margin);
            return new Point(Math.Clamp(pt.X, margin, maxX), Math.Clamp(pt.Y, margin, maxY));
        }

        private static Point AnchorOnInnerRim(Rect rect, Point center, Point toward, double inset)
        {
            Vector dir = toward - center;
            if (dir.Length < 1e-3) return center;
            dir.Normalize();

            double halfW = Math.Max(4.0, rect.Width * 0.5 - inset);
            double halfH = Math.Max(4.0, rect.Height * 0.5 - inset);

            double tx = Math.Abs(dir.X) > 1e-4 ? halfW / Math.Abs(dir.X) : double.PositiveInfinity;
            double ty = Math.Abs(dir.Y) > 1e-4 ? halfH / Math.Abs(dir.Y) : double.PositiveInfinity;
            double t = Math.Min(tx, ty);

            return center + dir * t;
        }

        private static SolidColorBrush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }

        private static DoubleCollection FreezeDash(params double[] values)
        {
            var collection = new DoubleCollection(values);
            collection.Freeze();
            return collection;
        }

        #endregion
    }
}
