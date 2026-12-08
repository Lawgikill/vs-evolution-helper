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
                if (!GameLocator.IsRunning()) ActivateOtherInstance(); // don't pull focus away from the game
                Shutdown();
                return;
            }
            Updater.CleanupAfterUpdate();
            // Started alongside a running game (normally by the mod): open quietly and close again with the game.
            bool withGame = GameLocator.IsRunning();
            Log.Info($"Started VS Evolution Helper {BuildInfo.Version}" + (withGame ? " (game already running)" : ""));

            var settings = Settings.Load();
            UI.PriorityStore.Init(settings);
            if (args.GameDir != null) settings.GamePathOverride = args.GameDir;
            if (args.SnapshotDir == null) RememberLocation(settings);
            var session = new Session(Dispatcher);
            // The stage being played picks which priority picks are in use (a stage profile, or the default ones).
            session.Changed += change => UI.PriorityStore.SetStage(session.InRun ? session.State.StageId : null);
            var controller = new AppController(settings, session) { OpenedWithGame = withGame };
            if (args.CheckEverySeconds.HasValue) controller.UpdateInterval = TimeSpan.FromSeconds(args.CheckEverySeconds.Value);
            if (args.Updated) controller.SetBanner($"Updated to version {BuildInfo.Version}.");

            var window = new MainWindow(controller) { ShowActivated = !withGame }; // never pull focus away from the game
            MainWindow = window;
            window.Show();

            if (args.Demo) Dev.InjectDemo(session, args.DemoPick, args.DemoFound, args.DemoFloor);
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

        /// <summary>
        /// Records where this exe lives so the mod can open it when the game starts, and clears Windows'
        /// "downloaded from the internet" mark on it, which would otherwise prompt every time it's opened that way.
        /// </summary>
        private static void RememberLocation(Settings settings)
        {
            try
            {
                var exe = Process.GetCurrentProcess().MainModule.FileName;
                DeleteFile(exe + ":Zone.Identifier");
                if (!string.Equals(settings.ExePath, exe, StringComparison.OrdinalIgnoreCase))
                {
                    settings.ExePath = exe;
                    settings.Save();
                }
            }
            catch (Exception ex) { Log.Warn("Couldn't record the app's location: " + ex.Message); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFile(string path);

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
