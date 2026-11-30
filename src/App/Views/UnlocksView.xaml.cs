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
        private string _character, _stage;   // null = any of yours
        private bool _picked;                // the user chose; stop following the game's last selection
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
                if (!_picked)
                {
                    // Start where the game's character and stage screens last were.
                    _character = _planner.Characters.Contains(_planner.SelectedCharacter) ? _planner.SelectedCharacter : _planner.Characters.FirstOrDefault();
                    _stage = _planner.Stages.Contains(_planner.SelectedStage) ? _planner.SelectedStage : _planner.Stages.FirstOrDefault();
                }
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
            _picked = true;
            Render();
        }

        private void Combo_Click(object sender, RoutedEventArgs e)
        {
            if (!((e.OriginalSource as FrameworkElement)?.DataContext is ComboVM combo)) return;
            _character = combo.Character;
            _stage = combo.Stage;
            _picked = true;
            FillPickers();
            Render();
            Scroll.ScrollToTop();
        }

        private void Filter_Changed(object sender, RoutedEventArgs e) => Render();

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

            var plan = _planner.Plan(_character, _stage);
            bool showSecret = ShowSecret.IsChecked == true;
            var rows = plan.Entries
                .Where(e => showSecret || !e.Info.Secret)
                .Select(UnlockRowVM.From)
                .Where(r => _group == All || r.Group == _group)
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
            Summary.Text = $"{plan.Done} of {plan.Total} unlocks done. {possible.Count} can be worked on {who} {where}: " +
                           (here.Count == 1 ? "1 needs a setup like this" : $"{here.Count} need a setup like this") +
                           $", {anyRun.Count} work in any run.";

            HereHeader.Text = $"ONLY WITH A SETUP LIKE THIS ({here.Count})";
            HereList.ItemsSource = here;
            HereEmpty.Text = "Nothing here needs this particular character or stage. Everything below works in any run, so another combination may be a better pick: see the suggestions above.";
            HereEmpty.Visibility = here.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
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

            var best = Diverse(plan.Best.Where(b => !(b.Character == _character && b.Stage == _stage)), 6)
                .Select(b => new ComboVM
                {
                    Character = b.Character,
                    Stage = b.Stage,
                    Title = $"{_planner.CharacterName(b.Character)} · {_planner.StageName(b.Stage)}",
                    Subtitle = $"{b.Specific} need this setup · {b.Total} in all" + (b.NeedsPurchase ? $" · buy for {_planner.PriceOf(b.Character):N0} gold" : ""),
                    ToolTip = b.NeedsPurchase ? "You've unlocked this character but haven't bought them yet" : null,
                })
                .ToList();
            Best.ItemsSource = best;
            BestPanel.Visibility = best.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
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
