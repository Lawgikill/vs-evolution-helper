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
    /// once Whip is at level 8; not a new Fire Wand, which still needs 8 levels). D: anything else, other new items
    /// included. On a page where nothing is above D (a level-up or the Arma Dio grid), a new item that would complete an
    /// evolution with what's in your inventory and what's lying on the stage is a C instead, and so is a passive (new or
    /// another level) whose weapon you hold or is lying on the stage. If that still leaves every choice a D, the tie
    /// goes to the weapons: with a passive slot free, those that evolve with a passive (Cross, with Clover); with none,
    /// all of them (see <see cref="OnPage"/>).
    /// F: there's a warning against taking it (lying on the stage, a slot something else still needs). Only evolutions
    /// whose other pieces can still show up this run count: one whose partner is locked moves nothing forward.
    /// </summary>
    public enum PickTier { S, A, B, C, D, F }

    public sealed class PickRating
    {
        public PickTier Tier { get; set; }

        /// <summary>
        /// S: why it's a priority pick (<see cref="PriorityLogic.Reason"/>: "" for the item itself, else the evolution's
        /// name, or for Arma Dio the passives it could give). A, B: the name of the evolution it moves forward (the closest, if several). Otherwise null.
        /// </summary>
        public string For { get; set; }

        /// <summary>A new item (D) that would complete an evolution with pieces in your inventory or lying on the stage
        /// (free to pick up): a C on a page with nothing better.</summary>
        public bool Completable { get; set; }

        /// <summary>A passive (D), new or another level, whose weapon you hold or is lying on the stage (an evolution
        /// that isn't made yet): a C on a page with nothing better too.</summary>
        public bool Pairs { get; set; }

        /// <summary>A new weapon (D), not Arma Dio. Breaks a tie on a page where everything is a D (see <see cref="OnPage"/>).</summary>
        public bool Weapon { get; set; }

        /// <summary>A new weapon (D) with an evolution that needs a passive and can still be made this run.</summary>
        public bool WithPassive { get; set; }

        /// <summary>Lit up by the page rules (a C, on a page with nothing better), before any tie-break.</summary>
        public bool Lit => Tier == PickTier.D && (Completable || Pairs);

        /// <summary>
        /// Rates taking <paramref name="offered"/>. <paramref name="warned"/>: a warning applies (F). Items lying on the
        /// stage count as pieces you have (they're free to pick up); <paramref name="priorities"/> should be the picks
        /// that can still be made.
        /// </summary>
        public static PickRating Rate(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held, ICollection<string> onStage,
                                      ICollection<string> priorities, Availability availability, bool warned)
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
                string completes = null;
                // Arma Dio is listed as a weapon, but it's a way to a passive: it doesn't break a tie.
                bool weapon = !idx.IsPassive(offered) && offered != PriorityLogic.ArmaDio, withPassive = false;
                foreach (var hint in EvolutionLogic.HintsFor(idx, offered, held, availability))
                {
                    if (hint.Ready) return new PickRating { Tier = PickTier.A, For = hint.View.Name };
                    if (completes == null && AllPieces(hint, onStage)) completes = hint.View.Name;
                    if (weapon && !withPassive)
                        foreach (var part in hint.Others)
                            if (idx.IsPassive(part.Id)) withPassive = true;
                }
                return new PickRating
                {
                    Tier = PickTier.D, For = completes, Completable = completes != null, Pairs = PairsWithWeapon(idx, offered, held, onStage),
                    Weapon = weapon, WithPassive = withPassive,
                };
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
            if (idx.IsPassive(offered)) return new PickRating { Tier = PickTier.D, Pairs = PairsWithWeapon(idx, offered, held, onStage) };
            return new PickRating { Tier = PickTier.C };
        }

        /// <summary>
        /// <paramref name="passive"/> is in an evolution you haven't made yet whose weapons you hold or are lying on the
        /// stage (Pummarola with Garlic, for Soul Eater). False for a weapon.
        /// </summary>
        private static bool PairsWithWeapon(CatalogIndex idx, string passive, IDictionary<string, HeldItem> held, ICollection<string> onStage)
        {
            if (!idx.IsPassive(passive)) return false;
            var completed = EvolutionLogic.CompletedResults(idx, held);
            foreach (var recipe in idx.RecipesUsing(passive))
            {
                if (completed.Contains(recipe.Result) || (held != null && held.ContainsKey(recipe.Result))) continue;
                bool anyWeapon = false, allThere = true;
                foreach (var ingredient in recipe.Ingredients)
                {
                    if (ingredient == passive || idx.IsPassive(ingredient)) continue;
                    anyWeapon = true;
                    bool there = (held != null && held.ContainsKey(ingredient)) || (onStage != null && onStage.Contains(ingredient));
                    if (!there) { allThere = false; break; }
                }
                if (anyWeapon && allThere) return true;
            }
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
            other != null && other.Tier == Tier && other.For == For && other.Completable == Completable && other.Pairs == Pairs
            && other.Weapon == Weapon && other.WithPassive == WithPassive;

        /// <summary>
        /// The tier among the other choices on the same page (a level-up, the Arma Dio grid; see <see cref="PickPage"/>).
        /// When none of them is above D (red ones don't count), a <see cref="Completable"/> new item, or a passive that
        /// <see cref="Pairs"/> with a weapon, is a C. When that still leaves every choice a D, the tie goes to the new
        /// weapons: with a passive slot free, those that evolve with a passive (<see cref="WithPassive"/>); with none
        /// free, all of them.
        /// </summary>
        public PickTier OnPage(PickPage page)
        {
            if (!page.NothingBetter || Tier != PickTier.D) return Tier;
            if (Lit) return PickTier.C;
            if (page.StillPlain && Weapon && (WithPassive || !page.PassiveSlotFree)) return PickTier.C;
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
        /// <summary>Nothing better, and the page rules light none of them up either: every choice is still a D.</summary>
        public bool StillPlain;
        /// <summary>A passive slot is free (or the limits aren't known).</summary>
        public bool PassiveSlotFree;

        public static PickPage Start(bool passiveSlotFree) =>
            new PickPage { NothingBetter = true, StillPlain = true, PassiveSlotFree = passiveSlotFree };

        public void Add(PickRating rating)
        {
            if (rating == null) return;
            if (rating.Tier < PickTier.D) NothingBetter = StillPlain = false;
            else if (rating.Lit) StillPlain = false;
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
