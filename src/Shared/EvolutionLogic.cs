using System;
using System.Collections.Generic;
using System.Linq;

// Pure evolution logic shared by the mod (overlay, level-up cards) and the app (Live, Grimoire).
// No game or UI types in here.
namespace EvolutionHelper.Shared
{
    public enum PartState { Done, NeedsLevels, Missing }

    /// <summary>One ingredient of a recipe, judged against what you hold.</summary>
    public sealed class Part
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool NeedsMax { get; set; }
        public PartState State { get; set; }
        public int Level { get; set; }      // 0 when not held
        public int MaxLevel { get; set; }
        /// <summary>False when you can't get it (locked, sealed, banished, or not offered this run).</summary>
        public bool Obtainable { get; set; } = true;
    }

    /// <summary>
    /// Which items can still be had. In a run: what you hold plus what the game can still offer (its level-up store).
    /// Outside a run: what you've unlocked. Evolved items count when one of their recipes can be completed.
    /// Without any information everything counts as obtainable.
    /// </summary>
    public sealed class Availability
    {
        private readonly CatalogIndex _idx;
        private readonly HashSet<string> _direct;
        private readonly Dictionary<string, bool> _memo = new Dictionary<string, bool>();

        public static readonly Availability Everything = new Availability(null, null);
        public bool Known => _direct != null;

        /// <summary>The run's free slots, for evolutions whose missing pieces no longer fit (see <see cref="WithRoom"/>);
        /// null outside a run.</summary>
        public SlotRoom Room { get; private set; }

        private Availability(CatalogIndex idx, HashSet<string> direct, SlotRoom room = null)
        {
            _idx = idx;
            _direct = direct;
            Room = room;
        }

        /// <summary>
        /// The same, knowing the run's free slots: an evolution counts for an item only if what it still misses fits in
        /// the slots left once that item has taken its own (see <see cref="EvolutionLogic.HintsFor"/>).
        /// </summary>
        public Availability WithRoom(CatalogIndex idx, IDictionary<string, HeldItem> held, ICollection<string> onStage, SlotLimits limits)
        {
            if (idx == null || limits == null || !limits.Known) return this;
            var room = new SlotRoom
            {
                FreeWeapons = SlotLogic.Free(idx, held, limits, false),
                FreePassives = SlotLogic.Free(idx, held, limits, true),
                OnStage = new HashSet<string>(onStage ?? new string[0]),
            };
            return new Availability(idx, _direct, room);
        }

        public static Availability ForRun(CatalogIndex idx, IEnumerable<string> held, IEnumerable<string> pool, IEnumerable<string> unlocked)
        {
            if (pool == null) return FromUnlocks(idx, unlocked);
            var direct = new HashSet<string>(pool);
            if (held != null) direct.UnionWith(held);
            AddPassivesIfMissing(idx, direct, unlocked);
            return new Availability(idx, direct);
        }

        public static Availability FromUnlocks(CatalogIndex idx, IEnumerable<string> unlocked)
        {
            if (unlocked == null) return Everything;
            var direct = new HashSet<string>(unlocked);
            AddPassivesIfMissing(idx, direct, null);
            return new Availability(idx, direct);
        }

        /// <summary>If a list holds no passives at all, it doesn't track them: treat them as available instead of locked.</summary>
        private static void AddPassivesIfMissing(CatalogIndex idx, HashSet<string> direct, IEnumerable<string> unlocked)
        {
            if (direct.Any(idx.IsPassive)) return;
            var source = unlocked != null && unlocked.Any(idx.IsPassive) ? unlocked : idx.Catalog.Items.Select(i => i.Id);
            direct.UnionWith(source.Where(idx.IsPassive));
        }

        /// <summary>The same, minus <paramref name="ids"/>: items that can't come anymore (no slot left for them, say).</summary>
        public Availability Without(CatalogIndex idx, ICollection<string> ids)
        {
            if (idx == null || ids == null || ids.Count == 0) return this;
            var direct = new HashSet<string>(_direct ?? idx.Catalog.Items.Select(i => i.Id));
            direct.ExceptWith(ids);
            return new Availability(idx, direct, Room);
        }

        /// <summary>
        /// In a run: the same without the items that only come lying on some stages (<see cref="FloorOnly"/>: the
        /// Metaglios and the rings), unless held. Add back the ones lying on this stage, or on a pick screen, with
        /// <see cref="With"/>.
        /// </summary>
        public Availability WithoutFloorOnly(CatalogIndex idx, IEnumerable<string> held)
        {
            if (idx == null) return this;
            var floorOnly = new HashSet<string>();
            foreach (var item in idx.Catalog.Items)
                if (FloorOnly.Is(item)) floorOnly.Add(item.Id);
            if (held != null) floorOnly.ExceptWith(held);
            return Without(idx, floorOnly);
        }

        /// <summary>The same, plus <paramref name="ids"/>: items you can get another way (lying on the stage, say).</summary>
        public Availability With(CatalogIndex idx, ICollection<string> ids)
        {
            if (idx == null || ids == null || ids.Count == 0 || _direct == null) return this;
            var direct = new HashSet<string>(_direct);
            direct.UnionWith(ids);
            return new Availability(idx, direct, Room);
        }

        public bool CanGet(string id)
        {
            if (_direct == null || id == null || _direct.Contains(id)) return true;
            if (_memo.TryGetValue(id, out var known)) return known;
            _memo[id] = false; // guards against cycles
            bool ok = _idx.RecipesProducing(id).Any(r => r.Ingredients.All(CanGet));
            _memo[id] = ok;
            return ok;
        }
    }

    /// <summary>
    /// Items you can only get by finding them lying on a stage that has them: never on level-ups (the game's
    /// isSpecialOnly) and sold by no merchant. The game's flag alone isn't enough: it's also on items that drop or are
    /// sold (Operation Guns' Weapon Power-Up drops, and its merchant sells it), so this takes the items known to be
    /// floor-only, and only while the game still flags them.
    /// </summary>
    public static class FloorOnly
    {
        private static readonly HashSet<string> Known = new HashSet<string> { "LEFT", "RIGHT", "SILVER", "GOLD" };

        public static bool Is(ItemInfo item) => item != null && item.Id != null && item.SpecialOnly && Known.Contains(item.Id);
    }

    /// <summary>Free weapon and passive slots in a run (-1: not known), and what's lying on the stage (needs no slot).</summary>
    public sealed class SlotRoom
    {
        public int FreeWeapons { get; set; } = -1;
        public int FreePassives { get; set; } = -1;
        public HashSet<string> OnStage { get; set; } = new HashSet<string>();
    }

    /// <summary>A recipe judged against what you hold.</summary>
    public sealed class RecipeView
    {
        public RecipeInfo Recipe { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }    // "Evolution" or "Union"
        public string Group { get; set; }
        public List<Part> Parts { get; set; } = new List<Part>();
        /// <summary>You already hold the result, or something it evolves further into.</summary>
        public bool Completed { get; set; }
        /// <summary>Some ingredient can't be obtained (locked, sealed, banished, not offered this run).</summary>
        public bool Locked => Parts.Any(p => !p.Obtainable);

        public int Owned => Parts.Count(p => p.State != PartState.Missing);
        public int Missing => Parts.Count(p => p.State == PartState.Missing);
        public int Leveling => Parts.Count(p => p.State == PartState.NeedsLevels);
        public bool Ready => !Completed && Missing == 0 && Leveling == 0;
    }

    /// <summary>What taking one level-up option does for one recipe.</summary>
    public sealed class OptionHint
    {
        public RecipeView View { get; set; }
        /// <summary>The offered item, as an ingredient of this recipe.</summary>
        public Part Offered { get; set; }
        /// <summary>Taking the option means you hold every ingredient.</summary>
        public bool Completes { get; set; }
        /// <summary>The other ingredients and their state.</summary>
        public List<Part> Others { get; set; } = new List<Part>();
        /// <summary>When it completes: ingredients that will still need levels afterwards (MaxLevel = the level to reach).</summary>
        public List<Part> StillLeveling { get; set; } = new List<Part>();
        /// <summary>Completes, and nothing needs more levels: the next chest evolves it.</summary>
        public bool Ready => Completes && StillLeveling.Count == 0;
        public int Score { get; set; }
    }

    public sealed class CatalogIndex
    {
        private static readonly IReadOnlyList<RecipeInfo> NoRecipes = new RecipeInfo[0];
        private readonly Dictionary<string, ItemInfo> _items = new Dictionary<string, ItemInfo>();
        private readonly Dictionary<string, List<RecipeInfo>> _byIngredient = new Dictionary<string, List<RecipeInfo>>();
        private readonly Dictionary<string, List<RecipeInfo>> _byResult = new Dictionary<string, List<RecipeInfo>>();

        public Catalog Catalog { get; }
        public IReadOnlyList<RecipeInfo> Recipes => Catalog.Recipes;
        public bool IsEmpty => Catalog.Recipes.Count == 0;

        public CatalogIndex(Catalog catalog)
        {
            Catalog = catalog ?? new Catalog();
            if (Catalog.Items == null) Catalog.Items = new List<ItemInfo>();
            if (Catalog.Recipes == null) Catalog.Recipes = new List<RecipeInfo>();

            foreach (var item in Catalog.Items)
                if (item != null && item.Id != null) _items[item.Id] = item;

            Catalog.Recipes.RemoveAll(r => r == null || r.Result == null);
            foreach (var r in Catalog.Recipes)
            {
                if (r.Ingredients == null) r.Ingredients = new List<string>();
                if (r.NeedMax == null) r.NeedMax = new List<string>();
                MaxEveryWeapon(r);
                Add(_byResult, r.Result, r);
                foreach (var ing in r.Ingredients.Distinct()) Add(_byIngredient, ing, r);
            }
        }

        /// <summary>
        /// The game wants every base weapon of an evolution at max level (Vandalier: Peachone and Ebony Wings;
        /// Phieraggi: Phiera Der Tuphello and Eight The Sparrow). Its data leaves some out: where it names only one of
        /// the weapons, and where it names passives that need max too (Muramasa: Stone Mask, and Night Sword as well;
        /// Crimson Shroud: the Metaglios, and Laurel as well). Add the rest. Catalogs from older mods need this.
        /// </summary>
        private void MaxEveryWeapon(RecipeInfo r)
        {
            foreach (var id in r.Ingredients)
            {
                var item = Item(id);
                if (item != null && !item.Passive && !item.Evolved && !r.NeedMax.Contains(id)) r.NeedMax.Add(id);
            }
        }

        private static void Add(Dictionary<string, List<RecipeInfo>> d, string key, RecipeInfo r)
        {
            if (key == null) return;
            if (!d.TryGetValue(key, out var list)) d[key] = list = new List<RecipeInfo>();
            list.Add(r);
        }

        public ItemInfo Item(string id) => id != null && _items.TryGetValue(id, out var i) ? i : null;

        public string NameOf(string id)
        {
            var i = Item(id);
            return i != null && !string.IsNullOrWhiteSpace(i.Name) ? i.Name : Prettify(id);
        }

        public bool IsPassive(string id) => Item(id)?.Passive ?? false;
        public bool IsResult(string id) => id != null && _byResult.ContainsKey(id);
        public IReadOnlyList<RecipeInfo> RecipesUsing(string id) => id != null && _byIngredient.TryGetValue(id, out var l) ? l : NoRecipes;
        public IReadOnlyList<RecipeInfo> RecipesProducing(string id) => id != null && _byResult.TryGetValue(id, out var l) ? l : NoRecipes;
        public string KindOf(RecipeInfo r) => r.Ingredients.Count(i => !IsPassive(i)) >= 2 ? "Union" : "Evolution";
        public string GroupOf(RecipeInfo r) => Item(r.Result)?.Group ?? "BASE";

        public static string Prettify(string id)
        {
            if (string.IsNullOrEmpty(id)) return "?";
            var words = id.ToLowerInvariant().Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", words.Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1)));
        }
    }

    public static class EvolutionLogic
    {
        private static readonly Dictionary<string, HeldItem> NoneHeld = new Dictionary<string, HeldItem>();

        public static Dictionary<string, HeldItem> HeldMap(IEnumerable<HeldItem> held)
        {
            var map = new Dictionary<string, HeldItem>();
            if (held != null)
                foreach (var h in held)
                    if (h != null && h.Id != null) map[h.Id] = h;
            return map;
        }

        /// <summary>
        /// Results you already have: anything held that is an evolution, plus every evolution it was built
        /// from (holding SILVERWIND3 means Festive Winds is done too, even though you no longer hold it).
        /// </summary>
        public static HashSet<string> CompletedResults(CatalogIndex idx, IDictionary<string, HeldItem> held)
        {
            var done = new HashSet<string>();
            if (held == null) return done;
            var queue = new Queue<string>(held.Keys.Where(idx.IsResult));
            while (queue.Count > 0)
            {
                var id = queue.Dequeue();
                if (!done.Add(id)) continue;
                foreach (var r in idx.RecipesProducing(id))
                    foreach (var ing in r.Ingredients)
                        if (idx.IsResult(ing) && !done.Contains(ing)) queue.Enqueue(ing);
            }
            return done;
        }

        public static RecipeView Evaluate(CatalogIndex idx, RecipeInfo r, IDictionary<string, HeldItem> held,
            HashSet<string> completed = null, Availability availability = null)
        {
            held = held ?? NoneHeld;
            availability = availability ?? Availability.Everything;
            var view = new RecipeView
            {
                Recipe = r,
                Name = idx.NameOf(r.Result),
                Kind = idx.KindOf(r),
                Group = idx.GroupOf(r),
                Completed = completed != null ? completed.Contains(r.Result) : held.ContainsKey(r.Result),
            };
            foreach (var id in r.Ingredients)
            {
                bool needsMax = r.NeedMax.Contains(id);
                bool have = held.TryGetValue(id, out var h);
                int itemMax = idx.Item(id)?.MaxLevel ?? 0;
                view.Parts.Add(new Part
                {
                    Id = id,
                    Name = idx.NameOf(id),
                    NeedsMax = needsMax,
                    State = !have ? PartState.Missing : (needsMax && !h.IsMax ? PartState.NeedsLevels : PartState.Done),
                    Level = have ? h.Level : 0,
                    MaxLevel = have && h.MaxLevel > 0 ? h.MaxLevel : itemMax,
                    Obtainable = have || availability.CanGet(id),
                });
            }
            return view;
        }

        /// <summary>Every recipe judged against what you hold (Grimoire).</summary>
        public static List<RecipeView> EvaluateAll(CatalogIndex idx, IDictionary<string, HeldItem> held, Availability availability = null)
        {
            var completed = CompletedResults(idx, held);
            return idx.Recipes.Select(r => Evaluate(idx, r, held, completed, availability)).ToList();
        }

        /// <summary>
        /// Evolutions you can work toward: you hold at least one ingredient, or one is lying on the stage
        /// (<paramref name="onStage"/>, free to pick up), you haven't made it yet, and you can still get the rest. Those
        /// with an ingredient you hold first, then those with only stage items; each closest first.
        /// </summary>
        public static List<RecipeView> InReach(CatalogIndex idx, IDictionary<string, HeldItem> held, Availability availability = null,
                                               ICollection<string> onStage = null)
        {
            availability = (availability ?? Availability.Everything).With(idx, onStage);
            return EvaluateAll(idx, held, availability)
                .Where(v => !v.Completed && !v.Locked && (v.Owned > 0 || v.Parts.Any(p => onStage != null && onStage.Contains(p.Id))))
                .OrderBy(v => v.Owned > 0 ? 0 : 1)
                .ThenBy(v => v.Missing)
                .ThenBy(v => v.Leveling)
                .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// What taking <paramref name="offered"/> does for each recipe it moves forward. Best first.
        /// A new item adds an ingredient. Another level of an item you already hold only counts when the recipe
        /// needs that item at max level and it isn't there yet; otherwise the pick changes nothing for that recipe.
        /// </summary>
        public static List<OptionHint> HintsFor(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held, Availability availability = null)
        {
            held = held ?? NoneHeld;
            var completed = CompletedResults(idx, held);
            bool alreadyHeld = held.TryGetValue(offered, out var current);
            var hints = new List<OptionHint>();
            foreach (var r in idx.RecipesUsing(offered))
            {
                if (completed.Contains(r.Result)) continue;
                bool needsMax = r.NeedMax.Contains(offered);
                if (alreadyHeld && !(needsMax && !current.IsMax)) continue; // this pick doesn't advance it

                var view = Evaluate(idx, r, held, completed, availability);
                var self = view.Parts.First(p => p.Id == offered);
                var others = view.Parts.Where(p => p.Id != offered).ToList();
                if (others.Any(p => !p.Obtainable)) continue; // the other half can't show up this run
                if (!Fits(idx, offered, alreadyHeld, others, held, availability)) continue; // no slot left for the rest
                int othersOwned = others.Count(p => p.State != PartState.Missing);
                bool completes = othersOwned == others.Count;

                var still = new List<Part>();
                if (completes)
                {
                    if (self.NeedsMax && !MaxAfterTaking(idx, offered, held)) still.Add(self);
                    still.AddRange(others.Where(p => p.State == PartState.NeedsLevels));
                }

                hints.Add(new OptionHint
                {
                    View = view,
                    Offered = self,
                    Completes = completes,
                    Others = others,
                    StillLeveling = still,
                    Score = othersOwned * 10 - others.Count + (completes ? 100 : 0) - still.Count,
                });
            }
            // Ties go to the base game first, then DLCs in release order (a fresh Clover should mention Heaven Sword
            // before a Castlevania whip).
            return hints.OrderByDescending(h => h.Score)
                .ThenBy(h => GroupRank(h.View.Group))
                .ThenBy(h => h.View.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Whether what an evolution still misses (not held, not lying on the stage) fits in the free slots once
        /// <paramref name="offered"/>, if new, has taken one of its kind (picked up on the stage too: it needs no free
        /// slot to take, but then fills one). True when the slots aren't known.
        /// </summary>
        private static bool Fits(CatalogIndex idx, string offered, bool alreadyHeld, List<Part> others, IDictionary<string, HeldItem> held,
                                 Availability availability)
        {
            var room = availability?.Room;
            if (room == null) return true;
            int freeWeapons = room.FreeWeapons, freePassives = room.FreePassives;
            if (!alreadyHeld)
            {
                if (idx.IsPassive(offered)) { if (freePassives > 0) freePassives--; }
                else if (freeWeapons > 0) freeWeapons--;
            }
            var needed = new HashSet<string>();
            foreach (var part in others)
            {
                if (part.State != PartState.Missing || room.OnStage.Contains(part.Id)) continue;
                if (!idx.IsResult(part.Id)) { needed.Add(part.Id); continue; }
                // A missing evolution (Bloody Tear in Fuwalafuwaloo): what it takes to make it.
                var sub = SlotLogic.Needs(idx, part.Id, held, room.OnStage, availability);
                if (sub == null) return false;
                foreach (var id in sub) if (id != offered) needed.Add(id);
            }
            int weapons = 0, passives = 0;
            foreach (var id in needed)
                if (idx.IsPassive(id)) passives++;
                else weapons++;
            return (freeWeapons < 0 || weapons <= freeWeapons) && (freePassives < 0 || passives <= freePassives);
        }

        private static readonly string[] GroupOrder =
            { "BASE", "EXTRA", "MOONSPELL", "FOSCARI", "CHALCEDONY", "FIRST_BLOOD", "THOSE_PEOPLE", "EMERALDS", "LEMON", "BLOODMOON" };

        private static int GroupRank(string group)
        {
            int i = Array.IndexOf(GroupOrder, group);
            return i < 0 ? GroupOrder.Length : i;
        }

        /// <summary>Whether taking one level of the item leaves it at max level.</summary>
        private static bool MaxAfterTaking(CatalogIndex idx, string id, IDictionary<string, HeldItem> held)
        {
            if (held.TryGetValue(id, out var h))
                return h.IsMax || (h.MaxLevel > 0 && h.Level + 1 >= h.MaxLevel);
            int max = idx.Item(id)?.MaxLevel ?? 0;
            return max > 0 && max <= 1;
        }
    }
}
