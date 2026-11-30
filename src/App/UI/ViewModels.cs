using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using EvolutionHelper.Shared;

namespace VSEvolutionHelper.UI
{
    internal static class Palette
    {
        public static readonly Brush Text = Make(0xEC, 0xEC, 0xEC);
        public static readonly Brush Muted = Make(0x9A, 0x9A, 0xAA);
        public static readonly Brush Line = Make(0x38, 0x38, 0x46);
        public static readonly Brush Gold = Make(0xFF, 0xD2, 0x4A);
        public static readonly Brush Green = Make(0x6B, 0xE3, 0x6B);
        public static readonly Brush Yellow = Make(0xF2, 0xE3, 0x5C);
        public static readonly Brush Red = Make(0xFF, 0x6B, 0x6B);

        private static Brush Make(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>Display names for the game's content groups (base game and DLCs).</summary>
    internal static class Groups
    {
        private static readonly (string Id, string Name)[] Known =
        {
            ("BASE", "Base game"),
            ("EXTRA", "Base game extras"),
            ("MOONSPELL", "Legacy of the Moonspell"),
            ("FOSCARI", "Tides of the Foscari"),
            ("CHALCEDONY", "Emergency Meeting"),
            ("FIRST_BLOOD", "Operation Guns"),
            ("THOSE_PEOPLE", "Ode to Castlevania"),
            ("EMERALDS", "Emerald Diorama"),
            ("LEMON", "Ante Chamber"),
            ("BLOODMOON", "Bloodmoon"),
            ("WORKSHOP", "Workshop"),
            ("CUSTOM", "Custom"),
        };

        public static string Name(string id)
        {
            foreach (var k in Known) if (k.Id == id) return k.Name;
            return CatalogIndex.Prettify(id);
        }

        /// <summary>Release order, for sorting filters.</summary>
        public static int Order(string id)
        {
            for (int i = 0; i < Known.Length; i++) if (Known[i].Id == id) return i;
            return Known.Length;
        }
    }

    internal sealed class ChipVM
    {
        public string Text { get; set; }
        public Brush Brush { get; set; } = Palette.Text;
        public FontWeight Weight { get; set; } = FontWeights.Normal;
        public string ToolTip { get; set; }
        public string ItemId { get; set; }
        public Cursor Cursor { get; set; }
    }

    internal sealed class RecipeRowVM
    {
        public string Title { get; set; }
        public Brush TitleBrush { get; set; } = Palette.Text;
        public string Badge { get; set; }
        public Brush BadgeBrush { get; set; } = Palette.Gold;
        public Visibility BadgeVisibility => Badge == null ? Visibility.Collapsed : Visibility.Visible;
        public string Subtitle { get; set; }
        public Visibility SubtitleVisibility => string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
        public List<ChipVM> Chips { get; set; } = new List<ChipVM>();
        public double Opacity { get; set; } = 1;
    }

    internal sealed class HintRowVM
    {
        public string Lead { get; set; }
        public Brush LeadBrush { get; set; } = Palette.Muted;
        public List<ChipVM> Chips { get; set; } = new List<ChipVM>();
    }

    internal sealed class OptionVM
    {
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public Brush BorderBrush { get; set; } = Palette.Line;
        public List<HintRowVM> Hints { get; set; } = new List<HintRowVM>();
        public string Empty { get; set; }
        public Visibility EmptyVisibility => Empty == null ? Visibility.Collapsed : Visibility.Visible;
    }

    internal static class Vm
    {
        /// <summary>An ingredient. With <paramref name="live"/> it is coloured by what you hold.</summary>
        public static ChipVM Part(Part p, bool live, bool clickable = false)
        {
            var chip = new ChipVM { ItemId = p.Id, Cursor = clickable ? Cursors.Hand : null };
            string max = p.NeedsMax ? " · max" : "";
            if (!live)
            {
                chip.Text = p.Name + max;
                chip.ToolTip = p.NeedsMax ? "Needs to be at max level" : null;
                return chip;
            }
            switch (p.State)
            {
                case PartState.Done:
                    chip.Text = p.Name;
                    chip.Brush = Palette.Green;
                    chip.ToolTip = "You have this";
                    break;
                case PartState.NeedsLevels:
                    chip.Text = p.Level > 0 && p.MaxLevel > 0 ? $"{p.Name} {p.Level}/{p.MaxLevel}" : p.Name + max;
                    chip.Brush = Palette.Yellow;
                    chip.ToolTip = "You have this; it needs to reach max level";
                    break;
                default:
                    chip.Text = p.Name + max;
                    chip.Brush = Palette.Red;
                    chip.ToolTip = p.NeedsMax ? "Missing (and needs max level)" : "Missing";
                    break;
            }
            return chip;
        }

        public static RecipeRowVM Recipe(RecipeView v, bool live, bool showMeta, bool clickable = false)
        {
            var row = new RecipeRowVM
            {
                Title = v.Name,
                Subtitle = showMeta ? $"{v.Kind} · {Groups.Name(v.Group)}" : null,
                Chips = v.Parts.Select(p => Part(p, live, clickable)).ToList(),
            };
            if (live && v.Completed)
            {
                row.Badge = "HAVE IT";
                row.BadgeBrush = Palette.Green;
                row.Opacity = 0.55;
            }
            else if (live && v.Ready)
            {
                row.Badge = "READY";
                row.TitleBrush = Palette.Gold;
            }
            return row;
        }

        /// <summary>One option on the level-up screen and what it does for your evolutions.</summary>
        public static OptionVM Option(CatalogIndex idx, string offered, Dictionary<string, HeldItem> held)
        {
            var vm = new OptionVM { Title = idx.NameOf(offered) };
            vm.Subtitle = held.TryGetValue(offered, out var h) ? $"Lv {h.Level} → {h.Level + 1}" : "New";

            var hints = EvolutionLogic.HintsFor(idx, offered, held);
            foreach (var hint in hints.Take(6))
            {
                var row = new HintRowVM();
                if (hint.Completes)
                {
                    row.Lead = "Completes";
                    row.LeadBrush = Palette.Gold;
                    row.Chips.Add(new ChipVM { Text = hint.View.Name, Brush = Palette.Gold, Weight = FontWeights.SemiBold });
                    if (hint.StillLeveling.Count > 0)
                        row.Chips.Add(new ChipVM { Text = "then max " + string.Join(", ", hint.StillLeveling), Brush = Palette.Muted });
                    vm.BorderBrush = Palette.Gold;
                }
                else
                {
                    row.Lead = "Toward";
                    row.Chips.Add(new ChipVM { Text = hint.View.Name, Weight = FontWeights.SemiBold, ToolTip = "Evolution" });
                    row.Chips.AddRange(hint.Others.Select(p => Part(p, live: true)));
                }
                vm.Hints.Add(row);
            }
            if (hints.Count > 6) vm.Hints.Add(new HintRowVM { Lead = "", Chips = { new ChipVM { Text = $"+{hints.Count - 6} more", Brush = Palette.Muted } } });
            if (hints.Count == 0) vm.Empty = "Not part of an evolution you can still make.";
            return vm;
        }

        public static ChipVM Held(CatalogIndex idx, HeldItem h)
        {
            var max = h.IsMax;
            return new ChipVM
            {
                ItemId = h.Id,
                Text = h.MaxLevel > 0 ? $"{idx.NameOf(h.Id)} {h.Level}/{h.MaxLevel}" : idx.NameOf(h.Id),
                Brush = max ? Palette.Gold : Palette.Text,
                ToolTip = max ? "Max level" : null,
            };
        }
    }
}
