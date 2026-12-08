using System;
using System.ComponentModel;
using System.Windows;
using VSEvolutionHelper.Core;
using VSEvolutionHelper.UI;

namespace VSEvolutionHelper
{
    public partial class MainWindow : Window
    {
        private readonly AppController _app;

        internal MainWindow(AppController app)
        {
            InitializeComponent();
            _app = app;
            RestorePlacement();

            Live.Attach(app);
            PrioritiesTab.Attach(app);
            Grimoire.Attach(app);
            UnlocksTab.Attach(app);
            BanishedTab.Attach(app);
            MinimapTab.Attach(app);
            Setup.Attach(app);
            app.Changed += RenderHeader;
            app.Session.Changed += change =>
            {
                RenderHeader();
                if ((change & (SessionChange.Unlocks | SessionChange.Catalog)) != 0) RenderSealed();
            };
            UI.PriorityStore.Changed += RenderSealed;
            app.UpdateFound += ShowUpdateDialog;
            Loaded += (s, e) =>
            {
                app.Start();
                if (!app.Status.Installed) Tabs.SelectedItem = SetupTab; // first run: straight to Setup
            };
            Closing += OnClosing;
            RenderHeader();
            RenderSealed();
        }

        private string _sealedText, _sealedHidden;

        /// <summary>The sealed-items warning, unless hidden (it comes back when it says something else).</summary>
        private void RenderSealed()
        {
            var lines = UI.SealedNotes.Lines(_app.Session);
            _sealedText = lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
            SealedText.Text = _sealedText ?? "";
            SealedBanner.Visibility = _sealedText != null && _sealedText != _sealedHidden ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SealedClose_Click(object sender, RoutedEventArgs e)
        {
            _sealedHidden = _sealedText;
            RenderSealed();
        }

        internal void SelectTab(int index) => Tabs.SelectedIndex = index;

        private void RenderHeader()
        {
            var session = _app.Session;
            var status = _app.Status;
            if (session.Connected)
            {
                Dot.Fill = Palette.Green;
                ConnectionText.Text = session.InRun ? "Connected · in a run" : "Connected to the game";
            }
            else if (status.GameRunning && status.Installed && status.Enabled)
            {
                Dot.Fill = Palette.Yellow;
                ConnectionText.Text = "Game running · waiting for the mod";
            }
            else
            {
                Dot.Fill = Palette.Muted;
                ConnectionText.Text = status.GameRunning ? "Game running without the mod" : "Game not running";
            }

            PlayButton.IsEnabled = status.GameFound && !status.GameRunning && !_app.Busy;
            OnTop.IsChecked = Topmost;

            Banner.Visibility = _app.Banner == null ? Visibility.Collapsed : Visibility.Visible;
            BannerText.Text = _app.Banner ?? "";
            BannerButton.Visibility = _app.BannerOffersUpdate ? Visibility.Visible : Visibility.Collapsed;
            BannerButton.IsEnabled = !_app.Busy;
        }

        private void Play_Click(object sender, RoutedEventArgs e)
        {
            if (!_app.Status.Installed) Tabs.SelectedItem = SetupTab;
            _app.Play();
            if (_app.Status.Installed) Tabs.SelectedItem = LiveTab;
        }

        private void OnTop_Click(object sender, RoutedEventArgs e)
        {
            Topmost = OnTop.IsChecked == true;
            _app.Settings.AlwaysOnTop = Topmost;
            _app.Settings.Save();
        }

        private void BannerButton_Click(object sender, RoutedEventArgs e) => ShowUpdateDialog();

        private Views.UpdateDialog _updateDialog;

        /// <summary>
        /// The "update available" popup. While the game is running it opens without taking focus,
        /// so it never pulls you out of a run.
        /// </summary>
        internal void ShowUpdateDialog()
        {
            if (_app.Latest == null || !_app.UpdateAvailable) return;
            if (_updateDialog != null) { _updateDialog.Activate(); return; }
            bool ownerUsable = IsVisible && WindowState != WindowState.Minimized;
            _updateDialog = new Views.UpdateDialog(_app)
            {
                Owner = ownerUsable ? this : null,
                WindowStartupLocation = ownerUsable ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                ShowActivated = !_app.Status.GameRunning,
            };
            _updateDialog.Closed += (s, e) => _updateDialog = null;
            Log.Info($"Showing the update popup for {_app.Latest.Version}");
            _updateDialog.Show();
        }
        private void BannerClose_Click(object sender, RoutedEventArgs e) => _app.SetBanner(null);

        private void RestorePlacement()
        {
            var s = _app.Settings;
            Topmost = s.AlwaysOnTop;
            if (s.Width >= MinWidth && s.Height >= MinHeight) { Width = s.Width; Height = s.Height; }
            if (s.Left.HasValue && s.Top.HasValue)
            {
                var area = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                    SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                if (area.Contains(new Point(s.Left.Value + 40, s.Top.Value + 20)))
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = s.Left.Value;
                    Top = s.Top.Value;
                }
            }
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            var s = _app.Settings;
            var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            s.Left = bounds.Left;
            s.Top = bounds.Top;
            s.Width = bounds.Width;
            s.Height = bounds.Height;
            s.Save();
        }
    }
}
