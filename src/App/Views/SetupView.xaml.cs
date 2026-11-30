using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VSEvolutionHelper.Core;
using VSEvolutionHelper.UI;

namespace VSEvolutionHelper.Views
{
    /// <summary>Install / update / disable / uninstall, game folder, app updates, log.</summary>
    public partial class SetupView : UserControl
    {
        private AppController _app;

        public SetupView() { InitializeComponent(); }

        internal void Attach(AppController app)
        {
            _app = app;
            app.Changed += Render;
            Log.Line += line => Dispatcher.BeginInvoke(new Action(() => { if (LogBox.IsVisible) LogBox.AppendText(line + Environment.NewLine); }));
            Render();
        }

        private void Render()
        {
            var s = _app.Status;
            var m = _app.Latest;
            bool busy = _app.Busy;
            bool running = s.GameRunning;

            // Mod
            if (!s.GameFound)
            {
                ModHeadline.Text = "Game not found";
                ModDetail.Text = "Point the app at your Vampire Survivors folder below (Change folder…).";
            }
            else if (!s.Installed)
            {
                ModHeadline.Text = "Not installed yet";
                ModDetail.Text = "Install adds MelonLoader (a free mod loader) and the Evolution Helper mod to the game folder. " +
                                 "Remove them any time with Uninstall.";
            }
            else
            {
                bool update = m != null && Installer.UpdateAvailable(s, m);
                ModHeadline.Text = !s.Enabled ? "Installed, but disabled" : update ? "Update available" : "Installed and up to date";
                ModDetail.Text = $"Mod {Versions.Short(s.ModVersion)}" +
                                 (m != null && update ? $" → {m.Mod.Version}" : "") +
                                 $" · MelonLoader {Versions.Short(s.MelonLoaderVersion)}" +
                                 (_app.Session.Connected ? " · connected to the game" : "");
            }
            ModHeadline.Foreground = !s.Installed || !s.Enabled ? Palette.Yellow : Palette.Text;

            InstallButton.Content = !s.Installed ? "Install" : _app.UpdateAvailable ? "Update" : "Reinstall / repair";
            InstallButton.IsEnabled = s.GameFound && !busy && !running;
            ToggleButton.Content = s.Enabled ? "Disable mod" : "Enable mod";
            ToggleButton.Visibility = s.MelonLoaderInstalled ? Visibility.Visible : Visibility.Collapsed;
            ToggleButton.IsEnabled = !busy && !running;
            UninstallButton.Visibility = s.MelonLoaderInstalled || s.ModInstalled ? Visibility.Visible : Visibility.Collapsed;
            UninstallButton.IsEnabled = !busy && !running;

            string progress = _app.Progress;
            if (progress == null && running && s.GameFound) progress = "Close the game to install, update, disable or uninstall.";
            ProgressText.Text = progress ?? "";
            ProgressText.Visibility = string.IsNullOrEmpty(progress) ? Visibility.Collapsed : Visibility.Visible;

            bool untested = s.Installed && s.Enabled && !_app.TestedOnThisGameBuild;
            Warning.Visibility = untested ? Visibility.Visible : Visibility.Collapsed;
            WarningText.Text = "Vampire Survivors has updated since this version of the mod was tested. " +
                               "If the game won't start, click \"Disable mod\" and check back for an update.";

            var hidden = s.GameFound ? Installer.ConsoleHidden(s.GameDir) : null;
            ShowConsole.Visibility = s.MelonLoaderInstalled ? Visibility.Visible : Visibility.Collapsed;
            ShowConsole.IsChecked = hidden != true;

            // Game
            GameHeadline.Text = s.GameFound ? "Vampire Survivors" : "Vampire Survivors not found";
            GameDetail.Text = s.GameFound
                ? s.GameDir + (s.SteamBuild != null ? $"\nSteam build {s.SteamBuild}" : "") + (running ? " · running" : "")
                : "Install it through Steam, or pick its folder if it's somewhere unusual.";
            OpenFolderButton.IsEnabled = s.GameFound;

            // App
            AppHeadline.Text = $"VS Evolution Helper {Versions.Short(Versions.Current)}";
            string checkedAt = _app.LastChecked.HasValue
                ? $"Last checked at {_app.LastChecked.Value:t}; checks again every {Hours(_app.UpdateInterval)}."
                : "";
            AppDetail.Text = m != null
                ? (_app.UpdateAvailable ? $"Version {m.Version} is available. " : "This is the latest version. ") + checkedAt
                : _app.UpdateError != null ? "Couldn't check for updates: " + _app.UpdateError : "Checking for updates…";
            CheckButton.IsEnabled = !busy;
            SilentUpdates.IsChecked = _app.Settings.SilentUpdates;
            LaunchWithGame.IsChecked = _app.Settings.LaunchWithGame;
            CloseWithGame.IsChecked = _app.Settings.CloseWithGame;
            CloseWithGame.IsEnabled = _app.Settings.LaunchWithGame;
        }

        private async void Install_Click(object sender, RoutedEventArgs e)
        {
            if (_app.Status.Installed && _app.UpdateAvailable) await _app.ApplyUpdateAsync();
            else await _app.InstallAsync();
        }

        private static string Hours(TimeSpan t) =>
            t.TotalHours >= 1 ? (t.TotalHours == 1 ? "hour" : $"{t.TotalHours:0.#} hours") : $"{Math.Max(1, (int)t.TotalMinutes)} min";

        private async void Toggle_Click(object sender, RoutedEventArgs e) => await _app.SetEnabledAsync(!_app.Status.Enabled);

        private async void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            var answer = MessageBox.Show(Window.GetWindow(this),
                "Remove MelonLoader and the Evolution Helper mod from the game folder?\n\nYour saves are not affected.",
                "Uninstall", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.OK) await _app.UninstallAsync();
        }

        private void ShowConsole_Click(object sender, RoutedEventArgs e) => _app.SetConsoleHidden(ShowConsole.IsChecked != true);

        private void ChangeFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Find VampireSurvivors.exe",
                Filter = "Vampire Survivors|VampireSurvivors.exe",
                InitialDirectory = _app.Status.GameDir ?? @"C:\Program Files (x86)\Steam\steamapps\common",
            };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true)
                _app.SetGameDir(Path.GetDirectoryName(dialog.FileName));
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e) => Open(_app.Status.GameDir);
        private async void Check_Click(object sender, RoutedEventArgs e) => await _app.CheckForUpdatesAsync(automatic: false);
        private void ReleasePage_Click(object sender, RoutedEventArgs e) => Open(Updater.ReleasesPage);

        private void LaunchWithGame_Click(object sender, RoutedEventArgs e)
        {
            _app.Settings.LaunchWithGame = LaunchWithGame.IsChecked == true;
            _app.Settings.Save();
            Render();
        }

        private void CloseWithGame_Click(object sender, RoutedEventArgs e)
        {
            _app.Settings.CloseWithGame = CloseWithGame.IsChecked == true;
            _app.Settings.Save();
        }

        private void SilentUpdates_Click(object sender, RoutedEventArgs e)
        {
            _app.Settings.SilentUpdates = SilentUpdates.IsChecked == true;
            _app.Settings.Save();
        }

        private void Log_Expanded(object sender, RoutedEventArgs e)
        {
            LogBox.Text = Log.RecentText() + Environment.NewLine;
            LogBox.ScrollToEnd();
        }

        private void OpenLogs_Click(object sender, RoutedEventArgs e) => Open(Paths.DataDir);

        private void OpenMelonLog_Click(object sender, RoutedEventArgs e)
        {
            var log = _app.Status.GameDir == null ? null : Path.Combine(_app.Status.GameDir, "MelonLoader", "Latest.log");
            if (log != null && File.Exists(log)) Open(log);
        }

        private static void Open(string target)
        {
            if (string.IsNullOrEmpty(target)) return;
            try { Process.Start(target); } catch (Exception ex) { Log.Warn($"Couldn't open {target}: {ex.Message}"); }
        }
    }
}
