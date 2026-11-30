using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;

namespace KeyRemap.Core
{
    /// <summary>
    /// Tracks whether the Helix application and each registered WPF window are actively in the
    /// foreground. When the user switches to another program (leaving Helix open underneath),
    /// minimizes Helix, or hides it to the tray, UI animations and render loops automatically
    /// pause so CPU usage drops to near 0% while Win32 keyboard/mouse hooks keep running at
    /// full speed.
    /// </summary>
    public static class UiSleepController
    {
        private static readonly Dictionary<Window, bool> WindowStates = new();
        private static bool _initialized;
        private static bool _isAppAwake = true;

        /// <summary>
        /// True while Helix owns OS foreground focus (any Helix window is the foreground window).
        /// </summary>
        public static bool IsAppAwake
        {
            get
            {
                EnsureInitialized();
                return _isAppAwake;
            }
        }

        /// <summary>
        /// Raised when the Helix application gains or loses OS foreground focus.
        /// </summary>
        public static event EventHandler? AppAwakeChanged;

        /// <summary>
        /// Raised when a tracked window transitions between awake and sleeping.
        /// </summary>
        public static event EventHandler<Window>? WindowAwakeChanged;

        /// <summary>
        /// Hooks Application-level Activated / Deactivated events once on startup.
        /// </summary>
        public static void Initialize()
        {
            EnsureInitialized();
        }

        private static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _isAppAwake = DetectInitialForegroundState();

            var app = Application.Current;
            if (app != null)
            {
                app.Activated += OnApplicationActivated;
                app.Deactivated += OnApplicationDeactivated;
            }
        }

        private static bool DetectInitialForegroundState()
        {
            try
            {
                var app = Application.Current;
                if (app != null)
                {
                    foreach (Window w in app.Windows)
                    {
                        if (w.IsActive) return true;
                    }
                }

                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    NativeMethods.GetWindowThreadProcessId(fg, out uint pid);
                    return pid == (uint)Environment.ProcessId;
                }
            }
            catch
            {
                // Fall back to awake if foreground probe fails
            }

            return true;
        }

        /// <summary>
        /// Starts tracking a window's activation, visibility, and minimize state.
        /// Automatically unregisters when the window closes.
        /// </summary>
        public static void RegisterWindow(Window window)
        {
            if (window == null) return;
            EnsureInitialized();

            if (WindowStates.ContainsKey(window))
                return;

            WindowStates[window] = ComputeWindowAwake(window);

            window.Activated += OnWindowActivated;
            window.Deactivated += OnWindowStateEvent;
            window.StateChanged += OnWindowStateEvent;
            window.IsVisibleChanged += OnWindowVisibilityChanged;
            window.Closed += OnWindowClosed;
        }

        /// <summary>
        /// Returns true if the given window is currently visible, not minimized, active, and the
        /// application holds OS foreground focus.
        /// </summary>
        public static bool IsWindowAwake(Window? window)
        {
            EnsureInitialized();

            if (window == null)
                return _isAppAwake;

            if (!WindowStates.ContainsKey(window))
                RegisterWindow(window);

            return ComputeWindowAwake(window);
        }

        private static bool ComputeWindowAwake(Window window)
        {
            return _isAppAwake &&
                   window.IsVisible &&
                   window.WindowState != WindowState.Minimized &&
                   window.IsActive;
        }

        private static void OnApplicationActivated(object? sender, EventArgs e)
        {
            if (!_isAppAwake)
            {
                _isAppAwake = true;
                AppAwakeChanged?.Invoke(null, EventArgs.Empty);
            }

            ReevaluateAllWindows();
        }

        private static void OnApplicationDeactivated(object? sender, EventArgs e)
        {
            if (_isAppAwake)
            {
                _isAppAwake = false;
                AppAwakeChanged?.Invoke(null, EventArgs.Empty);
            }

            ReevaluateAllWindows();
        }

        private static void OnWindowActivated(object? sender, EventArgs e)
        {
            if (!_isAppAwake)
            {
                _isAppAwake = true;
                AppAwakeChanged?.Invoke(null, EventArgs.Empty);
            }

            if (sender is Window window)
                ReevaluateWindow(window);
        }

        private static void OnWindowStateEvent(object? sender, EventArgs e)
        {
            if (sender is Window window)
                ReevaluateWindow(window);
        }

        private static void OnWindowVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is Window window)
                ReevaluateWindow(window);
        }

        private static void OnWindowClosed(object? sender, EventArgs e)
        {
            if (sender is not Window window) return;

            window.Activated -= OnWindowActivated;
            window.Deactivated -= OnWindowStateEvent;
            window.StateChanged -= OnWindowStateEvent;
            window.IsVisibleChanged -= OnWindowVisibilityChanged;
            window.Closed -= OnWindowClosed;
            WindowStates.Remove(window);
        }

        private static void ReevaluateAllWindows()
        {
            if (WindowStates.Count == 0) return;

            // Snapshot keys so handlers cannot break enumeration if a window opens/closes
            var windows = new Window[WindowStates.Count];
            WindowStates.Keys.CopyTo(windows, 0);

            for (int i = 0; i < windows.Length; i++)
            {
                ReevaluateWindow(windows[i]);
            }
        }

        private static void ReevaluateWindow(Window window)
        {
            if (!WindowStates.TryGetValue(window, out bool wasAwake))
                return;

            bool isNowAwake = ComputeWindowAwake(window);
            if (isNowAwake != wasAwake)
            {
                WindowStates[window] = isNowAwake;
                WindowAwakeChanged?.Invoke(null, window);
            }
        }
    }
}
