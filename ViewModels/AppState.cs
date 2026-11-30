using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using KeyRemap.Models;
using KeyRemap.Core;
using KeyRemap.Services;

namespace KeyRemap.ViewModels
{
    public class AppState : INotifyPropertyChanged
    {
        private static AppState? _instance;
        public static AppState Instance => _instance ??= new AppState();

        private bool _isKeyboardManagerEnabled;
        public bool IsKeyboardManagerEnabled
        {
            get => _isKeyboardManagerEnabled;
            set
            {
                if (_isKeyboardManagerEnabled != value)
                {
                    _isKeyboardManagerEnabled = value;
                    OnPropertyChanged();
                    
                    if (_isKeyboardManagerEnabled)
                        KeyboardHookManager.Start();
                    else
                        KeyboardHookManager.Stop();
                }
            }
        }

        private bool _isMouseScrollEnabled;
        public bool IsMouseScrollEnabled
        {
            get => _isMouseScrollEnabled;
            set
            {
                if (_isMouseScrollEnabled != value)
                {
                    _isMouseScrollEnabled = value;
                    OnPropertyChanged();
                    
                    if (_isMouseScrollEnabled)
                        MouseHookManager.Start();
                    else
                    {
                        MouseHookManager.Stop();
                        IsScrollModeActive = false;
                    }
                    SaveSettings();
                }
            }
        }

        private bool _isScrollModeActive;
        public bool IsScrollModeActive
        {
            get => _isScrollModeActive;
            set
            {
                if (_isScrollModeActive != value)
                {
                    _isScrollModeActive = value;
                    OnPropertyChanged();
                    // Keep the hook manager's local flag in sync
                    MouseHookManager.IsScrollModeActive = value;
                }
            }
        }

        private int _mouseHoldDelayMs = 200;
        public int MouseHoldDelayMs
        {
            get => _mouseHoldDelayMs;
            set
            {
                if (_mouseHoldDelayMs != value)
                {
                    _mouseHoldDelayMs = value;
                    MouseHookManager.HoldDelayMs = value;
                    OnPropertyChanged();
                    SaveSettings();
                }
            }
        }

        private int _mouseScrollIntervalMs = 80;
        public int MouseScrollIntervalMs
        {
            get => _mouseScrollIntervalMs;
            set
            {
                if (_mouseScrollIntervalMs != value)
                {
                    _mouseScrollIntervalMs = value;
                    MouseHookManager.ScrollIntervalMs = value;
                    OnPropertyChanged();
                    SaveSettings();
                }
            }
        }

        private ObservableCollection<RemapLayout> _layouts = new ObservableCollection<RemapLayout>();
        public ObservableCollection<RemapLayout> Layouts
        {
            get => _layouts;
            set
            {
                _layouts = value;
                OnPropertyChanged();
            }
        }

        private RemapLayout? _currentLayout;
        public RemapLayout? CurrentLayout
        {
            get => _currentLayout;
            set
            {
                if (_currentLayout != value)
                {
                    _currentLayout = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(Remaps));
                    UpdateHookRemaps();
                    SaveSettings();
                }
            }
        }

        // Keep Remaps property for backward compatibility with UI
        public ObservableCollection<RemapEntry>? Remaps
        {
            get => _currentLayout?.Remaps;
        }

        public AppState()
        {
            var settings = ConfigService.LoadSettings();
            _layouts = new ObservableCollection<RemapLayout>(settings.Layouts);
            _currentLayout = _layouts.FirstOrDefault(l => l.Name == settings.CurrentLayoutName) ?? _layouts.FirstOrDefault();
            
            _isMouseScrollEnabled = settings.IsMouseScrollEnabled;
            _mouseHoldDelayMs = settings.MouseHoldDelay;
            _mouseScrollIntervalMs = settings.MouseScrollInterval;
            MouseHookManager.HoldDelayMs = _mouseHoldDelayMs;
            MouseHookManager.ScrollIntervalMs = _mouseScrollIntervalMs;

            UpdateHookRemaps();

            if (_isMouseScrollEnabled)
            {
                MouseHookManager.Start();
            }
        }

        public void SaveSettings()
        {
            if (_currentLayout == null) return;
            
            var settings = new AppSettings
            {
                Layouts = _layouts.ToList(),
                CurrentLayoutName = _currentLayout.Name,
                IsMouseScrollEnabled = _isMouseScrollEnabled,
                MouseHoldDelay = _mouseHoldDelayMs,
                MouseScrollInterval = _mouseScrollIntervalMs
            };
            ConfigService.SaveSettings(settings);
        }

        public void UpdateLayoutRemaps(RemapLayout layout, IEnumerable<RemapEntry> remaps)
        {
            layout.Remaps = new ObservableCollection<RemapEntry>(
                remaps.Select(r => new RemapEntry { SourceKey = r.SourceKey, TargetKey = r.TargetKey }));

            if (ReferenceEquals(_currentLayout, layout))
            {
                OnPropertyChanged(nameof(Remaps));
                UpdateHookRemaps();
            }

            SaveSettings();
        }

        public bool TryCreateLayout(string rawName, out RemapLayout? created, out string? error, IEnumerable<RemapEntry>? initialRemaps = null)
        {
            created = null;
            string name = (rawName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                error = "Please enter a layout name.";
                return false;
            }

            if (_layouts.Any(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                error = $"A layout named “{name}” already exists.";
                return false;
            }

            var layout = new RemapLayout
            {
                Name = name,
                Remaps = initialRemaps != null
                    ? new ObservableCollection<RemapEntry>(initialRemaps.Select(r => new RemapEntry { SourceKey = r.SourceKey, TargetKey = r.TargetKey }))
                    : new ObservableCollection<RemapEntry>()
            };
            _layouts.Add(layout);
            CurrentLayout = layout;
            created = layout;
            error = null;
            return true;
        }

        public bool TryRenameLayout(RemapLayout layout, string rawName, out string? error)
        {
            string name = (rawName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                error = "Layout name cannot be empty.";
                return false;
            }

            if (_layouts.Any(l => !ReferenceEquals(l, layout) &&
                                  string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                error = $"A layout named “{name}” already exists.";
                return false;
            }

            if (!string.Equals(layout.Name, name, StringComparison.Ordinal))
            {
                layout.Name = name;
                SaveSettings();
            }

            error = null;
            return true;
        }

        public RemapLayout DuplicateLayout(RemapLayout source)
        {
            string copyName = GenerateUniqueLayoutName($"{source.Name} (Copy)");
            var clonedRemaps = source.Remaps.Select(r => new RemapEntry
            {
                SourceKey = r.SourceKey,
                TargetKey = r.TargetKey
            });

            var duplicate = new RemapLayout
            {
                Name = copyName,
                Remaps = new ObservableCollection<RemapEntry>(clonedRemaps)
            };

            int idx = _layouts.IndexOf(source);
            if (idx >= 0 && idx < _layouts.Count - 1)
                _layouts.Insert(idx + 1, duplicate);
            else
                _layouts.Add(duplicate);

            CurrentLayout = duplicate;
            return duplicate;
        }

        public RemapLayout ImportLayout(string desiredName, IEnumerable<RemapEntry> remaps, bool overwriteExisting)
        {
            string cleanName = string.IsNullOrWhiteSpace(desiredName) ? "Imported Layout" : desiredName.Trim();
            var clonedRemaps = new ObservableCollection<RemapEntry>(
                remaps.Select(r => new RemapEntry { SourceKey = r.SourceKey, TargetKey = r.TargetKey }));

            var existing = _layouts.FirstOrDefault(l =>
                string.Equals(l.Name, cleanName, StringComparison.OrdinalIgnoreCase));

            if (existing != null && overwriteExisting)
            {
                existing.Remaps = clonedRemaps;
                if (ReferenceEquals(_currentLayout, existing))
                {
                    OnPropertyChanged(nameof(Remaps));
                    UpdateHookRemaps();
                    SaveSettings();
                }
                else
                {
                    CurrentLayout = existing;
                }
                return existing;
            }

            string finalName = existing != null ? GenerateUniqueLayoutName(cleanName) : cleanName;
            var imported = new RemapLayout
            {
                Name = finalName,
                Remaps = clonedRemaps
            };

            _layouts.Add(imported);
            CurrentLayout = imported;
            return imported;
        }

        public void ClearLayoutRemaps(RemapLayout layout)
        {
            layout.Remaps.Clear();
            if (ReferenceEquals(_currentLayout, layout))
            {
                OnPropertyChanged(nameof(Remaps));
                UpdateHookRemaps();
            }
            SaveSettings();
        }

        public bool DeleteLayout(RemapLayout layout)
        {
            if (_layouts.Count <= 1 || !_layouts.Contains(layout))
                return false;

            int removedIndex = _layouts.IndexOf(layout);
            bool wasCurrent = ReferenceEquals(_currentLayout, layout);
            _layouts.Remove(layout);

            if (wasCurrent)
            {
                int nextIndex = Math.Clamp(removedIndex, 0, _layouts.Count - 1);
                CurrentLayout = _layouts[nextIndex];
            }
            else
            {
                SaveSettings();
            }

            return true;
        }

        public string GenerateUniqueLayoutName(string baseName)
        {
            string root = string.IsNullOrWhiteSpace(baseName) ? "New Layout" : baseName.Trim();
            if (!_layouts.Any(l => string.Equals(l.Name, root, StringComparison.OrdinalIgnoreCase)))
                return root;

            int suffix = 2;
            while (true)
            {
                string candidate = $"{root} {suffix}";
                if (!_layouts.Any(l => string.Equals(l.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                    return candidate;
                suffix++;
            }
        }

        public void UpdateHookRemaps()
        {
            var dict = new System.Collections.Generic.Dictionary<System.Windows.Input.Key, System.Windows.Input.Key>();
            if (_currentLayout != null)
            {
                foreach (var r in _currentLayout.Remaps)
                {
                    dict[r.SourceKey] = r.TargetKey;
                }
            }
            KeyboardHookManager.UpdateRemaps(dict);
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
