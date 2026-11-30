using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KeyRemap.Models;
using KeyRemap.ViewModels;
using Wpf.Ui.Controls;

namespace KeyRemap.Views
{
    public partial class RemapDialog : FluentWindow, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public ObservableCollection<RemapEntry> EditableRemaps { get; } = new();

        private IEnumerable<KeyDisplay>? _availableKeys;
        public IEnumerable<KeyDisplay> AvailableKeys
        {
            get => _availableKeys ?? Enumerable.Empty<KeyDisplay>();
            set
            {
                _availableKeys = value;
                OnPropertyChanged();
            }
        }

        private Key? _activeSourceKey;
        public Key? ActiveSourceKey
        {
            get => _activeSourceKey;
            private set
            {
                if (_activeSourceKey != value)
                {
                    _activeSourceKey = value;
                    OnPropertyChanged();
                }
            }
        }

        private Key? _highlightedChipKey;
        public Key? HighlightedChipKey
        {
            get => _highlightedChipKey;
            private set
            {
                if (_highlightedChipKey != value)
                {
                    _highlightedChipKey = value;
                    OnPropertyChanged();
                }
            }
        }

        private readonly RemapLayout? _editingLayout;
        private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(2.4) };

        private KeyboardSelectionPhase _phase = KeyboardSelectionPhase.PickingSource;
        private Key? _selectedSourceKey;
        private Key? _hoveredBoardKey;
        private Key? _hoveredChipSourceKey;
        private bool _isListening;
        private bool _isSimpleMode;
        private bool _syncingDeck;
        private bool _syncingBoardToggle;
        private bool _syncingViewMode;
        private RemapEntry? _pickingEntry;
        private bool _pickingSourceSlot;

        private const string BoardFooterTip =
            "Tip: Click a key on the board, then click its replacement — or press Listen to type keys.";
        private const string SimpleFooterTip =
            "Tip: Click a key slot to choose from the compact keyboard, or press the physical key.";

        private string? _transientNotice;
        private NoticeKind _transientNoticeKind = NoticeKind.None;

        private DependencyPropertyDescriptor? _showAllKeysDesc;
        private DependencyPropertyDescriptor? _highlightedPairDesc;
        private DependencyPropertyDescriptor? _selectedTargetDesc;
        private DependencyPropertyDescriptor? _selectedSourceDesc;
        private DependencyPropertyDescriptor? _selectionPhaseDesc;

        private enum NoticeKind { None, Success, Error }
        private enum KeyCapVisualState { Inactive, ActiveSlot, Locked, Preview, ExistingPreview, Warning }

        // Frozen Helix palette brushes for zero allocation during hover/state updates
        private static readonly SolidColorBrush ActiveSlotBg = Freeze("#261B1F");
        private static readonly SolidColorBrush ActiveSlotBorder = Freeze("#D8F0384F");
        private static readonly SolidColorBrush ActiveSlotFg = Freeze("#FFB8BFC9");

        private static readonly SolidColorBrush PreviewBg = Freeze("#311D24");
        private static readonly SolidColorBrush PreviewBorder = Freeze("#FFF0384F");
        private static readonly SolidColorBrush PreviewFg = Freeze("#FFFFFFFF");

        private static readonly SolidColorBrush LockedBg = Freeze("#2B2B32");
        private static readonly SolidColorBrush LockedBorder = Freeze("#4AFFFFFF");
        private static readonly SolidColorBrush LockedFg = Freeze("#FFF5F7FA");

        private static readonly SolidColorBrush ExistingPreviewBg = Freeze("#231A1E");
        private static readonly SolidColorBrush ExistingPreviewBorder = Freeze("#80F0384F");
        private static readonly SolidColorBrush ExistingPreviewFg = Freeze("#FFDCE0E8");

        private static readonly SolidColorBrush WarningBg = Freeze("#26191D");
        private static readonly SolidColorBrush WarningBorder = Freeze("#66F0384F");
        private static readonly SolidColorBrush WarningFg = Freeze("#FFF06478");

        private static readonly SolidColorBrush InactiveBg = Freeze("#18181C");
        private static readonly SolidColorBrush InactiveBorder = Freeze("#1FFFFFFF");
        private static readonly SolidColorBrush InactiveFg = Freeze("#5AFFFFFF");

        private static readonly SolidColorBrush ArrowMutedBrush = Freeze("#52FFFFFF");
        private static readonly SolidColorBrush ArrowCrimsonBrush = Freeze("#FFF0384F");
        private static readonly SolidColorBrush ArrowSoftCrimsonBrush = Freeze("#BBF0384F");

        private static readonly SolidColorBrush Step1BadgeBg = Freeze("#26262C");
        private static readonly SolidColorBrush Step1BadgeBorder = Freeze("#22FFFFFF");
        private static readonly SolidColorBrush Step1BadgeFg = Freeze("#FFB8BFC9");

        private static readonly SolidColorBrush Step2BadgeBg = Freeze("#2F1A22");
        private static readonly SolidColorBrush Step2BadgeBorder = Freeze("#70F0384F");
        private static readonly SolidColorBrush Step2BadgeFg = Freeze("#FFFF6E81");

        private static readonly SolidColorBrush LedOffBrush = Freeze("#4DFFFFFF");
        private static readonly SolidColorBrush LedOnBrush = Freeze("#FFF0384F");

        private static readonly SolidColorBrush NoticeErrorBrush = Freeze("#FFF0384F");
        private static readonly SolidColorBrush NoticeSuccessBrush = Freeze("#FF6CCB5F");

        private static SolidColorBrush Freeze(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        /// <summary>Opens a fresh dialog for creating a new named layout with key remaps.</summary>
        public static RemapDialog ForNewLayout() => new RemapDialog(editingLayout: null);

        /// <summary>Opens an edit-only dialog for modifying the key remaps of a specific saved layout.</summary>
        public static RemapDialog ForEditLayout(RemapLayout layout) => new RemapDialog(editingLayout: layout);

        private RemapDialog(RemapLayout? editingLayout)
        {
            InitializeComponent();
            _editingLayout = editingLayout;

            if (_editingLayout != null)
            {
                // Edit-only mode for a specific layout (no layout name input)
                string title = $"Edit “{_editingLayout.Name}”";
                DialogTitleBar.Title = title;
                Title = title;
                HeaderTitle.Text = title;
                HeaderSubtitle.Text = "Click any key on the board to add, rebind, or remove remaps for this layout.";
                PrimaryActionButton.Content = "Save";

                NewLayoutNamePanel.Visibility = Visibility.Collapsed;

                foreach (var remap in _editingLayout.Remaps)
                {
                    EditableRemaps.Add(new RemapEntry
                    {
                        SourceKey = remap.SourceKey,
                        TargetKey = remap.TargetKey
                    });
                }
            }
            else
            {
                // Create-only mode (inline layout name input, no layout switcher)
                DialogTitleBar.Title = "Remap keys";
                Title = "Remap keys";
                HeaderTitle.Text = "Remap keys";
                HeaderSubtitle.Text = "Name your layout and click any key on the board to remap it.";
                PrimaryActionButton.Content = "Create layout";

                NewLayoutNamePanel.Visibility = Visibility.Visible;

                Loaded += (_, _) =>
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                    {
                        NewLayoutNameBox.Focus();
                        Keyboard.Focus(NewLayoutNameBox);
                    }));
                };
            }

            EditableRemaps.CollectionChanged += EditableRemaps_CollectionChanged;
            RemapChipsControl.ItemsSource = EditableRemaps;
            SimpleView.BindRemaps(EditableRemaps);

            KeyboardDeck.Remaps = EditableRemaps;
            KeyboardDeck.SelectionPhase = KeyboardSelectionPhase.PickingSource;
            KeyboardDeck.SelectedSourceKey = null;
            KeyboardDeck.SelectedTargetKey = null;
            KeyboardDeck.HighlightedPairSourceKey = null;
            KeyboardDeck.ShowAllKeys = false;

            AttachDeckPropertyListeners();

            _noticeTimer.Tick += (_, _) =>
            {
                _noticeTimer.Stop();
                _transientNotice = null;
                _transientNoticeKind = NoticeKind.None;
                UpdateComposerVisuals();
            };

            PreviewKeyDown += RemapDialog_PreviewKeyDown;
            Closed += RemapDialog_Closed;

            UpdateAvailableKeys();
            UpdateDockState();
            UpdateComposerVisuals();
            UpdateViewModeCopy();
            KeyboardDeck.RefreshMappings();
            SimpleView.RefreshRows();
        }

        private void AttachDeckPropertyListeners()
        {
            _showAllKeysDesc = DependencyPropertyDescriptor.FromProperty(
                VisualKeyboardControl.ShowAllKeysProperty, typeof(VisualKeyboardControl));
            _showAllKeysDesc?.AddValueChanged(KeyboardDeck, OnDeckShowAllKeysChanged);

            _highlightedPairDesc = DependencyPropertyDescriptor.FromProperty(
                VisualKeyboardControl.HighlightedPairSourceKeyProperty, typeof(VisualKeyboardControl));
            _highlightedPairDesc?.AddValueChanged(KeyboardDeck, OnDeckHighlightedPairChanged);

            _selectedTargetDesc = DependencyPropertyDescriptor.FromProperty(
                VisualKeyboardControl.SelectedTargetKeyProperty, typeof(VisualKeyboardControl));
            _selectedTargetDesc?.AddValueChanged(KeyboardDeck, OnDeckSelectedTargetChanged);

            _selectedSourceDesc = DependencyPropertyDescriptor.FromProperty(
                VisualKeyboardControl.SelectedSourceKeyProperty, typeof(VisualKeyboardControl));
            _selectedSourceDesc?.AddValueChanged(KeyboardDeck, OnDeckSelectionStateChanged);

            _selectionPhaseDesc = DependencyPropertyDescriptor.FromProperty(
                VisualKeyboardControl.SelectionPhaseProperty, typeof(VisualKeyboardControl));
            _selectionPhaseDesc?.AddValueChanged(KeyboardDeck, OnDeckSelectionStateChanged);
        }

        private void RemapDialog_Closed(object? sender, EventArgs e)
        {
            _noticeTimer.Stop();
            _showAllKeysDesc?.RemoveValueChanged(KeyboardDeck, OnDeckShowAllKeysChanged);
            _highlightedPairDesc?.RemoveValueChanged(KeyboardDeck, OnDeckHighlightedPairChanged);
            _selectedTargetDesc?.RemoveValueChanged(KeyboardDeck, OnDeckSelectedTargetChanged);
            _selectedSourceDesc?.RemoveValueChanged(KeyboardDeck, OnDeckSelectionStateChanged);
            _selectionPhaseDesc?.RemoveValueChanged(KeyboardDeck, OnDeckSelectionStateChanged);
        }

        private void OnDeckShowAllKeysChanged(object? sender, EventArgs e)
        {
            if (_syncingBoardToggle) return;
            _syncingBoardToggle = true;
            try
            {
                bool showAll = KeyboardDeck.ShowAllKeys;
                AllKeysModeButton.IsChecked = showAll;
                StandardModeButton.IsChecked = !showAll;
                UpdateAvailableKeys();
            }
            finally
            {
                _syncingBoardToggle = false;
            }
        }

        private void OnDeckHighlightedPairChanged(object? sender, EventArgs e)
        {
            HighlightedChipKey = KeyboardDeck.HighlightedPairSourceKey;
        }

        private void OnDeckSelectedTargetChanged(object? sender, EventArgs e)
        {
            if (_syncingDeck) return;
            UpdateComposerVisuals();
        }

        private void OnDeckSelectionStateChanged(object? sender, EventArgs e)
        {
            if (_syncingDeck) return;
            _selectedSourceKey = KeyboardDeck.SelectedSourceKey;
            _phase = KeyboardDeck.SelectionPhase;
            ActiveSourceKey = _selectedSourceKey;
            UpdateComposerVisuals();
        }

        // ============ Board View Toggle (Standard / All Keys) ============

        private void StandardModeButton_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncingBoardToggle || KeyboardDeck == null) return;
            _syncingBoardToggle = true;
            try
            {
                KeyboardDeck.ShowAllKeys = false;
                UpdateAvailableKeys();
            }
            finally
            {
                _syncingBoardToggle = false;
            }
        }

        private void AllKeysModeButton_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncingBoardToggle || KeyboardDeck == null) return;
            _syncingBoardToggle = true;
            try
            {
                KeyboardDeck.ShowAllKeys = true;
                UpdateAvailableKeys();
            }
            finally
            {
                _syncingBoardToggle = false;
            }
        }

        // ============ Visual Keyboard Events ============

        private void KeyboardDeck_KeyClicked(object? sender, Key key)
        {
            if (IsTypingInTextInput())
            {
                Keyboard.ClearFocus();
            }
            HandleKeySelected(key, fromPhysicalKeyboard: false);
        }

        private void KeyboardDeck_KeyHovered(object? sender, Key? hoveredKey)
        {
            _hoveredBoardKey = hoveredKey;
            UpdateComposerVisuals();
        }

        // ============ Core 2-Step Remap State Machine ============

        private void HandleKeySelected(Key key, bool fromPhysicalKeyboard)
        {
            if (key == Key.None) return;

            if (fromPhysicalKeyboard)
            {
                KeyboardDeck.FlashPhysicalKey(key);
            }

            if (_phase != KeyboardSelectionPhase.PickingTarget || !_selectedSourceKey.HasValue)
            {
                EnterPickingTarget(key);
                return;
            }

            Key sourceKey = _selectedSourceKey.Value;

            // Edge case: same key as source and target -> subtle non-jarring inline hint
            if (key == sourceKey)
            {
                ShowTransientNotice(
                    $"Pick a different target key than {KeyDisplay.Format(sourceKey)}.",
                    NoticeKind.Error);
                return;
            }

            // Upsert in place if sourceKey is already mapped (no duplicates!)
            var existing = FindRemapBySource(sourceKey);
            bool updatedExisting = existing != null;

            if (existing != null)
            {
                existing.TargetKey = key;
                UpdateAvailableKeys();
                KeyboardDeck.RefreshMappings();
            }
            else
            {
                EditableRemaps.Add(new RemapEntry
                {
                    SourceKey = sourceKey,
                    TargetKey = key
                });
                RemapChipsScroller.ScrollToBottom();
            }

            // Tactile visual celebration on the board
            KeyboardDeck.FlashPhysicalKey(sourceKey);
            KeyboardDeck.FlashPhysicalKey(key);

            string verb = updatedExisting ? "Updated" : "Mapped";
            ReturnToPickingSource();
            ShowTransientNotice(
                $"{verb} {KeyDisplay.Format(sourceKey)} → {KeyDisplay.Format(key)}",
                NoticeKind.Success);
        }

        private void EnterPickingTarget(Key sourceKey)
        {
            ClearTransientNotice();
            _selectedSourceKey = sourceKey;
            _phase = KeyboardSelectionPhase.PickingTarget;
            ActiveSourceKey = sourceKey;

            SyncSelectionToDeck();
            UpdateComposerVisuals();
        }

        private void ReturnToPickingSource()
        {
            _selectedSourceKey = null;
            _phase = KeyboardSelectionPhase.PickingSource;
            ActiveSourceKey = null;

            SyncSelectionToDeck();
            UpdateComposerVisuals();
        }

        private void SyncSelectionToDeck()
        {
            _syncingDeck = true;
            try
            {
                KeyboardDeck.SelectedSourceKey = _selectedSourceKey;
                KeyboardDeck.SelectedTargetKey = null;
                KeyboardDeck.SelectionPhase = _phase;
            }
            finally
            {
                _syncingDeck = false;
            }
        }

        private RemapEntry? FindRemapBySource(Key sourceKey)
        {
            for (int i = 0; i < EditableRemaps.Count; i++)
            {
                if (EditableRemaps[i].SourceKey == sourceKey)
                    return EditableRemaps[i];
            }
            return null;
        }

        private void ShowTransientNotice(string message, NoticeKind kind)
        {
            _noticeTimer.Stop();
            _transientNotice = message;
            _transientNoticeKind = kind;
            UpdateComposerVisuals();
            _noticeTimer.Start();
        }

        private void ClearTransientNotice()
        {
            _noticeTimer.Stop();
            _transientNotice = null;
            _transientNoticeKind = NoticeKind.None;
        }

        // ============ Live Composer Visual Synchronization ============

        private void UpdateComposerVisuals()
        {
            if (ComposerBar == null) return;

            bool isStep2 = _phase == KeyboardSelectionPhase.PickingTarget && _selectedSourceKey.HasValue;

            if (!isStep2)
            {
                // STEP 1: PickingSource
                StepBadgeText.Text = "STEP 1";
                StepBadgeBorder.Background = Step1BadgeBg;
                StepBadgeBorder.BorderBrush = Step1BadgeBorder;
                StepBadgeText.Foreground = Step1BadgeFg;

                RemoveSelectedButton.Visibility = Visibility.Collapsed;
                CancelStepButton.Visibility = Visibility.Collapsed;
                ComposerActionsDivider.Visibility = Visibility.Collapsed;

                if (_hoveredBoardKey is Key hoveredKey)
                {
                    string hoveredName = KeyDisplay.Format(hoveredKey);
                    var existing = FindRemapBySource(hoveredKey);

                    if (existing != null)
                    {
                        string mappedTarget = KeyDisplay.Format(existing.TargetKey);
                        ApplyKeyCapVisual(SourceKeyCapBorder, SourceKeyText, KeyCapVisualState.Preview, hoveredName, hoveredName);
                        ApplyKeyCapVisual(TargetKeyCapBorder, TargetKeyText, KeyCapVisualState.ExistingPreview, mappedTarget, mappedTarget);
                        ComposerArrowPath.Stroke = ArrowSoftCrimsonBrush;

                        ComposerPromptText.Text = $"{hoveredName} → {mappedTarget}";
                        ApplyComposerHint("Click to rebind or remove this mapping.", NoticeKind.None, preferTransient: false);
                    }
                    else
                    {
                        ApplyKeyCapVisual(SourceKeyCapBorder, SourceKeyText, KeyCapVisualState.Preview, hoveredName, hoveredName);
                        ApplyKeyCapVisual(TargetKeyCapBorder, TargetKeyText, KeyCapVisualState.Inactive, "Target", null);
                        ComposerArrowPath.Stroke = ArrowMutedBrush;

                        ComposerPromptText.Text = $"Pick “{hoveredName}” as source key";
                        ApplyComposerHint(GetDefaultStep1Hint(), NoticeKind.None, preferTransient: true);
                    }
                }
                else
                {
                    ApplyKeyCapVisual(SourceKeyCapBorder, SourceKeyText, KeyCapVisualState.ActiveSlot, "Source", null);
                    ApplyKeyCapVisual(TargetKeyCapBorder, TargetKeyText, KeyCapVisualState.Inactive, "Target", null);
                    ComposerArrowPath.Stroke = ArrowMutedBrush;

                    ComposerPromptText.Text = _isListening
                        ? "Press any physical key to intercept"
                        : "Pick a key to intercept";
                    ApplyComposerHint(GetDefaultStep1Hint(), NoticeKind.None, preferTransient: true);
                }
            }
            else
            {
                // STEP 2: PickingTarget
                Key sourceKey = _selectedSourceKey!.Value;
                string sourceName = KeyDisplay.Format(sourceKey);
                var existing = FindRemapBySource(sourceKey);

                StepBadgeText.Text = "STEP 2";
                StepBadgeBorder.Background = Step2BadgeBg;
                StepBadgeBorder.BorderBrush = Step2BadgeBorder;
                StepBadgeText.Foreground = Step2BadgeFg;

                RemoveSelectedButton.Visibility = existing != null ? Visibility.Visible : Visibility.Collapsed;
                CancelStepButton.Visibility = Visibility.Visible;
                ComposerActionsDivider.Visibility = Visibility.Visible;

                ApplyKeyCapVisual(SourceKeyCapBorder, SourceKeyText, KeyCapVisualState.Locked, sourceName, sourceName);
                ComposerArrowPath.Stroke = ArrowCrimsonBrush;

                Key? previewTarget = _hoveredBoardKey ?? KeyboardDeck.SelectedTargetKey;

                if (previewTarget is Key targetKey)
                {
                    string targetName = KeyDisplay.Format(targetKey);

                    if (targetKey == sourceKey)
                    {
                        ApplyKeyCapVisual(TargetKeyCapBorder, TargetKeyText, KeyCapVisualState.Warning, targetName, targetName);
                        ComposerPromptText.Text = $"Pick a replacement for “{sourceName}”";
                        ApplyComposerHint($"Pick a different target key than {sourceName}.", NoticeKind.Error, preferTransient: false);
                    }
                    else
                    {
                        ApplyKeyCapVisual(TargetKeyCapBorder, TargetKeyText, KeyCapVisualState.Preview, targetName, targetName);
                        ComposerPromptText.Text = $"Map {sourceName} → {targetName}";
                        ApplyComposerHint("Click to apply this remap.", NoticeKind.None, preferTransient: false);
                    }
                }
                else
                {
                    string targetPlaceholder = existing != null
                        ? KeyDisplay.Format(existing.TargetKey)
                        : "Target";

                    ApplyKeyCapVisual(
                        TargetKeyCapBorder,
                        TargetKeyText,
                        KeyCapVisualState.ActiveSlot,
                        targetPlaceholder,
                        existing != null ? $"Current target: {targetPlaceholder}" : null);

                    ComposerPromptText.Text = existing != null
                        ? $"Rebind “{sourceName}” · pick new target"
                        : $"Pick what “{sourceName}” should send";

                    string step2DefaultHint = existing != null
                        ? $"Currently sends {KeyDisplay.Format(existing.TargetKey)} — click a new key or Remove."
                        : (_isListening
                            ? $"Press the replacement key on your keyboard, or click one below."
                            : $"Click a key on the keyboard below, or press Esc to cancel.");

                    ApplyComposerHint(step2DefaultHint, NoticeKind.None, preferTransient: true);
                }
            }
        }

        private string GetDefaultStep1Hint()
        {
            if (_isListening)
                return "Listening active — press a physical key (paused while typing a layout name).";
            return "Click a key on the keyboard or press Listen to capture physical keys.";
        }

        private void ApplyComposerHint(string defaultText, NoticeKind defaultKind, bool preferTransient)
        {
            string text;
            NoticeKind kind;

            if (preferTransient && !string.IsNullOrEmpty(_transientNotice))
            {
                text = _transientNotice!;
                kind = _transientNoticeKind;
            }
            else
            {
                text = defaultText;
                kind = defaultKind;
            }

            ComposerHintText.Text = text;

            switch (kind)
            {
                case NoticeKind.Error:
                    ComposerHintText.Foreground = NoticeErrorBrush;
                    break;
                case NoticeKind.Success:
                    ComposerHintText.Foreground = NoticeSuccessBrush;
                    break;
                default:
                    ComposerHintText.SetResourceReference(
                        System.Windows.Controls.TextBlock.ForegroundProperty,
                        "TextFillColorTertiaryBrush");
                    break;
            }
        }

        private static void ApplyKeyCapVisual(
            Border border,
            System.Windows.Controls.TextBlock label,
            KeyCapVisualState state,
            string text,
            string? tooltip)
        {
            label.Text = text;
            border.ToolTip = tooltip;

            switch (state)
            {
                case KeyCapVisualState.ActiveSlot:
                    border.Background = ActiveSlotBg;
                    border.BorderBrush = ActiveSlotBorder;
                    label.Foreground = ActiveSlotFg;
                    break;
                case KeyCapVisualState.Preview:
                    border.Background = PreviewBg;
                    border.BorderBrush = PreviewBorder;
                    label.Foreground = PreviewFg;
                    break;
                case KeyCapVisualState.Locked:
                    border.Background = LockedBg;
                    border.BorderBrush = LockedBorder;
                    label.Foreground = LockedFg;
                    break;
                case KeyCapVisualState.ExistingPreview:
                    border.Background = ExistingPreviewBg;
                    border.BorderBrush = ExistingPreviewBorder;
                    label.Foreground = ExistingPreviewFg;
                    break;
                case KeyCapVisualState.Warning:
                    border.Background = WarningBg;
                    border.BorderBrush = WarningBorder;
                    label.Foreground = WarningFg;
                    break;
                default:
                    border.Background = InactiveBg;
                    border.BorderBrush = InactiveBorder;
                    label.Foreground = InactiveFg;
                    break;
            }
        }

        // ============ Composer Actions (Listen, Quick Pick, Remove, Cancel Step) ============

        private void ListenToggleButton_Checked(object sender, RoutedEventArgs e)
        {
            _isListening = true;
            ListenLedDot.Fill = LedOnBrush;
            ListenButtonLabel.Text = "Listening";

            // Move focus away from the layout name box so physical keypresses are captured immediately
            if (IsTypingInTextInput())
            {
                Keyboard.Focus(ListenToggleButton);
            }

            UpdateComposerVisuals();
        }

        private void ListenToggleButton_Unchecked(object sender, RoutedEventArgs e)
        {
            _isListening = false;
            ListenLedDot.Fill = LedOffBrush;
            ListenButtonLabel.Text = "Listen";
            UpdateComposerVisuals();
        }

        private void SetListening(bool enabled)
        {
            if (ListenToggleButton.IsChecked != enabled)
                ListenToggleButton.IsChecked = enabled;
        }

        private void RemoveSelectedButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_selectedSourceKey.HasValue) return;

            Key sourceKey = _selectedSourceKey.Value;
            var existing = FindRemapBySource(sourceKey);
            if (existing != null)
            {
                if (_hoveredChipSourceKey == sourceKey)
                {
                    _hoveredChipSourceKey = null;
                    KeyboardDeck.HighlightedPairSourceKey = null;
                }
                EditableRemaps.Remove(existing);
            }

            ReturnToPickingSource();
            ShowTransientNotice($"Removed remap for {KeyDisplay.Format(sourceKey)}.", NoticeKind.None);
        }

        private void CancelStepButton_Click(object sender, RoutedEventArgs e)
        {
            ClearTransientNotice();
            ReturnToPickingSource();
        }

        // ============ Quick Pick Search Popover ============

        private void QuickPickButton_Click(object sender, RoutedEventArgs e)
        {
            QuickPickPopup.IsOpen = !QuickPickPopup.IsOpen;
        }

        private void QuickPickPopup_Opened(object? sender, EventArgs e)
        {
            QuickPickHeaderText.Text = _phase == KeyboardSelectionPhase.PickingTarget && _selectedSourceKey.HasValue
                ? $"PICK TARGET FOR {KeyDisplay.Format(_selectedSourceKey.Value).ToUpperInvariant()}"
                : "PICK SOURCE KEY";

            QuickPickSearchBox.Text = string.Empty;
            RefreshQuickPickResults(string.Empty);

            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                QuickPickSearchBox.Focus();
                Keyboard.Focus(QuickPickSearchBox);
            }));
        }

        private void QuickPickPopup_Closed(object? sender, EventArgs e)
        {
            QuickPickSearchBox.Text = string.Empty;
        }

        private void QuickPickSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshQuickPickResults(QuickPickSearchBox.Text);
        }

        private void RefreshQuickPickResults(string rawQuery)
        {
            string query = (rawQuery ?? string.Empty).Trim();

            // When empty, list keys matching the active board view; when searching, search all known keys so any key is reachable.
            IEnumerable<KeyDisplay> pool = string.IsNullOrEmpty(query)
                ? AvailableKeys
                : KeyDisplay.AllKeys.Select(k => new KeyDisplay(k));

            var matches = string.IsNullOrEmpty(query)
                ? pool.ToList()
                : pool.Where(kd =>
                        kd.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        kd.Key.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(kd => kd.DisplayName.StartsWith(query, StringComparison.OrdinalIgnoreCase))
                    .ThenBy(kd => kd.DisplayName.Length)
                    .ToList();

            QuickPickListBox.ItemsSource = matches;
            if (matches.Count > 0)
            {
                QuickPickListBox.SelectedIndex = 0;
            }
        }

        private void QuickPickSearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                QuickPickPopup.IsOpen = false;
                e.Handled = true;
            }
            else if (e.Key == Key.Down && QuickPickListBox.Items.Count > 0)
            {
                int next = Math.Min(QuickPickListBox.SelectedIndex + 1, QuickPickListBox.Items.Count - 1);
                QuickPickListBox.SelectedIndex = next;
                QuickPickListBox.ScrollIntoView(QuickPickListBox.SelectedItem);
                e.Handled = true;
            }
            else if (e.Key == Key.Up && QuickPickListBox.Items.Count > 0)
            {
                int prev = Math.Max(QuickPickListBox.SelectedIndex - 1, 0);
                QuickPickListBox.SelectedIndex = prev;
                QuickPickListBox.ScrollIntoView(QuickPickListBox.SelectedItem);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                CommitQuickPickSelection();
                e.Handled = true;
            }
        }

        private void QuickPickListBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitQuickPickSelection();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                QuickPickPopup.IsOpen = false;
                e.Handled = true;
            }
        }

        private void QuickPickListBox_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (FindVisualAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is { DataContext: KeyDisplay picked })
            {
                QuickPickPopup.IsOpen = false;
                KeyboardDeck.FlashPhysicalKey(picked.Key);
                HandleKeySelected(picked.Key, fromPhysicalKeyboard: false);
                e.Handled = true;
            }
        }

        private void CommitQuickPickSelection()
        {
            if (QuickPickListBox.SelectedItem is KeyDisplay picked)
            {
                QuickPickPopup.IsOpen = false;
                KeyboardDeck.FlashPhysicalKey(picked.Key);
                HandleKeySelected(picked.Key, fromPhysicalKeyboard: false);
            }
        }

        // ============ Dialog View Mode Switch (Board [default] | Simple) ============

        private void BoardViewModeButton_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncingViewMode || BoardModeContainer == null || SimpleView == null) return;
            SwitchToBoardMode();
        }

        private void SimpleViewModeButton_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncingViewMode || BoardModeContainer == null || SimpleView == null) return;
            SwitchToSimpleMode();
        }

        private void SwitchToBoardMode()
        {
            _syncingViewMode = true;
            try
            {
                if (CompactKeyPicker.IsPickerOpen)
                {
                    CompactKeyPicker.Close();
                }
                _pickingEntry = null;

                // Drop any completely blank unassigned rows cleanly when returning to Board view
                RemoveCompletelyBlankRows();

                _isSimpleMode = false;
                BoardViewModeButton.IsChecked = true;
                SimpleViewModeButton.IsChecked = false;

                SimpleView.ShowInlineHint(null);
                SimpleView.Visibility = Visibility.Collapsed;
                BoardModeContainer.Visibility = Visibility.Visible;
                BoardKeySetToggle.Visibility = Visibility.Visible;

                UpdateViewModeCopy();
                UpdateDockState();
                UpdateComposerVisuals();
                KeyboardDeck.RefreshMappings();
            }
            finally
            {
                _syncingViewMode = false;
            }
        }

        private void SwitchToSimpleMode()
        {
            _syncingViewMode = true;
            try
            {
                QuickPickPopup.IsOpen = false;
                SetListening(false);
                ClearTransientNotice();
                ReturnToPickingSource();

                _hoveredChipSourceKey = null;
                KeyboardDeck.HighlightedPairSourceKey = null;

                _isSimpleMode = true;
                BoardViewModeButton.IsChecked = false;
                SimpleViewModeButton.IsChecked = true;

                BoardModeContainer.Visibility = Visibility.Collapsed;
                BoardKeySetToggle.Visibility = Visibility.Collapsed;
                SimpleView.Visibility = Visibility.Visible;

                UpdateViewModeCopy();
                SimpleView.ShowInlineHint(null);
                SimpleView.RefreshRows();
            }
            finally
            {
                _syncingViewMode = false;
            }
        }

        private void UpdateViewModeCopy()
        {
            if (_isSimpleMode)
            {
                HeaderSubtitle.Text = _editingLayout != null
                    ? "Add, edit, or remove key remaps for this layout one by one."
                    : "Name your layout and add key remaps one by one.";
                FooterTipText.Text = SimpleFooterTip;
            }
            else
            {
                HeaderSubtitle.Text = _editingLayout != null
                    ? "Click any key on the board to add, rebind, or remove remaps for this layout."
                    : "Name your layout and click any key on the board to remap it.";
                FooterTipText.Text = BoardFooterTip;
            }
        }

        private void RemoveCompletelyBlankRows()
        {
            for (int i = EditableRemaps.Count - 1; i >= 0; i--)
            {
                if (EditableRemaps[i].SourceKey == Key.None && EditableRemaps[i].TargetKey == Key.None)
                {
                    EditableRemaps.RemoveAt(i);
                }
            }
        }

        // ============ Simple Mode Events & Compact Key Picker Wiring ============

        private void SimpleView_AddRemapRequested(object? sender, EventArgs e)
        {
            SimpleView.ShowInlineHint(null);
            EditableRemaps.Add(new RemapEntry
            {
                SourceKey = Key.None,
                TargetKey = Key.None
            });
            SimpleView.RefreshRows();
            SimpleView.ScrollToBottom();
        }

        private void SimpleView_SourceKeyRequested(object? sender, RemapEntry entry)
        {
            if (IsTypingInTextInput())
            {
                Keyboard.ClearFocus();
            }

            _pickingEntry = entry;
            _pickingSourceSlot = true;
            SimpleView.ShowInlineHint(null);

            CompactKeyPicker.Open(
                title: "Select source key",
                subtitle: "Click a key on the board or press it on your physical keyboard.",
                currentKey: entry.SourceKey == Key.None ? null : entry.SourceKey,
                disallowedKey: entry.TargetKey == Key.None ? null : entry.TargetKey,
                showAllKeys: KeyboardDeck.ShowAllKeys);
        }

        private void SimpleView_TargetKeyRequested(object? sender, RemapEntry entry)
        {
            if (IsTypingInTextInput())
            {
                Keyboard.ClearFocus();
            }

            _pickingEntry = entry;
            _pickingSourceSlot = false;
            SimpleView.ShowInlineHint(null);

            string title = entry.SourceKey != Key.None
                ? $"Select target key for {KeyDisplay.Format(entry.SourceKey)}"
                : "Select target key";

            CompactKeyPicker.Open(
                title: title,
                subtitle: "Click the replacement key or press it on your physical keyboard.",
                currentKey: entry.TargetKey == Key.None ? null : entry.TargetKey,
                disallowedKey: entry.SourceKey == Key.None ? null : entry.SourceKey,
                showAllKeys: KeyboardDeck.ShowAllKeys);
        }

        private void SimpleView_DeleteRemapRequested(object? sender, RemapEntry entry)
        {
            if (ReferenceEquals(_pickingEntry, entry))
            {
                _pickingEntry = null;
                if (CompactKeyPicker.IsPickerOpen)
                    CompactKeyPicker.Close();
            }

            if (_hoveredChipSourceKey == entry.SourceKey)
            {
                _hoveredChipSourceKey = null;
                KeyboardDeck.HighlightedPairSourceKey = null;
            }

            EditableRemaps.Remove(entry);
            SimpleView.ShowInlineHint(null);
            SimpleView.RefreshRows();
            KeyboardDeck.RefreshMappings();
        }

        private void SimpleView_ClearAllRequested(object? sender, EventArgs e)
        {
            _pickingEntry = null;
            if (CompactKeyPicker.IsPickerOpen)
                CompactKeyPicker.Close();

            _hoveredChipSourceKey = null;
            KeyboardDeck.HighlightedPairSourceKey = null;

            EditableRemaps.Clear();
            ReturnToPickingSource();
            SimpleView.ShowInlineHint(null);
            SimpleView.RefreshRows();
            KeyboardDeck.RefreshMappings();
        }

        private void CompactKeyPicker_KeyPicked(object? sender, Key key)
        {
            var entry = _pickingEntry;
            bool isSource = _pickingSourceSlot;
            _pickingEntry = null;

            if (entry == null || key == Key.None || !EditableRemaps.Contains(entry))
                return;

            if (isSource)
            {
                bool duplicateSource = EditableRemaps.Any(r => !ReferenceEquals(r, entry) && r.SourceKey == key);
                if (duplicateSource)
                {
                    SimpleView.ShowInlineHint($"{KeyDisplay.Format(key)} is already mapped on another row.");
                    return;
                }

                entry.SourceKey = key;
            }
            else
            {
                if (entry.SourceKey != Key.None && key == entry.SourceKey)
                {
                    SimpleView.ShowInlineHint($"Choose a different target key than {KeyDisplay.Format(entry.SourceKey)}.");
                    return;
                }

                entry.TargetKey = key;
            }

            SimpleView.ShowInlineHint(null);
            UpdateAvailableKeys();
            SimpleView.RefreshRows();
            KeyboardDeck.RefreshMappings();
        }

        private void CompactKeyPicker_Cancelled(object? sender, EventArgs e)
        {
            _pickingEntry = null;
        }

        // ============ Keyboard Handling (Physical Capture & Esc Flow) ============

        private void RemapDialog_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // When the Compact Key Picker overlay is open, route Esc and physical key presses to it first
            if (CompactKeyPicker.IsPickerOpen)
            {
                Key pickerKey = e.Key == Key.System ? e.SystemKey : e.Key;

                if (pickerKey == Key.Escape)
                {
                    _pickingEntry = null;
                    CompactKeyPicker.Close();
                    e.Handled = true;
                    return;
                }

                if (CompactKeyPicker.HandlePhysicalKeyPress(pickerKey))
                {
                    e.Handled = true;
                    return;
                }

                return;
            }

            // Never hijack typing keystrokes while in Layout name or Quick Pick search box
            if (IsTypingInTextInput())
            {
                if (e.Key == Key.Escape)
                {
                    if (QuickPickPopup.IsOpen)
                    {
                        QuickPickPopup.IsOpen = false;
                        e.Handled = true;
                    }
                    else if (_phase == KeyboardSelectionPhase.PickingTarget)
                    {
                        ClearTransientNotice();
                        ReturnToPickingSource();
                        e.Handled = true;
                    }
                    else
                    {
                        CloseDialogWithResult(false);
                        e.Handled = true;
                    }
                }
                else if (e.Key == Key.Enter &&
                         (ReferenceEquals(Keyboard.FocusedElement, NewLayoutNameBox) ||
                          IsDescendantOf(Keyboard.FocusedElement as DependencyObject, NewLayoutNameBox)))
                {
                    // Move focus out of the text box cleanly after naming the layout
                    Keyboard.ClearFocus();
                    e.Handled = true;
                }
                return;
            }

            if (QuickPickPopup.IsOpen)
            {
                if (e.Key == Key.Escape)
                {
                    QuickPickPopup.IsOpen = false;
                    e.Handled = true;
                }
                return;
            }

            Key resolvedKey = e.Key == Key.System ? e.SystemKey : e.Key;

            // Esc cancels Step 2 cleanly back to Step 1; in Step 1 turns off Listen or closes dialog cleanly
            if (resolvedKey == Key.Escape)
            {
                e.Handled = true;

                if (_phase == KeyboardSelectionPhase.PickingTarget)
                {
                    ClearTransientNotice();
                    ReturnToPickingSource();
                    return;
                }

                if (_isListening)
                {
                    SetListening(false);
                    return;
                }

                CloseDialogWithResult(false);
                return;
            }

            // Physical Key Capture (when Listen mode is armed)
            if (_isListening)
            {
                if (resolvedKey == Key.None ||
                    resolvedKey == Key.DeadCharProcessed ||
                    resolvedKey == Key.ImeProcessed)
                {
                    return;
                }

                e.Handled = true;
                HandleKeySelected(resolvedKey, fromPhysicalKeyboard: true);
            }
        }

        private static bool IsTypingInTextInput()
        {
            return Keyboard.FocusedElement is TextBoxBase;
        }

        private static bool IsDescendantOf(DependencyObject? child, DependencyObject ancestor)
        {
            DependencyObject? current = child;
            while (current != null)
            {
                if (ReferenceEquals(current, ancestor))
                    return true;
                current = VisualTreeHelper.GetParent(current);
            }
            return false;
        }

        private static T? FindVisualAncestor<T>(DependencyObject? start) where T : DependencyObject
        {
            DependencyObject? current = start;
            while (current != null)
            {
                if (current is T match)
                    return match;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        // ============ Bottom Active Remaps Dock ============

        private void EditableRemaps_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            UpdateDockState();
            UpdateAvailableKeys();
            KeyboardDeck.RefreshMappings();
            UpdateComposerVisuals();
            SimpleView?.RefreshRows();
        }

        private void UpdateDockState()
        {
            int count = EditableRemaps.Count;
            bool hasRemaps = count > 0;

            RemapCountText.Text = count.ToString(CultureInfo.InvariantCulture);
            EmptyDockNotice.Visibility = hasRemaps ? Visibility.Collapsed : Visibility.Visible;
            ClearAllButton.Visibility = hasRemaps ? Visibility.Visible : Visibility.Collapsed;
            ClearAllButton.IsEnabled = hasRemaps;
            DockSubtitleHint.Visibility = hasRemaps ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RemapChip_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement { Tag: RemapEntry entry })
            {
                _hoveredChipSourceKey = entry.SourceKey;
                KeyboardDeck.HighlightedPairSourceKey = entry.SourceKey;
            }
        }

        private void RemapChip_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement { Tag: RemapEntry entry } && _hoveredChipSourceKey == entry.SourceKey)
            {
                _hoveredChipSourceKey = null;
                KeyboardDeck.HighlightedPairSourceKey = null;
            }
        }

        private void RemapChip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            // Ignore clicks that originated on the chip's delete X button
            if (FindVisualAncestor<ButtonBase>(e.OriginalSource as DependencyObject) != null)
                return;

            if (sender is FrameworkElement { Tag: RemapEntry entry })
            {
                if (entry.SourceKey == Key.None)
                {
                    SwitchToSimpleMode();
                    e.Handled = true;
                    return;
                }

                KeyboardDeck.FlashPhysicalKey(entry.SourceKey);
                EnterPickingTarget(entry.SourceKey);
                e.Handled = true;
            }
        }

        private void DeleteRemapChip_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is not FrameworkElement { Tag: RemapEntry entry }) return;

            if (_hoveredChipSourceKey == entry.SourceKey)
            {
                _hoveredChipSourceKey = null;
                KeyboardDeck.HighlightedPairSourceKey = null;
            }

            bool wasSelectedSource = _selectedSourceKey == entry.SourceKey;
            EditableRemaps.Remove(entry);

            if (wasSelectedSource)
            {
                ReturnToPickingSource();
            }

            ShowTransientNotice($"Removed {entry.SourceKeyDisplay} → {entry.TargetKeyDisplay}", NoticeKind.None);
        }

        private void ClearAllButton_Click(object sender, RoutedEventArgs e)
        {
            if (EditableRemaps.Count == 0) return;

            _hoveredChipSourceKey = null;
            KeyboardDeck.HighlightedPairSourceKey = null;
            EditableRemaps.Clear();
            ReturnToPickingSource();
            ShowTransientNotice("Cleared all remaps.", NoticeKind.None);
        }

        // ============ Layout Name Validation & Available Keys ============

        private void NewLayoutNameBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (NewLayoutErrorText.Visibility == Visibility.Visible)
                NewLayoutErrorText.Visibility = Visibility.Collapsed;
        }

        private void UpdateAvailableKeys()
        {
            bool showAll = KeyboardDeck != null && KeyboardDeck.ShowAllKeys;
            var baseList = showAll ? KeyDisplay.AllKeys : KeyDisplay.StandardKeys;
            var seen = new HashSet<Key>(baseList);
            var ordered = new List<KeyDisplay>(baseList.Count + 4);

            foreach (var key in baseList)
                ordered.Add(new KeyDisplay(key));

            foreach (var remap in EditableRemaps)
            {
                if (remap.SourceKey != Key.None && seen.Add(remap.SourceKey))
                    ordered.Add(new KeyDisplay(remap.SourceKey));
                if (remap.TargetKey != Key.None && seen.Add(remap.TargetKey))
                    ordered.Add(new KeyDisplay(remap.TargetKey));
            }

            if (_availableKeys is List<KeyDisplay> current &&
                current.Count == ordered.Count &&
                current.SequenceEqual(ordered))
            {
                return;
            }

            AvailableKeys = ordered;
        }

        // ============ Footer Primary / Cancel Actions ============

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (CompactKeyPicker.IsPickerOpen)
            {
                CompactKeyPicker.Close();
            }

            // Ignore completely blank rows cleanly
            RemoveCompletelyBlankRows();

            // Block saving if any remaining row is half-complete
            bool hasIncomplete = EditableRemaps.Any(r => r.SourceKey == Key.None || r.TargetKey == Key.None);
            if (hasIncomplete)
            {
                if (!_isSimpleMode)
                {
                    SwitchToSimpleMode();
                }

                SimpleView.RefreshRows();
                SimpleView.ShowInlineHint("Finish selecting both source and target keys, or remove incomplete rows.");
                return;
            }

            var finalRemaps = EditableRemaps.ToList();

            if (_editingLayout == null)
            {
                if (!AppState.Instance.TryCreateLayout(NewLayoutNameBox.Text, out _, out var error, finalRemaps))
                {
                    NewLayoutErrorText.Text = error ?? "Please enter a valid layout name.";
                    NewLayoutErrorText.Visibility = Visibility.Visible;
                    NewLayoutNameBox.Focus();
                    Keyboard.Focus(NewLayoutNameBox);
                    return;
                }
            }
            else
            {
                AppState.Instance.UpdateLayoutRemaps(_editingLayout, finalRemaps);
            }

            CloseDialogWithResult(true);
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            CloseDialogWithResult(false);
        }

        private void CloseDialogWithResult(bool result)
        {
            try
            {
                DialogResult = result;
            }
            catch (InvalidOperationException)
            {
                // Window was not opened via ShowDialog() (e.g. non-modal test harness)
            }
            Close();
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    /// <summary>
    /// Returns "Selected" when a remap chip's SourceKey is active in Step 2,
    /// "Highlighted" when its SourceKey matches the board's highlighted pair, or "None".
    /// </summary>
    public sealed class ChipHighlightStateConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length < 3 || values[0] is not Key entrySourceKey)
                return "None";

            if (values[1] is Key activeSource && activeSource == entrySourceKey)
                return "Selected";

            if (values[2] is Key highlightedSource && highlightedSource == entrySourceKey)
                return "Highlighted";

            return "None";
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
