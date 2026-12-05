using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
        /// <summary>Missing, but lying on the stage: pick it up there.</summary>
        public static readonly Brush Blue = Make(0x6C, 0xC4, 0xFF);
        public static readonly Brush ChipBackground = Make(0x29, 0x29, 0x34);
        public static readonly Brush Panel = Make(0x1F, 0x1F, 0x28);
        /// <summary>Card background for a priority pick: the panel with a gold wash.</summary>
        public static readonly Brush PriorityPanel = Make(0x3A, 0x33, 0x1E);
        /// <summary>Card background for a choice with a warning: the panel with a red wash.</summary>
        public static readonly Brush WarnPanel = Make(0x3A, 0x1E, 0x22);
        /// <summary>Card backgrounds for good picks, best to worst: the panel with a green wash, ever fainter.</summary>
        public static readonly Brush GreatPanel = Make(0x1C, 0x38, 0x22);
        public static readonly Brush GoodPanel = Make(0x1E, 0x2E, 0x24);
        public static readonly Brush DecentPanel = Make(0x1F, 0x26, 0x25);
        public static readonly Brush Transparent = Brushes.Transparent;

        private static SolidColorBrush _warnPulse, _goldPulse, _greatPulse, _goodPulse, _decentPulse;

        // Pulsing borders, as on the game's cards. One brush per colour for every card, so a card the Live tab re-creates
        // on an update picks up the same beat instead of starting over.
        /// <summary>A choice with a warning: red, blinking fastest.</summary>
        public static Brush WarnPulse => Pulsing(ref _warnPulse, Color.FromRgb(0xFF, 0x4A, 0x4A), 1.0, 0.2, 0.55);
        /// <summary>A priority pick.</summary>
        public static Brush GoldPulse => Pulsing(ref _goldPulse, Color.FromRgb(0xFF, 0xD2, 0x4A), 1.0, 0.45, 0.9);
        /// <summary>Good picks, best to worst: a vivid green to a greyish one, ever weaker and slower.</summary>
        public static Brush GreatPulse => Pulsing(ref _greatPulse, Color.FromRgb(0x3D, 0xF0, 0x5A), 1.0, 0.4, 0.75);
        public static Brush GoodPulse => Pulsing(ref _goodPulse, Color.FromRgb(0x4C, 0xAF, 0x5C), 0.8, 0.25, 1.0);
        public static Brush DecentPulse => Pulsing(ref _decentPulse, Color.FromRgb(0x7A, 0xA0, 0x7E), 0.6, 0.15, 1.3);

        private static Brush Pulsing(ref SolidColorBrush brush, Color color, double from, double to, double seconds)
        {
            if (brush != null) return brush;
            brush = new SolidColorBrush(color);
            brush.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(from, to, new Duration(TimeSpan.FromSeconds(seconds)))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
            });
            return brush;
        }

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
        public Brush Background { get; set; } = Palette.ChipBackground;
        public Thickness BorderThickness { get; set; } = new Thickness(1);
        public ImageSource Icon { get; set; }
        /// <summary>Fixed width for item chips in formulas (NaN = fit the text).</summary>
        public double Width { get; set; } = double.NaN;

        /// <summary>A gold star in front of priority picks.</summary>
        public Visibility StarVisibility => PriorityStore.IsPriority(ItemId) ? Visibility.Visible : Visibility.Collapsed;
        /// <summary>Items get a right-click menu to make them a priority pick (separators like "+" don't).</summary>
        public bool HasItem => ItemId != null;
        public string PriorityMenuText => PriorityStore.IsPriority(ItemId) ? "Remove from priority picks" : "★  Make this a priority pick";

        /// <summary>Unboxed text between chips, e.g. an arrow.</summary>
        public static ChipVM Plain(string text, Brush brush = null) =>
            new ChipVM { Text = text, Brush = brush ?? Palette.Muted, Background = Palette.Transparent, BorderThickness = new Thickness(0) };
    }

    internal sealed class RecipeRowVM
    {
        public ImageSource Icon { get; set; }
        public string Title { get; set; }
        public Brush TitleBrush { get; set; } = Palette.Text;
        public string Badge { get; set; }
        public Brush BadgeBrush { get; set; } = Palette.Gold;
        public Visibility BadgeVisibility => Badge == null ? Visibility.Collapsed : Visibility.Visible;
        public string Subtitle { get; set; }
        public Visibility SubtitleVisibility => string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
        public List<ChipVM> Chips { get; set; } = new List<ChipVM>();
        public double Opacity { get; set; } = 1;
        public double CardWidth { get; set; } = double.NaN;
        public Visibility HeaderVisibility => Badge == null && string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
    }

    internal sealed class HintRowVM
    {
        public string Lead { get; set; }
        public Brush LeadBrush { get; set; } = Palette.Muted;
        public List<ChipVM> Chips { get; set; } = new List<ChipVM>();
    }

    internal sealed class OptionVM
    {
        public ImageSource Icon { get; set; }
        public string Title { get; set; }
        /// <summary>What the item does (<see cref="Vm.ItemTip"/>): the hover text of the card's icon and name.</summary>
        public string ItemTip { get; set; }
        public string Subtitle { get; set; }
        public Brush BorderBrush { get; set; } = Palette.Line;
        public Thickness BorderThickness { get; set; } = new Thickness(1);
        public Brush Background { get; set; } = Palette.Panel;
        /// <summary>"Priority pick" or "Priority pick for Bloody Tear"; null if it isn't one.</summary>
        public string PriorityText { get; set; }
        public Visibility PriorityVisibility => PriorityText == null ? Visibility.Collapsed : Visibility.Visible;
        /// <summary>How good a pick it is (<see cref="PickRating"/>): the card's colour, and the order of the pick-any-one grid.</summary>
        public PickTier Tier { get; set; } = PickTier.D;
        /// <summary>The rating behind <see cref="Tier"/>, which can still change with the other choices (<see cref="Vm.OnPage"/>).</summary>
        public PickRating Rating { get; set; }
        /// <summary>Why not to take it here (lying on the stage, a slot the priority picks need), or null. A card with a
        /// warning is greyed out (<see cref="ContentOpacity"/>) except for the warning itself.</summary>
        public string WarnText { get; set; }
        /// <summary>"ON STAGE · SKIP", "LAST SLOT · SKIP".</summary>
        public string WarnBadge { get; set; }
        public Visibility WarnVisibility => WarnText == null ? Visibility.Collapsed : Visibility.Visible;
        public double ContentOpacity { get; set; } = 1.0;
        public List<HintRowVM> Hints { get; set; } = new List<HintRowVM>();
        public string Empty { get; set; }
        public Visibility EmptyVisibility => Empty == null ? Visibility.Collapsed : Visibility.Visible;
        /// <summary>NaN = the full width (level-up choices); <see cref="Vm.OptionCardWidth"/> in columns.</summary>
        public double CardWidth { get; set; } = double.NaN;
        public Thickness CardMargin { get; set; } = new Thickness(0, 0, 0, 6);
    }

    internal static class Vm
    {
        /// <summary>
        /// The hover text of every item: what it does, as the game describes it ("Sonic Whip: Chance to instant kill based
        /// on curse."; just the name when the game has no description), then any <paramref name="more"/> lines that say
        /// something the screen doesn't show.
        /// </summary>
        public static string ItemTip(CatalogIndex idx, string id, params string[] more)
        {
            var name = idx != null ? idx.NameOf(id) : CatalogIndex.Prettify(id);
            var description = idx?.Item(id)?.Description;
            var text = string.IsNullOrWhiteSpace(description) ? name : name + ": " + description.Trim();
            if (more != null)
                foreach (var line in more)
                    if (!string.IsNullOrWhiteSpace(line)) text += "\n" + line;
            return text;
        }

        /// <summary>An ingredient. With <paramref name="live"/> it is coloured by what you hold.</summary>
        public static ChipVM Part(CatalogIndex idx, Part p, bool live, bool clickable = false)
        {
            var chip = new ChipVM { ItemId = p.Id, Cursor = clickable ? Cursors.Hand : null, Icon = IconStore.For(p.Id) };
            string max = p.NeedsMax ? " · max" : "";
            // Missing but lying on the stage (whatever the level-up pool would offer): blue, pick it up there.
            var onStage = live && p.State == PartState.Missing ? StageItems.Get(p.Id) : null;
            if (onStage != null)
            {
                chip.Text = p.Name + max;
                chip.Brush = Palette.Blue;
                chip.ToolTip = ItemTip(idx, p.Id, $"Lying on this stage ({Where(onStage)}): pick it up there" + (p.NeedsMax ? ", then max it" : ""));
                return chip;
            }
            if (!p.Obtainable && p.State == PartState.Missing)
            {
                chip.Text = p.Name + max;
                chip.Brush = Palette.Muted;
                chip.ToolTip = ItemTip(idx, p.Id, live && RunSlots.Shut.Contains(p.Id)
                    ? "Can't get this anymore: no slot left for it (unless one lies on the stage)"
                    : "Can't get this: not unlocked yet, sealed, banished, or not offered in this run");
                return chip;
            }
            // Have it, needs levels, missing: the colour, the level and "· max" say so.
            chip.ToolTip = ItemTip(idx, p.Id);
            if (!live)
            {
                chip.Text = p.Name + max;
                return chip;
            }
            switch (p.State)
            {
                case PartState.Done:
                    chip.Text = p.Name;
                    chip.Brush = Palette.Green;
                    break;
                case PartState.NeedsLevels:
                    chip.Text = p.Level > 0 && p.MaxLevel > 0 ? $"{p.Name} {p.Level}/{p.MaxLevel}" : p.Name + max;
                    chip.Brush = Palette.Yellow;
                    break;
                default:
                    chip.Text = p.Name + max;
                    chip.Brush = Palette.Red;
                    break;
            }
            return chip;
        }

        public const double ChipWidth = 150;
        public const double FormulaCardWidth = 570;
        /// <summary>A choice card in columns: room for a three-item formula after the "Toward" / "Max" label.</summary>
        public const double OptionCardWidth = 610;

        /// <summary>A recipe as a formula: ingredients + ... = result, all as same-width chips.</summary>
        public static RecipeRowVM Recipe(CatalogIndex idx, RecipeView v, bool live, bool showMeta, bool clickable = false)
        {
            var row = new RecipeRowVM
            {
                Icon = IconStore.For(v.Recipe.Result),
                Title = v.Name,
                Subtitle = showMeta ? $"{v.Kind} · {Groups.Name(v.Group)}" : null,
                CardWidth = showMeta ? FormulaCardWidth : double.NaN,
            };
            for (int i = 0; i < v.Parts.Count; i++)
            {
                if (i > 0) row.Chips.Add(ChipVM.Plain("+"));
                var chip = Part(idx, v.Parts[i], live, clickable);
                chip.Width = ChipWidth;
                row.Chips.Add(chip);
            }
            row.Chips.Add(ChipVM.Plain("="));
            row.Chips.Add(new ChipVM
            {
                Text = v.Name, ItemId = v.Recipe.Result, Icon = row.Icon, Width = ChipWidth, Weight = FontWeights.SemiBold,
                Brush = live && v.Ready ? Palette.Gold : Palette.Text, Cursor = clickable ? Cursors.Hand : null,
                ToolTip = ItemTip(idx, v.Recipe.Result),
            });

            if (live && v.Completed)
            {
                row.Badge = "HAVE IT";
                row.BadgeBrush = Palette.Green;
                row.Opacity = 0.55;
            }
            else if (v.Locked)
            {
                row.Badge = "LOCKED";
                row.BadgeBrush = Palette.Muted;
                row.Opacity = 0.55;
            }
            else if (live && v.Ready)
            {
                row.Badge = "READY";
            }
            return row;
        }

        /// <summary>Which way and how far a floor item is: "↗ about 7.5 screens away".</summary>
        public static string Where(FloorItem f)
        {
            if (f.OnScreen) return f.Direction + " on screen";
            if (f.Screens <= 0) return f.Direction;
            return f.Screens <= 1 ? f.Direction + " about 1 screen away" : $"{f.Direction} about {f.Screens:0.#} screens away";
        }

        /// <summary>
        /// A choice, as on the level-up screen, and what it does for your evolutions (the same formulas as the in-game
        /// card), coloured by how good a pick it is (<see cref="PickRating"/>). With <paramref name="onStage"/> (the same item lying on the stage), a
        /// new item that isn't a priority pick gets "skip it here": picked up there it doesn't take a slot. So does
        /// another level when the copies lying there max it anyway (<see cref="FloorLogic.LevelWasted"/>). With
        /// <paramref name="takesSlot"/> (a level-up or the pick-any-one grid), a new item that would leave too few slots
        /// for what the priority picks still need gets a warning too.
        /// </summary>
        public static OptionVM Option(CatalogIndex idx, string offered, Dictionary<string, HeldItem> held, Availability availability = null,
                                      FloorItem onStage = null, bool takesSlot = false)
        {
            var vm = new OptionVM { Title = idx.NameOf(offered), Icon = IconStore.For(offered), ItemTip = ItemTip(idx, offered) };
            bool alreadyHeld = held.TryGetValue(offered, out var h);
            vm.Subtitle = alreadyHeld ? $"Lv {h.Level} → {h.Level + 1}" : "New";

            var hints = EvolutionLogic.HintsFor(idx, offered, held, availability);
            foreach (var hint in hints.Take(6))
            {
                // Same formula as everywhere else: [this choice] + [other ingredients] = [result].
                var row = new HintRowVM();
                if (hint.Ready) { row.Lead = "Ready"; row.LeadBrush = Palette.Gold; }
                else if (hint.Completes) { row.Lead = "Max"; row.LeadBrush = Palette.Gold; }
                else if (StageItems.CompletesWithStage(hint)) { row.Lead = "Stage"; row.LeadBrush = Palette.Blue; }
                else row.Lead = "Toward";

                var self = hint.Offered.State == PartState.Missing
                    ? new ChipVM { Text = hint.Offered.Name, ItemId = hint.Offered.Id, Icon = IconStore.For(hint.Offered.Id) }
                    : Part(idx, hint.Offered, live: true);
                self.Width = ChipWidth;
                self.ToolTip = ItemTip(idx, hint.Offered.Id);
                row.Chips.Add(self);
                foreach (var p in hint.Others)
                {
                    row.Chips.Add(ChipVM.Plain("+"));
                    var chip = Part(idx, p, live: true);
                    chip.Width = ChipWidth;
                    row.Chips.Add(chip);
                }
                row.Chips.Add(ChipVM.Plain("="));
                bool completes = hint.Completes;
                row.Chips.Add(new ChipVM
                {
                    Text = hint.View.Name, ItemId = hint.View.Recipe.Result, Icon = IconStore.For(hint.View.Recipe.Result),
                    Width = ChipWidth, Weight = FontWeights.SemiBold, Brush = completes ? Palette.Gold : Palette.Text,
                    ToolTip = ItemTip(idx, hint.View.Recipe.Result), // "Ready" and "Max" in front of the row say the rest
                });
                vm.Hints.Add(row);
            }
            if (hints.Count > 6) vm.Hints.Add(new HintRowVM { Lead = "", Chips = { ChipVM.Plain($"+{hints.Count - 6} more") } });
            if (hints.Count == 0)
                vm.Empty = alreadyHeld ? "Another level doesn't move any evolution forward." : "Not part of an evolution you can still make.";

            // Picks that can't be made anymore (no slot left for an ingredient) don't count as priority picks.
            var priorities = RunSlots.Priorities;
            var reason = PriorityLogic.Reason(idx, priorities, offered, held);
            if (reason != null)
            {
                vm.PriorityText = PriorityLogic.Label(reason);
                if (vm.Empty != null) vm.Empty = vm.PriorityText + ".";
            }

            // Reasons not to take it: as loud as the game's card (greyed out, pulsing red, the warning on top).
            var warnings = new List<string>();
            string badge = null;
            if (onStage != null && FloorLogic.SuggestSkip(idx, offered, held, new[] { offered }, priorities))
            {
                warnings.Add($"On this stage ({Where(onStage)}): pick it up there instead. That doesn't use a slot, so keep this pick for something else.");
                badge = "ON STAGE · SKIP";
            }
            int copies = StageItems.Copies(offered);
            if (onStage != null && FloorLogic.LevelWasted(idx, offered, held, copies, priorities))
            {
                warnings.Add(copies == 1
                    ? $"On this stage ({Where(onStage)}): picking it up there maxes it for free. Take this level instead and the one on the stage vanishes."
                    : $"{copies} on this stage (one {Where(onStage)}): picking them up there maxes it for free. Take this level instead and at max the rest vanish.");
                badge = "ON STAGE · SKIP";
            }
            var slot = takesSlot ? RunSlots.Warning(offered) : null;
            if (slot != null)
            {
                warnings.Add(SlotLogic.Sentence(idx, slot) + ".");
                if (badge == null) badge = slot.Free == 1 ? "LAST SLOT · SKIP" : "SLOTS · SKIP";
            }
            if (warnings.Count > 0)
            {
                vm.WarnText = string.Join("\n", warnings);
                vm.WarnBadge = badge;
                vm.ContentOpacity = 0.4;
            }

            // How good a pick it is, as loud as the game's card: pulsing gold for a priority pick, pulsing greens from
            // vivid to faint for good to decent picks, pulsing red for a warning; the rest as is.
            vm.Rating = PickRating.Rate(idx, offered, held, StageItems.Ids, priorities, availability, warnings.Count > 0, RunSlots.Limits);
            ApplyTier(vm, vm.Rating.Tier);
            return vm;
        }

        /// <summary>
        /// The choices on one page (a level-up, the pick-any-one grid): when none is rated above plain, new weapons that
        /// can evolve pulse faintly, and failing that passives whose weapon you hold, and so on (see
        /// <see cref="PickRating.OnPage"/>).
        /// </summary>
        public static void OnPage(IList<OptionVM> page)
        {
            if (page == null) return;
            var summary = PickPage.Of(page.Select(v => v.Rating), RunSlots.PassiveSlotFree);
            if (!summary.NothingBetter) return;
            foreach (var vm in page)
            {
                if (vm.Rating == null) continue;
                var tier = vm.Rating.OnPage(summary);
                if (tier != vm.Tier) ApplyTier(vm, tier);
            }
        }

        private static void ApplyTier(OptionVM vm, PickTier tier)
        {
            vm.Tier = tier;
            switch (tier)
            {
                case PickTier.S: Look(vm, Palette.GoldPulse, Palette.PriorityPanel); break;
                case PickTier.A: Look(vm, Palette.GreatPulse, Palette.GreatPanel); break;
                case PickTier.B: Look(vm, Palette.GoodPulse, Palette.GoodPanel); break;
                case PickTier.C: Look(vm, Palette.DecentPulse, Palette.DecentPanel); break;
                case PickTier.F: Look(vm, Palette.WarnPulse, Palette.WarnPanel); break;
            }
        }

        private static void Look(OptionVM vm, Brush border, Brush background)
        {
            vm.BorderBrush = border;
            vm.BorderThickness = new Thickness(2);
            vm.Background = background;
        }

        public static ChipVM Held(CatalogIndex idx, HeldItem h)
        {
            var max = h.IsMax;
            var text = h.MaxLevel > 0 ? $"{idx.NameOf(h.Id)} {h.Level}/{h.MaxLevel}" : idx.NameOf(h.Id);
            return new ChipVM
            {
                ItemId = h.Id,
                Icon = IconStore.For(h.Id),
                Text = text,
                Width = ChipWidth, // same boxes as the formulas below
                Brush = max ? Palette.Gold : Palette.Text,
                // The level too: a long name can cut it off the chip.
                ToolTip = ItemTip(idx, h.Id, max ? "Max level" : h.MaxLevel > 0 ? $"Level {h.Level}/{h.MaxLevel}" : null),
            };
        }
    }
}
