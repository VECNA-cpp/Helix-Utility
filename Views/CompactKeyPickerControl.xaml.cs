using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using KeyRemap.Models;
using Path = System.Windows.Shapes.Path;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace KeyRemap.Views
{
    /// <summary>
    /// Compact CNC-styled floating visual keyboard overlay for picking a single key
    /// in Simple mode. Supports Standard TKL and All Keys layouts, live search filtering,
    /// current/disallowed visual states, and instant physical key capture.
    /// </summary>
    public partial class CompactKeyPickerControl : UserControl
    {
        private sealed class PickerKeyVisual
        {
            public required KeyCapSpec Spec { get; init; }
            public required Rect Bounds { get; init; }
            public required Button HostButton { get; init; }
            public required Border ActiveHalo { get; init; }
            public required Border OuterSkirt { get; init; }
            public required Border TopCap { get; init; }
            public required TranslateTransform CapTranslate { get; init; }
            public required Border FlashOverlay { get; init; }
            public required TextBlock PrimaryLegend { get; init; }
            public required string FullDisplayName { get; init; }
            public required string NormalizedSearchText { get; init; }
            public int LastVisualMask = -1;
        }

        private readonly Dictionary<Key, List<PickerKeyVisual>> _keyVisuals = new();
        private readonly HashSet<Key> _matchedKeys = new();

        private bool _isInitialized;
        private bool _suppressToggleEvents;
        private bool _showAllKeys;
        private bool? _builtShowAllKeys;

        private Key? _currentKey;
        private Key? _disallowedKey;
        private PickerKeyVisual? _hoveredVisual;
        private Key? _hoveredKey;

        private string _searchQuery = string.Empty;
        private Key? _topSearchMatch;
        private int _hiddenAllKeysMatchCount;
        private string? _inlineHint;

        private Ellipse? _ledCurrent;
        private Ellipse? _ledMode;

        // Cached XAML resource brushes
        private readonly Brush _wellFillBrush;
        private readonly Brush _wellStrokeBrush;
        private readonly Brush _dividerGrooveBrush;
        private readonly Brush _dividerHighlightBrush;
        private readonly Brush _deckLabelBrush;

        private readonly Brush _alphaCapBrush;
        private readonly Brush _modCapBrush;
        private readonly Brush _extCapBrush;
        private readonly Brush _hoverCapBrush;
        private readonly Brush _currentCapBrush;
        private readonly Brush _searchMatchCapBrush;
        private readonly Brush _disallowedCapBrush;

        private readonly Brush _skirtDefaultBrush;
        private readonly Brush _skirtCurrentBrush;
        private readonly Brush _skirtSearchBrush;

        private readonly Brush _borderAlphaBrush;
        private readonly Brush _borderModBrush;
        private readonly Brush _borderHoverBrush;
        private readonly Brush _borderCurrentBrush;
        private readonly Brush _borderCurrentHaloBrush;
        private readonly Brush _borderSearchMatchBrush;
        private readonly Brush _borderSearchTopHaloBrush;
        private readonly Brush _borderDisallowedBrush;

        private readonly Brush _topRimAlphaBrush;
        private readonly Brush _topRimModBrush;
        private readonly Brush _topRimHoverBrush;
        private readonly Brush _topRimCurrentBrush;
        private readonly Brush _topRimSearchBrush;
        private readonly Brush _topRimDisallowedBrush;

        private readonly Brush _legendPrimaryBrush;
        private readonly Brush _legendSecondaryBrush;
        private readonly Brush _legendSpaceBrush;
        private readonly Brush _legendWhiteBrush;
        private readonly Brush _legendDisallowedBrush;
        private readonly Brush _crimsonBrush;
        private readonly Brush _homingBarBrush;

        private readonly Style _keyCapButtonStyle;

        private static readonly Brush LedOffBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x34)));
        private static readonly Brush LedSilverBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x98, 0x9F, 0xAE)));
        private static readonly Brush StatusStripFillBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x18)));
        private static readonly Brush StatusStripBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x2C)));
        private static readonly Brush StatusTitleBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x7A, 0x80, 0x8E)));
        private static readonly Brush StatusSubBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x52, 0x56, 0x64)));
        private static readonly Brush FlashFillBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x2A, 0xF0, 0x38, 0x4F)));
        private static readonly Brush FooterMutedBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x8A, 0x90, 0x9E)));
        private static readonly Brush FooterHintCrimsonBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xF0, 0x38, 0x4F)));
        private static readonly FontFamily KeyLegendFont = new("Segoe UI Variable Text, Segoe UI");
        private static readonly FontFamily DeckMicroFont = new("Segoe UI Variable Text, Segoe UI");
        private static readonly Thickness BorderThin = new(1.0);
        private static readonly Thickness BorderMedium = new(1.25);
        private static readonly Thickness BorderActive = new(1.5);

        public bool IsPickerOpen { get; private set; }

        public event EventHandler<Key>? KeyPicked;
        public event EventHandler? Cancelled;

        public CompactKeyPickerControl()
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
            _currentCapBrush = (Brush)Resources["CurrentCapBrush"];
            _searchMatchCapBrush = (Brush)Resources["SearchMatchCapBrush"];
            _disallowedCapBrush = (Brush)Resources["DisallowedCapBrush"];

            _skirtDefaultBrush = (Brush)Resources["SkirtDefaultBrush"];
            _skirtCurrentBrush = (Brush)Resources["SkirtCurrentBrush"];
            _skirtSearchBrush = (Brush)Resources["SkirtSearchBrush"];

            _borderAlphaBrush = (Brush)Resources["BorderAlphaBrush"];
            _borderModBrush = (Brush)Resources["BorderModBrush"];
            _borderHoverBrush = (Brush)Resources["BorderHoverBrush"];
            _borderCurrentBrush = (Brush)Resources["BorderCurrentBrush"];
            _borderCurrentHaloBrush = (Brush)Resources["BorderCurrentHaloBrush"];
            _borderSearchMatchBrush = (Brush)Resources["BorderSearchMatchBrush"];
            _borderSearchTopHaloBrush = (Brush)Resources["BorderSearchTopHaloBrush"];
            _borderDisallowedBrush = (Brush)Resources["BorderDisallowedBrush"];

            _topRimAlphaBrush = (Brush)Resources["TopRimAlphaBrush"];
            _topRimModBrush = (Brush)Resources["TopRimModBrush"];
            _topRimHoverBrush = (Brush)Resources["TopRimHoverBrush"];
            _topRimCurrentBrush = (Brush)Resources["TopRimCurrentBrush"];
            _topRimSearchBrush = (Brush)Resources["TopRimSearchBrush"];
            _topRimDisallowedBrush = (Brush)Resources["TopRimDisallowedBrush"];

            _legendPrimaryBrush = (Brush)Resources["LegendPrimaryBrush"];
            _legendSecondaryBrush = (Brush)Resources["LegendSecondaryBrush"];
            _legendSpaceBrush = (Brush)Resources["LegendSpaceBrush"];
            _legendWhiteBrush = (Brush)Resources["LegendWhiteBrush"];
            _legendDisallowedBrush = (Brush)Resources["LegendDisallowedBrush"];
            _crimsonBrush = (Brush)Resources["CrimsonBrush"];
            _homingBarBrush = (Brush)Resources["HomingBarBrush"];

            _keyCapButtonStyle = (Style)Resources["PickerKeyCapButtonStyle"];

            _isInitialized = true;
            ApplyModeAndRebuild(showAllKeys: false);
        }

        #region Public API

        public void Open(string title, string subtitle, Key? currentKey, Key? disallowedKey, bool showAllKeys)
        {
            PickerTitleText.Text = string.IsNullOrWhiteSpace(title) ? "Select key" : title;
            PickerSubtitleText.Text = string.IsNullOrWhiteSpace(subtitle)
                ? "Click a key on the keyboard or press it on your real keyboard."
                : subtitle;

            _currentKey = currentKey.HasValue && currentKey.Value != Key.None ? currentKey : null;
            _disallowedKey = disallowedKey.HasValue && disallowedKey.Value != Key.None ? disallowedKey : null;
            _hoveredVisual = null;
            _hoveredKey = null;
            _inlineHint = null;
            _searchQuery = string.Empty;

            _suppressToggleEvents = true;
            try
            {
                SearchBox.Text = string.Empty;
                StandardToggle.IsChecked = !showAllKeys;
                AllKeysToggle.IsChecked = showAllKeys;
            }
            finally
            {
                _suppressToggleEvents = false;
            }

            if (_currentKey.HasValue)
            {
                CurrentKeyLegendText.Text = $"Current: {KeyDisplay.Format(_currentKey.Value)}";
                CurrentKeyLegendPanel.Visibility = Visibility.Visible;
            }
            else
            {
                CurrentKeyLegendPanel.Visibility = Visibility.Collapsed;
            }

            ApplyModeAndRebuild(showAllKeys);
            RecomputeSearchMatches();
            UpdateAllKeycapVisuals();
            UpdateStatusLeds();
            UpdateFooterStatus();

            IsPickerOpen = true;
            Visibility = Visibility.Visible;

            // Keep focus off SearchBox on open so physical keypresses are captured immediately
            if (SearchBox.IsKeyboardFocusWithin)
            {
                Keyboard.ClearFocus();
            }
            PickerCard.Focus();
        }

        public void Close()
        {
            if (!IsPickerOpen && Visibility != Visibility.Visible)
                return;

            IsPickerOpen = false;
            Visibility = Visibility.Collapsed;
            _hoveredVisual = null;
            _hoveredKey = null;
            _inlineHint = null;

            if (SearchBox.IsKeyboardFocusWithin)
            {
                Keyboard.ClearFocus();
            }

            Cancelled?.Invoke(this, EventArgs.Empty);
        }

        public bool HandlePhysicalKeyPress(Key key)
        {
            if (!IsPickerOpen)
                return false;

            if (SearchBox.IsKeyboardFocusWithin)
                return false;

            if (key == Key.None || key == Key.DeadCharProcessed || key == Key.ImeProcessed)
                return false;

            if (key == Key.Escape)
            {
                Close();
                return true;
            }

            FlashKeyCap(key);
            TrySelectKey(key);
            return true;
        }

        #endregion

        #region Selection & Search

        private void TrySelectKey(Key key)
        {
            if (key == Key.None) return;

            if (_disallowedKey.HasValue && key == _disallowedKey.Value)
            {
                _inlineHint = $"Choose a different key than {KeyDisplay.Format(key)}";
                UpdateFooterStatus();
                return;
            }

            IsPickerOpen = false;
            Visibility = Visibility.Collapsed;
            _hoveredVisual = null;
            _hoveredKey = null;
            _inlineHint = null;

            if (SearchBox.IsKeyboardFocusWithin)
            {
                Keyboard.ClearFocus();
            }

            KeyPicked?.Invoke(this, key);
        }

        private void RecomputeSearchMatches()
        {
            _matchedKeys.Clear();
            _topSearchMatch = null;
            _hiddenAllKeysMatchCount = 0;

            string query = _searchQuery;
            if (string.IsNullOrWhiteSpace(query))
                return;

            string normalizedQuery = NormalizeForSearch(query);

            int bestScore = -1;
            bool bestIsDisallowed = true;
            int bestNameLength = int.MaxValue;

            foreach (var kvp in _keyVisuals)
            {
                var visual = kvp.Value[0];
                int score = ScoreMatch(visual.Spec, visual.FullDisplayName, visual.NormalizedSearchText, query, normalizedQuery);
                if (score <= 0) continue;

                _matchedKeys.Add(kvp.Key);

                bool isDisallowed = _disallowedKey.HasValue && kvp.Key == _disallowedKey.Value;
                int nameLen = visual.FullDisplayName.Length;

                bool isBetter =
                    (bestIsDisallowed && !isDisallowed) ||
                    (bestIsDisallowed == isDisallowed && score > bestScore) ||
                    (bestIsDisallowed == isDisallowed && score == bestScore && nameLen < bestNameLength);

                if (isBetter)
                {
                    bestScore = score;
                    bestIsDisallowed = isDisallowed;
                    bestNameLength = nameLen;
                    _topSearchMatch = kvp.Key;
                }
            }

            // If Standard mode has no matches, check whether All Keys has matches so we can guide the user
            if (!_showAllKeys && _matchedKeys.Count == 0)
            {
                var hiddenSeen = new HashSet<Key>();
                foreach (var spec in KeyboardLayoutData.Keys)
                {
                    if (!spec.AllKeysOnly || spec.IsSecondaryInstance || !hiddenSeen.Add(spec.Key))
                        continue;

                    string fullName = KeyDisplay.Format(spec.Key);
                    string normalized = NormalizeForSearch($"{fullName} {spec.Legend} {spec.Key}");
                    if (ScoreMatch(spec, fullName, normalized, query, normalizedQuery) > 0)
                    {
                        _hiddenAllKeysMatchCount++;
                    }
                }
            }
        }

        private static int ScoreMatch(KeyCapSpec spec, string fullName, string normalizedSearchText, string query, string normalizedQuery)
        {
            if (string.Equals(spec.Legend, query, StringComparison.OrdinalIgnoreCase)
                || string.Equals(fullName, query, StringComparison.OrdinalIgnoreCase))
            {
                return 5;
            }

            if (string.Equals(spec.Key.ToString(), query, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrEmpty(normalizedQuery) && string.Equals(NormalizeForSearch(fullName), normalizedQuery, StringComparison.Ordinal)))
            {
                return 4;
            }

            if (fullName.StartsWith(query, StringComparison.OrdinalIgnoreCase)
                || spec.Legend.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            {
                return 3;
            }

            string[] tokens = fullName.Split(new[] { ' ', '-', '/', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens)
            {
                if (token.StartsWith(query, StringComparison.OrdinalIgnoreCase))
                    return 2;
            }

            if (fullName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || spec.Legend.Contains(query, StringComparison.OrdinalIgnoreCase)
                || spec.Key.ToString().Contains(query, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrEmpty(normalizedQuery) && normalizedSearchText.Contains(normalizedQuery, StringComparison.Ordinal)))
            {
                return 1;
            }

            return 0;
        }

        private static string NormalizeForSearch(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;

            Span<char> buffer = input.Length <= 128 ? stackalloc char[input.Length] : new char[input.Length];
            int count = 0;
            foreach (char ch in input)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    buffer[count++] = char.ToLowerInvariant(ch);
                }
            }
            return new string(buffer[..count]);
        }

        #endregion

        #region UI Events

        private void ScrimBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Close();
            e.Handled = true;
        }

        private void ClosePickerButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void StandardToggle_Checked(object sender, RoutedEventArgs e)
        {
            if (!_isInitialized || _suppressToggleEvents) return;
            SwitchDeckMode(showAllKeys: false);
        }

        private void AllKeysToggle_Checked(object sender, RoutedEventArgs e)
        {
            if (!_isInitialized || _suppressToggleEvents) return;
            SwitchDeckMode(showAllKeys: true);
        }

        private void SwitchDeckMode(bool showAllKeys)
        {
            _inlineHint = null;
            ApplyModeAndRebuild(showAllKeys);
            RecomputeSearchMatches();
            UpdateAllKeycapVisuals();
            UpdateStatusLeds();
            UpdateFooterStatus();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isInitialized || _suppressToggleEvents) return;

            _searchQuery = SearchBox.Text?.Trim() ?? string.Empty;
            _inlineHint = null;
            RecomputeSearchMatches();
            UpdateAllKeycapVisuals();
            UpdateFooterStatus();
        }

        private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                if (_topSearchMatch.HasValue)
                {
                    FlashKeyCap(_topSearchMatch.Value);
                    TrySelectKey(_topSearchMatch.Value);
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (!string.IsNullOrEmpty(SearchBox.Text))
                {
                    SearchBox.Text = string.Empty;
                    PickerCard.Focus();
                }
                else
                {
                    Close();
                }
                e.Handled = true;
            }
        }

        #endregion

        #region Board & Keycap Construction

        private void ApplyModeAndRebuild(bool showAllKeys)
        {
            _showAllKeys = showAllKeys;
            PickerCard.MaxWidth = showAllKeys ? 940.0 : 820.0;
            BoardViewbox.MaxHeight = showAllKeys ? 330.0 : 270.0;

            if (_builtShowAllKeys == showAllKeys && _keyVisuals.Count > 0)
                return;

            _builtShowAllKeys = showAllKeys;

            Size stageSize = KeyboardLayoutData.GetStageSize(showAllKeys);
            BoardStage.Width = stageSize.Width;
            BoardStage.Height = stageSize.Height;
            ChassisCanvas.Width = stageSize.Width;
            ChassisCanvas.Height = stageSize.Height;
            KeysCanvas.Width = stageSize.Width;
            KeysCanvas.Height = stageSize.Height;

            ChassisCanvas.Children.Clear();
            KeysCanvas.Children.Clear();
            _keyVisuals.Clear();
            _hoveredVisual = null;
            _hoveredKey = null;

            BuildChassis(showAllKeys);
            BuildKeycaps(showAllKeys);
        }

        private void BuildChassis(bool showAll)
        {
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

            ChassisCanvas.Children.Add(BuildInvertedTArrowWell());

            Rect badgeRect = showAll
                ? KeyboardLayoutData.GetKeyRect(new KeyCapSpec(Key.None, string.Empty, 19.0, KeyboardLayoutData.Row0Y, 4.0, KeyboardLayoutData.Row0H))
                : KeyboardLayoutData.GetKeyRect(new KeyCapSpec(Key.None, string.Empty, 15.5, KeyboardLayoutData.Row0Y, 3.0, KeyboardLayoutData.Row0H));

            var statusStrip = BuildHardwareStatusStrip(badgeRect, showAll);
            Canvas.SetLeft(statusStrip, badgeRect.Left);
            Canvas.SetTop(statusStrip, badgeRect.Top);
            ChassisCanvas.Children.Add(statusStrip);

            if (!showAll) return;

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
            _ledCurrent = new Ellipse { Width = 5, Height = 5, Fill = LedOffBrush };
            _ledMode = new Ellipse { Width = 5, Height = 5, Margin = new Thickness(6, 0, 0, 0), Fill = LedOffBrush };
            ledPanel.Children.Add(_ledCurrent);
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

        private void BuildKeycaps(bool showAll)
        {
            foreach (var spec in KeyboardLayoutData.Keys)
            {
                if (spec.AllKeysOnly && !showAll) continue;

                var visual = CreateKeyCapVisual(spec);
                if (!_keyVisuals.TryGetValue(spec.Key, out var list))
                {
                    list = new List<PickerKeyVisual>(1);
                    _keyVisuals[spec.Key] = list;
                }
                list.Add(visual);

                Canvas.SetLeft(visual.HostButton, visual.Bounds.Left);
                Canvas.SetTop(visual.HostButton, visual.Bounds.Top);
                KeysCanvas.Children.Add(visual.HostButton);
            }
        }

        private PickerKeyVisual CreateKeyCapVisual(KeyCapSpec spec)
        {
            var rect = KeyboardLayoutData.GetKeyRect(spec);
            var capTranslate = new TranslateTransform(0, 0);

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

            var legendHost = new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Margin = new Thickness(4.5, 2, 4.5, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = primaryLegend,
                IsHitTestVisible = false
            };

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
            capContentGrid.Children.Add(legendHost);

            if (spec.HasHomingBar)
            {
                capContentGrid.Children.Add(new Border
                {
                    Width = 10,
                    Height = 1.5,
                    CornerRadius = new CornerRadius(0.75),
                    Background = _homingBarBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 5.5),
                    IsHitTestVisible = false
                });
            }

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
                BorderBrush = _borderCurrentHaloBrush,
                BorderThickness = new Thickness(1.5),
                Opacity = 0,
                IsHitTestVisible = false
            };

            var rootGrid = new Grid();
            rootGrid.Children.Add(activeHalo);
            rootGrid.Children.Add(outerSkirt);

            string fullName = KeyDisplay.Format(spec.Key);
            var button = new Button
            {
                Style = _keyCapButtonStyle,
                Width = rect.Width,
                Height = rect.Height,
                Tag = spec.Key,
                ToolTip = fullName,
                Content = rootGrid
            };
            AutomationProperties.SetName(button, fullName);

            var visual = new PickerKeyVisual
            {
                Spec = spec,
                Bounds = rect,
                HostButton = button,
                ActiveHalo = activeHalo,
                OuterSkirt = outerSkirt,
                TopCap = topCap,
                CapTranslate = capTranslate,
                FlashOverlay = flashOverlay,
                PrimaryLegend = primaryLegend,
                FullDisplayName = fullName,
                NormalizedSearchText = NormalizeForSearch($"{fullName} {spec.Legend} {spec.Key}")
            };

            button.PreviewMouseLeftButtonDown += (_, _) =>
            {
                if (!(_disallowedKey.HasValue && spec.Key == _disallowedKey.Value))
                {
                    AnimateCapTravel(visual, 2.0, 45);
                }
            };
            button.PreviewMouseLeftButtonUp += (_, _) => AnimateCapTravel(visual, 0.0, 110);
            button.Click += (_, _) => TrySelectKey(spec.Key);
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

        private static void AnimateCapTravel(PickerKeyVisual visual, double targetY, double durationMs)
        {
            var anim = new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            visual.CapTranslate.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        private void FlashKeyCap(Key key)
        {
            if (key == Key.None || !_keyVisuals.TryGetValue(key, out var visuals))
                return;

            foreach (var visual in visuals)
            {
                var pressAnim = new DoubleAnimationUsingKeyFrames
                {
                    Duration = TimeSpan.FromMilliseconds(180),
                    FillBehavior = FillBehavior.Stop
                };
                pressAnim.KeyFrames.Add(new EasingDoubleKeyFrame(2.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(50)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
                pressAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
                visual.CapTranslate.BeginAnimation(TranslateTransform.YProperty, pressAnim);

                var flashAnim = new DoubleAnimationUsingKeyFrames
                {
                    Duration = TimeSpan.FromMilliseconds(220),
                    FillBehavior = FillBehavior.Stop
                };
                flashAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(40))));
                flashAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
                visual.FlashOverlay.BeginAnimation(OpacityProperty, flashAnim);
            }
        }

        #endregion

        #region Visual State & Footer Sync

        private void HandleKeyMouseEnter(PickerKeyVisual visual)
        {
            _hoveredVisual = visual;
            _hoveredKey = visual.Spec.Key;
            if (!(_disallowedKey.HasValue && _hoveredKey == _disallowedKey.Value))
            {
                _inlineHint = null;
            }
            UpdateAllKeycapVisuals();
            UpdateFooterStatus();
        }

        private void HandleKeyMouseLeave(PickerKeyVisual visual)
        {
            AnimateCapTravel(visual, 0.0, 110);

            if (_hoveredVisual == visual)
            {
                _hoveredVisual = null;
                _hoveredKey = null;
                UpdateAllKeycapVisuals();
                UpdateFooterStatus();
            }
        }

        private void UpdateAllKeycapVisuals()
        {
            bool hasSearch = !string.IsNullOrWhiteSpace(_searchQuery);

            foreach (var kvp in _keyVisuals)
            {
                Key key = kvp.Key;
                bool isCurrent = _currentKey.HasValue && key == _currentKey.Value;
                bool isDisallowed = _disallowedKey.HasValue && key == _disallowedKey.Value;
                bool isSearchMatch = hasSearch && _matchedKeys.Contains(key);
                bool isTopSearchMatch = hasSearch && _topSearchMatch.HasValue && key == _topSearchMatch.Value;

                int baseMask =
                    (isDisallowed ? 1 : 0) |
                    (isCurrent ? 2 : 0) |
                    (hasSearch ? 4 : 0) |
                    (isSearchMatch ? 8 : 0) |
                    (isTopSearchMatch ? 16 : 0);

                foreach (var visual in kvp.Value)
                {
                    bool isHovered = _hoveredVisual == visual;
                    int mask = baseMask | (isHovered ? 32 : 0);
                    if (visual.LastVisualMask == mask)
                        continue;

                    visual.LastVisualMask = mask;

                    if (isDisallowed)
                    {
                        visual.HostButton.Opacity = 0.32;
                        visual.HostButton.ToolTip = "Same as source key";
                        visual.ActiveHalo.Opacity = 0.0;
                        visual.OuterSkirt.Background = _skirtDefaultBrush;
                        visual.OuterSkirt.BorderBrush = _borderDisallowedBrush;
                        visual.OuterSkirt.BorderThickness = BorderThin;
                        visual.TopCap.Background = _disallowedCapBrush;
                        visual.TopCap.BorderBrush = _topRimDisallowedBrush;
                        visual.PrimaryLegend.Foreground = _legendDisallowedBrush;
                        continue;
                    }

                    visual.HostButton.ToolTip = isCurrent
                        ? $"{visual.FullDisplayName} (Current)"
                        : visual.FullDisplayName;

                    if (hasSearch && !isSearchMatch)
                    {
                        bool isAlpha = visual.Spec.Kind == KeyCapKind.Alpha;
                        visual.HostButton.Opacity = isHovered ? 0.58 : 0.28;
                        visual.ActiveHalo.Opacity = 0.0;
                        visual.OuterSkirt.Background = _skirtDefaultBrush;
                        visual.OuterSkirt.BorderBrush = isAlpha ? _borderAlphaBrush : _borderModBrush;
                        visual.OuterSkirt.BorderThickness = BorderThin;
                        visual.TopCap.Background = ResolveDefaultCapBrush(visual.Spec.Kind);
                        visual.TopCap.BorderBrush = isAlpha ? _topRimAlphaBrush : _topRimModBrush;
                        visual.PrimaryLegend.Foreground = ResolveDefaultLegendBrush(visual.Spec.Kind);
                        continue;
                    }

                    visual.HostButton.Opacity = 1.0;

                    if (isSearchMatch)
                    {
                        visual.ActiveHalo.BorderBrush = isCurrent ? _borderCurrentHaloBrush : _borderSearchTopHaloBrush;
                        visual.ActiveHalo.Opacity = isTopSearchMatch ? 1.0 : 0.0;
                        visual.OuterSkirt.Background = isCurrent ? _skirtCurrentBrush : _skirtSearchBrush;
                        visual.OuterSkirt.BorderBrush = _borderSearchMatchBrush;
                        visual.OuterSkirt.BorderThickness = BorderActive;
                        visual.TopCap.Background = isCurrent ? _currentCapBrush : _searchMatchCapBrush;
                        visual.TopCap.BorderBrush = _topRimSearchBrush;
                        visual.PrimaryLegend.Foreground = _legendWhiteBrush;
                    }
                    else if (isCurrent)
                    {
                        visual.ActiveHalo.BorderBrush = _borderCurrentHaloBrush;
                        visual.ActiveHalo.Opacity = 1.0;
                        visual.OuterSkirt.Background = _skirtCurrentBrush;
                        visual.OuterSkirt.BorderBrush = _borderCurrentBrush;
                        visual.OuterSkirt.BorderThickness = BorderActive;
                        visual.TopCap.Background = _currentCapBrush;
                        visual.TopCap.BorderBrush = _topRimCurrentBrush;
                        visual.PrimaryLegend.Foreground = _legendWhiteBrush;
                    }
                    else if (isHovered)
                    {
                        visual.ActiveHalo.Opacity = 0.0;
                        visual.OuterSkirt.Background = _skirtDefaultBrush;
                        visual.OuterSkirt.BorderBrush = _borderHoverBrush;
                        visual.OuterSkirt.BorderThickness = BorderMedium;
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
            if (_ledCurrent != null)
            {
                _ledCurrent.Fill = _currentKey.HasValue ? _crimsonBrush : LedOffBrush;
            }
            if (_ledMode != null)
            {
                _ledMode.Fill = _showAllKeys ? LedSilverBrush : LedOffBrush;
            }
        }

        private void UpdateFooterStatus()
        {
            if (!string.IsNullOrWhiteSpace(_inlineHint))
            {
                FooterStatusIcon.Symbol = SymbolRegular.Warning20;
                FooterStatusIcon.Foreground = FooterHintCrimsonBrush;
                FooterPrefixText.Text = _inlineHint;
                FooterPrefixText.Foreground = FooterHintCrimsonBrush;
                FooterHighlightText.Visibility = Visibility.Collapsed;
                return;
            }

            if (_hoveredKey.HasValue && _hoveredKey.Value != Key.None)
            {
                if (_disallowedKey.HasValue && _hoveredKey.Value == _disallowedKey.Value)
                {
                    FooterStatusIcon.Symbol = SymbolRegular.Prohibited20;
                    FooterStatusIcon.Foreground = FooterMutedBrush;
                    FooterPrefixText.Text = $"{KeyDisplay.Format(_hoveredKey.Value)} — same as source key";
                    FooterPrefixText.Foreground = FooterMutedBrush;
                    FooterHighlightText.Visibility = Visibility.Collapsed;
                    return;
                }

                FooterStatusIcon.Symbol = SymbolRegular.Keyboard20;
                FooterStatusIcon.Foreground = FooterMutedBrush;
                FooterPrefixText.Text = "Hovering:";
                FooterPrefixText.Foreground = FooterMutedBrush;
                FooterHighlightText.Text = KeyDisplay.Format(_hoveredKey.Value);
                FooterHighlightText.Visibility = Visibility.Visible;
                return;
            }

            if (!string.IsNullOrWhiteSpace(_searchQuery))
            {
                FooterStatusIcon.Symbol = SymbolRegular.Search20;
                FooterStatusIcon.Foreground = FooterMutedBrush;
                FooterPrefixText.Foreground = FooterMutedBrush;

                if (_topSearchMatch.HasValue)
                {
                    string matchWord = _matchedKeys.Count == 1 ? "match" : "matches";
                    FooterPrefixText.Text = $"{_matchedKeys.Count} {matchWord} — press Enter to select";
                    FooterHighlightText.Text = KeyDisplay.Format(_topSearchMatch.Value);
                    FooterHighlightText.Visibility = Visibility.Visible;
                }
                else if (_hiddenAllKeysMatchCount > 0)
                {
                    string matchWord = _hiddenAllKeysMatchCount == 1 ? "match" : "matches";
                    FooterPrefixText.Text = $"No matches in Standard — switch to All Keys ({_hiddenAllKeysMatchCount} {matchWord})";
                    FooterHighlightText.Visibility = Visibility.Collapsed;
                }
                else
                {
                    FooterPrefixText.Text = $"No keys matching “{_searchQuery}”";
                    FooterHighlightText.Visibility = Visibility.Collapsed;
                }
                return;
            }

            FooterStatusIcon.Symbol = SymbolRegular.Keyboard20;
            FooterStatusIcon.Foreground = FooterMutedBrush;
            FooterPrefixText.Text = "Press any physical key to select immediately";
            FooterPrefixText.Foreground = FooterMutedBrush;
            FooterHighlightText.Visibility = Visibility.Collapsed;
        }

        private static SolidColorBrush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }

        #endregion
    }
}
