using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KeyRemap.Models;
using KeyRemap.ViewModels;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace KeyRemap.Views
{
    public partial class LayoutManagerDialog : FluentWindow
    {
        private static readonly JsonSerializerOptions ExportJsonOptions = new() { WriteIndented = true };

        private readonly ObservableCollection<LayoutRowViewModel> _rows = new();
        private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(3.5) };
        private Action? _confirmPrimaryAction;
        private Action? _confirmSecondaryAction;

        public LayoutManagerDialog()
        {
            InitializeComponent();
            LayoutsList.ItemsSource = _rows;

            _statusTimer.Tick += (_, _) =>
            {
                _statusTimer.Stop();
                ResetFooterHint();
            };

            PreviewKeyDown += LayoutManagerDialog_PreviewKeyDown;
            Closed += (_, _) => _statusTimer.Stop();

            RefreshRows();
        }

        private void RefreshRows(RemapLayout? preserveRenameLayout = null)
        {
            var state = AppState.Instance;
            int total = state.Layouts.Count;
            bool canDelete = total > 1;

            _rows.Clear();
            foreach (var layout in state.Layouts)
            {
                bool isActive = ReferenceEquals(layout, state.CurrentLayout);
                var row = new LayoutRowViewModel(layout, isActive, canDelete);
                if (ReferenceEquals(layout, preserveRenameLayout))
                {
                    row.BeginRename();
                }
                _rows.Add(row);
            }

            LayoutCountText.Text = total.ToString();
        }

        private void LayoutManagerDialog_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;

            if (ConfirmOverlay.Visibility == Visibility.Visible)
            {
                HideConfirmation();
                e.Handled = true;
                return;
            }

            var renaming = _rows.FirstOrDefault(r => r.IsRenaming);
            if (renaming != null)
            {
                renaming.CancelRename();
                e.Handled = true;
                return;
            }

            Close();
            e.Handled = true;
        }

        // ============ Edit Layout Key Remaps (opens edit-only RemapDialog for this layout) ============

        private void EditLayoutRemaps_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: LayoutRowViewModel row }) return;

            CancelAnyInlineRename();
            var dialog = RemapDialog.ForEditLayout(row.Layout);
            dialog.Owner = this;

            if (dialog.ShowDialog() == true)
            {
                RefreshRows();
                int count = row.Layout.Remaps.Count;
                string keyLabel = count == 1 ? "1 key" : $"{count} keys";
                ShowStatus($"Updated “{row.Layout.Name}” ({keyLabel}).", isError: false);
            }
        }

        // ============ Activate / Switch Layout ============

        private void ActivateLayout_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: LayoutRowViewModel row })
            {
                CancelAnyInlineRename();
                AppState.Instance.CurrentLayout = row.Layout;
                RefreshRows();
                ShowStatus($"Switched active layout to “{row.Layout.Name}”.", isError: false);
            }
        }

        // ============ Inline Rename ============

        private void LayoutInfo_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 && sender is FrameworkElement { Tag: LayoutRowViewModel row })
            {
                BeginInlineRename(row);
                e.Handled = true;
            }
        }

        private void StartRename_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: LayoutRowViewModel row })
            {
                BeginInlineRename(row);
            }
        }

        private void BeginInlineRename(LayoutRowViewModel row)
        {
            CancelAnyInlineRename();
            row.BeginRename();
        }

        private void CancelAnyInlineRename()
        {
            foreach (var r in _rows)
                r.CancelRename();
        }

        private void RenameTextBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is true && sender is Wpf.Ui.Controls.TextBox tb)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    tb.Focus();
                    Keyboard.Focus(tb);
                    tb.SelectAll();
                }));
            }
        }

        private void RenameTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: LayoutRowViewModel row }) return;

            if (e.Key == Key.Enter)
            {
                CommitRename(row);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                row.CancelRename();
                e.Handled = true;
            }
        }

        private void ConfirmRename_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: LayoutRowViewModel row })
                CommitRename(row);
        }

        private void CancelRename_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: LayoutRowViewModel row })
                row.CancelRename();
        }

        private void CommitRename(LayoutRowViewModel row)
        {
            string oldName = row.Layout.Name;
            if (!AppState.Instance.TryRenameLayout(row.Layout, row.DraftName, out var error))
            {
                row.RenameError = error ?? "Invalid layout name.";
                return;
            }

            row.CancelRename();
            RefreshRows();
            if (!string.Equals(oldName, row.Layout.Name, StringComparison.Ordinal))
                ShowStatus($"Renamed “{oldName}” to “{row.Layout.Name}”.", isError: false);
        }

        // ============ Duplicate ============

        private void DuplicateLayout_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: LayoutRowViewModel row })
            {
                CancelAnyInlineRename();
                var copy = AppState.Instance.DuplicateLayout(row.Layout);
                RefreshRows();
                ShowStatus($"Duplicated as “{copy.Name}”.", isError: false);
            }
        }

        // ============ Import / Export ============

        private void ImportLayout_Click(object sender, RoutedEventArgs e)
        {
            CancelAnyInlineRename();

            var dialog = new OpenFileDialog
            {
                Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*",
                Title = "Import Remap Layout"
            };

            if (dialog.ShowDialog(this) != true)
                return;

            try
            {
                string json = File.ReadAllText(dialog.FileName);
                string fallbackName = Path.GetFileNameWithoutExtension(dialog.FileName);

                if (!TryParseImportedLayout(json, fallbackName, out string layoutName, out List<RemapEntry>? remaps) || remaps == null)
                {
                    ShowStatus("Invalid layout file. Choose a Helix / KeyRemap JSON layout.", isError: true);
                    return;
                }

                bool exists = AppState.Instance.Layouts.Any(l =>
                    string.Equals(l.Name, layoutName, StringComparison.OrdinalIgnoreCase));

                if (exists)
                {
                    ShowConfirmation(
                        title: $"“{layoutName}” already exists",
                        message: $"Replace the existing “{layoutName}” layout with the {remaps.Count} imported key(s), or keep both as a separate copy?",
                        primaryText: "Replace",
                        primaryAppearance: ControlAppearance.Primary,
                        onPrimary: () =>
                        {
                            var imported = AppState.Instance.ImportLayout(layoutName, remaps, overwriteExisting: true);
                            RefreshRows();
                            ShowStatus($"Replaced “{imported.Name}” ({imported.Remaps.Count} keys).", isError: false);
                        },
                        secondaryText: "Import as copy",
                        onSecondary: () =>
                        {
                            var imported = AppState.Instance.ImportLayout(layoutName, remaps, overwriteExisting: false);
                            RefreshRows();
                            ShowStatus($"Imported “{imported.Name}” ({imported.Remaps.Count} keys).", isError: false);
                        },
                        icon: SymbolRegular.Folder24);
                }
                else
                {
                    var imported = AppState.Instance.ImportLayout(layoutName, remaps, overwriteExisting: false);
                    RefreshRows();
                    ShowStatus($"Imported “{imported.Name}” ({imported.Remaps.Count} keys).", isError: false);
                }
            }
            catch
            {
                ShowStatus("Failed to read layout file. Ensure it is valid JSON.", isError: true);
            }
        }

        private static bool TryParseImportedLayout(string json, string fallbackName, out string name, out List<RemapEntry>? remaps)
        {
            name = fallbackName;
            remaps = null;

            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                remaps = JsonSerializer.Deserialize<List<RemapEntry>>(json);
                return remaps != null;
            }

            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                var single = JsonSerializer.Deserialize<RemapLayout>(json);
                if (single?.Remaps != null)
                {
                    if (!string.IsNullOrWhiteSpace(single.Name))
                        name = single.Name.Trim();
                    remaps = single.Remaps.ToList();
                    return true;
                }
            }

            return false;
        }

        private void ExportLayout_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: LayoutRowViewModel row }) return;

            string safeFileName = SanitizeFileName(row.Layout.Name);
            var dialog = new SaveFileDialog
            {
                Filter = "JSON Files (*.json)|*.json",
                Title = $"Export “{row.Layout.Name}”",
                FileName = safeFileName + ".json"
            };

            if (dialog.ShowDialog(this) != true)
                return;

            try
            {
                string json = JsonSerializer.Serialize(
                    row.Layout.Remaps,
                    ExportJsonOptions);
                File.WriteAllText(dialog.FileName, json);
                ShowStatus($"Exported “{row.Layout.Name}” to {Path.GetFileName(dialog.FileName)}.", isError: false);
            }
            catch
            {
                ShowStatus("Failed to export layout file.", isError: true);
            }
        }

        private static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            string cleaned = new string(name.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray()).Trim();
            return string.IsNullOrWhiteSpace(cleaned) ? "layout" : cleaned;
        }

        // ============ Clear Remaps / Delete Layout ============

        private void ClearRemaps_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: LayoutRowViewModel row } || !row.HasRemaps) return;
            CancelAnyInlineRename();

            int count = row.Layout.Remaps.Count;
            string keyLabel = count == 1 ? "1 remapped key" : $"{count} remapped keys";
            ShowConfirmation(
                title: $"Clear remaps in “{row.Layout.Name}”?",
                message: $"This removes {keyLabel} from this layout. The layout itself will remain saved.",
                primaryText: "Clear remaps",
                primaryAppearance: ControlAppearance.Danger,
                onPrimary: () =>
                {
                    AppState.Instance.ClearLayoutRemaps(row.Layout);
                    RefreshRows();
                    ShowStatus($"Cleared all remaps from “{row.Layout.Name}”.", isError: false);
                });
        }

        private void DeleteLayout_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: LayoutRowViewModel row } || !row.CanDelete) return;
            CancelAnyInlineRename();

            int count = row.Layout.Remaps.Count;
            string detail = count == 0
                ? "This empty layout will be permanently removed."
                : $"This permanently removes this layout and its {(count == 1 ? "1 remapped key" : $"{count} remapped keys")}.";

            ShowConfirmation(
                title: $"Delete “{row.Layout.Name}”?",
                message: detail,
                primaryText: "Delete",
                primaryAppearance: ControlAppearance.Danger,
                onPrimary: () =>
                {
                    string deletedName = row.Layout.Name;
                    if (AppState.Instance.DeleteLayout(row.Layout))
                    {
                        RefreshRows();
                        ShowStatus($"Deleted “{deletedName}”.", isError: false);
                    }
                });
        }

        // ============ Confirmation Overlay ============

        private void ShowConfirmation(
            string title,
            string message,
            string primaryText,
            ControlAppearance primaryAppearance,
            Action onPrimary,
            string? secondaryText = null,
            Action? onSecondary = null,
            SymbolRegular icon = SymbolRegular.Warning24)
        {
            ConfirmTitle.Text = title;
            ConfirmMessage.Text = message;
            ConfirmIcon.Symbol = icon;

            ConfirmPrimaryButton.Content = primaryText;
            ConfirmPrimaryButton.Appearance = primaryAppearance;
            _confirmPrimaryAction = onPrimary;

            if (!string.IsNullOrEmpty(secondaryText) && onSecondary != null)
            {
                ConfirmSecondaryButton.Content = secondaryText;
                ConfirmSecondaryButton.Visibility = Visibility.Visible;
                _confirmSecondaryAction = onSecondary;
            }
            else
            {
                ConfirmSecondaryButton.Visibility = Visibility.Collapsed;
                _confirmSecondaryAction = null;
            }

            ConfirmOverlay.Visibility = Visibility.Visible;
        }

        private void HideConfirmation()
        {
            ConfirmOverlay.Visibility = Visibility.Collapsed;
            _confirmPrimaryAction = null;
            _confirmSecondaryAction = null;
        }

        private void ConfirmPrimary_Click(object sender, RoutedEventArgs e)
        {
            var action = _confirmPrimaryAction;
            HideConfirmation();
            action?.Invoke();
        }

        private void ConfirmSecondary_Click(object sender, RoutedEventArgs e)
        {
            var action = _confirmSecondaryAction;
            HideConfirmation();
            action?.Invoke();
        }

        private void ConfirmCancel_Click(object sender, RoutedEventArgs e) => HideConfirmation();

        // ============ Footer Status ============

        private void ShowStatus(string message, bool isError)
        {
            _statusTimer.Stop();
            StatusDot.Visibility = Visibility.Visible;
            StatusDot.Fill = (Brush)FindResource(isError ? "HelixRedBrush" : "HelixSuccessBrush");
            FooterHintText.Text = message;
            FooterHintText.Foreground = (Brush)FindResource(isError ? "HelixRedBrush" : "TextFillColorPrimaryBrush");
            _statusTimer.Start();
        }

        private void ResetFooterHint()
        {
            StatusDot.Visibility = Visibility.Collapsed;
            FooterHintText.Text = "Changes apply and save automatically.";
            FooterHintText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
        }

        private void Done_Click(object sender, RoutedEventArgs e) => Close();

        // ============ Per-Row ViewModel ============

        public sealed record KeyPreviewPair(string Source, string Target, bool IsLayoutActive);

        public sealed class LayoutRowViewModel : INotifyPropertyChanged
        {
            private bool _isRenaming;
            private string _draftName = string.Empty;
            private string? _renameError;

            public RemapLayout Layout { get; }
            public bool IsActive { get; }
            public bool CanDelete { get; }
            public bool HasRemaps => Layout.Remaps.Count > 0;
            public string Name => Layout.Name;

            public string DeleteTooltip => CanDelete ? "Delete layout" : "At least one layout is required";
            public string ClearTooltip => HasRemaps ? "Clear all remaps in this layout" : "No remaps to clear";

            public string KeyCountLabel
            {
                get
                {
                    int count = Layout.Remaps.Count;
                    return count switch
                    {
                        0 => "Empty",
                        1 => "1 key",
                        _ => $"{count} keys"
                    };
                }
            }

            public IReadOnlyList<KeyPreviewPair> PreviewPairs { get; }
            public string? OverflowLabel { get; }

            public bool IsRenaming
            {
                get => _isRenaming;
                private set
                {
                    if (_isRenaming != value)
                    {
                        _isRenaming = value;
                        OnPropertyChanged();
                    }
                }
            }

            public string DraftName
            {
                get => _draftName;
                set
                {
                    if (_draftName != value)
                    {
                        _draftName = value;
                        OnPropertyChanged();
                        if (!string.IsNullOrEmpty(_renameError))
                            RenameError = null;
                    }
                }
            }

            public string? RenameError
            {
                get => _renameError;
                set
                {
                    if (_renameError != value)
                    {
                        _renameError = value;
                        OnPropertyChanged();
                    }
                }
            }

            public LayoutRowViewModel(RemapLayout layout, bool isActive, bool canDelete)
            {
                Layout = layout;
                IsActive = isActive;
                CanDelete = canDelete;
                _draftName = layout.Name;

                const int maxPreview = 3;
                PreviewPairs = layout.Remaps
                    .Take(maxPreview)
                    .Select(r => new KeyPreviewPair(r.SourceKeyDisplay, r.TargetKeyDisplay, isActive))
                    .ToList();
                OverflowLabel = layout.Remaps.Count > maxPreview
                    ? $"+{layout.Remaps.Count - maxPreview}"
                    : null;
            }

            public void BeginRename()
            {
                DraftName = Layout.Name;
                RenameError = null;
                IsRenaming = true;
            }

            public void CancelRename()
            {
                IsRenaming = false;
                RenameError = null;
                DraftName = Layout.Name;
            }

            public event PropertyChangedEventHandler? PropertyChanged;
            private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
                => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
