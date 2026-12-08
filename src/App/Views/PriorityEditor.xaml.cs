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
    /// <summary>
    /// One list of priority picks: the chips (✕ removes) and a search box to add more. Edits the list in use right now
    /// (<see cref="FollowActive"/>, the Live tab) or a fixed one: the default picks (<see cref="Profile"/> null) or a stage
    /// profile. The owner calls <see cref="Render"/>.
    /// </summary>
    public partial class PriorityEditor : UserControl
    {
        private AppController _app;

        /// <summary>Edit whichever list the stage being played uses (the Live tab).</summary>
        internal bool FollowActive { get; set; }
        /// <summary>The stage profile to edit (a stage id), or null for the default picks. Ignored with FollowActive.</summary>
        internal string Profile { get; set; }
        /// <summary>Fade and strike out picks that can't be made anymore this run.</summary>
        internal bool ShowReach { get; set; }

        private string Target => FollowActive ? PriorityStore.ActiveProfile : Profile;

        public PriorityEditor()
        {
            InitializeComponent();
            PriorityList.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(PriorityRemove_Click));
            PriorityMatches.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(PriorityMatch_Click));
        }

        internal void Attach(AppController app) => _app = app;

        /// <summary>Weapons, then passives, then evolutions (and unions), each alphabetical; in the standard chip width.</summary>
        internal void Render()
        {
            if (_app == null) return;
            var idx = _app.Session.Index;
            PriorityList.ItemsSource = PriorityStore.IdsOf(Target)
                .Select(id => new PriorityItemVM
                {
                    Id = id,
                    Name = idx?.NameOf(id) ?? CatalogIndex.Prettify(id),
                    Icon = IconStore.For(id),
                    Width = Vm.ChipWidth,
                })
                .OrderBy(p => PriorityRank(idx, p.Id))
                .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(p =>
                {
                    var sealedBy = SealedNotes.Blocking(_app.Session, p.Id);
                    if (sealedBy.Count > 0)
                    {
                        // Sealed in the Collection: it never comes up until you unseal it.
                        var what = sealedBy.Count == 1 && sealedBy[0] == p.Id ? "Sealed in your Collection: it never comes up"
                            : "Can't be made: " + string.Join(", ", sealedBy.Select(s => idx?.NameOf(s) ?? CatalogIndex.Prettify(s))) + (sealedBy.Count == 1 ? " is" : " are") + " sealed in your Collection";
                        p.ToolTip = Vm.ItemTip(idx, p.Id, what);
                        p.Opacity = 0.6;
                        p.Decorations = TextDecorations.Strikethrough;
                        p.BorderBrush = Palette.Red;
                    }
                    else if (ShowReach && RunSlots.OutOfReach.TryGetValue(p.Id, out var why))
                    {
                        // Can't be made anymore this run: faded and struck through, and its ingredients no longer light up.
                        p.ToolTip = Vm.ItemTip(idx, p.Id, "Out of reach this run: " + why);
                        p.Opacity = 0.45;
                        p.Decorations = TextDecorations.Strikethrough;
                    }
                    else
                        p.ToolTip = Vm.ItemTip(idx, p.Id);
                    return p;
                })
                .ToList();
        }

        private static int PriorityRank(CatalogIndex idx, string id)
        {
            var item = idx?.Item(id);
            if (item == null) return idx != null && idx.IsResult(id) ? 2 : 3; // unknown: last
            if (item.Evolved || idx.IsResult(id)) return 2;
            return item.Passive ? 1 : 0;
        }

        private List<PriorityItemVM> Matches(string query)
        {
            var idx = _app?.Session.Index;
            if (idx == null || query.Length == 0) return new List<PriorityItemVM>();
            var have = new HashSet<string>(PriorityStore.IdsOf(Target));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return idx.Catalog.Items
                .Where(i => !have.Contains(i.Id) && !string.IsNullOrWhiteSpace(i.Name) && i.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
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
                    ToolTip = Vm.ItemTip(idx, i.Id),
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
                    FindChild<Button>(first)?.Focus();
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
            if ((e.OriginalSource as Button)?.Tag is string id) PriorityStore.Remove(Target, id);
        }

        private void AddPriority(string id)
        {
            var target = Target;
            PriorityAdd.Text = "";
            PriorityPopup.IsOpen = false;
            PriorityStore.Add(target, id);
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
    }
}
