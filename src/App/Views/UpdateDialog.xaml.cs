using System;
using System.Linq;
using System.Windows;
using VSEvolutionHelper.Core;

namespace VSEvolutionHelper.Views
{
    /// <summary>"Update available": what's new, and Update now / Later (or "when I close the game").</summary>
    public partial class UpdateDialog : Window
    {
        private readonly AppController _app;
        private string _error;

        internal UpdateDialog(AppController app)
        {
            InitializeComponent();
            _app = app;
            _app.Changed += Render;
            Closed += (s, e) => _app.Changed -= Render;
            Render();
        }

        private void Render()
        {
            var m = _app.Latest;
            if (m == null) return;
            VersionText.Text = $"Version {m.Version} · you have {Versions.Short(_app.InstalledVersion)}";

            var notes = PlainNotes(m.Notes);
            NotesText.Text = notes;
            NotesPanel.Visibility = notes.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

            if (_app.Busy)
            {
                StatusText.Text = _app.Progress ?? "Updating…";
                PrimaryButton.IsEnabled = LaterButton.IsEnabled = false;
                return;
            }
            PrimaryButton.IsEnabled = LaterButton.IsEnabled = true;

            if (_app.UpdatePending)
            {
                PrimaryButton.Content = "OK";
                StatusText.Text = "It installs automatically as soon as you close the game.";
            }
            else if (_app.UpdateNeedsGameClosed)
            {
                PrimaryButton.Content = "Update when I close the game";
                StatusText.Text = "The game is running, and the mod can't be replaced while it's open.";
            }
            else
            {
                PrimaryButton.Content = "Update now";
                StatusText.Text = _app.AppUpdateAvailable ? "The app restarts to finish updating. It only takes a moment." : "";
            }
            if (_error != null) StatusText.Text = _error;
            StatusText.Visibility = string.IsNullOrEmpty(StatusText.Text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private async void Primary_Click(object sender, RoutedEventArgs e)
        {
            if (_app.UpdatePending) { Close(); return; }
            if (_app.UpdateNeedsGameClosed) { _app.DeferUpdateUntilGameCloses(); Close(); return; }

            _error = null;
            await _app.ApplyUpdateAsync(); // an app update restarts the app from in here
            if (!_app.UpdateAvailable) { Close(); return; }
            _error = "The update didn't finish: " + (_app.Progress ?? "see the troubleshooting log on the Setup tab.");
            Render();
        }

        private void Later_Click(object sender, RoutedEventArgs e) => Close();

        /// <summary>Release notes are written in Markdown on GitHub; show them as plain text with bullets.</summary>
        internal static string PlainNotes(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown)) return "";
            var lines = markdown.Replace("\r", "").Split('\n')
                .Select(l => l.Replace("**", "").Replace("`", "").TrimEnd())
                .Select(l => l.TrimStart().StartsWith("- ") || l.TrimStart().StartsWith("* ") ? "•  " + l.TrimStart().Substring(2) : l);
            return string.Join("\n", lines).Trim();
        }
    }
}
