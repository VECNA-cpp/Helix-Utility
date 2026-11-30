using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KeyRemap.Models;

namespace KeyRemap.Views
{
    public partial class SimpleRemapView : UserControl
    {
        public event EventHandler? AddRemapRequested;
        public event EventHandler<RemapEntry>? SourceKeyRequested;
        public event EventHandler<RemapEntry>? TargetKeyRequested;
        public event EventHandler<RemapEntry>? DeleteRemapRequested;
        public event EventHandler? ClearAllRequested;

        private readonly ObservableCollection<SimpleRemapRowItem> _rows = new();
        private readonly HashSet<RemapEntry> _subscribedEntries = new();
        private ObservableCollection<RemapEntry>? _remaps;

        public SimpleRemapView()
        {
            InitializeComponent();
            RemapRowsItemsControl.ItemsSource = _rows;
            UpdateEmptyAndHeaderState();
        }

        public void BindRemaps(ObservableCollection<RemapEntry> remaps)
        {
            if (ReferenceEquals(_remaps, remaps))
            {
                RefreshRows();
                return;
            }

            DetachRemaps();

            _remaps = remaps;
            if (_remaps != null)
            {
                _remaps.CollectionChanged += Remaps_CollectionChanged;
                SyncEntrySubscriptions();
            }

            RefreshRows();
        }

        public void RefreshRows()
        {
            SyncEntrySubscriptions();

            if (_remaps == null || _remaps.Count == 0)
            {
                if (_rows.Count > 0)
                    _rows.Clear();

                UpdateEmptyAndHeaderState();
                return;
            }

            var sourceCounts = new Dictionary<Key, int>();
            for (int i = 0; i < _remaps.Count; i++)
            {
                Key src = _remaps[i].SourceKey;
                if (src != Key.None)
                {
                    sourceCounts[src] = sourceCounts.TryGetValue(src, out int count) ? count + 1 : 1;
                }
            }

            if (MatchesExactSequence(_rows, _remaps))
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    UpdateRowItem(_rows[i], i, sourceCounts);
                }
            }
            else if (_rows.Count == _remaps.Count - 1 && MatchesPrefix(_rows, _remaps))
            {
                // Preserve existing visual containers and scroll state when appending a row
                for (int i = 0; i < _rows.Count; i++)
                {
                    UpdateRowItem(_rows[i], i, sourceCounts);
                }

                var addedRow = new SimpleRemapRowItem(_remaps[^1]);
                UpdateRowItem(addedRow, _remaps.Count - 1, sourceCounts);
                _rows.Add(addedRow);
            }
            else
            {
                _rows.Clear();
                for (int i = 0; i < _remaps.Count; i++)
                {
                    var row = new SimpleRemapRowItem(_remaps[i]);
                    UpdateRowItem(row, i, sourceCounts);
                    _rows.Add(row);
                }
            }

            UpdateEmptyAndHeaderState();
        }

        public void ShowInlineHint(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                InlineHintText.Text = string.Empty;
                InlineHintText.ToolTip = null;
                InlineHintPanel.Visibility = Visibility.Collapsed;
                return;
            }

            string trimmed = message.Trim();
            InlineHintText.Text = trimmed;
            InlineHintText.ToolTip = trimmed;
            InlineHintPanel.Visibility = Visibility.Visible;
        }

        public void ScrollToBottom()
        {
            if (RemapRowsScrollViewer == null)
                return;

            RemapRowsScrollViewer.UpdateLayout();
            RemapRowsScrollViewer.ScrollToBottom();

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (RemapRowsScrollViewer.Visibility == Visibility.Visible)
                {
                    RemapRowsScrollViewer.UpdateLayout();
                    RemapRowsScrollViewer.ScrollToBottom();
                }
            }));
        }

        private void UpdateEmptyAndHeaderState()
        {
            int count = _remaps?.Count ?? 0;
            bool hasRows = count > 0;

            RemapCountText.Text = count.ToString();
            ClearAllButton.Visibility = hasRows ? Visibility.Visible : Visibility.Collapsed;
            ClearAllButton.IsEnabled = hasRows;
            ColumnHeaderStrip.Visibility = hasRows ? Visibility.Visible : Visibility.Collapsed;
            RemapRowsScrollViewer.Visibility = hasRows ? Visibility.Visible : Visibility.Collapsed;
            EmptyStateCard.Visibility = hasRows ? Visibility.Collapsed : Visibility.Visible;

            if (hasRows)
            {
                SyncColumnHeaderAlignment();
            }
        }

        private void RemapList_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            SyncColumnHeaderAlignment();
        }

        private void SyncColumnHeaderAlignment()
        {
            if (RemapRowsScrollViewer == null || RemapRowsItemsControl == null || ColumnHeaderStrip == null)
                return;

            double scrollWidth = RemapRowsScrollViewer.ActualWidth;
            double itemsWidth = RemapRowsItemsControl.ActualWidth;
            if (scrollWidth <= 0 || itemsWidth <= 0)
                return;

            // Inner border has 18px left + 18px right padding; any extra delta is the vertical scrollbar width.
            double scrollbarDelta = Math.Max(0.0, scrollWidth - itemsWidth - 36.0);
            double desiredRight = 35.0 + scrollbarDelta;

            if (Math.Abs(ColumnHeaderStrip.Padding.Right - desiredRight) > 0.25)
            {
                ColumnHeaderStrip.Padding = new Thickness(35.0, 8.0, desiredRight, 4.0);
            }
        }

        private static bool MatchesExactSequence(ObservableCollection<SimpleRemapRowItem> rows, ObservableCollection<RemapEntry> remaps)
        {
            if (rows.Count != remaps.Count)
                return false;

            for (int i = 0; i < remaps.Count; i++)
            {
                if (!ReferenceEquals(rows[i].Entry, remaps[i]))
                    return false;
            }

            return true;
        }

        private static bool MatchesPrefix(ObservableCollection<SimpleRemapRowItem> rows, ObservableCollection<RemapEntry> remaps)
        {
            if (rows.Count > remaps.Count)
                return false;

            for (int i = 0; i < rows.Count; i++)
            {
                if (!ReferenceEquals(rows[i].Entry, remaps[i]))
                    return false;
            }

            return true;
        }

        private static void UpdateRowItem(SimpleRemapRowItem row, int index, Dictionary<Key, int> sourceCounts)
        {
            Key sourceKey = row.Entry.SourceKey;
            Key targetKey = row.Entry.TargetKey;

            string? errorTooltip = null;
            if (sourceKey != Key.None && sourceCounts.TryGetValue(sourceKey, out int count) && count > 1)
            {
                errorTooltip = $"Duplicate source key — {KeyDisplay.Format(sourceKey)} is mapped on multiple rows.";
            }
            else if (sourceKey != Key.None && sourceKey == targetKey)
            {
                errorTooltip = $"Source and target keys cannot both be {KeyDisplay.Format(sourceKey)}.";
            }

            row.Update(index, errorTooltip);
        }

        private void DetachRemaps()
        {
            if (_remaps != null)
            {
                _remaps.CollectionChanged -= Remaps_CollectionChanged;
                _remaps = null;
            }

            foreach (var entry in _subscribedEntries)
            {
                entry.PropertyChanged -= Entry_PropertyChanged;
            }
            _subscribedEntries.Clear();
        }

        private void SyncEntrySubscriptions()
        {
            if (_remaps == null || _remaps.Count == 0)
            {
                foreach (var entry in _subscribedEntries)
                {
                    entry.PropertyChanged -= Entry_PropertyChanged;
                }
                _subscribedEntries.Clear();
                return;
            }

            var currentSet = new HashSet<RemapEntry>(_remaps);

            if (_subscribedEntries.Count > 0)
            {
                List<RemapEntry>? toRemove = null;
                foreach (var existing in _subscribedEntries)
                {
                    if (!currentSet.Contains(existing))
                    {
                        existing.PropertyChanged -= Entry_PropertyChanged;
                        (toRemove ??= new List<RemapEntry>()).Add(existing);
                    }
                }

                if (toRemove != null)
                {
                    for (int i = 0; i < toRemove.Count; i++)
                    {
                        _subscribedEntries.Remove(toRemove[i]);
                    }
                }
            }

            foreach (var entry in currentSet)
            {
                if (_subscribedEntries.Add(entry))
                {
                    entry.PropertyChanged += Entry_PropertyChanged;
                }
            }
        }

        private void Remaps_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            RefreshRows();
        }

        private void Entry_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(RemapEntry.SourceKey) or nameof(RemapEntry.TargetKey) or null or "")
            {
                RefreshRows();
            }
        }

        private void SourceKeyButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: SimpleRemapRowItem row })
            {
                SourceKeyRequested?.Invoke(this, row.Entry);
            }
        }

        private void TargetKeyButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: SimpleRemapRowItem row })
            {
                TargetKeyRequested?.Invoke(this, row.Entry);
            }
        }

        private void DeleteRowButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: SimpleRemapRowItem row })
            {
                DeleteRemapRequested?.Invoke(this, row.Entry);
            }
        }

        private void AddRemapButton_Click(object sender, RoutedEventArgs e)
        {
            AddRemapRequested?.Invoke(this, EventArgs.Empty);
        }

        private void ClearAllButton_Click(object sender, RoutedEventArgs e)
        {
            ClearAllRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    public sealed class SimpleRemapRowItem : INotifyPropertyChanged
    {
        public RemapEntry Entry { get; }

        private string _indexText = "01";
        private bool _hasSourceKey;
        private bool _hasTargetKey;
        private string _sourceDisplayText = "Choose source key...";
        private string _targetDisplayText = "Choose target key...";
        private string _sourceTooltip = "Click to choose the key to intercept";
        private string _targetTooltip = "Click to choose the replacement key";
        private bool _isComplete;
        private bool _hasError;
        private string? _errorTooltip;

        public SimpleRemapRowItem(RemapEntry entry)
        {
            Entry = entry;
        }

        public string IndexText => _indexText;
        public bool HasSourceKey => _hasSourceKey;
        public bool HasTargetKey => _hasTargetKey;
        public string SourceDisplayText => _sourceDisplayText;
        public string TargetDisplayText => _targetDisplayText;
        public string SourceTooltip => _sourceTooltip;
        public string TargetTooltip => _targetTooltip;
        public bool IsComplete => _isComplete;
        public bool HasError => _hasError;
        public string? ErrorTooltip => _errorTooltip;

        public void Update(int index, string? errorTooltip)
        {
            Key src = Entry.SourceKey;
            Key tgt = Entry.TargetKey;

            string indexText = (index + 1).ToString("D2");
            bool hasSource = src != Key.None;
            bool hasTarget = tgt != Key.None;
            string sourceText = hasSource ? KeyDisplay.Format(src) : "Choose source key...";
            string targetText = hasTarget ? KeyDisplay.Format(tgt) : "Choose target key...";
            string sourceTip = hasSource
                ? $"Source key: {sourceText} — click to change"
                : "Click to choose the key to intercept";
            string targetTip = hasTarget
                ? $"Target key: {targetText} — click to change"
                : "Click to choose the replacement key";
            bool hasError = !string.IsNullOrEmpty(errorTooltip);
            bool isComplete = hasSource && hasTarget && !hasError;

            SetProperty(ref _indexText, indexText, nameof(IndexText));
            SetProperty(ref _hasSourceKey, hasSource, nameof(HasSourceKey));
            SetProperty(ref _hasTargetKey, hasTarget, nameof(HasTargetKey));
            SetProperty(ref _sourceDisplayText, sourceText, nameof(SourceDisplayText));
            SetProperty(ref _targetDisplayText, targetText, nameof(TargetDisplayText));
            SetProperty(ref _sourceTooltip, sourceTip, nameof(SourceTooltip));
            SetProperty(ref _targetTooltip, targetTip, nameof(TargetTooltip));
            SetProperty(ref _hasError, hasError, nameof(HasError));
            SetProperty(ref _errorTooltip, errorTooltip, nameof(ErrorTooltip));
            SetProperty(ref _isComplete, isComplete, nameof(IsComplete));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return;

            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
