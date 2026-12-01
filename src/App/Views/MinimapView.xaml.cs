using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;

namespace VSEvolutionHelper.Views
{
    /// <summary>
    /// The in-game minimap's settings: on/off, size, opacity, zoom. The game keeps them (the M key and the minimap's
    /// +/- buttons change them too), so this page shows what the mod reports and sends changes as one command.
    /// </summary>
    public partial class MinimapView : UserControl
    {
        private const double DefaultWidth = 300, DefaultOpacity = 0.9, DefaultZoom = 1;
        private static readonly TimeSpan HoldReports = TimeSpan.FromSeconds(1.5);

        private AppController _app;
        private bool _syncing;                       // the controls are being set from the game's report: don't send
        private DateTime _lastEdit = DateTime.MinValue;
        private readonly DispatcherTimer _send;

        public MinimapView()
        {
            InitializeComponent();
            // While a slider moves, send at most every 120 ms (the latest values), so the game follows along.
            _send = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _send.Tick += (s, e) => { _send.Stop(); Send(); };
        }

        internal void Attach(AppController app)
        {
            _app = app;
            app.Session.Changed += change => { if ((change & (SessionChange.State | SessionChange.Connection)) != 0) Render(); };
            app.Changed += () => { if (!_app.Session.Connected) Render(); };
            Render();
        }

        private void Render()
        {
            var session = _app.Session;
            var state = session.Connected ? session.State : null;
            var m = state?.Minimap;
            Controls.IsEnabled = m != null;

            string status = null;
            if (!session.Connected) status = "Start the game to change these: the game keeps the minimap's settings.";
            else if (m == null) status = "Update the mod (Setup tab) to change these from here.";
            else if (!state.InRun) status = "Changes show in your next run.";
            else if (m.On && !m.Shown) status = "No minimap on screen right now: it needs the map (the Milky Way Map relic), and it hides while the pause menu is open.";
            StatusText.Text = status ?? "";
            StatusCard.Visibility = status == null ? Visibility.Collapsed : Visibility.Visible;

            // Follow the game (M key, its +/- buttons), but not while you're adjusting things here.
            if (m != null && DateTime.UtcNow - _lastEdit > HoldReports)
            {
                _syncing = true;
                try
                {
                    ShowCheck.IsChecked = m.On;
                    SizeSlider.Value = Clamp(SizeSlider, m.Width);
                    OpacitySlider.Value = Clamp(OpacitySlider, m.Opacity * 100);
                    if (m.ZoomMin > 0 && m.ZoomMax > m.ZoomMin)
                    {
                        ZoomSlider.Minimum = -Math.Log10(m.ZoomMax);
                        ZoomSlider.Maximum = -Math.Log10(m.ZoomMin);
                    }
                    ZoomSlider.Value = Clamp(ZoomSlider, -Math.Log10(Math.Max(0.01, m.Zoom)));
                }
                finally { _syncing = false; }
            }
            UpdateLabels();
        }

        private static double Clamp(Slider s, double v) => Math.Max(s.Minimum, Math.Min(s.Maximum, v));

        /// <summary>The game's zoom factor (bigger shows more): the slider is its log, reversed so right is closer.</summary>
        private double ZoomFactor => Math.Round(Math.Pow(10, -ZoomSlider.Value), 2);

        private void UpdateLabels()
        {
            SizeValue.Text = $"{SizeSlider.Value / DefaultWidth * 100:0}%";
            OpacityValue.Text = $"{OpacitySlider.Value:0}%";
            ZoomValue.Text = $"{1 / ZoomFactor:0.0}×";
        }

        private void Edited(object sender, RoutedEventArgs e)
        {
            if (_app == null || _syncing) return;
            _lastEdit = DateTime.UtcNow;
            UpdateLabels();
            if (!_send.IsEnabled) _send.Start();
        }

        private void Send()
        {
            var m = new MinimapState
            {
                On = ShowCheck.IsChecked == true,
                Width = (float)Math.Round(SizeSlider.Value),
                Opacity = (float)Math.Round(OpacitySlider.Value / 100, 2),
                Zoom = (float)ZoomFactor,
            };
            _lastEdit = DateTime.UtcNow;
            CompanionCommandFile.Send(CompanionCommands.MinimapCommand(m));
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            _syncing = true;
            try
            {
                ShowCheck.IsChecked = true;
                SizeSlider.Value = DefaultWidth;
                OpacitySlider.Value = DefaultOpacity * 100;
                ZoomSlider.Value = Clamp(ZoomSlider, -Math.Log10(DefaultZoom));
            }
            finally { _syncing = false; }
            Edited(sender, e);
        }
    }
}
