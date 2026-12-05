using System.Collections.Generic;

// How good a choice is, best to worst, for the colour of the level-up cards, the Arma Dio / Candybox grid and the
// companion's Live tab (never shown as a grade).
// Shared by the mod and the app. Plain loops: the mod's build fails with CS0656 on some lambdas.
namespace EvolutionHelper.Shared
{
    /// <summary>
    /// How good a pick is, best first. Only for ordering and colour: it's never shown as a grade. S: a priority pick.
    /// A, B and C are another level of something you hold, which beats a new item: A, it moves an evolution forward and
    /// you hold every piece of it; B, it moves an evolution forward, but a piece is still missing; C, a weapon whose
    /// level moves no evolution forward. A new item is only an A when taking it makes an evolution ready for the next
    /// chest: every other piece in your inventory and done, and the item itself needing no more levels (Hollow Heart
    /// once Whip is at level 8; not a new Fire Wand, which still needs 8 levels), or when it's the second half of a
    /// union whose other weapon you hold (Phiera Der Tuphello with Eight The Sparrow). A new passive while passives lie on the
    /// stage, or a new weapon while weapons do (those don't need a slot: fill the slots, then pick them up), is rated by
    /// its evolutions instead: A, every other piece in your inventory or on the stage; B, some missing but a slot for
    /// each; else C. D: anything else, other new items included. On a page where nothing is above D (a level-up or the Arma Dio grid), the first of these that any
    /// choice on the page meets turns those choices into a C: a new weapon that can still evolve this run (Cross, with
    /// Clover); else a new passive (not another level) whose weapon you hold; else a new passive whose weapon is lying on
    /// the stage; else, with no passive slot free, every new weapon (see <see cref="OnPage"/>).
    /// F: there's a warning against taking it (lying on the stage, a slot something else still needs). Only evolutions
    /// whose other pieces can still show up this run count: one whose partner is locked moves nothing forward, and so
    /// does one whose missing pieces don't fit in the slots left after taking it (see <see cref="Availability.WithRoom"/>).
    /// </summary>
    public enum PickTier { S, A, B, C, D, F }

    /// <summary>Where the weapons of a passive's evolution are (see <see cref="PickRating.Pairs"/>).</summary>
    public enum Pairing { None, OnStage, Held }

    public sealed class PickRating
    {
        public PickTier Tier { get; set; }

        /// <summary>
        /// S: why it's a priority pick (<see cref="PriorityLogic.Reason"/>: "" for the item itself, else the evolution's
        /// name, or for Arma Dio the passives it could give). A, B: the name of the evolution it moves forward (the closest, if several). Otherwise null.
        /// </summary>
        public string For { get; set; }

        /// <summary>A new weapon (D), not Arma Dio (see <see cref="OnPage"/>).</summary>
        public bool Weapon { get; set; }

        /// <summary>A new weapon (D) with an evolution that can still be made this run (its other pieces can still
        /// show up: not locked or banished, a slot left for them).</summary>
        public bool Evolves { get; set; }

        /// <summary>A new passive (D, not another level) in an evolution that isn't made yet: whether you hold its
        /// weapons, or they're lying on the stage (some or all; the rest held).</summary>
        public Pairing Pairs { get; set; }

        /// <summary>
        /// Rates taking <paramref name="offered"/>. <paramref name="warned"/>: a warning applies (F). Items lying on the
        /// stage count as pieces you have (they're free to pick up); <paramref name="priorities"/> should be the picks
        /// that can still be made.
        /// </summary>
        public static PickRating Rate(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held, ICollection<string> onStage,
                                      ICollection<string> priorities, Availability availability, bool warned, SlotLimits limits = null)
        {
            if (warned) return new PickRating { Tier = PickTier.F };
            if (idx == null || offered == null) return new PickRating { Tier = PickTier.D };
            var reason = PriorityLogic.Reason(idx, priorities, offered, held);
            if (reason != null) return new PickRating { Tier = PickTier.S, For = reason };
            // Something you already hold comes before anything new, unless taking the new item makes an evolution
            // ready for the next chest (every other piece in your inventory and done, not just lying on the stage, and
            // the item itself needing no more levels).
            if (held == null || !held.ContainsKey(offered))
            {
                // Arma Dio is listed as a weapon, but it's a way to a passive: it doesn't count as one.
                bool weapon = !idx.IsPassive(offered) && offered != PriorityLogic.ArmaDio, evolves = false;
                // The evolutions it can still go into this run (pieces can show up, and fit in the slots left).
                var possible = new List<RecipeInfo>();
                foreach (var hint in EvolutionLogic.HintsFor(idx, offered, held, availability))
                {
                    if (hint.Ready) return new PickRating { Tier = PickTier.A, For = hint.View.Name };
                    evolves = true;
                    possible.Add(hint.View.Recipe);
                }
                // The second half of a union whose first half you hold: the union is what that weapon is for.
                var union = SlotLogic.UnionSecondHalf(idx, offered, held, onStage, availability, limits);
                if (union != null) return new PickRating { Tier = PickTier.A, For = idx.NameOf(union), Weapon = weapon, Evolves = true };
                // Items lying on the stage don't need a slot: with some of this kind there, fill the slots now and pick
                // those up on top. Rated like that (A, B or C), so the page rules don't run on this page.
                if (offered != PriorityLogic.ArmaDio && KindOnStage(idx, idx.IsPassive(offered), onStage))
                {
                    var floor = FloorTier(idx, offered, held, onStage, availability, limits);
                    return new PickRating { Tier = floor.Key, For = floor.Value, Pairs = PairsWithWeapon(idx, offered, held, onStage, possible), Weapon = weapon, Evolves = weapon && evolves };
                }
                return new PickRating { Tier = PickTier.D, Pairs = PairsWithWeapon(idx, offered, held, onStage, possible), Weapon = weapon, Evolves = weapon && evolves };
            }

            // Another level only moves an evolution forward when it needs this item maxed. Best first: the first one you
            // hold every piece of, else the closest. (HintsFor leaves out evolutions whose other pieces can't show up
            // this run: locked, banished, no slot left.)
            string toward = null;
            foreach (var hint in EvolutionLogic.HintsFor(idx, offered, held, availability))
            {
                if (AllPieces(hint, onStage)) return new PickRating { Tier = PickTier.A, For = hint.View.Name };
                if (toward == null) toward = hint.View.Name;
            }
            if (toward != null) return new PickRating { Tier = PickTier.B, For = toward };
            // Another level of a passive: the page rules only count new passives.
            if (idx.IsPassive(offered)) return new PickRating { Tier = PickTier.D };
            // A weapon you hold whose level moves no evolution forward.
            return new PickRating { Tier = PickTier.C };
        }

        /// <summary>
        /// Whether <paramref name="passive"/> is in an evolution you haven't made yet whose weapons you hold (Pummarola
        /// with Garlic, for Soul Eater), or hold or could pick up on the stage. Held wins over the stage. None for a weapon.
        /// Only evolutions in <paramref name="possible"/> count: those whose pieces can still show up and fit in the slots left.
        /// </summary>
        private static Pairing PairsWithWeapon(CatalogIndex idx, string passive, IDictionary<string, HeldItem> held, ICollection<string> onStage,
                                               List<RecipeInfo> possible)
        {
            if (!idx.IsPassive(passive)) return Pairing.None;
            var completed = EvolutionLogic.CompletedResults(idx, held);
            var best = Pairing.None;
            foreach (var recipe in idx.RecipesUsing(passive))
            {
                if (completed.Contains(recipe.Result) || (held != null && held.ContainsKey(recipe.Result))) continue;
                if (!possible.Contains(recipe)) continue;
                bool anyWeapon = false, allHeld = true, allThere = true;
                foreach (var ingredient in recipe.Ingredients)
                {
                    if (ingredient == passive || idx.IsPassive(ingredient)) continue;
                    anyWeapon = true;
                    if (held != null && held.ContainsKey(ingredient)) continue;
                    allHeld = false;
                    if (onStage == null || !onStage.Contains(ingredient)) { allThere = false; break; }
                }
                if (!anyWeapon || !allThere) continue;
                if (allHeld) return Pairing.Held;
                best = Pairing.OnStage;
            }
            return best;
        }

        /// <summary>
        /// A new item while its kind lies on the stage, by the evolutions it's in (that aren't made yet and whose pieces
        /// can still show up): A, every other piece is in your inventory or on the stage; B, some are still missing but
        /// there's a slot for each after taking this one (or the limits aren't known); C, no evolution can come of it.
        /// With the evolution's name for A and B.
        /// </summary>
        private static KeyValuePair<PickTier, string> FloorTier(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held,
                                                                ICollection<string> onStage, Availability availability, SlotLimits limits)
        {
            bool passive = idx.IsPassive(offered);
            int freeWeapons = SlotLogic.Free(idx, held, limits, false), freePassives = SlotLogic.Free(idx, held, limits, true);
            // Taking it uses a slot of its kind.
            if (passive) { if (freePassives > 0) freePassives--; }
            else if (freeWeapons > 0) freeWeapons--;
            string possible = null;
            foreach (var hint in EvolutionLogic.HintsFor(idx, offered, held, availability))
            {
                int missingWeapons = 0, missingPassives = 0;
                foreach (var part in hint.Others)
                {
                    if (Have(part, onStage)) continue;
                    if (idx.IsPassive(part.Id)) missingPassives++;
                    else missingWeapons++;
                }
                if (missingWeapons == 0 && missingPassives == 0) return new KeyValuePair<PickTier, string>(PickTier.A, hint.View.Name);
                // -1: limits not known, so there's room as far as we know.
                bool room = (freeWeapons < 0 || missingWeapons <= freeWeapons) && (freePassives < 0 || missingPassives <= freePassives);
                if (room && possible == null) possible = hint.View.Name;
            }
            return possible != null ? new KeyValuePair<PickTier, string>(PickTier.B, possible) : new KeyValuePair<PickTier, string>(PickTier.C, null);
        }

        /// <summary>A passive (or, for <paramref name="passive"/> false, a weapon) is lying on the stage.</summary>
        private static bool KindOnStage(CatalogIndex idx, bool passive, ICollection<string> onStage)
        {
            if (onStage == null) return false;
            foreach (var id in onStage)
                if (id != null && id != PriorityLogic.ArmaDio && idx.Item(id) != null && idx.IsPassive(id) == passive) return true;
            return false;
        }

        /// <summary>You hold every other piece of the evolution (or could pick the rest up on the stage).</summary>
        private static bool AllPieces(OptionHint hint, ICollection<string> onStage)
        {
            foreach (var part in hint.Others)
                if (!Have(part, onStage)) return false;
            return true;
        }

        private static bool Have(Part part, ICollection<string> onStage) =>
            part.State != PartState.Missing || (onStage != null && onStage.Contains(part.Id));

        public bool Same(PickRating other) =>
            other != null && other.Tier == Tier && other.For == For && other.Pairs == Pairs && other.Weapon == Weapon && other.Evolves == Evolves;

        /// <summary>
        /// The tier among the other choices on the same page (a level-up, the Arma Dio grid; see <see cref="PickPage"/>).
        /// When none of them is above D (red ones don't count), the first of these that any D on the page meets makes
        /// those a C: a new weapon that <see cref="Evolves"/>; else a new passive whose weapons you hold
        /// (<see cref="Pairs"/>); else a new passive whose weapons are lying on the stage; else, with no passive slot free,
        /// every new <see cref="Weapon"/>.
        /// </summary>
        public PickTier OnPage(PickPage page)
        {
            if (!page.NothingBetter || Tier != PickTier.D) return Tier;
            if (page.EvolvingWeapon) return Evolves ? PickTier.C : Tier;
            if (page.PairsHeld) return Pairs == Pairing.Held ? PickTier.C : Tier;
            if (page.PairsOnStage) return Pairs == Pairing.OnStage ? PickTier.C : Tier;
            if (!page.PassiveSlotFree && Weapon) return PickTier.C;
            return Tier;
        }
    }

    /// <summary>
    /// What the other choices on a page (a level-up, the Arma Dio / Candybox grid) mean for each of them (see
    /// <see cref="PickRating.OnPage"/>). Built with <see cref="Start"/> and <see cref="Add"/>, one choice at a time (the
    /// mod does it every frame, without a list).
    /// </summary>
    public struct PickPage
    {
        /// <summary>No choice is rated above D (red ones don't count).</summary>
        public bool NothingBetter;
        /// <summary>A D on the page is a new weapon that can still evolve.</summary>
        public bool EvolvingWeapon;
        /// <summary>A D on the page is a new passive whose weapons you hold.</summary>
        public bool PairsHeld;
        /// <summary>A D on the page is a new passive whose weapons are lying on the stage.</summary>
        public bool PairsOnStage;
        /// <summary>A passive slot is free (or the limits aren't known).</summary>
        public bool PassiveSlotFree;

        public static PickPage Start(bool passiveSlotFree) => new PickPage { NothingBetter = true, PassiveSlotFree = passiveSlotFree };

        public void Add(PickRating rating)
        {
            if (rating == null) return;
            if (rating.Tier < PickTier.D) { NothingBetter = false; return; }
            if (rating.Tier != PickTier.D) return; // red ones don't count
            if (rating.Evolves) EvolvingWeapon = true;
            if (rating.Pairs == Pairing.Held) PairsHeld = true;
            else if (rating.Pairs == Pairing.OnStage) PairsOnStage = true;
        }

        public static PickPage Of(IEnumerable<PickRating> page, bool passiveSlotFree)
        {
            var result = Start(passiveSlotFree);
            if (page != null)
                foreach (var r in page) result.Add(r);
            return result;
        }
    }
}
