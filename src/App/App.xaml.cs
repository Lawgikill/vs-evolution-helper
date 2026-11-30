using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using VSEvolutionHelper.Core;

namespace VSEvolutionHelper
{
    public partial class App : Application
    {
        private const string MutexName = @"Local\VSEvolutionHelper.SingleInstance";
        private Mutex _mutex;
        private bool _ownsMutex;
        private PipeServer _pipe;

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Log.Init();
            DispatcherUnhandledException += (s, a) =>
            {
                Log.Error("Unexpected error", a.Exception);
                MessageBox.Show("Something went wrong:\n\n" + a.Exception.Message + "\n\nDetails are in the log (Setup → Troubleshooting log).",
                    "VS Evolution Helper", MessageBoxButton.OK, MessageBoxImage.Warning);
                a.Handled = true;
            };

            var args = CommandLine.Parse(e.Args);
            if (args.Manifest != null) Updater.ManifestOverride = args.Manifest;

            if (args.Cli != null)
            {
                Shutdown(await Dev.RunCliAsync(args));
                return;
            }

            // Screenshot runs (testing) may run next to the real app; everything else is single-instance.
            if (args.SnapshotDir == null && !AcquireSingleInstance(args.Updated))
            {
                ActivateOtherInstance();
                Shutdown();
                return;
            }
            Updater.CleanupAfterUpdate();
            Log.Info($"Started VS Evolution Helper {BuildInfo.Version}");

            var settings = Settings.Load();
            if (args.GameDir != null) settings.GamePathOverride = args.GameDir;
            var session = new Session(Dispatcher);
            var controller = new AppController(settings, session);
            if (args.CheckEverySeconds.HasValue) controller.UpdateInterval = TimeSpan.FromSeconds(args.CheckEverySeconds.Value);
            if (args.Updated) controller.SetBanner($"Updated to version {BuildInfo.Version}.");

            var window = new MainWindow(controller);
            MainWindow = window;
            window.Show();

            if (args.Demo) Dev.InjectDemo(session);
            else if (args.SnapshotDir == null)
            {
                _pipe = new PipeServer(session);
                _pipe.Start();
            }
            if (args.SnapshotDir != null)
            {
                await Dev.SnapshotAsync(window, args.SnapshotDir);
                Shutdown();
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _pipe?.Dispose();
            if (_ownsMutex) { try { _mutex.ReleaseMutex(); } catch { } }
            _mutex?.Dispose();
            base.OnExit(e);
        }

        private bool AcquireSingleInstance(bool afterUpdate)
        {
            _mutex = new Mutex(false, MutexName);
            try { _ownsMutex = _mutex.WaitOne(afterUpdate ? TimeSpan.FromSeconds(20) : TimeSpan.Zero); }
            catch (AbandonedMutexException) { _ownsMutex = true; }
            return _ownsMutex;
        }

        private static void ActivateOtherInstance()
        {
            try
            {
                var me = Process.GetCurrentProcess();
                var other = Process.GetProcessesByName(me.ProcessName).FirstOrDefault(p => p.Id != me.Id && p.MainWindowHandle != IntPtr.Zero);
                if (other == null) return;
                ShowWindow(other.MainWindowHandle, 9 /* SW_RESTORE */);
                SetForegroundWindow(other.MainWindowHandle);
            }
            catch { }
        }

        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    }
}
