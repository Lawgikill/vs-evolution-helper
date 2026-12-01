using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;
using VSEvolutionHelper.UI;

namespace VSEvolutionHelper.Views
{
    /// <summary>The current run: level-up choices, evolutions in reach, and what you hold.</summary>
    public partial class LiveView : UserControl
    {
        private AppController _app;

        public LiveView()
        {
            InitializeComponent();
            PriorityList.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(PriorityRemove_Click));
            PriorityMatches.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(PriorityMatch_Click));
        }

        internal void Attach(AppController app)
        {
            _app = app;
            app.Session.Changed += change => { if ((change & (SessionChange.State | SessionChange.Catalog | SessionChange.Connection)) != 0) Render(); };
            app.Changed += () => { if (!_app.Session.Connected) Render(); };
            PriorityStore.Changed += Render;
            Render();
        }

        private void Render()
        {
            var session = _app.Session;
            var status = _app.Status;
            RenderPriorities();

            if (!session.Connected)
            {
                if (!status.GameFound) ShowStatus("Vampire Survivors wasn't found", "Open the Setup tab to point this app at the game.");
                else if (!status.Installed) ShowStatus("One-time setup", "Open the Setup tab and click Install. Then press Play.");
                else if (!status.Enabled) ShowStatus("The mod is disabled", "Enable it on the Setup tab, then press Play.");
                else if (status.GameRunning) ShowStatus("Waiting for the game…", "The game is starting. This page connects as soon as the mod loads (the very first start can take a few minutes).");
                else ShowStatus("Ready when you are", "Press Play. During a run, this page shows your build, the evolutions you can make, and what each level-up choice is worth.");
                return;
            }
            if (session.Index == null || session.Index.IsEmpty) { ShowStatus("Reading game data…", "This takes a moment after the game starts."); return; }
            var state = session.State;
            if (state == null || !state.InRun) { ShowStatus("Connected to the game", "Start a run. Your build and evolutions show up here."); return; }

            StatusPanel.Visibility = Visibility.Collapsed;
            RunPanel.Visibility = Visibility.Visible;

            var idx = session.Index;
            var held = EvolutionLogic.HeldMap(state.Held);
            var availability = session.Availability();

            CharacterText.Text = string.IsNullOrEmpty(state.Character) ? "" : "Playing as " + state.Character;
            CharacterText.Visibility = string.IsNullOrEmpty(state.Character) ? Visibility.Collapsed : Visibility.Visible;

            bool choosing = state.LevelUpOpen && state.Offered != null && state.Offered.Count > 0;
            ChoicesPanel.Visibility = choosing ? Visibility.Visible : Visibility.Collapsed;
            Choices.ItemsSource = choosing ? state.Offered.Select(o => Vm.Option(idx, o, held, availability)).ToList() : null;

            var reach = EvolutionLogic.InReach(idx, held, availability);
            InReach.ItemsSource = reach.Select(v => Vm.Recipe(v, live: true, showMeta: false)).ToList();
            NoneInReach.Visibility = reach.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            var heldItems = state.Held ?? new System.Collections.Generic.List<HeldItem>();
            var weapons = heldItems.Where(h => !idx.IsPassive(h.Id)).Select(h => Vm.Held(idx, h)).ToList();
            var passives = heldItems.Where(h => idx.IsPassive(h.Id)).Select(h => Vm.Held(idx, h)).ToList();
            Weapons.ItemsSource = weapons;
            Passives.ItemsSource = passives;
            NoWeapons.Visibility = weapons.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NoPassives.Visibility = passives.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---- Priority picks ----

        /// <summary>Weapons, then passives, then evolutions (and unions), each alphabetical; in the standard chip width.</summary>
        private void RenderPriorities()
        {
            var idx = _app.Session.Index;
            PriorityList.ItemsSource = PriorityStore.Ids
                .Select(id => new PriorityItemVM
                {
                    Id = id,
                    Name = idx?.NameOf(id) ?? EvolutionHelper.Shared.CatalogIndex.Prettify(id),
                    Icon = IconStore.For(id),
                    Width = Vm.ChipWidth,
                })
                .OrderBy(p => PriorityRank(idx, p.Id))
                .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(p =>
                {
                    p.ToolTip = p.Name + ": " + (idx != null && idx.IsResult(p.Id) ? "its ingredients light up until you've made it" : "lights up every time it's offered");
                    return p;
                })
                .ToList();
        }

        private static int PriorityRank(EvolutionHelper.Shared.CatalogIndex idx, string id)
        {
            var item = idx?.Item(id);
            if (item == null) return idx != null && idx.IsResult(id) ? 2 : 3; // unknown: last
            if (item.Evolved || idx.IsResult(id)) return 2;
            return item.Passive ? 1 : 0;
        }

        private List<PriorityItemVM> Matches(string query)
        {
            var idx = _app.Session.Index;
            if (idx == null || query.Length == 0) return new List<PriorityItemVM>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return idx.Catalog.Items
                .Where(i => !PriorityStore.IsPriority(i.Id) && !string.IsNullOrWhiteSpace(i.Name) && i.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(i => i.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(i => i.Hidden)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .Where(i => seen.Add(i.Name))
                .Take(8)
                .Select(i => new PriorityItemVM
                {
                    Id = i.Id,
                    Name = i.Name,
                    Icon = IconStore.For(i.Id),
                    Kind = i.Evolved ? (idx.IsResult(i.Id) ? idx.KindOf(idx.RecipesProducing(i.Id)[0]) : "Evolution") : i.Passive ? "Passive" : "Weapon",
                })
                .ToList();
        }

        private void PriorityAdd_TextChanged(object sender, TextChangedEventArgs e)
        {
            var query = (PriorityAdd.Text ?? "").Trim();
            PriorityAddHint.Visibility = PriorityAdd.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var matches = Matches(query);
            PriorityMatches.ItemsSource = matches;
            PriorityPopup.IsOpen = matches.Count > 0;
        }

        private void PriorityAdd_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var matches = PriorityMatches.ItemsSource as List<PriorityItemVM>;
            if (e.Key == Key.Enter && matches != null && matches.Count > 0) { AddPriority(matches[0].Id); e.Handled = true; }
            else if (e.Key == Key.Escape) { PriorityPopup.IsOpen = false; e.Handled = true; }
            else if (e.Key == Key.Down && PriorityPopup.IsOpen)
            {
                PriorityMatches.UpdateLayout();
                if (PriorityMatches.ItemContainerGenerator.ContainerFromIndex(0) is DependencyObject first)
                {
                    var button = FindChild<Button>(first);
                    button?.Focus();
                }
                e.Handled = true;
            }
        }

        // While the suggestions are open they hold the mouse, so a click on the box's ✕ would only close them.
        private void PriorityBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (PriorityPopup.IsOpen && TextBoxClear.ClearIfOver(PriorityAdd, e)) e.Handled = true;
        }

        private void PriorityMatch_Click(object sender, RoutedEventArgs e)
        {
            if ((e.OriginalSource as Button)?.Tag is string id) AddPriority(id);
        }

        private void PriorityRemove_Click(object sender, RoutedEventArgs e)
        {
            if ((e.OriginalSource as Button)?.Tag is string id) PriorityStore.Remove(id);
        }

        private void AddPriority(string id)
        {
            PriorityStore.Add(id);
            PriorityAdd.Text = "";
            PriorityPopup.IsOpen = false;
            PriorityAdd.Focus();
        }

        private static T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match) return match;
                var deeper = FindChild<T>(child);
                if (deeper != null) return deeper;
            }
            return null;
        }

        private void ShowStatus(string title, string text)
        {
            StatusTitle.Text = title;
            StatusText.Text = text;
            StatusPanel.Visibility = Visibility.Visible;
            RunPanel.Visibility = Visibility.Collapsed;
        }
    }
}
