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
        /// <summary>The MOST BANISHED drop-down: over how many of your last runs.</summary>
        private static readonly int[] StatsChoices = { 5, 10, 20, 50 };
        private const int DefaultStatsRuns = 10;
        private AppController _app;
        private bool _statsReady;
        private BanishLog _log;
        private string _stateKey = "";

        private static string LogFile => Path.Combine(Paths.DataDir, BanishLog.FileName);

        public BanishedView() { InitializeComponent(); }

        internal void Attach(AppController app)
        {
            _app = app;
            Intro.Text = "What you banish on level-ups, run by run. The mod keeps your last " + BanishLog.MaxRuns +
                         " runs, also when this window is closed.";
            foreach (var n in StatsChoices) StatsRuns.Items.Add(new ComboBoxItem { Content = $"Last {n} runs", Tag = n });
            int saved = Array.IndexOf(StatsChoices, app.Settings.BanishStatsRuns);
            StatsRuns.SelectedIndex = saved >= 0 ? saved : Array.IndexOf(StatsChoices, DefaultStatsRuns);
            _statsReady = true;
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

            RenderStats(idx, past, thisRun);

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
            foreach (var id in banished) row.Chips.Add(Chip(idx, id, thisRun));
            return row;
        }

        /// <summary>A banished item: green, with a note, if you've banished it in this run too.</summary>
        private static ChipVM Chip(CatalogIndex idx, string id, List<string> thisRun)
        {
            bool again = thisRun != null && thisRun.Contains(id);
            return new ChipVM
            {
                Text = idx != null ? idx.NameOf(id) : id, ItemId = id, Icon = IconStore.For(id), Width = Vm.ChipWidth,
                Brush = again ? Palette.Green : Palette.Text,
                ToolTip = Vm.ItemTip(idx, id, again ? "Banished this run too" : null),
            };
        }

        // ---- Most banished ----

        private int StatsWindow => (StatsRuns.SelectedItem as ComboBoxItem)?.Tag is int n ? n : DefaultStatsRuns;

        private void StatsRuns_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_statsReady || _app == null) return;
            _app.Settings.BanishStatsRuns = StatsWindow;
            _app.Settings.Save();
            Render();
        }

        /// <summary>
        /// MOST BANISHED: in how many of your last runs (the drop-down) you banished each item, most often first, then the
        /// most recent. Only finished runs count: in a run this one is left out, and what you've banished in it again is green.
        /// </summary>
        private void RenderStats(CatalogIndex idx, List<BanishedRun> past, List<string> thisRun)
        {
            var window = past.Take(StatsWindow).ToList();
            StatsPanel.Visibility = window.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (window.Count == 0) { Stats.ItemsSource = null; return; }

            var times = new Dictionary<string, int>();
            var lastTime = new Dictionary<string, string>(); // newest run first: the first one seen is the last time
            int total = 0;
            foreach (var run in window)
                foreach (var id in run.Banished.Where(id => id != null).Distinct())
                {
                    total++;
                    times[id] = times.TryGetValue(id, out var n) ? n + 1 : 1;
                    if (!lastTime.ContainsKey(id)) lastTime[id] = run.Started;
                }

            var runs = window.Count < StatsWindow
                ? (window.Count == 1 ? "Your only run so far" : $"All {window.Count} runs so far")
                : $"Your last {window.Count} runs";
            StatsSummary.Text = runs + (thisRun != null ? " (not counting this one)" : "") + ": " +
                                (total == 0 ? "nothing banished."
                                    : $"{total} {(total == 1 ? "banish" : "banishes")} of {times.Count} different {(times.Count == 1 ? "item" : "items")}.");
            StatsTable.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
            Stats.ItemsSource = times
                .OrderByDescending(kv => kv.Value)
                .ThenByDescending(kv => lastTime[kv.Key] ?? "", StringComparer.Ordinal) // ISO times sort as text
                .ThenBy(kv => idx != null ? idx.NameOf(kv.Key) : kv.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(kv => new BanishStatVM
                {
                    Item = Chip(idx, kv.Key, thisRun),
                    Times = kv.Value.ToString(CultureInfo.CurrentCulture),
                    Share = (100.0 * kv.Value / window.Count).ToString("0", CultureInfo.CurrentCulture) + "%",
                    Last = Day(lastTime[kv.Key]) ?? "",
                })
                .ToList();
        }

        /// <summary>"today 14:32", "yesterday 9:05" or "Dec 3, 14:32", in local time; null if unknown.</summary>
        private static string When(string started)
        {
            if (!Local(started, out var local)) return null;
            var day = Day(local);
            var time = local.ToString("t", CultureInfo.CurrentCulture);
            return day == "today" || day == "yesterday" ? day + " " + time : day + ", " + time;
        }

        /// <summary>"today", "yesterday" or "Dec 3", in local time; null if unknown.</summary>
        private static string Day(string started) => Local(started, out var local) ? Day(local) : null;

        private static string Day(DateTime local)
        {
            var days = (DateTime.Today - local.Date).Days;
            if (days == 0) return "today";
            if (days == 1) return "yesterday";
            return local.ToString(local.Year == DateTime.Today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.CurrentCulture);
        }

        private static bool Local(string started, out DateTime local)
        {
            local = default(DateTime);
            if (string.IsNullOrEmpty(started) ||
                !DateTime.TryParse(started, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var utc)) return false;
            local = utc.ToLocalTime();
            return true;
        }
    }

    /// <summary>One line of MOST BANISHED.</summary>
    internal sealed class BanishStatVM
    {
        public ChipVM Item { get; set; }
        /// <summary>In how many of the runs: "7".</summary>
        public string Times { get; set; }
        /// <summary>Of the runs: "70%".</summary>
        public string Share { get; set; }
        /// <summary>The last time: "today", "Dec 3".</summary>
        public string Last { get; set; }
    }
}
