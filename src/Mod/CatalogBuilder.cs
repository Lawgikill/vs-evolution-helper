using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using EvolutionHelper.Shared;
using Il2CppI2.Loc;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.Data.Weapons;
using Il2CppVampireSurvivors.Framework;
using MelonLoader;
using MelonLoader.Utils;

namespace EvolutionHelper
{
    /// <summary>
    /// Turns the game's weapon data into a <see cref="Catalog"/> of items and evolution recipes.
    /// Everything comes from the live DataManager (base game + installed DLC), so nothing is hand-maintained.
    /// </summary>
    internal static class CatalogBuilder
    {
        private static DataManager _source;
        internal static DataManager Source => _source ?? GM.Core?.DataManager;
        private static bool _dirty;
        private static DateTime _dirtyAt;
        private static bool _dumped;
        private static bool _loggedError;
        private static readonly TimeSpan Debounce = TimeSpan.FromSeconds(1.5);

        /// <summary>The current catalog; null until game data has loaded.</summary>
        public static CatalogIndex Index { get; private set; }

        /// <summary>Bumped every time <see cref="Index"/> is rebuilt.</summary>
        public static int Version { get; private set; }

        private static Dictionary<string, WeaponData> _data = new();

        /// <summary>The game's level-1 data for an item id (e.g. for its icon), or null.</summary>
        public static WeaponData DataFor(string id) => id != null && _data.TryGetValue(id, out var d) ? d : null;

        /// <summary>Called from the DataManager hooks whenever the game (re)builds its data, e.g. after loading a DLC.</summary>
        public static void OnDataChanged(DataManager dm)
        {
            if (dm == null) return;
            _source = dm;
            _dirty = true;
            _dirtyAt = DateTime.UtcNow;
        }

        /// <summary>Rebuild soon with the current data source (e.g. unlocks changed).</summary>
        public static void MarkDirty()
        {
            _dirty = true;
            _dirtyAt = DateTime.UtcNow;
        }

        /// <summary>Main thread, every frame: build once the data has settled.</summary>
        public static void Tick()
        {
            if (_source == null)
            {
                var gm = GM.Core;
                if (gm != null && gm.DataManager != null) OnDataChanged(gm.DataManager);
            }
            if (_dirty && DateTime.UtcNow - _dirtyAt >= Debounce)
            {
                _dirty = false;
                Build();
            }
        }

        /// <summary>Build right now if there is no catalog yet (e.g. a level-up before the debounce expired).</summary>
        public static CatalogIndex EnsureBuilt()
        {
            if (Index == null)
            {
                if (_source == null && GM.Core != null) _source = GM.Core.DataManager;
                _dirty = false;
                Build();
            }
            return Index;
        }

        private static void Build()
        {
            var dm = _source;
            if (dm == null) return;
            try
            {
                var level1 = new Dictionary<WeaponType, WeaponData>();
                var levelCount = new Dictionary<WeaponType, int>();

                void Absorb(Il2CppSystem.Collections.Generic.Dictionary<WeaponType, Il2CppSystem.Collections.Generic.List<WeaponData>> dict)
                {
                    if (dict == null) return;
                    foreach (var kv in dict)
                    {
                        var list = kv.Value;
                        if (list == null || list.Count == 0 || level1.ContainsKey(kv.Key)) continue;
                        var d = list[0];
                        if (d == null) continue;
                        level1[kv.Key] = d;
                        levelCount[kv.Key] = list.Count;
                    }
                }

                Absorb(dm._weaponData);
                var dlc = dm._dlcWeaponData;
                if (dlc != null)
                    foreach (var kv in dlc) Absorb(kv.Value);
                if (level1.Count == 0) return; // data not loaded yet; a later hook will retry

                var catalog = new Catalog { GameVersion = GameVersion() };
                _translatedNames = _translatedDescriptions = 0;
                foreach (var (type, d) in level1)
                {
                    var id = type.ToString();
                    catalog.Items.Add(new ItemInfo
                    {
                        Id = id,
                        Name = DisplayName(d, type, id),
                        Description = Description(d, type),
                        Passive = d.isPowerUp,
                        Evolved = d.isEvolution,
                        MaxLevel = levelCount[type],
                        Group = d.contentGroup.ToString(),
                        Hidden = d.hidden || d.alwaysHidden,
                        SpecialOnly = d.isSpecialOnly,
                    });
                }

                var names = new Dictionary<string, string>();
                foreach (var item in catalog.Items) names[item.Id] = item.Name;
                catalog.Recipes = BuildRecipes(level1)
                    .Where(r => HasLetters(names, r.Result))
                    .OrderBy(r => names[r.Result], StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var data = new Dictionary<string, WeaponData>();
                foreach (var (type, d) in level1) data[type.ToString()] = d;
                _data = data;
                catalog.Unlocked = Unlocks.Unlocked();
                catalog.IconsVersion = IconExporter.Export(catalog);
                Index = new CatalogIndex(catalog);
                Version++;
                MelonLogger.Msg($"Catalog built: {catalog.Items.Count} items ({_translatedNames} names and {_translatedDescriptions} descriptions " +
                                $"in the game's language), {catalog.Recipes.Count} recipes, " +
                                (catalog.Unlocked == null ? "unlocks not read yet." : $"{catalog.Unlocked.Count} unlocked."));
                if (!_dumped) { _dumped = true; Dump(Index); }
            }
            catch (Exception ex)
            {
                if (!_loggedError) { _loggedError = true; MelonLogger.Error("Failed to build catalog: " + ex); }
            }
        }

        private static bool HasLetters(Dictionary<string, string> names, string id)
        {
            if (!names.TryGetValue(id, out var name) || name == null) return false;
            foreach (var c in name) if (char.IsLetter(c)) return true;
            return false;
        }

        private static List<RecipeInfo> BuildRecipes(Dictionary<WeaponType, WeaponData> level1)
        {
            var recipes = new List<RecipeInfo>();
            var seen = new HashSet<string>();
            var covered = new HashSet<WeaponType>();

            List<WeaponType> L(Il2CppSystem.Collections.Generic.List<WeaponType> l)
            {
                var r = new List<WeaponType>();
                if (l != null) for (int i = 0; i < l.Count; i++) r.Add(l[i]);
                return r;
            }

            void Add(WeaponType result, List<WeaponType> ingredients, IEnumerable<WeaponType> needMax)
            {
                var ings = ingredients.Where(t => t != result).Distinct().ToList();
                if (ings.Count < 2) return; // not a combination
                var r = new RecipeInfo
                {
                    Result = result.ToString(),
                    Ingredients = ings.Select(t => t.ToString()).ToList(),
                    NeedMax = needMax.Where(ings.Contains).Distinct().Select(t => t.ToString()).ToList(),
                };
                var key = r.Result + "=" + string.Join("+", r.Ingredients.OrderBy(x => x));
                if (seen.Add(key)) { recipes.Add(r); covered.Add(result); }
            }

            // 1) Evolved weapons describe their own requirements.
            foreach (var (type, d) in level1)
            {
                var from = L(d.evolvesFrom);
                var req = L(d.requires);
                var reqMax = L(d.requiresMax);
                if (from.Count + req.Count + reqMax.Count == 0) continue;
                // The base weapon always needs max level; requiresMax adds to that (Muramasa: Night Sword and Stone
                // Mask, the game's tip only names the extra "Requires Max: Stone Mask").
                Add(type, from.Concat(req).Concat(reqMax).ToList(), from.Concat(reqMax));
            }

            // 2) Base weapons that point at an evolution (evoInto + evoSynergy) not covered above.
            foreach (var (type, d) in level1)
            {
                var into = d.evoInto;
                if (string.IsNullOrEmpty(into) || !Enum.TryParse(into, out WeaponType result) || covered.Contains(result)) continue;
                var syn = d.evoSynergy;
                if (syn == null || syn.Length == 0) continue;
                var ings = new List<WeaponType> { type };
                for (int i = 0; i < syn.Length; i++) if (syn[i] != result) ings.Add(syn[i]);
                Add(result, ings, new[] { type });
            }
            return recipes;
        }

        private static readonly Regex LooksLikeId = new Regex("^[A-Z0-9_]+$");
        private static readonly string[] DlcPrefixes = { "FB_", "TP_", "MS_", "C1_", "EME_", "LEM_", "EX_" };

        /// <summary>
        /// The name the player sees: the game's translation (<see cref="Translate"/>), then the data's English name, then a
        /// tidied-up id.
        /// </summary>
        private static string DisplayName(WeaponData d, WeaponType type, string id)
        {
            var translated = Translate(d, () => d.GetLocalizedNameTerm(type));
            if (translated != null) _translatedNames++;
            var name = (translated ?? d.name ?? string.Empty).Trim();
            if (name.Length == 0 || IsPlaceholder(name) || (LooksLikeId.IsMatch(name) && (name.Contains('_') || name == id)))
            {
                var bare = id;
                foreach (var p in DlcPrefixes)
                    if (bare.StartsWith(p, StringComparison.Ordinal) && bare.Length > p.Length) { bare = bare.Substring(p.Length); break; }
                return CatalogIndex.Prettify(bare);
            }
            return name;
        }

        private static int _translatedNames, _translatedDescriptions;

        private static string Description(WeaponData d, WeaponType type)
        {
            var translated = Translate(d, () => d.GetLocalizedDescriptionTerm(type));
            if (translated != null) _translatedDescriptions++;
            var text = translated ?? d.description;
            // The data has "-" or "." where the real text is only in the translations.
            return string.IsNullOrWhiteSpace(text) || IsPlaceholder(text) || !text.Any(char.IsLetter) ? null : text.Trim();
        }

        /// <summary>
        /// The game's text for a term such as "weaponLang/{WHIP}name", in the game's language. The term is complete, so it
        /// goes straight to the localization system: WeaponData.GetTranslation is for the game's other texts and answers
        /// these with a placeholder ("lang/weaponLang/{WHIP}name"), which left the data's English (or a "-") in the catalog.
        /// </summary>
        private static string Translate(WeaponData d, Func<string> term)
        {
            string t;
            try { t = term(); }
            catch { return null; }
            if (string.IsNullOrEmpty(t)) return null;
            return Usable(() => LocalizationManager.GetTranslation(t, true, 0, true, false, null, null, true), t) ??
                   Usable(() => d.GetTranslation(t), t);
        }

        private static string Usable(Func<string> lookup, string term)
        {
            try
            {
                var s = lookup();
                return string.IsNullOrWhiteSpace(s) || s == term || IsPlaceholder(s) ? null : s;
            }
            catch { return null; }
        }

        /// <summary>What the localization system returns for a missing term, e.g. "lang/weaponLang/{WHIP}name".</summary>
        private static bool IsPlaceholder(string s) =>
            s.StartsWith("lang/", StringComparison.OrdinalIgnoreCase) ||
            s.IndexOf("Lang/", StringComparison.Ordinal) >= 0 ||
            (s.IndexOf('{') >= 0 && s.IndexOf('}') > s.IndexOf('{'));

        private static string GameVersion()
        {
            try { return MelonLoader.InternalUtils.UnityInformationHandler.GameVersion; }
            catch { return null; }
        }

        private static void Dump(CatalogIndex idx)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# Evolution Helper - recipes read from game data");
                sb.AppendLine($"# game {idx.Catalog.GameVersion}, {idx.Recipes.Count} recipes, {idx.Catalog.Items.Count} items");
                foreach (var r in idx.Recipes)
                {
                    var parts = r.Ingredients.Select(t => idx.NameOf(t) + (r.NeedMax.Contains(t) ? " (max)" : ""));
                    sb.AppendLine($"{idx.NameOf(r.Result),-28} = {string.Join(" + ", parts)}    [{r.Result}; {idx.GroupOf(r)}; {idx.KindOf(r)}]");
                }
                File.WriteAllText(Path.Combine(MelonEnvironment.UserDataDirectory, "EvolutionHelper_recipes.txt"), sb.ToString());
            }
            catch (Exception ex) { MelonLogger.Warning("Could not write recipe dump: " + ex.Message); }
        }
    }
}
