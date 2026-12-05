using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;
using VSEvolutionHelper.UI;

namespace VSEvolutionHelper.Views
{
    /// <summary>
    /// Pick a character and a stage: which unlocks that run can work on, which need another setup, and which
    /// combinations of yours can work on the most.
    /// </summary>
    public partial class UnlocksView : UserControl
    {
        private const string All = "*";
        private AppController _app;
        private UnlockPlanner _planner;
        private string _character, _stage;   // null = any of yours (the start: the best of everything)
        private bool _filling;
        private string _group = All;
        public UnlocksView()
        {
            InitializeComponent();
            Best.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Combo_Click));
            MaybeToggle.IsChecked = true;
            MaybeList.Visibility = Visibility.Visible;
            AnyRunToggle.IsChecked = true;
        }

        internal void Attach(AppController app)
        {
            _app = app;
            BuildGroupPills();
            app.Session.Changed += change =>
            {
                if ((change & (SessionChange.Unlocks | SessionChange.Catalog)) != 0) Rebuild();
            };
            Rebuild();
        }

        private void BuildGroupPills()
        {
            KindPills.Children.Clear();
            foreach (var (value, label) in new[] { (All, "Everything"), ("Characters", "Characters"), ("Items", "Weapons & passives"), ("Stages", "Stages"), ("Other", "Other") })
            {
                var rb = new RadioButton { Content = label, GroupName = "unlockGroup", IsChecked = value == _group, Style = (Style)FindResource("Pill") };
                rb.Checked += (s, e) => { _group = value; Render(); };
                KindPills.Children.Add(rb);
            }
        }

        private void Rebuild()
        {
            if (_app == null) return;
            var session = _app.Session;
            if (session.Unlocks == null || session.Unlocks.Unlocks == null || session.Unlocks.Unlocks.Count == 0)
            {
                _planner = null;
                ShowEmpty("This tab fills in the next time the game runs with the mod (version 0.6.0 or later). After that it works even when the game is closed.");
                return;
            }
            _planner = new UnlockPlanner(session.Unlocks, session.Progress, session.Index);
            if (!_planner.HasProgress)
            {
                ShowEmpty("Your progress hasn't been read yet. Start the game with the mod once and this fills in.");
                return;
            }
            FillPickers();
            Render();
        }

        private void ShowEmpty(string text)
        {
            Empty.Text = text;
            Empty.Visibility = Visibility.Visible;
            Sections.Visibility = Visibility.Collapsed;
            Summary.Text = "";
        }

        private void FillPickers()
        {
            _filling = true;
            try
            {
                if (_character != null && !_planner.Characters.Contains(_character)) _character = null;
                if (_stage != null && !_planner.Stages.Contains(_stage)) _stage = null;

                Fill(CharacterBox, "Any of my characters", _planner.Characters,
                    c => _planner.CharacterName(c) + (_planner.IsBought(c) ? "" : "  (not bought yet)"), _character);
                Fill(StageBox, "Any of my stages", _planner.Stages, _planner.StageName, _stage);
            }
            finally { _filling = false; }
        }

        private static void Fill(ComboBox box, string anyLabel, IEnumerable<string> ids, Func<string, string> name, string selected)
        {
            box.Items.Clear();
            box.Items.Add(new ComboBoxItem { Content = anyLabel, Tag = null });
            foreach (var id in ids) box.Items.Add(new ComboBoxItem { Content = name(id), Tag = id });
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == selected) ?? box.Items[0];
        }

        private void Picker_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_filling || _planner == null) return;
            _character = (CharacterBox.SelectedItem as ComboBoxItem)?.Tag as string;
            _stage = (StageBox.SelectedItem as ComboBoxItem)?.Tag as string;
            Render();
        }

        /// <summary>The character and stage the game's selection screens last had (null: not one of yours).</summary>
        private (string Character, string Stage) LastRun() =>
            (_planner.Characters.Contains(_planner.SelectedCharacter) ? _planner.SelectedCharacter : null,
             _planner.Stages.Contains(_planner.SelectedStage) ? _planner.SelectedStage : null);

        private void LastRun_Click(object sender, RoutedEventArgs e)
        {
            if (_planner == null) return;
            (_character, _stage) = LastRun();
            FillPickers();
            Render();
        }

        private void UpdateLastRunButton()
        {
            var (c, s) = LastRun();
            LastRunButton.Visibility = c == null && s == null ? Visibility.Collapsed : Visibility.Visible;
            LastRunButton.IsEnabled = c != _character || s != _stage;
            var what = string.Join(" · ", new[] { c != null ? _planner.CharacterName(c) : null, s != null ? _planner.StageName(s) : null }.Where(x => x != null));
            LastRunButton.ToolTip = LastRunButton.IsEnabled
                ? $"Pick {what}: the character and stage you last chose in the game"
                : $"Showing {what}, your last run's character and stage";
        }

        private void Combo_Click(object sender, RoutedEventArgs e)
        {
            if (!((e.OriginalSource as FrameworkElement)?.DataContext is ComboVM combo)) return;
            _character = combo.Character;
            _stage = combo.Stage;
            FillPickers();
            Render();
            Scroll.ScrollToTop();
        }

        private void Filter_Changed(object sender, RoutedEventArgs e) => Render();

        private bool[] _foldedBeforeSearch; // the sections' open/closed state before a search opened them all

        private string Query => (Search.Text ?? "").Trim();

        private void Search_TextChanged(object sender, TextChangedEventArgs e)
        {
            SearchHint.Visibility = string.IsNullOrEmpty(Search.Text) ? Visibility.Visible : Visibility.Collapsed;
            var toggles = new[] { AnyRunToggle, MaybeToggle, ElsewhereToggle, NotYetToggle };
            bool searching = Query.Length > 0;
            if (searching && _foldedBeforeSearch == null)
            {
                // Matches can be in any section: open them all while searching, and put them back afterwards.
                _foldedBeforeSearch = toggles.Select(t => t.IsChecked == true).ToArray();
                foreach (var t in toggles) t.IsChecked = true;
                Toggle_Click(null, null);
            }
            else if (!searching && _foldedBeforeSearch != null)
            {
                for (int i = 0; i < toggles.Length; i++) toggles[i].IsChecked = _foldedBeforeSearch[i];
                _foldedBeforeSearch = null;
                Toggle_Click(null, null);
            }
            Render();
        }

        /// <summary>Every word of the search is somewhere in the unlock: its reward, what to do, where, progress.</summary>
        private static bool Matches(UnlockRowVM r, string[] words)
        {
            var text = string.Join("\n", r.Title, r.Text, r.Kind, r.Also, r.Opens, r.Notes, r.Progress, r.Entry?.Info?.Description);
            return words.All(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void Toggle_Click(object sender, RoutedEventArgs e)
        {
            AnyRunList.Visibility = AnyRunToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            MaybeList.Visibility = MaybeToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            ElsewhereList.Visibility = ElsewhereToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            NotYetList.Visibility = NotYetToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Render()
        {
            if (_planner == null || !_planner.HasProgress) return;
            Empty.Visibility = Visibility.Collapsed;
            Sections.Visibility = Visibility.Visible;
            UpdateLastRunButton();

            var plan = _planner.Plan(_character, _stage);
            bool showSecret = ShowSecret.IsChecked == true;
            var query = Query;
            var words = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            bool searching = words.Length > 0;
            var everything = plan.Entries.Select(e => UnlockRowVM.From(e, _app.Session.Index)).ToList();
            var rows = everything
                .Where(r => showSecret || !r.Entry.Info.Secret)
                .Where(r => _group == All || r.Group == _group)
                .Where(r => !searching || Matches(r, words))
                .ToList();

            List<UnlockRowVM> Section(UnlockStatus status) =>
                rows.Where(r => r.Entry.Status == status)
                    .OrderByDescending(r => r.Entry.Specific)
                    .ThenByDescending(r => r.Entry.Opens.Count > 0)
                    .ThenBy(r => GroupOrder(r.Group))
                    .ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
                    .ToList();

            var possible = Section(UnlockStatus.Here);
            var here = possible.Where(r => r.Entry.Specific).ToList();
            var anyRun = possible.Where(r => !r.Entry.Specific).ToList();
            var maybe = Section(UnlockStatus.Maybe);
            var elsewhere = Section(UnlockStatus.Elsewhere);
            var notYet = Section(UnlockStatus.NotYet);

            string who = _character != null ? "as " + _planner.CharacterName(_character) : "with any of your characters";
            string where = _stage != null ? "in " + _planner.StageName(_stage) : "on any of your stages";
            if (searching)
                Summary.Text = SearchSummary(query, words, rows.Count, everything.Count(r => Matches(r, words)) - rows.Count, who, where);
            else
                Summary.Text = $"{plan.Done} of {plan.Total} unlocks done. {possible.Count} can be worked on {who} {where}: " +
                               (here.Count == 1 ? "1 needs a setup like this" : $"{here.Count} need a setup like this") +
                               $", {anyRun.Count} work in any run.";

            HereHeader.Text = $"ONLY WITH A SETUP LIKE THIS ({here.Count})";
            HereHeader.Visibility = searching && here.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            HereList.ItemsSource = here;
            HereEmpty.Text = "Nothing here needs this particular character or stage. Everything below works in any run, so another combination may be a better pick: see the suggestions above.";
            HereEmpty.Visibility = here.Count == 0 && !searching ? Visibility.Visible : Visibility.Collapsed;
            HereHelp.Visibility = here.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            AnyRunToggle.Content = $"ANY RUN WORKS FOR THESE ({anyRun.Count})";
            AnyRunList.ItemsSource = anyRun;
            AnyRunPanel.Visibility = anyRun.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            MaybeToggle.Content = $"PROBABLY HERE TOO ({maybe.Count})";
            MaybeList.ItemsSource = maybe;
            MaybePanel.Visibility = maybe.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            ElsewhereToggle.Content = $"NEEDS ANOTHER CHARACTER OR STAGE ({elsewhere.Count})";
            ElsewhereList.ItemsSource = elsewhere;
            ElsewherePanel.Visibility = elsewhere.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            NotYetToggle.Content = $"NOT POSSIBLE YET ({notYet.Count})";
            NotYetList.ItemsSource = notYet;
            NotYetPanel.Visibility = notYet.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            RenderBest(plan, searching);
        }

        /// <summary>
        /// The combinations worth playing. A stage picked: your characters ranked for that stage (the one you picked
        /// marked). Only a character picked: your stages ranked for it. Neither: the best pairs overall. Ranked by the
        /// unlocks they can work on that need a particular character or stage, then by all they can work on.
        /// </summary>
        private void RenderBest(UnlockPlan plan, bool searching)
        {
            bool byStage = _stage != null;
            bool byCharacter = !byStage && _character != null;
            const int Shown = 8;
            List<ComboScore> ranked;
            string mine = null; // your pick, if it isn't in the list
            if (byStage || byCharacter)
            {
                var all = plan.Best.Where(b => byStage ? b.Stage == _stage : b.Character == _character).ToList();
                ranked = all.Take(Shown).ToList();
                var name = byStage ? _planner.StageName(_stage) : _planner.CharacterName(_character);
                BestHeader.Text = (byStage ? "BEST CHARACTERS FOR " : "BEST STAGES FOR ") + name.ToUpperInvariant();
                BestHelp.Text = byStage
                    ? $"Your characters, ranked by how many unlocks they can work on in {name} that need a particular character or stage. Click one to pick it."
                    : $"Your stages, ranked by how many unlocks {name} can work on there that need a particular character or stage. Click one to pick it.";
                if (_character != null && _stage != null && !ranked.Any(b => b.Character == _character && b.Stage == _stage))
                {
                    var pick = all.FirstOrDefault(b => b.Character == _character && b.Stage == _stage);
                    var who = byStage ? _planner.CharacterName(_character) : _planner.StageName(_stage);
                    mine = pick == null
                        ? $" Your pick, {who}, has nothing here that needs a particular setup."
                        : $" Your pick, {who}, is number {all.IndexOf(pick) + 1} of {all.Count} ({pick.Specific} need this setup).";
                }
                if (ranked.Count == 0)
                    BestHelp.Text = byStage
                        ? $"No character of yours has an unlock in {name} that needs a particular character or stage: anyone works the same there."
                        : $"{name} has no unlock left that needs a particular stage or this character: anywhere works the same.";
                else if (mine != null)
                    BestHelp.Text += mine;
            }
            else
            {
                ranked = Diverse(plan.Best, 6);
                BestHeader.Text = "BEST COMBINATIONS FOR YOU";
                BestHelp.Text = "Character and stage pairs that can work on the most unlocks needing that particular character or stage. Click one to pick it.";
            }

            var best = ranked
                .Select(b =>
                {
                    bool current = b.Character == _character && b.Stage == _stage;
                    var title = byStage ? _planner.CharacterName(b.Character)
                        : byCharacter ? _planner.StageName(b.Stage)
                        : $"{_planner.CharacterName(b.Character)} · {_planner.StageName(b.Stage)}";
                    return new ComboVM
                    {
                        Character = b.Character,
                        Stage = b.Stage,
                        Title = title + (current ? "  ✓" : ""),
                        Subtitle = $"{b.Specific} need this setup · {b.Total} in all" + (b.NeedsPurchase ? $" · buy for {_planner.PriceOf(b.Character):N0} gold" : ""),
                        ToolTip = Tip(current ? "Your current pick" : null,
                                      b.NeedsPurchase ? "You've unlocked this character but haven't bought them yet" : null),
                    };
                })
                .ToList();
            Best.ItemsSource = best;
            bool scoped = byStage || byCharacter;
            BestPanel.Visibility = (best.Count > 0 || scoped) && !searching ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string Tip(params string[] parts)
        {
            var text = string.Join(". ", parts.Where(p => p != null));
            return text.Length == 0 ? null : text;
        }

        /// <summary>"2 unlocks match "yellow sign" (sorted below for Antonio in Mad Forest). Already done: ..."</summary>
        private string SearchSummary(string query, string[] words, int shown, int hidden, string who, string where)
        {
            var done = _planner.DoneEntries().Select(UnlockRowVM.From).Where(r => Matches(r, words)).Select(r => r.Title).Distinct().ToList();
            var text = shown == 0 ? $"No unlock still to do matches \"{query}\""
                : (shown == 1 ? "1 unlock matches" : $"{shown} unlocks match") + $" \"{query}\", sorted below for a run {who} {where}";
            if (hidden > 0) text += $" ({hidden} more hidden by the filters above)";
            text += ".";
            if (done.Count > 0)
                text += " Already done: " + string.Join(", ", done.Take(8)) + (done.Count > 8 ? $" and {done.Count - 8} more" : "") + ".";
            return text;
        }

        /// <summary>The top combinations, but no stage or character more than twice: real alternatives, not one stage six times.</summary>
        private static List<ComboScore> Diverse(IEnumerable<ComboScore> ranked, int count)
        {
            var result = new List<ComboScore>();
            var perStage = new Dictionary<string, int>();
            var perChar = new Dictionary<string, int>();
            foreach (var b in ranked)
            {
                perStage.TryGetValue(b.Stage, out var s);
                perChar.TryGetValue(b.Character, out var c);
                if (s >= 2 || c >= 2) continue;
                perStage[b.Stage] = s + 1;
                perChar[b.Character] = c + 1;
                result.Add(b);
                if (result.Count == count) break;
            }
            return result;
        }

        private static int GroupOrder(string group)
        {
            switch (group)
            {
                case "Characters": return 0;
                case "Items": return 1;
                case "Stages": return 2;
                default: return 3;
            }
        }
    }
}
