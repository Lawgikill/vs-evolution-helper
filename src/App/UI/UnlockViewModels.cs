using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using EvolutionHelper.Shared;

namespace VSEvolutionHelper.UI
{
    /// <summary>One unlock on the Unlocks tab.</summary>
    internal sealed class UnlockRowVM
    {
        public UnlockEntry Entry { get; set; }
        public ImageSource Icon { get; set; }
        public string Title { get; set; }
        /// <summary>What the weapon or passive it gives does (<see cref="Vm.ItemTip"/>), for its icon and name; null for the rest.</summary>
        public string ItemTip { get; set; }
        public string Kind { get; set; }
        public Brush KindBrush { get; set; } = Palette.Muted;
        public Visibility KindVisibility => string.IsNullOrEmpty(Kind) ? Visibility.Collapsed : Visibility.Visible;
        public string Text { get; set; }
        public Visibility TextVisibility => string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
        public string Also { get; set; }
        public Visibility AlsoVisibility => string.IsNullOrEmpty(Also) ? Visibility.Collapsed : Visibility.Visible;
        public string Opens { get; set; }
        public Visibility OpensVisibility => string.IsNullOrEmpty(Opens) ? Visibility.Collapsed : Visibility.Visible;
        public string Progress { get; set; }
        public Visibility ProgressVisibility => string.IsNullOrEmpty(Progress) ? Visibility.Collapsed : Visibility.Visible;
        public string Notes { get; set; }
        public Brush NotesBrush { get; set; } = Palette.Muted;
        public Visibility NotesVisibility => string.IsNullOrEmpty(Notes) ? Visibility.Collapsed : Visibility.Visible;
        public Brush BorderBrush { get; set; } = Palette.Transparent;
        public double Opacity { get; set; } = 1;

        /// <summary>Filter group: Characters, Items (weapons and passives), Stages, Other.</summary>
        public string Group { get; set; }

        private static readonly Brush Arcana = Make(0xC3, 0x9B, 0xFF);

        public static UnlockRowVM From(UnlockEntry e) => From(e, null);

        public static UnlockRowVM From(UnlockEntry e, CatalogIndex idx)
        {
            var main = e.Rewards.FirstOrDefault();
            var vm = new UnlockRowVM
            {
                Entry = e,
                Title = main?.Name ?? e.Text,
                Text = main != null ? e.Text : null,
                Kind = main == null ? null : (main.Kind ?? "").ToUpperInvariant() + (e.Info.Secret ? " · SECRET" : ""),
                Icon = main?.Item != null ? IconStore.For(main.Item) : null,
                // Only with a description: the name alone is the title already.
                ItemTip = main?.Item != null && !string.IsNullOrWhiteSpace(idx?.Item(main.Item)?.Description) ? Vm.ItemTip(idx, main.Item) : null,
                Group = GroupOf(main?.Kind),
                Progress = e.Progress,
            };
            vm.KindBrush = BrushFor(main?.Kind);
            var also = e.Rewards.Skip(1).Select(r => r.Kind == "Gold" || r.Kind == "Skin" ? r.Name : $"{r.Name} ({r.Kind.ToLowerInvariant()})").ToList();
            if (also.Count > 0) vm.Also = "Also: " + string.Join(", ", also);
            if (e.Opens.Count > 0)
                vm.Opens = "Opens " + string.Join(", ", e.Opens.Take(4)) + (e.Opens.Count > 4 ? $" and {e.Opens.Count - 4} more" : "") +
                           (e.Opens.Count == 1 ? " (an evolution you can't make yet)" : " (evolutions you can't make yet)");
            vm.Notes = string.Join("\n", e.Notes);

            switch (e.Status)
            {
                case UnlockStatus.Here:
                    if (e.Specific) vm.BorderBrush = Palette.Gold; // only some setups can do it, and this is one
                    break;
                case UnlockStatus.Maybe:
                    vm.Notes = string.Join("\n", new[] { "The game checks this one itself, so this is a best guess." }.Concat(e.Notes));
                    break;
                case UnlockStatus.Elsewhere:
                    vm.NotesBrush = Palette.Yellow;
                    break;
                case UnlockStatus.NotYet:
                    vm.NotesBrush = Palette.Red;
                    vm.Opacity = 0.75;
                    break;
            }
            return vm;
        }

        public static string GroupOf(string kind)
        {
            switch (kind)
            {
                case "Character":
                case "Skin":
                    return "Characters";
                case "Weapon":
                case "Passive":
                case "Evolution":
                    return "Items";
                case "Stage":
                case "Hyper mode":
                    return "Stages";
                default:
                    return "Other";
            }
        }

        private static Brush BrushFor(string kind)
        {
            switch (kind)
            {
                case "Character":
                case "Stage":
                    return Palette.Gold;
                case "Weapon":
                case "Passive":
                case "Evolution":
                    return Palette.Green;
                case "Arcana":
                    return Arcana;
                case "Relic":
                case "Power-up":
                case "Hyper mode":
                    return Palette.Yellow;
                default:
                    return Palette.Muted;
            }
        }

        private static Brush Make(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>A suggested character + stage combination.</summary>
    internal sealed class ComboVM
    {
        public string Character { get; set; }
        public string Stage { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string ToolTip { get; set; }
    }
}
