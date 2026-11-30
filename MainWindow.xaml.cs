using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using KeyRemap.ViewModels;
using KeyRemap.Views;
using KeyRemap.Core;

namespace KeyRemap
{
    public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
    {
        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        private System.Drawing.Icon? _trayActiveIcon;
        private System.Drawing.Icon? _trayInactiveIcon;
        private bool? _lastTrayIconActive;

        public MainWindow()
        {
            InitializeComponent();
            UiSleepController.RegisterWindow(this);
            
            // Watch OS theme changes to prevent dark text on dark background
            Wpf.Ui.Appearance.SystemThemeWatcher.Watch(this);
            
            var state = AppState.Instance;
            
            UpdateTrayIcon(state.IsKeyboardManagerEnabled);
            
            state.PropertyChanged += (s, e) => {
                if (e.PropertyName == nameof(AppState.IsKeyboardManagerEnabled))
                    UpdateTrayIcon(state.IsKeyboardManagerEnabled);
            };

            this.Loaded += (s, e) => 
            {
                // Navigate to Dashboard initially once the window is fully loaded
                RootNavigation.Navigate(typeof(DashboardPage));

                // Trim memory after startup — release all init objects
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                    new Action(TrimMemory));
            };
        }

        public void NavigateToKeyboardManager()
        {
            RootNavigation.Navigate(typeof(KeyboardManagerPage));
        }

        public void NavigateToMouseScroll()
        {
            RootNavigation.Navigate(typeof(MouseScrollPage));
        }

        private void UpdateTrayIcon(bool active)
        {
            if (_lastTrayIconActive == active)
                return;

            try
            {
                var icon = active
                    ? (_trayActiveIcon ??= LoadTrayIcon("pack://application:,,,/Assets/Icons/helix_icon.ico"))
                    : (_trayInactiveIcon ??= LoadTrayIcon("pack://application:,,,/Assets/tray_inactive.ico"));

                if (icon != null)
                {
                    TrayIcon.Icon = icon;
                    _lastTrayIconActive = active;
                }
            }
            catch
            {
                // Ignore if icons are missing during dev
            }
        }

        private static System.Drawing.Icon? LoadTrayIcon(string packUri)
        {
            var streamInfo = Application.GetResourceStream(new Uri(packUri));
            if (streamInfo == null) return null;
            using var stream = streamInfo.Stream;
            return new System.Drawing.Icon(stream);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            e.Cancel = true;
            this.Hide();
            // Window hidden to tray — flush all UI memory back to OS
            TrimMemory();
        }

        private void TrayIcon_TrayMouseDoubleClick(object sender, RoutedEventArgs e)
        {
            this.Show();
            this.WindowState = WindowState.Normal;
            this.Activate();
        }

        private void MenuItemOpen_Click(object sender, RoutedEventArgs e)
        {
            this.Show();
            this.WindowState = WindowState.Normal;
            this.Activate();
        }

        private void MenuItemExit_Click(object sender, RoutedEventArgs e)
        {
            MouseHookManager.Stop();
            KeyboardHookManager.Stop();
            CursorManager.Cleanup();
            TrayIcon.Dispose();
            _trayActiveIcon?.Dispose();
            _trayActiveIcon = null;
            _trayInactiveIcon?.Dispose();
            _trayInactiveIcon = null;
            Application.Current.Shutdown();
        }

        /// <summary>
        /// Forces GC and tells Windows to page out unused memory.
        /// Drops working set from ~130MB to ~15-25MB while in tray.
        /// </summary>
        private static void TrimMemory()
        {
            // Non-blocking Gen2 collection so low-level input hooks never stall during tray hide
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
            SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
        }
    }
}