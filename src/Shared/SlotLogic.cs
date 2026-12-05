using System.Collections.Generic;

// Weapon and passive slots. A new weapon or passive taken at a level-up (or from the Arma Dio / Candybox grid) uses one
// of a limited number of slots (6 of each, usually). Once they're full nothing new of that kind can come, so a priority
// pick that still needs one can't be made anymore. Items picked up on the stage don't need a slot.
// Shared by the mod (the warning on level-up cards and the grid) and the app (the Live tab). Plain loops: the mod's
// build fails with CS0656 on some lambdas.
namespace EvolutionHelper.Shared
{
    /// <summary>How many weapons and passives the character can carry (0 = not known).</summary>
    public sealed class SlotLimits
    {
        public int Weapons { get; set; }
        public int Passives { get; set; }
        public int Of(bool passive) => passive ? Passives : Weapons;
        public bool Known => Weapons > 0 || Passives > 0;
    }

    /// <summary>Taking a choice would leave too few slots for what the priority picks still need.</summary>
    public sealed class SlotWarning
    {
        public bool Passive { get; set; }
        /// <summary>Free slots of that kind before taking it.</summary>
        public int Free { get; set; }
        /// <summary>The items the priority picks still need (ids), in the order of the picks.</summary>
        public List<string> Items { get; set; } = new List<string>();
        /// <summary>For each needed item, the priority pick it's for.</summary>
        public Dictionary<string, string> For { get; set; } = new Dictionary<string, string>();
    }

    public static class SlotLogic
    {
        /// <summary>Free slots of a kind, or -1 if the limit isn't known.</summary>
        public static int Free(CatalogIndex idx, IDictionary<string, HeldItem> held, SlotLimits limits, bool passive)
        {
            int max = limits == null ? 0 : limits.Of(passive);
            if (idx == null || max <= 0) return -1;
            int used = 0;
            if (held != null)
                foreach (var id in held.Keys)
                    if (idx.IsPassive(id) == passive) used++;
            return used >= max ? 0 : max - used;
        }

        /// <summary>
        /// What can't come anymore because every slot of its kind is taken: weapons (or passives) you don't hold, except
        /// those lying on the stage. Empty when nothing is full or the limits aren't known.
        /// </summary>
        public static HashSet<string> Shut(CatalogIndex idx, IDictionary<string, HeldItem> held, ICollection<string> onStage, SlotLimits limits)
        {
            var shut = new HashSet<string>();
            if (idx == null || limits == null || !limits.Known) return shut;
            bool weaponsFull = Free(idx, held, limits, false) == 0, passivesFull = Free(idx, held, limits, true) == 0;
            if (!weaponsFull && !passivesFull) return shut;
            foreach (var item in idx.Catalog.Items)
            {
                var id = item.Id;
                if (id == null || idx.IsResult(id)) continue;
                if ((held != null && held.ContainsKey(id)) || (onStage != null && onStage.Contains(id))) continue;
                if (idx.IsPassive(id) ? passivesFull : weaponsFull) shut.Add(id);
            }
            return shut;
        }

        /// <summary>
        /// The weapons and passives <paramref name="root"/> still needs that would each take a slot: not held, not lying
        /// on the stage. An evolution counts the ingredients of the recipe that needs the fewest (and of the evolutions
        /// it's made from). Empty: nothing more is needed. Null: it can't be made this run anyway.
        /// </summary>
        public static List<string> Needs(CatalogIndex idx, string root, IDictionary<string, HeldItem> held,
                                         ICollection<string> onStage, Availability availability = null)
        {
            if (idx == null || root == null) return null;
            held = held ?? new Dictionary<string, HeldItem>();
            return NeedsOf(idx, root, held, EvolutionLogic.CompletedResults(idx, held), onStage, availability, new HashSet<string>());
        }

        private static List<string> NeedsOf(CatalogIndex idx, string id, IDictionary<string, HeldItem> held, HashSet<string> completed,
                                            ICollection<string> onStage, Availability availability, HashSet<string> visiting)
        {
            if (held.ContainsKey(id) || completed.Contains(id)) return new List<string>();
            if (!idx.IsResult(id))
            {
                if (onStage != null && onStage.Contains(id)) return new List<string>();
                if (availability != null && !availability.CanGet(id)) return null;
                return new List<string> { id };
            }
            if (!visiting.Add(id)) return null; // a recipe loop
            List<string> best = null;
            foreach (var recipe in idx.RecipesProducing(id))
            {
                var need = new List<string>();
                bool possible = true;
                foreach (var ingredient in recipe.Ingredients)
                {
                    var sub = NeedsOf(idx, ingredient, held, completed, onStage, availability, visiting);
                    if (sub == null) { possible = false; break; }
                    foreach (var s in sub)
                        if (!need.Contains(s)) need.Add(s);
                }
                if (possible && (best == null || need.Count < best.Count)) best = need;
            }
            visiting.Remove(id);
            return best;
        }

        /// <summary>
        /// Priority picks that can't be made anymore: they need more weapon or passive slots than are left, or a piece
        /// that can't show up this run (with <paramref name="availability"/>: locked, banished, or only found lying on
        /// some stages and not on this one, like the Metaglios for Crimson Shroud). Pick id → why ("no weapon slot
        /// left for Pentagram"). The slot check needs the limits; the other doesn't.
        /// </summary>
        public static Dictionary<string, string> OutOfReach(CatalogIndex idx, ICollection<string> priorities, IDictionary<string, HeldItem> held,
                                                            ICollection<string> onStage, SlotLimits limits, Availability availability = null)
        {
            var result = new Dictionary<string, string>();
            if (idx == null || priorities == null) return result;
            bool slotsKnown = limits != null && limits.Known;
            foreach (var root in priorities)
            {
                var needs = Needs(idx, root, held, onStage);
                if (needs == null || needs.Count == 0) continue;
                if (slotsKnown)
                    foreach (var passive in new[] { false, true })
                    {
                        int free = Free(idx, held, limits, passive);
                        if (free < 0) continue;
                        var kind = OfKind(idx, needs, passive);
                        if (kind.Count <= free) continue;
                        var names = Names(idx, kind, " and ");
                        result[root] = free == 0
                            ? $"no {Kind(passive)} slot left for {names}"
                            : $"needs {kind.Count} {Kind(passive)} slots ({names}), only {free} left";
                        break;
                    }
                if (result.ContainsKey(root) || availability == null || Needs(idx, root, held, onStage, availability) != null) continue;
                result[root] = CantShowUp(idx, root, held, onStage, availability);
            }
            return result;
        }

        /// <summary>"Metaglio Left and Metaglio Right aren't on this stage (level-ups never offer them)", or "Spellbinder
        /// can't show up this run": what keeps <paramref name="root"/> from being made.</summary>
        private static string CantShowUp(CatalogIndex idx, string root, IDictionary<string, HeldItem> held, ICollection<string> onStage,
                                         Availability availability)
        {
            var missing = new List<string>();
            Unobtainable(idx, root, held ?? new Dictionary<string, HeldItem>(), EvolutionLogic.CompletedResults(idx, held), onStage, availability,
                         missing, new HashSet<string>());
            if (missing.Count == 0) return "a piece can't show up this run";
            bool allFloorOnly = true;
            foreach (var id in missing)
                if (!FloorOnly.Is(idx.Item(id))) allFloorOnly = false;
            var names = Names(idx, missing, " and ");
            if (allFloorOnly)
                return names + (missing.Count == 1 ? " isn't on this stage (level-ups never offer it)" : " aren't on this stage (level-ups never offer them)");
            return names + " can't show up this run";
        }

        private static void Unobtainable(CatalogIndex idx, string id, IDictionary<string, HeldItem> held, HashSet<string> completed,
                                         ICollection<string> onStage, Availability availability, List<string> missing, HashSet<string> visiting)
        {
            if (held.ContainsKey(id) || completed.Contains(id) || (onStage != null && onStage.Contains(id))) return;
            if (!idx.IsResult(id))
            {
                if (!availability.CanGet(id) && !missing.Contains(id)) missing.Add(id);
                return;
            }
            if (!visiting.Add(id)) return;
            foreach (var recipe in idx.RecipesProducing(id))
                foreach (var ingredient in recipe.Ingredients)
                    Unobtainable(idx, ingredient, held, completed, onStage, availability, missing, visiting);
        }

        /// <summary>The priority picks without those that are out of reach (see <see cref="OutOfReach"/>), keeping the
        /// whole list for Arma Dio (<see cref="ReachablePicks.All"/>).</summary>
        public static ReachablePicks Reachable(CatalogIndex idx, ICollection<string> priorities, IDictionary<string, HeldItem> held,
                                               ICollection<string> onStage, SlotLimits limits, Availability availability = null)
        {
            var reachable = new List<string>();
            if (priorities == null) return new ReachablePicks(reachable, reachable);
            var gone = OutOfReach(idx, priorities, held, onStage, limits, availability);
            foreach (var p in priorities)
                if (!gone.ContainsKey(p)) reachable.Add(p);
            return new ReachablePicks(reachable, priorities);
        }

        /// <summary>
        /// Whether taking <paramref name="offered"/> as a new item would leave too few slots of its kind for what's still
        /// needed. First the priority picks: anything that isn't for one of them is warned about when they need every
        /// free slot. Then your build: when the priority picks and what the weapons and passives you hold, or that lie on
        /// the stage, need to evolve take every free slot, anything that doesn't evolve something you have (or something
        /// lying on the stage) is warned about. Null if not: it's held already, it's wanted itself, there's room to spare, or the limits aren't
        /// known. Picks that are out of reach already don't count (nothing would change for them).
        /// </summary>
        public static SlotWarning Warning(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held, ICollection<string> onStage,
                                          ICollection<string> priorities, SlotLimits limits, Availability availability = null)
        {
            if (idx == null || offered == null) return null;
            if (held != null && held.ContainsKey(offered)) return null;
            if (idx.IsResult(offered)) return null;
            if (offered == PriorityLogic.ArmaDio) return null; // it never takes a slot: you get a passive from it instead
            if (PriorityLogic.Reason(idx, priorities, offered, held) != null) return null; // wanted itself
            if (UnionSecondHalf(idx, offered, held, onStage, availability, limits) != null) return null; // the union gives the slot back
            bool passive = idx.IsPassive(offered);
            // The priority picks come first: even something that evolves what you hold mustn't take their slot.
            var forPicks = Squeeze(idx, held, onStage, priorities, limits, availability, passive, build: false);
            if (forPicks != null) return forPicks;
            if (Evolves(idx, offered, held, onStage, availability)) return null;
            return Squeeze(idx, held, onStage, priorities, limits, availability, passive, build: true);
        }

        /// <summary>
        /// Whether what's still needed takes every free slot of a kind, so that anything else new of that kind would leave
        /// something out. Needed: what the priority picks still need, and with <paramref name="build"/> also what the
        /// weapons and passives you hold, and those lying on the stage (free to pick up), need to evolve (for each, the
        /// evolution that needs the fewest new items). Null
        /// if there's room to spare (or no free slot, or the limits aren't known).
        /// </summary>
        public static SlotWarning Squeeze(CatalogIndex idx, IDictionary<string, HeldItem> held, ICollection<string> onStage,
                                          ICollection<string> priorities, SlotLimits limits, Availability availability, bool passive,
                                          bool build = false)
        {
            if (idx == null) return null;
            int free = Free(idx, held, limits, passive);
            if (free <= 0) return null;

            var warning = new SlotWarning { Passive = passive, Free = free };
            if (priorities != null)
                foreach (var root in priorities)
                    Add(warning, idx, root, Needs(idx, root, held, onStage, availability), free);
            if (build)
            {
                // Each weapon or passive you hold that can still evolve, then each one lying on the stage (free to pick
                // up, so its evolutions are in reach too): its cheapest evolution.
                var have = held ?? new Dictionary<string, HeldItem>();
                var completed = EvolutionLogic.CompletedResults(idx, have);
                foreach (var id in have.Keys)
                    AddCheapest(warning, idx, id, have, completed, onStage, availability, free);
                if (onStage != null)
                    foreach (var id in onStage)
                        if (!have.ContainsKey(id) && !idx.IsResult(id))
                            AddCheapest(warning, idx, id, have, completed, onStage, availability, free);
            }
            // After taking it, free - 1 slots: enough for everything still needed?
            return warning.Items.Count > 0 && warning.Items.Count >= free ? warning : null;
        }

        /// <summary>
        /// Counts what the cheapest evolution <paramref name="id"/> is in still needs. Of equally cheap ones, the one whose
        /// partner is counted already (Crown with the Pentagram Gorgeous Moon needs), then one with base-game partners
        /// (Clover with Cross, not with a DLC weapon).
        /// </summary>
        private static void AddCheapest(SlotWarning warning, CatalogIndex idx, string id, IDictionary<string, HeldItem> held,
                                        HashSet<string> completed, ICollection<string> onStage, Availability availability, int free)
        {
            string bestResult = null;
            List<string> best = null;
            int bestFresh = 0, bestDlc = 0;
            foreach (var recipe in idx.RecipesUsing(id))
            {
                if (completed.Contains(recipe.Result) || held.ContainsKey(recipe.Result)) continue;
                var needs = Needs(idx, recipe.Result, held, onStage, availability);
                if (needs == null) continue;
                int fresh = 0, dlc = 0;
                foreach (var n in needs)
                {
                    if (idx.IsPassive(n) == warning.Passive && !warning.Items.Contains(n)) fresh++;
                    var item = idx.Item(n);
                    if (item != null && item.Group != null && item.Group != "BASE") dlc++;
                }
                bool better = best == null
                    || needs.Count < best.Count
                    || (needs.Count == best.Count && (fresh < bestFresh || (fresh == bestFresh && dlc < bestDlc)));
                if (!better) continue;
                best = needs; bestResult = recipe.Result; bestFresh = fresh; bestDlc = dlc;
            }
            if (best != null) Add(warning, idx, bestResult, best, free);
        }

        /// <summary>Counts what <paramref name="root"/> needs of the warning's kind (unless that's more than is free:
        /// then it's out of reach anyway).</summary>
        private static void Add(SlotWarning warning, CatalogIndex idx, string root, List<string> needs, int free)
        {
            if (needs == null) return;
            var kind = OfKind(idx, needs, warning.Passive);
            if (kind.Count == 0 || kind.Count > free) return;
            foreach (var item in kind)
            {
                if (warning.Items.Contains(item)) continue;
                warning.Items.Add(item);
                warning.For[item] = root;
            }
        }

        /// <summary>
        /// <paramref name="offered"/> is the second half of a union: a new weapon whose union partner (every other weapon
        /// in it) you hold, like Phiera Der Tuphello with Eight The Sparrow (Phieraggi). Returns the union's id, else null.
        /// The union's passives don't need to be held, but must be able to show up this run: held, lying on the stage, or
        /// else in the run's pool (not locked or banished) with a passive slot free for them. The union makes its
        /// weapons one, so the slot it takes comes back.
        /// </summary>
        public static string UnionSecondHalf(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held,
                                             ICollection<string> onStage, Availability availability, SlotLimits limits)
        {
            if (idx == null || offered == null || idx.IsPassive(offered) || held == null || held.ContainsKey(offered)) return null;
            HashSet<string> completed = null;
            foreach (var recipe in idx.RecipesUsing(offered))
            {
                if (idx.KindOf(recipe) != "Union" || held.ContainsKey(recipe.Result)) continue;
                if (completed == null) completed = EvolutionLogic.CompletedResults(idx, held);
                if (completed.Contains(recipe.Result)) continue;
                bool ok = true;
                int passivesNeeded = 0;
                foreach (var part in recipe.Ingredients)
                {
                    if (part == offered || held.ContainsKey(part)) continue;
                    if (!idx.IsPassive(part)) { ok = false; break; } // the other half isn't held
                    if (onStage != null && onStage.Contains(part)) continue; // picked up there, it needs no slot
                    if (availability != null && !availability.CanGet(part)) { ok = false; break; } // locked or banished
                    passivesNeeded++;
                }
                // A slot for each passive still to come (-1: the limits aren't known, so as far as we know there is).
                int freePassives = Free(idx, held, limits, true);
                if (ok && passivesNeeded > 0 && freePassives >= 0 && passivesNeeded > freePassives) ok = false;
                if (ok) return recipe.Result;
            }
            return null;
        }

        /// <summary>Taking <paramref name="offered"/> moves an evolution forward together with something you hold, or
        /// something lying on the stage (free to pick up).</summary>
        public static bool Evolves(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held, ICollection<string> onStage,
                                   Availability availability = null)
        {
            if (idx == null || offered == null) return false;
            foreach (var hint in EvolutionLogic.HintsFor(idx, offered, held, availability))
                foreach (var part in hint.Others)
                    if (part.State != PartState.Missing || (onStage != null && onStage.Contains(part.Id))) return true;
            return false;
        }

        /// <summary>"LAST WEAPON SLOT" or "2 WEAPON SLOTS LEFT".</summary>
        public static string Headline(SlotWarning w) =>
            w.Free == 1 ? $"LAST {Kind(w.Passive).ToUpperInvariant()} SLOT" : $"{w.Free} {Kind(w.Passive).ToUpperInvariant()} SLOTS LEFT";

        /// <summary>"keep it for Pentagram (Gorgeous Moon)", "keep it for Empty Tome or Pummarola", "keep them for
        /// Hollow Heart, Empty Tome, Pummarola +3 more".</summary>
        public static string Detail(CatalogIndex idx, SlotWarning w)
        {
            if (w.Items.Count == 1)
            {
                var item = w.Items[0];
                var root = w.For.TryGetValue(item, out var r) ? r : item;
                return "keep it for " + idx.NameOf(item) + (root != item ? $" ({idx.NameOf(root)})" : "");
            }
            return (w.Free == 1 ? "keep it for " : "keep them for ") + Names(idx, w.Items, w.Free == 1 ? " or " : " and ");
        }

        /// <summary>"Last weapon slot: keep it for Pentagram (Gorgeous Moon)".</summary>
        public static string Sentence(CatalogIndex idx, SlotWarning w)
        {
            var head = Headline(w);
            return head.Substring(0, 1) + head.Substring(1).ToLowerInvariant() + ": " + Detail(idx, w);
        }

        private static string Kind(bool passive) => passive ? "passive" : "weapon";

        private static List<string> OfKind(CatalogIndex idx, List<string> ids, bool passive)
        {
            var list = new List<string>();
            foreach (var id in ids)
                if (idx.IsPassive(id) == passive) list.Add(id);
            return list;
        }

        /// <summary>"A and B", "A, B or C"; past three, "A, B, C +2 more" (keeps the warning short).</summary>
        private static string Names(CatalogIndex idx, List<string> ids, string last)
        {
            const int Shown = 3;
            var names = new List<string>();
            foreach (var id in ids) names.Add(idx.NameOf(id));
            if (names.Count <= 1) return names.Count == 1 ? names[0] : "";
            if (names.Count > Shown) return string.Join(", ", names.GetRange(0, Shown)) + $" +{names.Count - Shown} more";
            return string.Join(", ", names.GetRange(0, names.Count - 1)) + last + names[names.Count - 1];
        }
    }
}
