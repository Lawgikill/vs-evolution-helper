using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace VSEvolutionHelper.Core
{
    /// <summary>App-level logic: install status, updates, and the actions behind the Setup tab and header buttons.</summary>
    internal sealed class AppController
    {
        private readonly SemaphoreSlim _busy = new SemaphoreSlim(1, 1);
        private readonly DispatcherTimer _poll;
        private bool _modUpdatePending;

        public Settings Settings { get; }
        public Session Session { get; }
        public InstallStatus Status { get; private set; } = new InstallStatus();
        public ReleaseManifest Latest { get; private set; }
        public string UpdateError { get; private set; }
        public bool Busy { get; private set; }
        public string Progress { get; private set; }

        /// <summary>Short message for the banner under the header (null = hidden).</summary>
        public string Banner { get; private set; }
        public bool BannerOffersAppUpdate { get; private set; }

        /// <summary>Raised on the UI thread whenever anything above changes.</summary>
        public event Action Changed;

        public AppController(Settings settings, Session session)
        {
            Settings = settings;
            Session = session;
            _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _poll.Tick += async (s, e) => await PollAsync();
        }

        public void Start()
        {
            RefreshStatus();
            _poll.Start();
            _ = CheckForUpdatesAsync(automatic: true);
        }

        public void RefreshStatus()
        {
            var dir = GameLocator.Find(Settings.GamePathOverride);
            Status = Installer.Status(dir);
            Changed?.Invoke();
        }

        private async Task PollAsync()
        {
            bool wasRunning = Status.GameRunning;
            if (!Busy) RefreshStatus();
            // A mod update waits until the game closes.
            if (wasRunning && !Status.GameRunning && _modUpdatePending && Settings.AutoUpdate)
                await InstallAsync(automatic: true);
        }

        public bool TestedOnThisGameBuild =>
            Latest == null || Status.SteamBuild == null || Latest.TestedSteamBuilds == null ||
            Latest.TestedSteamBuilds.Count == 0 || Latest.TestedSteamBuilds.Contains(Status.SteamBuild);

        public async Task CheckForUpdatesAsync(bool automatic)
        {
            UpdateError = null;
            Progress = automatic ? Progress : "Checking for updates…";
            Changed?.Invoke();
            try
            {
                Latest = await Updater.FetchManifestAsync();
                Log.Info($"Latest release: {Latest.Version} (app {Latest.App?.Version}, mod {Latest.Mod?.Version}, MelonLoader {Latest.MelonLoader?.Version})");
            }
            catch (Exception ex)
            {
                UpdateError = ex.Message;
                Log.Warn("Update check failed: " + ex.Message);
                if (!automatic) Progress = "Couldn't check for updates: " + ex.Message;
                Changed?.Invoke();
                return;
            }
            if (!automatic) Progress = null;

            if (Updater.AppUpdateAvailable(Latest))
            {
                if (automatic && Settings.AutoUpdate && !Session.Connected) { await UpdateAppAsync(); return; }
                SetBanner($"Version {Latest.App.Version} of this app is available.", offersAppUpdate: true);
            }

            RefreshStatus();
            if (Installer.UpdateAvailable(Status, Latest))
            {
                if (Status.GameRunning)
                {
                    _modUpdatePending = true;
                    SetBanner($"Mod update {Latest.Mod.Version} is ready. It installs when you close the game.");
                }
                else if (Settings.AutoUpdate || !automatic)
                {
                    await InstallAsync(automatic: true);
                }
                else
                {
                    SetBanner($"Mod update {Latest.Mod.Version} is available on the Setup tab.");
                }
            }
            Changed?.Invoke();
        }

        public async Task UpdateAppAsync()
        {
            if (Latest == null || !Updater.AppUpdateAvailable(Latest)) return;
            await RunBusyAsync($"Updating the app to {Latest.App.Version}…", async progress =>
            {
                await Updater.SelfUpdateAsync(Latest, progress);
                Application.Current.Shutdown();
            });
        }

        /// <summary>Install (first time) or update MelonLoader + the mod to the latest release.</summary>
        public async Task InstallAsync(bool automatic = false)
        {
            if (Status.GameDir == null) { Progress = "Vampire Survivors wasn't found. Use \"Change…\" to pick its folder."; Changed?.Invoke(); return; }
            if (Latest == null)
            {
                await CheckForUpdatesAsync(automatic: true);
                if (Latest == null) { Progress = "Couldn't reach GitHub: " + UpdateError; Changed?.Invoke(); return; }
            }
            bool firstInstall = !Status.Installed;
            bool ok = await RunBusyAsync(firstInstall ? "Installing…" : "Updating…", async progress =>
            {
                await Installer.InstallAsync(Status.GameDir, Latest, progress);
            });
            if (!ok) return;
            _modUpdatePending = false;
            RefreshStatus();
            if (firstInstall)
            {
                Progress = "Installed! Press Play. The first start shows a black MelonLoader window for 1–3 minutes while it sets up, then the game opens.";
                SetBanner(null);
            }
            else
            {
                Progress = $"Up to date (mod {Latest.Mod.Version}).";
                if (automatic) SetBanner($"Updated the mod to {Latest.Mod.Version}.");
            }
            Changed?.Invoke();
        }

        public Task UninstallAsync() => RunBusyAsync("Removing…", progress =>
        {
            Installer.Uninstall(Status.GameDir);
            progress.Report("Removed MelonLoader and the mod. The game is back to normal.");
            return Task.CompletedTask;
        }, keepProgress: true);

        public Task SetEnabledAsync(bool enabled) => RunBusyAsync(enabled ? "Enabling…" : "Disabling…", progress =>
        {
            Installer.SetEnabled(Status.GameDir, enabled);
            progress.Report(enabled ? "Mod enabled." : "Mod disabled. The game starts without mods until you enable it again.");
            return Task.CompletedTask;
        }, keepProgress: true);

        public void SetConsoleHidden(bool hidden)
        {
            try { Installer.SetConsoleHidden(Status.GameDir, hidden); }
            catch (Exception ex) { Progress = "Couldn't change the console setting: " + ex.Message; Changed?.Invoke(); }
        }

        public void SetGameDir(string dir)
        {
            Settings.GamePathOverride = dir;
            Settings.Save();
            RefreshStatus();
        }

        public void Play()
        {
            try { Process.Start("steam://rungameid/" + GameLocator.SteamAppId); }
            catch (Exception ex) { Progress = "Couldn't start the game through Steam: " + ex.Message; Changed?.Invoke(); }
        }

        public void SetBanner(string text, bool offersAppUpdate = false)
        {
            Banner = text;
            BannerOffersAppUpdate = offersAppUpdate;
            Changed?.Invoke();
        }

        private async Task<bool> RunBusyAsync(string label, Func<IProgress<string>, Task> work, bool keepProgress = false)
        {
            if (!await _busy.WaitAsync(0)) return false;
            Busy = true;
            Progress = label;
            Changed?.Invoke();
            var progress = new Progress<string>(p => { Progress = p; Changed?.Invoke(); });
            try
            {
                await work(progress);
                if (!keepProgress) Progress = null;
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(label.TrimEnd('…') + " failed", ex);
                Progress = ex is UnauthorizedAccessException
                    ? "Windows blocked a file change in the game folder. Try running this app as administrator."
                    : ex.Message;
                return false;
            }
            finally
            {
                Busy = false;
                _busy.Release();
                RefreshStatus();
            }
        }
    }
}
