using System;
using System.Collections.Generic;
using System.IO;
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
            // Missing ingredients lying on the stage show in blue (none outside a run).
            var live = session.Connected ? session.State : null;
            bool inRun = live != null && live.InRun && session.Index != null && !session.Index.IsEmpty;
            StageItems.Set(inRun ? live.FloorItems : null);
            // Slots: which priority picks can't be made anymore, which choices would take a slot they still need.
            RunSlots.Set(inRun ? session.Index : null, inRun ? live : null, inRun ? session.Availability() : null);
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

            bool who = !string.IsNullOrEmpty(state.Character), where = !string.IsNullOrEmpty(state.Stage);
            CharacterText.Text = who && where ? $"Playing as {state.Character} in {state.Stage}"
                : who ? "Playing as " + state.Character
                : where ? "Playing in " + state.Stage : "";
            CharacterText.Visibility = who || where ? Visibility.Visible : Visibility.Collapsed;
            PauseButton.Content = state.QuickPaused ? "▶  Resume game" : "⏸  Pause game";
            PauseButton.IsEnabled = state.QuickPaused || state.CanQuickPause;
            PauseButton.ToolTip = state.QuickPaused ? "Carry on (same as P in the game)"
                : state.CanQuickPause ? "Pause the run without the pause screen (same as P in the game)"
                : "Not right now: the game is paused already (level-up, chest or the pause menu), or it's online co-op";

            var onStage = OnStage(state);
            bool choosing = state.LevelUpOpen && state.Offered != null && state.Offered.Count > 0;
            ChoicesPanel.Visibility = choosing ? Visibility.Visible : Visibility.Collapsed;
            List<OptionVM> choices = null;
            if (choosing)
            {
                choices = state.Offered.Select(o => Vm.Option(idx, o, held, availability, Floor(onStage, o), takesSlot: true)).ToList();
                Vm.OnPage(choices); // nothing better on offer: weapons that can evolve light up, else passives that pair
            }
            Choices.ItemsSource = choices;
            RenderFound(idx, state.Found, held, availability);
            RenderPick(idx, state, held, availability, onStage);
            RenderFloor(idx, state, held, availability);

            var reach = EvolutionLogic.InReach(idx, held, availability, StageItems.Ids);
            InReach.ItemsSource = reach.Select(v => Vm.Recipe(v, live: true, showMeta: false)).ToList();
            NoneInReach.Visibility = reach.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            var heldItems = state.Held ?? new System.Collections.Generic.List<HeldItem>();
            var weapons = heldItems.Where(h => !idx.IsPassive(h.Id)).Select(h => Vm.Held(idx, h)).ToList();
            var passives = heldItems.Where(h => idx.IsPassive(h.Id)).Select(h => Vm.Held(idx, h)).ToList();
            Weapons.ItemsSource = weapons;
            Passives.ItemsSource = passives;
            WeaponsLabel.Text = SlotLabel("Weapons", false);
            WeaponsNote.Text = SlotNote(false);
            PassivesLabel.Text = SlotLabel("Passives", true);
            PassivesNote.Text = SlotNote(true);
            NoWeapons.Visibility = weapons.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NoPassives.Visibility = passives.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>"Weapons 5/6" (just "Weapons" if the mod doesn't say how many fit).</summary>
        private static string SlotLabel(string what, bool passive)
        {
            var count = RunSlots.Count(passive);
            return count == null ? what : what + " " + count;
        }

        /// <summary>"  ·  Last weapon slot: keep it for Pentagram (Gorgeous Moon)" when the priority picks and
        /// what your build needs to evolve take every free slot.</summary>
        private static string SlotNote(bool passive)
        {
            var squeeze = RunSlots.Squeeze(passive);
            return squeeze == null ? "" : "  ·  " + squeeze;
        }

        /// <summary>Pause / resume through the mod (the pipe only carries the mod's messages: a command file, see CompanionCommands).</summary>
        private void PauseButton_Click(object sender, RoutedEventArgs e)
        {
            var state = _app.Session.State;
            var command = state != null && state.QuickPaused ? CompanionCommands.Resume : CompanionCommands.Pause;
            if (!CompanionCommandFile.Send(command)) return;
            PauseButton.IsEnabled = false; // until the game says it's done
            Log.Info("Asked the game to " + command);
        }

        // ---- Other screens where you pick something ----

        /// <summary>"Weapon Found!": the item like a level-up choice. One that's in no recipe (Arma Dio, say) shows what it does.</summary>
        private void RenderFound(CatalogIndex idx, string found, Dictionary<string, HeldItem> held, Availability availability)
        {
            FoundPanel.Visibility = found != null ? Visibility.Visible : Visibility.Collapsed;
            if (found == null) { FoundChoice.ItemsSource = null; return; }
            var vm = Vm.Option(idx, found, held, availability);
            var description = idx.Item(found)?.Description;
            if (vm.Hints.Count == 0 && vm.PriorityText == null && !string.IsNullOrWhiteSpace(description)) vm.Empty = description;
            FoundChoice.ItemsSource = new[] { vm };
        }

        /// <summary>
        /// The pick-any-one grid (Arma Dio, Candybox): a card for every option that does something for your evolutions,
        /// best first (by how good a pick it is, then what completes a recipe, then what moves one forward, then the game's
        /// order); the rest in one line.
        /// </summary>
        private void RenderPick(CatalogIndex idx, LiveState state, Dictionary<string, HeldItem> held, Availability availability, Dictionary<string, FloorItem> onStage)
        {
            var offered = state.PickOffered;
            bool picking = offered != null && offered.Count > 0;
            PickPanel.Visibility = picking ? Visibility.Visible : Visibility.Collapsed;
            if (!picking) { PickChoices.ItemsSource = null; return; }

            // Named by what it offers: Arma Dio's grid is all passives, Candybox's all weapons.
            var what = offered.All(idx.IsPassive) ? "PICK ANY PASSIVE" : offered.All(id => !idx.IsPassive(id)) ? "PICK ANY WEAPON" : "PICK ONE";
            PickHeader.Text = $"{what} ({offered.Count} options)";
            var priorities = RunSlots.Priorities;
            var ranked = offered.Distinct()
                .Select((id, order) => new
                {
                    Id = id, Order = order,
                    // With a warning: last among the cards. Lying on the stage always gets a card (that's worth knowing);
                    // taking a slot the priority picks need only if it does something (else it's in the line below).
                    Score = FloorLogic.SuggestSkip(idx, id, held, onStage.Keys, priorities) ? 1
                        : RunSlots.Warning(id) != null ? Math.Min(1, PickScore(idx, id, held, availability, priorities))
                        : PickScore(idx, id, held, availability, priorities),
                })
                .ToList();
            // Every option is rated, the ones in the line below too: whether anything beats plain depends on all of them.
            var built = ranked
                .Select(r =>
                {
                    var vm = Vm.Option(idx, r.Id, held, availability, Floor(onStage, r.Id), takesSlot: true);
                    vm.CardWidth = Vm.OptionCardWidth; // in columns, like the Grimoire
                    vm.CardMargin = new Thickness(0, 0, 8, 8);
                    return new { r.Score, r.Order, Vm = vm };
                })
                .ToList();
            Vm.OnPage(built.Select(x => x.Vm).ToList());
            PickChoices.ItemsSource = built.Where(x => x.Score > 0)
                .OrderBy(x => x.Vm.Tier).ThenByDescending(x => x.Score).ThenBy(x => x.Order) // priority picks first, warnings last
                .Select(x => x.Vm)
                .ToList();
            var rest = ranked.Where(r => r.Score == 0).Select(r => idx.NameOf(r.Id)).ToList();
            PickRest.Text = rest.Count == 0 ? "" : "In no evolution you can still make: " + string.Join(", ", rest);
            PickRest.Visibility = rest.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>"On this stage": priority picks first, then the nearest, each with which way and how far it is.</summary>
        private void RenderFloor(CatalogIndex idx, LiveState state, Dictionary<string, HeldItem> held, Availability availability)
        {
            var floor = state.FloorItems;
            bool any = floor != null && floor.Count > 0;
            FloorPanel.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            if (!any) { FloorChoices.ItemsSource = null; return; }
            var priorities = RunSlots.Priorities;
            FloorChoices.ItemsSource = floor
                .OrderByDescending(f => PriorityLogic.Reason(idx, priorities, f.Id, held) != null)
                .ThenBy(f => f.OnScreen ? 0 : 1).ThenBy(f => f.Screens)
                .Select(f =>
                {
                    var vm = Vm.Option(idx, f.Id, held, availability);
                    vm.Subtitle = Where(f) + "  ·  " + vm.Subtitle;
                    var description = idx.Item(f.Id)?.Description;
                    if (vm.Hints.Count == 0 && vm.PriorityText == null && !string.IsNullOrWhiteSpace(description)) vm.Empty = description;
                    vm.CardWidth = Vm.OptionCardWidth;
                    vm.CardMargin = new Thickness(0, 0, 8, 8);
                    return vm;
                })
                .ToList();
        }

        private static string Where(FloorItem f) => Vm.Where(f);

        /// <summary>The weapons and passives lying on the stage, by id.</summary>
        private static Dictionary<string, FloorItem> OnStage(LiveState state)
        {
            var map = new Dictionary<string, FloorItem>();
            if (state.FloorItems != null)
                foreach (var f in state.FloorItems)
                    if (f?.Id != null && !map.ContainsKey(f.Id)) map[f.Id] = f;
            return map;
        }

        private static FloorItem Floor(Dictionary<string, FloorItem> onStage, string id) =>
            id != null && onStage.TryGetValue(id, out var f) ? f : null;

        private static int PickScore(CatalogIndex idx, string id, Dictionary<string, HeldItem> held, Availability availability, HashSet<string> priorities)
        {
            int score = 0;
            if (PriorityLogic.Reason(idx, priorities, id, held) != null) score += 1000;
            var hints = EvolutionLogic.HintsFor(idx, id, held, availability);
            if (hints.Count > 0) score += 10 + Math.Min(hints.Count, 9);
            if (hints.Any(h => h.Completes || h.Ready)) score += 100;
            else if (hints.Any(StageItems.CompletesWithStage)) score += 60; // completes with an item lying on the stage
            return score;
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
                    if (RunSlots.OutOfReach.TryGetValue(p.Id, out var why))
                    {
                        // Can't be made anymore this run: faded and struck through, and its ingredients no longer light up.
                        p.ToolTip = $"{p.Name}: out of reach this run ({why})";
                        p.Opacity = 0.45;
                        p.Decorations = TextDecorations.Strikethrough;
                    }
                    else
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
