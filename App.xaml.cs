using System;
using System.Threading;
using System.Windows;
using KeyRemap.Core;
using KeyRemap.Views;

namespace KeyRemap
{
    public partial class App : Application
    {
        private static Mutex? _mutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            // Ensure cursor & hooks are always restored on any abnormal exit or OS shutdown
            AppDomain.CurrentDomain.ProcessExit += (_, _) => SafeRestoreAndCleanup();
            AppDomain.CurrentDomain.UnhandledException += (_, _) => SafeRestoreAndCleanup();
            this.SessionEnding += (_, _) => SafeRestoreAndCleanup();

            this.DispatcherUnhandledException += (s, args) =>
            {
                SafeRestoreAndCleanup();
                try { System.IO.File.WriteAllText("crash.log", args.Exception.ToString()); } catch { }
                MessageBox.Show(args.Exception.Message, "Crash");
            };

            const string appName = "KeyRemapAppMutex";
            bool createdNew;

            _mutex = new Mutex(true, appName, out createdNew);

            if (!createdNew)
            {
                // App is already running, exit.
                Current.Shutdown();
                return;
            }

            // Recover immediately if a previous instance was force-killed while the red cursor was active
            CursorManager.RecoverIfNeeded();

            UiSleepController.Initialize();
            SmoothScroll.Register();
            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SafeRestoreAndCleanup();
            base.OnExit(e);
        }

        private static void SafeRestoreAndCleanup()
        {
            KeyboardHookManager.Stop();
            MouseHookManager.Stop();
            CursorManager.Cleanup();
        }
    }
}
