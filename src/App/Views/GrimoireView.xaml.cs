using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;
using VSEvolutionHelper.UI;

namespace VSEvolutionHelper.Views
{
    /// <summary>Every evolution and union in the game data, searchable, coloured by your current run.</summary>
    public partial class GrimoireView : UserControl
    {
        private const string All = "*";
        private AppController _app;
        private string _group = All;
        private string _kind = All;
        private string _groupsShown = "";

        public GrimoireView() { InitializeComponent(); }

        internal void Attach(AppController app)
        {
            _app = app;
            BuildKindPills();
            app.Session.Changed += change =>
            {
                if ((change & (SessionChange.Catalog | SessionChange.Held | SessionChange.Connection)) != 0) Render();
            };
            PriorityStore.Changed += Render; // stars on the chips
            Render();
        }

        private void BuildKindPills()
        {
            KindPills.Children.Clear();
            foreach (var (value, label) in new[] { (All, "All types"), ("Evolution", "Evolutions"), ("Union", "Unions"), (Weapons, "Weapons"), (Passives, "Passives") })
                KindPills.Children.Add(Pill("kind", label, value, value == _kind, v => { _kind = v; Render(); }));
        }

        private const string Weapons = "Weapon";
        private const string Passives = "Passive";
        private bool ItemMode => _kind == Weapons || _kind == Passives;

        /// <summary>The base weapons or passives (not evolutions, not the game's hidden ones), in the game's order.</summary>
        private static IEnumerable<ItemInfo> BaseItems(CatalogIndex idx, bool passive) =>
            idx.Catalog.Items.Where(i => i != null && i.Id != null && !i.Hidden && !i.Evolved && i.Passive == passive);

        private void BuildGroupPills(CatalogIndex idx)
        {
            var groups = idx.Recipes.Select(idx.GroupOf)
                .Concat(idx.Catalog.Items.Where(i => i != null && !i.Hidden && !i.Evolved).Select(i => i.Group ?? "BASE"))
                .Distinct().OrderBy(Groups.Order).ToList();
            var key = string.Join(",", groups);
            if (key == _groupsShown) return;
            _groupsShown = key;
            if (_group != All && !groups.Contains(_group)) _group = All;
            GroupPills.Children.Clear();
            GroupPills.Children.Add(Pill("group", "All", All, _group == All, v => { _group = v; Render(); }));
            foreach (var g in groups)
                GroupPills.Children.Add(Pill("group", Groups.Name(g), g, _group == g, v => { _group = v; Render(); }));
        }

        private RadioButton Pill(string groupName, string label, string value, bool isChecked, Action<string> onChecked)
        {
            var rb = new RadioButton { Content = label, GroupName = groupName, IsChecked = isChecked, Style = (Style)FindResource("Pill") };
            rb.Checked += (s, e) => onChecked(value);
            return rb;
        }

        private void Render()
        {
            if (_app == null) return;
            var idx = _app.Session.Index;
            if (idx == null || idx.IsEmpty)
            {
                Empty.Text = "The Grimoire fills in the first time the game runs with the mod installed. After that it works even when the game is closed.";
                Empty.Visibility = Visibility.Visible;
                List.ItemsSource = null;
                Count.Text = "";
                return;
            }
            BuildGroupPills(idx);

            bool live = _app.Session.InRun;
            OnlyReach.IsEnabled = live;
            var held = live ? EvolutionLogic.HeldMap(_app.Session.State.Held) : new Dictionary<string, HeldItem>();
            var query = (Search.Text ?? "").Trim();
            if (ItemMode) { RenderItems(idx, live, held, query); return; }

            var availability = _app.Session.Availability();
            var all = EvolutionLogic.EvaluateAll(idx, held, availability)
                .Where(v => _group == All || v.Group == _group)
                .Where(v => _kind == All || v.Kind == _kind)
                .Where(v => query.Length == 0 || Matches(v, query))
                .ToList();
            int locked = all.Count(v => v.Locked && !v.Completed);
            bool showLocked = ShowLocked.IsChecked == true;
            ShowLocked.Visibility = availability.Known ? Visibility.Visible : Visibility.Collapsed;

            var views = all
                .Where(v => showLocked || !v.Locked || v.Completed)
                .Where(v => !(live && OnlyReach.IsChecked == true) || (!v.Completed && v.Owned > 0));

            var ordered = live
                ? views.OrderBy(v => v.Locked).ThenBy(v => v.Completed).ThenByDescending(v => v.Ready).ThenByDescending(v => v.Owned > 0).ThenBy(v => v.Missing).ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                : views.OrderBy(v => v.Locked).ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase);

            var rows = ordered.Select(v => Vm.Recipe(idx, v, live, showMeta: true, clickable: true)).ToList();
            List.ItemsSource = rows;
            Count.Text = (rows.Count == 1 ? "1 recipe" : $"{rows.Count} recipes") +
                         (!showLocked && locked > 0 ? $" · {locked} locked hidden" : "");
            Empty.Text = "No recipes match.";
            Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// The weapons or passives themselves: unlocked ones (all of them with Show locked), each with what it evolves
        /// into. Locked means not unlocked in your save (or sealed), whatever the run: this is your collection, not the
        /// run's store. In a run, what you hold comes first with its level.
        /// </summary>
        private void RenderItems(CatalogIndex idx, bool live, Dictionary<string, HeldItem> held, string query)
        {
            bool passive = _kind == Passives;
            var unlocked = Availability.FromUnlocks(idx, idx.Catalog.Unlocked);
            var runAvailability = _app.Session.Availability();
            var evaluated = EvolutionLogic.EvaluateAll(idx, held, runAvailability).ToDictionary(v => v.Recipe);
            bool showLocked = ShowLocked.IsChecked == true;
            ShowLocked.Visibility = unlocked.Known ? Visibility.Visible : Visibility.Collapsed;

            var all = BaseItems(idx, passive)
                .Where(i => _group == All || (i.Group ?? "BASE") == _group)
                .Where(i => query.Length == 0 || MatchesItem(idx, i, query))
                .GroupBy(i => i.Id).Select(g => g.First()) // one card per item, should the data list one twice
                .ToList();
            int locked = all.Count(i => !unlocked.CanGet(i.Id) && !held.ContainsKey(i.Id));
            var order = all.Select((item, n) => (item, n)).ToDictionary(p => p.item.Id, p => p.n);

            var shown = all
                .Where(i => showLocked || unlocked.CanGet(i.Id) || held.ContainsKey(i.Id))
                // Building toward: what you hold, or a piece of an evolution you've started.
                .Where(i => !(live && OnlyReach.IsChecked == true) || held.ContainsKey(i.Id) ||
                            idx.RecipesUsing(i.Id).Any(r => evaluated.TryGetValue(r, out var v) && !v.Completed && !v.Locked && v.Owned > 0))
                .OrderBy(i => !unlocked.CanGet(i.Id) && !held.ContainsKey(i.Id))
                .ThenBy(i => live && !held.ContainsKey(i.Id))
                .ThenBy(i => order[i.Id]);

            var rows = shown.Select(i => ItemRow(idx, i, live, held, unlocked, evaluated)).ToList();
            List.ItemsSource = rows;
            string noun = passive ? "passive" : "weapon";
            Count.Text = (rows.Count == 1 ? $"1 {noun}" : $"{rows.Count} {noun}s") +
                         (!showLocked && locked > 0 ? $" · {locked} locked hidden" : "");
            Empty.Text = $"No {noun}s match.";
            Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>[Whip] → [Bloody Tear]: the item, then everything it goes into.</summary>
        private static RecipeRowVM ItemRow(CatalogIndex idx, ItemInfo item, bool live, Dictionary<string, HeldItem> held,
                                           Availability unlocked, Dictionary<RecipeInfo, RecipeView> evaluated)
        {
            bool have = held.TryGetValue(item.Id, out var h);
            bool isLocked = !have && !unlocked.CanGet(item.Id);
            var row = new RecipeRowVM
            {
                Icon = IconStore.For(item.Id),
                Title = item.Name,
                Subtitle = $"{(item.Passive ? "Passive" : "Weapon")} · {Groups.Name(item.Group ?? "BASE")}" +
                           (item.MaxLevel > 0 ? $" · {item.MaxLevel} levels" : ""),
                CardWidth = Vm.FormulaCardWidth,
            };
            row.Chips.Add(new ChipVM
            {
                Text = item.Name, ItemId = item.Id, Icon = row.Icon, Width = Vm.ChipWidth, Weight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Brush = live && have ? Palette.Green : Palette.Text,
                ToolTip = Vm.ItemTip(idx, item.Id),
            });

            var recipes = idx.RecipesUsing(item.Id);
            if (recipes.Count == 0)
            {
                row.Chips.Add(ChipVM.Plain("doesn't evolve"));
            }
            else
            {
                row.Chips.Add(ChipVM.Plain("→"));
                // What you can make first, then what needs something still locked.
                foreach (var r in recipes.OrderBy(r => !r.Ingredients.All(unlocked.CanGet)))
                {
                    evaluated.TryGetValue(r, out var v);
                    string Named(string i) => idx.NameOf(i) + (r.NeedMax.Contains(i) ? " (max)" : "");
                    var others = r.Ingredients.Where(i => i != item.Id).Select(Named).ToList();
                    var name = idx.NameOf(r.Result);
                    bool canMake = r.Ingredients.All(unlocked.CanGet);
                    row.Chips.Add(new ChipVM
                    {
                        Text = name, ItemId = r.Result, Icon = IconStore.For(r.Result), Width = Vm.ChipWidth, Cursor = Cursors.Hand,
                        Brush = live && v != null && v.Ready ? Palette.Gold : canMake ? Palette.Text : Palette.Muted,
                        // What it does, then the whole recipe: this row only shows the item and what it goes into.
                        ToolTip = Vm.ItemTip(idx, r.Result,
                                             Named(item.Id) + string.Concat(others.Select(o => " + " + o)) + " = " + name,
                                             canMake ? null : "Needs something you haven't unlocked",
                                             live && v != null && v.Completed ? "You have it this run" : null),
                    });
                }
            }

            if (live && have)
            {
                row.Badge = h.IsMax ? "HAVE IT · MAX" : h.Level > 0 && h.MaxLevel > 0 ? $"HAVE IT · {h.Level}/{h.MaxLevel}" : "HAVE IT";
                row.BadgeBrush = Palette.Green;
            }
            else if (isLocked)
            {
                row.Badge = "LOCKED";
                row.BadgeBrush = Palette.Muted;
                row.Opacity = 0.55;
            }
            return row;
        }

        private static bool MatchesItem(CatalogIndex idx, ItemInfo i, string q) =>
            (i.Name ?? i.Id).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
            (i.Description ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
            idx.RecipesUsing(i.Id).Any(r => idx.NameOf(r.Result).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);

        private static bool Matches(RecipeView v, string q) =>
            v.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
            v.Parts.Any(p => p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);

        private void Search_TextChanged(object sender, TextChangedEventArgs e)
        {
            SearchHint.Visibility = string.IsNullOrEmpty(Search.Text) ? Visibility.Visible : Visibility.Collapsed;
            Render();
        }

        private void Filter_Changed(object sender, RoutedEventArgs e) => Render();

        /// <summary>Clicking an ingredient searches for it, to see everything that item feeds into.</summary>
        private void List_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            for (var el = e.OriginalSource as DependencyObject; el != null && el != List;
                 el = el is Visual ? VisualTreeHelper.GetParent(el) : LogicalTreeHelper.GetParent(el))
            {
                if (el is FrameworkElement fe && fe.DataContext is ChipVM chip && chip.ItemId != null)
                {
                    // From the item list: back to the recipes, to see everything it goes into.
                    if (ItemMode) { _kind = All; BuildKindPills(); }
                    Search.Text = _app.Session.Index?.NameOf(chip.ItemId) ?? chip.Text;
                    Search.CaretIndex = Search.Text.Length;
                    Scroll.ScrollToTop();
                    e.Handled = true;
                    return;
                }
            }
        }
    }
}
