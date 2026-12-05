using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;
using VSEvolutionHelper.UI;

namespace VSEvolutionHelper.Views
{
    /// <summary>
    /// What you banished in your last runs, from the log the mod keeps (<see cref="BanishLog"/>), with this run's banishes
    /// live while you play.
    /// </summary>
    public partial class BanishedView : UserControl
    {
        private const int EarlierShown = 10;
        private AppController _app;
        private BanishLog _log;
        private string _stateKey = "";

        private static string LogFile => Path.Combine(Paths.DataDir, BanishLog.FileName);

        public BanishedView() { InitializeComponent(); }

        internal void Attach(AppController app)
        {
            _app = app;
            Intro.Text = "What you banish on level-ups, run by run. The mod keeps your last " + BanishLog.MaxRuns +
                         " runs, also when this window is closed.";
            app.Session.Changed += change =>
            {
                if ((change & SessionChange.Catalog) != 0) Render();
                if ((change & (SessionChange.State | SessionChange.Connection)) == 0) return;
                // The mod saves the log before it sends the state, so a new banish or a new run means a fresh read.
                var state = app.Session.State;
                var key = state == null ? "" : state.InRun + "|" + string.Join(",", state.Banished ?? new List<string>());
                if (key == _stateKey) return;
                _stateKey = key;
                Reload();
            };
            IsVisibleChanged += (s, e) => { if (IsVisible) Reload(); };
            PriorityStore.Changed += Render; // stars on the chips
            Reload();
        }

        private void Reload()
        {
            _log = Load();
            Render();
        }

        private static BanishLog Load()
        {
            try
            {
                if (!File.Exists(LogFile)) return null;
                string text;
                using (var stream = new FileStream(LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    text = reader.ReadToEnd();
                var log = Json.Parse<BanishLog>(text);
                if (log?.Runs == null) return null;
                log.Runs.RemoveAll(r => r == null);
                foreach (var r in log.Runs) if (r.Banished == null) r.Banished = new List<string>();
                return log;
            }
            catch (Exception ex)
            {
                Log.Warn("Could not read the banish log: " + ex.Message);
                return null;
            }
        }

        private void Render()
        {
            if (_app == null) return;
            var idx = _app.Session.Index;
            var state = _app.Session.InRun ? _app.Session.State : null;
            var runs = _log?.Runs ?? new List<BanishedRun>();

            // In a run (with a mod that tracks banishes), the log's newest entry is this run: show it live.
            bool live = state?.Banished != null;
            var thisRun = live ? state.Banished : null;
            var past = live && runs.Count > 0 ? runs.Skip(1).ToList() : runs;

            ThisRunPanel.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
            if (live)
            {
                var current = runs.Count > 0 ? runs[0] : new BanishedRun();
                ThisRun.ItemsSource = new[] { Row(idx, current.Character ?? state.Character, current.Stage ?? state.Stage, null, thisRun, null) };
            }

            var last = past.FirstOrDefault();
            LastRunPanel.Visibility = last != null ? Visibility.Visible : Visibility.Collapsed;
            LastRun.ItemsSource = last != null ? new[] { Row(idx, last.Character, last.Stage, last.Started, last.Banished, thisRun) } : null;

            var earlier = past.Skip(1).Where(r => r.Banished.Count > 0).Take(EarlierShown).ToList();
            EarlierPanel.Visibility = earlier.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Earlier.ItemsSource = earlier.Select(r => Row(idx, r.Character, r.Stage, r.Started, r.Banished, null)).ToList();

            Empty.Visibility = !live && last == null ? Visibility.Visible : Visibility.Collapsed;
            Empty.Text = "No runs recorded yet. Your banishes show up here from your next run with the mod.";
        }

        /// <summary>One run: where and when, then what was banished. Items also banished in this run are green.</summary>
        private static RecipeRowVM Row(CatalogIndex idx, string character, string stage, string started, List<string> banished, List<string> thisRun)
        {
            var row = new RecipeRowVM
            {
                Subtitle = string.Join(" · ", new[] { stage, character, When(started) }.Where(s => !string.IsNullOrWhiteSpace(s))),
            };
            if (banished == null || banished.Count == 0)
            {
                row.Chips.Add(ChipVM.Plain("Nothing banished"));
                return row;
            }
            foreach (var id in banished)
            {
                var item = idx?.Item(id);
                var name = idx != null ? idx.NameOf(id) : id;
                bool again = thisRun != null && thisRun.Contains(id);
                var tip = item == null || string.IsNullOrWhiteSpace(item.Description) ? name : name + ": " + item.Description.Trim();
                row.Chips.Add(new ChipVM
                {
                    Text = name, ItemId = id, Icon = IconStore.For(id), Width = Vm.ChipWidth,
                    Brush = again ? Palette.Green : Palette.Text,
                    ToolTip = again ? tip + "\nBanished this run too" : tip,
                });
            }
            return row;
        }

        /// <summary>"today 14:32", "yesterday 9:05" or "Dec 3, 14:32", in local time; null if unknown.</summary>
        private static string When(string started)
        {
            if (string.IsNullOrEmpty(started) ||
                !DateTime.TryParse(started, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var utc)) return null;
            var local = utc.ToLocalTime();
            var time = local.ToString("t", CultureInfo.CurrentCulture);
            var days = (DateTime.Today - local.Date).Days;
            if (days == 0) return "today " + time;
            if (days == 1) return "yesterday " + time;
            var date = local.ToString(local.Year == DateTime.Today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.CurrentCulture);
            return date + ", " + time;
        }
    }
}
