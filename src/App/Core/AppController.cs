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
        /// <summary>How often a running app looks for a new release (it also checks at startup).</summary>
        public static readonly TimeSpan DefaultUpdateInterval = TimeSpan.FromHours(2);

        private readonly SemaphoreSlim _busy = new SemaphoreSlim(1, 1);
        private readonly DispatcherTimer _poll;
        private readonly DispatcherTimer _updateTimer;
        private bool _updatePending;      // waiting for the game to close
        private string _announcedVersion; // popup already shown for this version (until the app restarts)

        public Settings Settings { get; }
        public Session Session { get; }
        public InstallStatus Status { get; private set; } = new InstallStatus();
        public ReleaseManifest Latest { get; private set; }
        public string UpdateError { get; private set; }
        public bool Busy { get; private set; }
        public string Progress { get; private set; }

        public DateTime? LastChecked { get; private set; }

        /// <summary>The game was already running when the app started (normally: the mod opened the app).</summary>
        public bool OpenedWithGame { get; set; }

        /// <summary>Short message for the banner under the header (null = hidden).</summary>
        public string Banner { get; private set; }
        /// <summary>The banner is about an available update (it shows an "Update…" button).</summary>
        public bool BannerOffersUpdate { get; private set; }

        public bool AppUpdateAvailable => Latest != null && Updater.AppUpdateAvailable(Latest);
        public bool ModUpdateAvailable => Latest != null && Installer.UpdateAvailable(Status, Latest);
        public bool UpdateAvailable => AppUpdateAvailable || ModUpdateAvailable;
        /// <summary>The mod's files can't be replaced while the game has them loaded.</summary>
        public bool UpdateNeedsGameClosed => ModUpdateAvailable && Status.GameRunning;
        public bool UpdatePending => _updatePending;

        /// <summary>The oldest part you have installed (the app or the mod), which is what an update moves you from.</summary>
        public Version InstalledVersion
        {
            get
            {
                var mod = Status.ModVersion;
                bool modCounts = mod != null && mod != new Version(1, 0, 0, 0); // 1.0.0.0 = unversioned first test build
                return modCounts && mod < Versions.Current ? mod : Versions.Current;
            }
        }

        public TimeSpan UpdateInterval
        {
            get => _updateTimer.Interval;
            set => _updateTimer.Interval = value;
        }

        /// <summary>Raised on the UI thread whenever anything above changes.</summary>
        public event Action Changed;

        /// <summary>Raised on the UI thread when a check finds an update the user should hear about (show the popup).</summary>
        public event Action UpdateFound;

        public AppController(Settings settings, Session session)
        {
            Settings = settings;
            Session = session;
            _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _poll.Tick += async (s, e) => await PollAsync();
            _updateTimer = new DispatcherTimer { Interval = DefaultUpdateInterval };
            _updateTimer.Tick += async (s, e) => await CheckForUpdatesAsync(automatic: true);
        }

        public void Start()
        {
            RefreshStatus();
            _poll.Start();
            _updateTimer.Start();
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
            if (!wasRunning || Status.GameRunning) return;

            // The game just closed. A deferred update installs now (an app update restarts the app).
            if (_updatePending)
            {
                _updatePending = false;
                await ApplyUpdateAsync();
            }
            // If the app came up with the game, it goes away with it.
            if (OpenedWithGame && Settings.CloseWithGame && !_updatePending && !Busy)
            {
                Log.Info("The game closed; closing too (opened with the game)");
                Application.Current.MainWindow?.Close();
            }
        }

        public bool TestedOnThisGameBuild =>
            Latest == null || Status.SteamBuild == null || Latest.TestedSteamBuilds == null ||
            Latest.TestedSteamBuilds.Count == 0 || Latest.TestedSteamBuilds.Contains(Status.SteamBuild);

        /// <summary>
        /// Looks for a new release (at startup, every <see cref="UpdateInterval"/>, and from the Setup tab).
        /// Normally announces it with a popup; with "install without asking" it applies it instead.
        /// </summary>
        public async Task CheckForUpdatesAsync(bool automatic)
        {
            UpdateError = null;
            if (!automatic) { Progress = "Checking for updates…"; Changed?.Invoke(); }
            try
            {
                Latest = await Updater.FetchManifestAsync();
                LastChecked = DateTime.Now;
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

            RefreshStatus();
            if (!UpdateAvailable)
            {
                if (!automatic) Progress = "You're up to date.";
                if (BannerOffersUpdate) SetBanner(null);
                Changed?.Invoke();
                return;
            }
            if (!automatic) Progress = null;
            if (_updatePending) { Changed?.Invoke(); return; } // already queued for when the game closes

            if (Settings.SilentUpdates)
            {
                await ApplyUpdateAsync(deferWhileGameRuns: true);
                return;
            }

            SetBanner($"Update {Latest.Version} is available.", offersUpdate: true);
            if (!automatic || _announcedVersion != Latest.Version)
            {
                _announcedVersion = Latest.Version;
                UpdateFound?.Invoke();
            }
        }

        /// <summary>
        /// Installs whatever the latest release changes: the mod/MelonLoader (needs the game closed), then the app
        /// itself (restarts it). If the game is running and the mod must change, the update waits for it to close.
        /// </summary>
        public async Task ApplyUpdateAsync(bool deferWhileGameRuns = false)
        {
            if (Latest == null) return;
            RefreshStatus();
            if (Status.GameRunning && (UpdateNeedsGameClosed || (deferWhileGameRuns && AppUpdateAvailable)))
            {
                DeferUpdateUntilGameCloses();
                return;
            }
            if (ModUpdateAvailable)
            {
                await InstallAsync();
                if (ModUpdateAvailable) return; // failed: the reason is in Progress
            }
            if (AppUpdateAvailable)
            {
                await UpdateAppAsync(); // restarts the app
                return;
            }
            SetBanner($"Updated to version {Latest.Version}.");
        }

        public void DeferUpdateUntilGameCloses()
        {
            if (Latest == null) return;
            _updatePending = true;
            SetBanner($"Update {Latest.Version} installs automatically when you close the game.");
            Log.Info($"Update {Latest.Version} queued until the game closes");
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
        public async Task InstallAsync()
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
            _updatePending = false;
            RefreshStatus();
            if (firstInstall)
            {
                Progress = "Installed! Press Play. The first start shows a black MelonLoader window for 1–3 minutes while it sets up, then the game opens.";
                SetBanner(null);
            }
            else
            {
                Progress = $"Up to date (mod {Latest.Mod.Version}).";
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

        public void SetBanner(string text, bool offersUpdate = false)
        {
            Banner = text;
            BannerOffersUpdate = offersUpdate;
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
