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
            foreach (var (value, label) in new[] { (All, "All types"), ("Evolution", "Evolutions"), ("Union", "Unions") })
                KindPills.Children.Add(Pill("kind", label, value, value == _kind, v => { _kind = v; Render(); }));
        }

        private void BuildGroupPills(CatalogIndex idx)
        {
            var groups = idx.Recipes.Select(idx.GroupOf).Distinct().OrderBy(Groups.Order).ToList();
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

            var rows = ordered.Select(v => Vm.Recipe(v, live, showMeta: true, clickable: true)).ToList();
            List.ItemsSource = rows;
            Count.Text = (rows.Count == 1 ? "1 recipe" : $"{rows.Count} recipes") +
                         (!showLocked && locked > 0 ? $" · {locked} locked hidden" : "");
            Empty.Text = "No recipes match.";
            Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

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
