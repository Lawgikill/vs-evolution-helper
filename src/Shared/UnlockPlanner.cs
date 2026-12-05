using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// Which unlocks a character + stage combination can work on. Pure logic, shared by the app (Unlocks tab).
// Keep to APIs that exist in .NET Framework 4.8 too.
namespace EvolutionHelper.Shared
{
    public enum UnlockStatus
    {
        /// <summary>Everything it needs is possible with the chosen character and stage.</summary>
        Here,
        /// <summary>Probably possible here, but the game's data doesn't say for sure (e.g. checked by its own code).</summary>
        Maybe,
        /// <summary>Not with this combination, but with another character or stage you have.</summary>
        Elsewhere,
        /// <summary>Needs something you haven't unlocked yet.</summary>
        NotYet,
    }

    public sealed class UnlockReward
    {
        public string Kind { get; set; }    // Character, Stage, Weapon, Passive, Evolution, Arcana, Relic, Power-up, Hyper mode, Skin, Gold
        public string Name { get; set; }
        /// <summary>Weapon or passive id, for its icon.</summary>
        public string Item { get; set; }
    }

    public sealed class UnlockEntry
    {
        public UnlockInfo Info { get; set; }
        /// <summary>What to do, in the game's words when it has them.</summary>
        public string Text { get; set; }
        public UnlockStatus Status { get; set; }
        /// <summary>Most notable reward first; empty when the unlock gives nothing but the entry itself.</summary>
        public List<UnlockReward> Rewards { get; set; } = new List<UnlockReward>();
        /// <summary>Which characters / stages it needs, or what's missing.</summary>
        public List<string> Notes { get; set; } = new List<string>();
        public string Progress { get; set; }
        /// <summary>Only some characters or stages work (as opposed to "any run").</summary>
        public bool Specific { get; set; }
        /// <summary>Evolutions the reward makes possible that aren't yet.</summary>
        public List<string> Opens { get; set; } = new List<string>();
    }

    public sealed class ComboScore
    {
        public string Character { get; set; }
        public string Stage { get; set; }
        /// <summary>Unlocks this combination can work on that need a particular character or stage.</summary>
        public int Specific { get; set; }
        /// <summary>All unlocks it can work on, including "any run" ones.</summary>
        public int Total { get; set; }
        public bool NeedsPurchase { get; set; }
    }

    public sealed class UnlockPlan
    {
        public List<UnlockEntry> Entries { get; set; } = new List<UnlockEntry>();
        public int Done { get; set; }
        public int Total { get; set; }
        public List<ComboScore> Best { get; set; } = new List<ComboScore>();
    }

    public sealed class UnlockPlanner
    {
        private enum R { No = 0, Maybe = 1, Yes = 2 }

        /// <summary>One unlock judged against every character and every stage (each condition depends on one or the other).</summary>
        private sealed class Eval
        {
            public UnlockInfo Info;
            public R Global = R.Yes;
            public Dictionary<string, R> ByChar;   // null: any character
            public Dictionary<string, R> ByStage;  // null: any stage
            /// <summary>A rule on the character and the stage together ("this stage, or one of these characters"); null: none.</summary>
            public Func<string, string, R> ByPair;
            public readonly List<string> Blockers = new List<string>();
            public readonly List<string> Notes = new List<string>();
            public string Progress;
            public UnlockEntry Entry;
            public bool Specific => Restricted(ByChar) || Restricted(ByStage) || ByPair != null;
            private static bool Restricted(Dictionary<string, R> d) => d != null && d.Values.Any(r => r != R.Yes);
        }

        private readonly UnlockGuide _guide;
        private readonly UnlockProgress _p;
        private readonly CatalogIndex _idx;

        private readonly Dictionary<string, CharacterInfo> _chars = new Dictionary<string, CharacterInfo>();
        /// <summary>Data name → shown name, for characters the selection screen names differently (<see cref="CharacterNames"/>).</summary>
        private readonly Dictionary<string, string> _renamedChars = new Dictionary<string, string>();
        private readonly Dictionary<string, StageInfo> _stages = new Dictionary<string, StageInfo>();
        private readonly Dictionary<string, NamedInfo> _items = new Dictionary<string, NamedInfo>();
        private readonly Dictionary<string, string> _arcanas = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _powerUps = new Dictionary<string, string>();

        private readonly HashSet<string> _done, _unlockedChars, _bought, _unlockedStages, _collectedWeapons, _collectedItems, _coffins;
        private readonly HashSet<string> _unlockedWeapons; // null: unknown (everything counts)
        private readonly List<string> _charUniverse, _stageUniverse;

        private readonly Dictionary<string, HashSet<string>> _enemyStages = new Dictionary<string, HashSet<string>>();
        private readonly Dictionary<string, HashSet<string>> _relicStages = new Dictionary<string, HashSet<string>>();
        private readonly Dictionary<string, HashSet<string>> _coffinStages = new Dictionary<string, HashSet<string>>();
        private readonly Dictionary<string, Availability> _availability = new Dictionary<string, Availability>();
        private Availability _anyAvailability;

        private readonly List<Eval> _evals = new List<Eval>();

        public UnlockPlanner(UnlockGuide guide, UnlockProgress progress, CatalogIndex idx)
        {
            _guide = guide ?? new UnlockGuide();
            _p = progress ?? new UnlockProgress();
            _idx = idx;

            foreach (var c in _guide.Characters ?? new List<CharacterInfo>()) if (c?.Id != null) _chars[c.Id] = c;
            foreach (var c in _chars.Values)
            {
                var shown = CharacterName(c.Id);
                if (!string.IsNullOrWhiteSpace(c.Name) && shown != c.Name) _renamedChars[c.Name] = shown;
            }
            foreach (var s in _guide.Stages ?? new List<StageInfo>()) if (s?.Id != null) _stages[s.Id] = s;
            foreach (var i in _guide.Items ?? new List<NamedInfo>()) if (i?.Id != null) _items[i.Id] = i;
            foreach (var a in _guide.Arcanas ?? new List<NamedInfo>())
            {
                if (a?.Id == null) continue;
                _arcanas[a.Id] = a.Name;
                if (a.Number != null) _arcanas[a.Number] = a.Name;
            }
            foreach (var pu in _guide.PowerUps ?? new List<NamedInfo>()) if (pu?.Id != null) _powerUps[pu.Id] = pu.Name;

            _done = Set(_p.Done);
            _unlockedChars = Set(_p.UnlockedCharacters);
            _unlockedChars.UnionWith(_p.BoughtCharacters ?? new List<string>());
            _bought = Set(_p.BoughtCharacters);
            foreach (var id in _unlockedChars) if (_chars.TryGetValue(id, out var c) && c.Price == 0) _bought.Add(id);
            _unlockedStages = Set(_p.UnlockedStages);
            _collectedWeapons = Set(_p.CollectedWeapons);
            _collectedItems = Set(_p.CollectedItems);
            _coffins = Set(_p.OpenedCoffins);
            _unlockedWeapons = idx?.Catalog?.Unlocked != null ? new HashSet<string>(idx.Catalog.Unlocked) : null;

            // Universe: what you can pick on the character and stage screens (in the game's own order).
            _charUniverse = (_guide.Characters ?? new List<CharacterInfo>()).Select(c => c.Id).Where(_unlockedChars.Contains).ToList();
            foreach (var id in _unlockedChars) if (!_charUniverse.Contains(id)) _charUniverse.Add(id);
            _stageUniverse = (_guide.Stages ?? new List<StageInfo>()).Select(s => s.Id).Where(_unlockedStages.Contains).ToList();
            foreach (var id in _unlockedStages) if (!_stageUniverse.Contains(id)) _stageUniverse.Add(id);

            foreach (var s in _stages.Values)
            {
                foreach (var e in (s.Enemies ?? new List<string>()).Concat(s.Bosses ?? new List<string>())) Add(_enemyStages, e, s.Id);
                foreach (var r in s.Relics ?? new List<string>()) Add(_relicStages, r, s.Id);
                if (s.Coffin != null) Add(_coffinStages, s.Coffin, s.Id);
            }

            foreach (var u in _guide.Unlocks ?? new List<UnlockInfo>())
                if (u?.Id != null && !_done.Contains(u.Id)) _evals.Add(Evaluate(u));
        }

        // ---- Public helpers for the UI ----

        /// <summary>Unlocked characters, in the game's order.</summary>
        public IReadOnlyList<string> Characters => _charUniverse;
        public IReadOnlyList<string> Stages => _stageUniverse;
        public bool HasProgress => _p.UnlockedCharacters != null && _p.UnlockedCharacters.Count > 0;
        public bool IsBought(string character) => _bought.Contains(character);
        public int PriceOf(string character) => _chars.TryGetValue(character ?? "", out var c) ? c.Price : 0;
        public string SelectedCharacter => _p.SelectedCharacter;
        public string SelectedStage => _p.SelectedStage;

        /// <summary>As the character selection screen shows it (<see cref="CharacterNames.Display"/>).</summary>
        public string CharacterName(string id) => CharacterNames.Display(id, DataCharacterName(id));

        /// <summary>As the game's character data has it.</summary>
        private string DataCharacterName(string id) =>
            id != null && _chars.TryGetValue(id, out var c) && !string.IsNullOrWhiteSpace(c.Name) ? c.Name : CatalogIndex.Prettify(id);

        /// <summary>As the stage screen shows it (<see cref="StageNames.Display"/>).</summary>
        public string StageName(string id) => StageNames.Display(id, DataStageName(id));

        /// <summary>As the game's stage data has it.</summary>
        private string DataStageName(string id) =>
            id != null && _stages.TryGetValue(id, out var s) && !string.IsNullOrWhiteSpace(s.Name) ? s.Name : CatalogIndex.Prettify(id);

        /// <summary>How unlock descriptions name the stage (<see cref="StageNames.InDescriptions"/>).</summary>
        private string[] DescriptionNames(string id) => StageNames.InDescriptions(id, DataStageName(id));

        public string ItemName(string id) =>
            id != null && _items.TryGetValue(id, out var i) && !string.IsNullOrWhiteSpace(i.Name) ? i.Name : CatalogIndex.Prettify(StripRelic(id));

        private string WeaponName(string id) => _idx != null ? _idx.NameOf(id) : CatalogIndex.Prettify(id);

        private List<UnlockEntry> _doneEntries;

        /// <summary>Unlocks already done (what they gave, in the game's words), so a search can say so.</summary>
        public IReadOnlyList<UnlockEntry> DoneEntries()
        {
            if (_doneEntries != null) return _doneEntries;
            _doneEntries = new List<UnlockEntry>();
            foreach (var u in _guide.Unlocks ?? new List<UnlockInfo>())
                if (u?.Id != null && _done.Contains(u.Id)) _doneEntries.Add(MakeEntry(new Eval { Info = u }));
            return _doneEntries;
        }

        /// <summary>Unlocks still to do, judged for one character and one stage (null = any of yours).</summary>
        public UnlockPlan Plan(string character, string stage)
        {
            var chars = character != null ? new List<string> { character } : _charUniverse;
            var stages = stage != null ? new List<string> { stage } : _stageUniverse;
            var plan = new UnlockPlan
            {
                Total = (_guide.Unlocks ?? new List<UnlockInfo>()).Count,
                Done = (_guide.Unlocks ?? new List<UnlockInfo>()).Count(u => u != null && _done.Contains(u.Id)),
            };

            foreach (var e in _evals)
            {
                var entry = e.Entry ?? (e.Entry = MakeEntry(e));
                var here = Judge(e, chars, stages);
                var anywhere = Judge(e, _charUniverse, _stageUniverse);
                var result = new UnlockEntry
                {
                    Info = entry.Info,
                    Text = entry.Text,
                    Rewards = entry.Rewards,
                    Progress = e.Progress,
                    Specific = e.Specific,
                    Opens = entry.Opens,
                    Status = here == R.Yes ? UnlockStatus.Here
                        : here == R.Maybe ? UnlockStatus.Maybe
                        : anywhere != R.No ? UnlockStatus.Elsewhere
                        : UnlockStatus.NotYet,
                };
                result.Notes.AddRange(result.Status == UnlockStatus.NotYet ? Blockers(e) : Where(e));
                result.Notes.AddRange(e.Notes);
                plan.Entries.Add(result);
            }

            foreach (var c in _charUniverse)
                foreach (var s in _stageUniverse)
                {
                    int specific = 0, total = 0;
                    foreach (var e in _evals)
                    {
                        if (At(e, c, s) != R.Yes) continue;
                        total++;
                        if (e.Specific) specific++;
                    }
                    if (specific > 0) plan.Best.Add(new ComboScore { Character = c, Stage = s, Specific = specific, Total = total, NeedsPurchase = !_bought.Contains(c) });
                }
            plan.Best = plan.Best.OrderByDescending(b => b.Specific).ThenByDescending(b => b.Total).ThenBy(b => b.NeedsPurchase).ToList();
            return plan;
        }

        // ---- Judging one unlock ----

        private Eval Evaluate(UnlockInfo u)
        {
            var e = new Eval { Info = u };

            // Needed before the game even counts it.
            if (u.RequiresCharacter != null && !_unlockedChars.Contains(u.RequiresCharacter)) Block(e, $"Unlock {CharacterName(u.RequiresCharacter)} first");
            if (u.RequiresStage != null && !_unlockedStages.Contains(u.RequiresStage)) Block(e, $"Unlock {StageName(u.RequiresStage)} first");
            if (u.RequiresItem != null && !_collectedItems.Contains(u.RequiresItem)) Block(e, $"Find {ItemName(u.RequiresItem)} first" + FoundIn(u.RequiresItem));
            if (u.RequiresWeapon != null && _unlockedWeapons != null && !_unlockedWeapons.Contains(u.RequiresWeapon)) Block(e, $"Unlock {WeaponName(u.RequiresWeapon)} first");

            var conditions = (u.Conditions ?? new List<UnlockCondition>()).Where(c => c != null).ToList();
            if (conditions.Count == 0)
            {
                // The game checks this one in its own code: go by what the description names.
                e.Global = Min(e.Global, R.Maybe);
                RestrictToHints(e, u, characters: true);
                return e;
            }
            foreach (var c in conditions) Apply(e, u, c);
            return e;
        }

        private void Apply(Eval e, UnlockInfo u, UnlockCondition c)
        {
            switch (c.Type)
            {
                case "PlayXCharacter":
                case "ReachedXLevelAsCharacter":
                    if (c.Character == null) break;
                    RestrictChar(e, ch => ch == c.Character ? R.Yes : R.No);
                    if (!_unlockedChars.Contains(c.Character)) e.Blockers.Add($"Unlock {CharacterName(c.Character)} first");
                    break;

                case "PlayInStage":
                    if (c.Stage == null) break;
                    RestrictStage(e, s => s == c.Stage ? R.Yes : R.No);
                    if (!_unlockedStages.Contains(c.Stage)) e.Blockers.Add($"Unlock {StageName(c.Stage)} first");
                    break;

                case "SurviveXSeconds":
                case "ReachedXLevel":
                case "KillXNumberOfEnemiesInRun":
                    break; // any run

                case "KillXNumberOfEnemies":
                {
                    long have = _p.Kills?.Values.Sum(v => (long)v) ?? 0;
                    e.Progress = ProgressText(u, have, c.Count, "defeated");
                    break;
                }

                case "KillXNumberOfEnemiesOfTypes":
                {
                    var types = c.Enemies ?? new List<string>();
                    long have = types.Sum(t => (long)Kills(t));
                    e.Progress = ProgressText(u, have, c.Count, "defeated");
                    if (c.Count > 0 && have >= c.Count) break;
                    var where = new HashSet<string>(types.SelectMany(StagesWithEnemy));
                    if (where.Count == 0) { LocationUnknown(e, u); break; }
                    RestrictStage(e, s => where.Contains(s) ? R.Yes : R.No);
                    if (!where.Any(_unlockedStages.Contains)) e.Blockers.Add("Found in " + StageList(where) + " (not unlocked yet)");
                    break;
                }

                case "KillBossTypesInRun":
                    foreach (var boss in c.Enemies ?? new List<string>())
                    {
                        var where = StagesWithEnemy(boss);
                        if (where.Count == 0) { LocationUnknown(e, u); continue; }
                        RestrictStage(e, s => where.Contains(s) ? R.Yes : R.No);
                        if (!where.Any(_unlockedStages.Contains)) e.Blockers.Add("The boss is in " + StageList(where) + " (not unlocked yet)");
                    }
                    break;

                case "FindItems":
                    foreach (var item in c.Items ?? new List<string>())
                        if (!_collectedItems.Contains(item)) FindItem(e, u, item);
                    break;

                case "FindXNumberOfItems":
                {
                    var items = c.Items ?? new List<string>();
                    long have = items.Sum(i => (long)Pickups(i));
                    e.Progress = ProgressText(u, have, c.Count, "found");
                    if (c.Count > 0 && have >= c.Count) break;
                    foreach (var item in items) FindItem(e, u, item);
                    break;
                }

                case "FindXNumberOfAnyItems":
                    e.Progress = ProgressText(u, _collectedWeapons.Count + _collectedItems.Count, c.Count, "in the Collection");
                    break;

                case "FindWeapons":
                case "CollectedWeapons":
                    foreach (var w in c.Weapons ?? new List<string>())
                        if (!_collectedWeapons.Contains(w)) Weapon(e, u, new List<string> { w });
                    break;

                case "HaveLeveledWeaponToSpecificLevel":
                case "HaveLeveledWeaponToSpecificLevelOrEvolved":
                {
                    var any = (c.Weapons ?? new List<string>()).Concat(c.EvolvedWeapons ?? new List<string>()).Distinct().ToList();
                    if (any.Count > 0) Weapon(e, u, any);
                    break;
                }

                case "HaveOpenedCoffinForXCharacter":
                {
                    if (c.Character == null || _coffins.Contains(c.Character)) break;
                    if (!_coffinStages.TryGetValue(c.Character, out var where) || where.Count == 0) { LocationUnknown(e, u); break; }
                    RestrictStage(e, s => where.Contains(s) ? R.Yes : R.No);
                    if (!where.Any(_unlockedStages.Contains)) e.Blockers.Add("The coffin is in " + StageList(where) + " (not unlocked yet)");
                    break;
                }

                case "HaveModifiers":
                    foreach (var mod in c.Modifiers ?? new List<string>())
                    {
                        if (string.Equals(mod, "Inverse", StringComparison.OrdinalIgnoreCase))
                        {
                            if (_collectedItems.Contains("RELIC_MIRROR")) AddNote(e, "Turn on Inverse mode");
                            else if (u.RequiresItem == "RELIC_MIRROR") e.Global = R.No; // already says "find the mirror first"
                            else Block(e, $"Needs Inverse mode ({ItemName("RELIC_MIRROR")})");
                        }
                        else AddNote(e, $"Turn on {mod}");
                    }
                    break;

                default:
                    e.Global = Min(e.Global, R.Maybe); // a kind of condition this version doesn't know
                    break;
            }
        }

        /// <summary>A weapon (or any of several) the run needs: the character must be able to get it.</summary>
        private void Weapon(Eval e, UnlockInfo u, List<string> anyOf)
        {
            if (_idx == null) { e.Global = Min(e.Global, R.Maybe); return; }
            // Finding the very item the unlock gives means it's placed on a map somewhere (e.g. "Find a Stone Mask").
            if (anyOf.Count == 1 && anyOf[0] == u.Weapon && (_unlockedWeapons == null || !_unlockedWeapons.Contains(u.Weapon)))
            {
                LocationUnknown(e, u);
                return;
            }
            RestrictChar(e, ch => anyOf.Any(w => AvailabilityFor(ch).CanGet(w)) ? R.Yes : R.No);
            if (_charUniverse.Any(ch => anyOf.Any(w => AvailabilityFor(ch).CanGet(w)))) return;

            // Nobody you have can get it: say what's missing.
            var w0 = anyOf[0];
            var missing = new List<string>();
            var recipe = _idx.RecipesProducing(w0)
                .OrderBy(r => r.Ingredients.Count(i => !AnyCanGet(i)))
                .FirstOrDefault();
            if (recipe != null)
                missing.AddRange(recipe.Ingredients.Where(i => !AnyCanGet(i)).Select(WeaponName));
            e.Blockers.Add(missing.Count > 0 ? "Needs " + Join(missing) + " unlocked" : $"Needs {WeaponName(w0)} unlocked");
        }

        /// <summary>A DLC whose pickups only show up in its stages (any character) or for its characters (any stage).
        /// Its content's ids start with <see cref="Prefix"/>.</summary>
        private sealed class DlcRule
        {
            public string Name;
            public string Prefix;
            public string[] Stages;
            public bool IsCharacter(string id) => id != null && id.StartsWith(Prefix, StringComparison.Ordinal);
        }

        private static readonly DlcRule Castlevania = new DlcRule { Name = "Ode to Castlevania", Prefix = "TP_", Stages = new[] { StageNames.Castlevania } };
        private static readonly DlcRule OperationGuns = new DlcRule { Name = "Operation Guns", Prefix = "FB_", Stages = new[] { StageNames.Galuga, StageNames.Highway } };

        // The game's data says these drop anywhere, but in play they only show up under their DLC's rule.
        private static readonly Dictionary<string, KeyValuePair<string, DlcRule>> DlcPickups = new Dictionary<string, KeyValuePair<string, DlcRule>>
        {
            { "TP_MIRROR_OF_TRUTH", new KeyValuePair<string, DlcRule>("Mirrors of Truth", Castlevania) },
            { "TP_HEART_REFRESH", new KeyValuePair<string, DlcRule>("Heart Refresh", Castlevania) },
            { "TP_KARMA_COIN", new KeyValuePair<string, DlcRule>("Karma Coins", Castlevania) },
            { "FB_GRENADE", new KeyValuePair<string, DlcRule>("Grenades", OperationGuns) },
            { "FB_BARRIER", new KeyValuePair<string, DlcRule>("Barriers", OperationGuns) },
            { "FB_RAPIDFIRE", new KeyValuePair<string, DlcRule>("Rapid Fires", OperationGuns) },
        };

        private void FindItem(Eval e, UnlockInfo u, string item)
        {
            if (DlcPickups.TryGetValue(item, out var dlc)) { DlcOnly(e, dlc.Key, dlc.Value); return; }
            var where = StagesWithItem(item);
            if (where == null) { LocationUnknown(e, u); return; }
            RestrictStage(e, s => where.Contains(s) ? R.Yes : R.No);
            if (!where.Any(_unlockedStages.Contains)) e.Blockers.Add($"{ItemName(item)} is found in " + StageList(where) + " (not unlocked yet)");
        }

        /// <summary>Only in the DLC's stages (any character), or with one of its characters (any stage).</summary>
        private void DlcOnly(Eval e, string what, DlcRule dlc)
        {
            var previous = e.ByPair;
            Func<string, string, R> rule = (c, s) => Array.IndexOf(dlc.Stages, s) >= 0 || dlc.IsCharacter(c) ? R.Yes : R.No;
            e.ByPair = previous == null ? rule : (c, s) => Min(previous(c, s), rule(c, s));
            var stages = string.Join(" or ", dlc.Stages.Select(StageName));
            AddNote(e, $"{what}: in {stages} with any character, or on any stage with an {dlc.Name} character");
            if (!dlc.Stages.Any(_unlockedStages.Contains) && !_charUniverse.Any(dlc.IsCharacter))
                e.Blockers.Add($"Needs {stages} or an {dlc.Name} character (none unlocked yet)");
        }

        /// <summary>The data doesn't say where: go by the stage the unlock needs or its description names, else "maybe" anywhere.</summary>
        private void LocationUnknown(Eval e, UnlockInfo u)
        {
            if (!RestrictToHints(e, u, characters: false)) e.Global = Min(e.Global, R.Maybe);
        }

        private bool RestrictToHints(Eval e, UnlockInfo u, bool characters)
        {
            bool any = false;
            var stageHints = StageHints(u);
            if (stageHints.Count > 0)
            {
                RestrictStage(e, s => stageHints.Contains(s) ? R.Maybe : R.No);
                if (!stageHints.Any(_unlockedStages.Contains)) e.Blockers.Add("Probably in " + StageList(stageHints) + " (not unlocked yet)");
                any = true;
            }
            if (characters)
            {
                var charHints = CharacterHints(u);
                if (charHints.Count > 0)
                {
                    RestrictChar(e, ch => charHints.Contains(ch) ? R.Maybe : R.No);
                    if (!charHints.Any(_unlockedChars.Contains)) e.Blockers.Add("Probably needs " + Join(charHints.Select(CharacterName), "or") + " (not unlocked yet)");
                    any = true;
                }
            }
            return any;
        }

        private HashSet<string> StageHints(UnlockInfo u)
        {
            var hints = new HashSet<string>();
            if (u.RequiresStage != null) hints.Add(u.RequiresStage);
            var text = u.Description ?? "";
            if (text.Length < 4) return hints;
            var words = Words(text);
            // Longest names first, so "Abyss Foscari" isn't also read as "Lake Foscari" or similar.
            var names = new List<KeyValuePair<string, string>>(); // stage, a name descriptions use for it
            foreach (var s in _stages.Values)
                foreach (var n in DescriptionNames(s.Id))
                    if ((n ?? "").Trim().Length >= 4) names.Add(new KeyValuePair<string, string>(s.Id, n.Trim()));
            foreach (var pair in names.OrderByDescending(p => p.Value.Length))
            {
                var name = pair.Value;
                if (name.StartsWith("A test", StringComparison.OrdinalIgnoreCase)) continue;
                // "Castle Dracula" is "Dracula's Castle" in some descriptions: also accept every word of a longer name.
                var nameWords = Words(name).Where(w => w.Length >= 3 && w != "the").ToList();
                bool named = ContainsWord(text, name) || (nameWords.Count >= 2 && nameWords.All(words.Contains));
                if (named && !hints.Any(h => DescriptionNames(h).Any(n => (n ?? "").IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)))
                    hints.Add(pair.Key);
            }
            return hints;
        }

        /// <summary>Characters a description names as the one to play ("... with Gennaro", "with either Gallo or Divano").</summary>
        private HashSet<string> CharacterHints(UnlockInfo u)
        {
            var hints = new HashSet<string>();
            var text = u.Description ?? "";
            int with = text.IndexOf("with ", StringComparison.OrdinalIgnoreCase);
            if (with < 0) return hints;
            var after = text.Substring(with + 5);
            foreach (var c in _chars.Values)
            {
                var first = (c.FirstName ?? "").Trim();
                if (first.Length >= 4 && !NotNames.Contains(first) && ContainsWord(after, first)) hints.Add(c.Id);
            }
            return hints;
        }

        /// <summary>Character names that are also ordinary words in descriptions ("with Random Events").</summary>
        private static readonly HashSet<string> NotNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Random", "Bats" };

        private static HashSet<string> Words(string text)
        {
            var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(text.Replace("'s", ""), "[A-Za-z0-9]+")) words.Add(m.Value.ToLowerInvariant());
            return words;
        }

        private static bool ContainsWord(string text, string phrase)
        {
            int at = 0;
            while ((at = text.IndexOf(phrase, at, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                bool startOk = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
                int end = at + phrase.Length;
                bool endOk = end >= text.Length || !char.IsLetterOrDigit(text[end]);
                if (startOk && endOk) return true;
                at = end;
            }
            return false;
        }

        // ---- Where things are ----

        private HashSet<string> StagesWithEnemy(string enemy) =>
            enemy != null && _enemyStages.TryGetValue(enemy, out var s) ? s : new HashSet<string>();

        /// <summary>Stages where an item can be found, or null if the data doesn't say.</summary>
        private HashSet<string> StagesWithItem(string item)
        {
            var where = new HashSet<string>();
            if (_relicStages.TryGetValue(item, out var relic)) where.UnionWith(relic);
            if (_items.TryGetValue(item, out var info) && info.Drop)
                foreach (var s in _stages.Values)
                    if (s.Drops == null || s.Drops.Contains(item)) where.Add(s.Id);
            return where.Count > 0 ? where : null;
        }

        private string FoundIn(string item)
        {
            var where = StagesWithItem(item);
            if (where == null || where.Count > 3) return "";
            return " (in " + StageList(where) + ")";
        }

        private Availability AvailabilityFor(string character)
        {
            if (_availability.TryGetValue(character, out var a)) return a;
            var own = new List<string>();
            if (_chars.TryGetValue(character, out var c))
            {
                if (c.StartingWeapon != null) own.Add(c.StartingWeapon);
                if (c.ExtraWeapons != null) own.AddRange(c.ExtraWeapons);
            }
            a = _unlockedWeapons == null ? Availability.Everything : Availability.ForRun(_idx, own, _unlockedWeapons, _unlockedWeapons);
            _availability[character] = a;
            return a;
        }

        private bool AnyCanGet(string id)
        {
            if (_anyAvailability == null)
                _anyAvailability = _unlockedWeapons == null ? Availability.Everything
                    : Availability.ForRun(_idx, OwnWeapons(_charUniverse), _unlockedWeapons, _unlockedWeapons);
            return _anyAvailability.CanGet(id);
        }

        /// <summary>Starting and character-only weapons of these characters.</summary>
        private List<string> OwnWeapons(IEnumerable<string> characters)
        {
            var own = new List<string>();
            foreach (var ch in characters)
            {
                if (ch == null || !_chars.TryGetValue(ch, out var c)) continue;
                if (c.StartingWeapon != null) own.Add(c.StartingWeapon);
                if (c.ExtraWeapons != null) own.AddRange(c.ExtraWeapons);
            }
            return own;
        }

        // ---- Describing ----

        private UnlockEntry MakeEntry(Eval e)
        {
            var u = e.Info;
            var entry = new UnlockEntry { Info = u, Text = Describe(u) };
            if (u.Character != null) entry.Rewards.Add(new UnlockReward { Kind = "Character", Name = CharacterName(u.Character) });
            foreach (var c in u.Characters ?? new List<string>())
                if (c != u.Character) entry.Rewards.Add(new UnlockReward { Kind = "Character", Name = CharacterName(c) });
            if (u.Stage != null) entry.Rewards.Add(new UnlockReward { Kind = "Stage", Name = StageName(u.Stage) });
            if (u.Weapon != null)
            {
                var item = _idx?.Item(u.Weapon);
                var kind = item == null ? "Weapon" : item.Passive ? "Passive" : item.Evolved ? "Evolution" : "Weapon";
                entry.Rewards.Add(new UnlockReward { Kind = kind, Name = WeaponName(u.Weapon), Item = u.Weapon });
                entry.Opens.AddRange(OpensEvolutions(u.Weapon));
            }
            if (u.Arcana != null) entry.Rewards.Add(new UnlockReward { Kind = "Arcana", Name = _arcanas.TryGetValue(u.Arcana, out var an) && an != null ? an : "Arcana " + u.Arcana });
            if (u.Relic != null) entry.Rewards.Add(new UnlockReward { Kind = "Relic", Name = ItemName(u.Relic) });
            if (u.PowerUp != null) entry.Rewards.Add(new UnlockReward { Kind = "Power-up", Name = _powerUps.TryGetValue(u.PowerUp, out var pn) && pn != null ? pn : CatalogIndex.Prettify(u.PowerUp) });
            if (u.Hyper != null) entry.Rewards.Add(new UnlockReward { Kind = "Hyper mode", Name = StageName(u.Hyper) + " (Hyper)" });
            foreach (var who in (u.Skins ?? new List<string>()).Distinct())
                entry.Rewards.Add(new UnlockReward { Kind = "Skin", Name = CharacterName(who) + " skin" });
            if (u.Gold > 0) entry.Rewards.Add(new UnlockReward { Kind = "Gold", Name = u.Gold.ToString("N0", CultureInfo.InvariantCulture) + " gold" });
            return entry;
        }

        /// <summary>Evolutions that become possible once <paramref name="weapon"/> is unlocked.</summary>
        private List<string> OpensEvolutions(string weapon)
        {
            var result = new List<string>();
            if (_idx == null || _unlockedWeapons == null || _unlockedWeapons.Contains(weapon)) return result;
            var with = new HashSet<string>(_unlockedWeapons) { weapon };
            var after = Availability.ForRun(_idx, OwnWeapons(_charUniverse), with, with);
            foreach (var r in _idx.RecipesUsing(weapon))
                if (!AnyCanGet(r.Result) && after.CanGet(r.Result))
                {
                    var name = _idx.NameOf(r.Result);
                    if (!result.Contains(name)) result.Add(name);
                }
            return result;
        }

        private static readonly Regex IdToken = new Regex(@"\b[A-Z][A-Z0-9]*(?:_[A-Z0-9]+)+\b|\b[A-Z]{3,}[0-9]+\b");

        /// <summary>The game's wording, with stray ids replaced by names; generated from the conditions when it has none.</summary>
        private string Describe(UnlockInfo u)
        {
            var text = (u.Description ?? "").Trim();
            if (text.Length < 3 || text.Trim('_', '.', '-', ' ', '?').Length == 0)
                return Generate(u);
            text = text.Replace("<BOSS>", "the boss");
            // "Survive 15 minutes with Colonel Bahamut." → "with Bahamut", as the character selection screen names him.
            foreach (var kv in _renamedChars) text = text.Replace(kv.Key, kv.Value);
            return IdToken.Replace(text, new MatchEvaluator(ReplaceId));
        }

        private string ReplaceId(Match m)
        {
            var name = NameForId(m.Value);
            return name != null ? name : m.Value;
        }

        private string NameForId(string id)
        {
            if (_idx?.Item(id) != null) return _idx.NameOf(id);
            if (_chars.ContainsKey(id)) return CharacterName(id);
            if (_stages.ContainsKey(id)) return StageName(id);
            if (_items.ContainsKey(id)) return ItemName(id);
            return null;
        }

        private string Generate(UnlockInfo u)
        {
            var actions = new List<string>();
            string with = null, where = null;
            var extra = new List<string>();
            foreach (var c in u.Conditions ?? new List<UnlockCondition>())
            {
                if (c == null) continue;
                switch (c.Type)
                {
                    case "PlayXCharacter": with = CharacterName(c.Character); break;
                    case "PlayInStage": where = StageName(c.Stage); break;
                    case "SurviveXSeconds": actions.Add(c.Seconds >= 60 ? $"survive {c.Seconds / 60} minutes" : $"survive {c.Seconds} seconds"); break;
                    case "ReachedXLevel": actions.Add($"reach level {c.Level}"); break;
                    case "ReachedXLevelAsCharacter": actions.Add($"reach level {c.Level}"); with = CharacterName(c.Character); break;
                    case "KillXNumberOfEnemiesInRun": actions.Add($"defeat {c.Count:N0} enemies in one run"); break;
                    case "KillXNumberOfEnemies": actions.Add($"defeat {c.Count:N0} enemies in total"); break;
                    case "KillXNumberOfEnemiesOfTypes": actions.Add($"defeat {c.Count:N0} " + Join((c.Enemies ?? new List<string>()).Take(2).Select(CatalogIndex.Prettify))); break;
                    case "KillBossTypesInRun": actions.Add("defeat " + Join((c.Enemies ?? new List<string>()).Select(x => CatalogIndex.Prettify(StripBoss(x))))); break;
                    case "FindItems": actions.Add("find " + Join((c.Items ?? new List<string>()).Select(ItemName))); break;
                    case "FindXNumberOfItems": actions.Add($"find {c.Count} " + Join((c.Items ?? new List<string>()).Select(ItemName))); break;
                    case "FindXNumberOfAnyItems": actions.Add($"fill {c.Count} entries in the Collection"); break;
                    case "FindWeapons":
                    case "CollectedWeapons":
                        foreach (var w in c.Weapons ?? new List<string>())
                            actions.Add((_idx?.Item(w)?.Evolved ?? false) ? "evolve " + WeaponName(w) : "find " + WeaponName(w));
                        break;
                    case "HaveLeveledWeaponToSpecificLevel":
                    case "HaveLeveledWeaponToSpecificLevelOrEvolved":
                        actions.Add($"get {Join((c.Weapons ?? new List<string>()).Select(WeaponName), "or")} to level {c.Level}"); break;
                    case "HaveOpenedCoffinForXCharacter": actions.Add($"open {CharacterName(c.Character)}'s coffin"); break;
                    case "HaveModifiers": extra.AddRange((c.Modifiers ?? new List<string>()).Select(m => $"in {m} mode")); break;
                }
            }
            if (actions.Count == 0) return "Hidden unlock (the game doesn't describe it).";
            var sb = new StringBuilder(Join(actions));
            if (with != null) sb.Append(" with ").Append(with);
            if (where != null) sb.Append(" in ").Append(where);
            foreach (var x in extra) sb.Append(' ').Append(x);
            sb.Append('.');
            sb[0] = char.ToUpperInvariant(sb[0]);
            return sb.ToString();
        }

        /// <summary>Which characters / stages work, for the notes.</summary>
        private IEnumerable<string> Where(Eval e)
        {
            var chars = Allowed(e.ByChar, _charUniverse);
            var stages = Allowed(e.ByStage, _stageUniverse);
            if (chars != null)
            {
                yield return "Character: " + (chars.Count == 0 ? "none of yours yet" : Join(chars.Take(4).Select(CharacterName), "or") + (chars.Count > 4 ? $" (+{chars.Count - 4} more)" : ""));
                var unbought = chars.Where(c => !_bought.Contains(c)).ToList();
                if (unbought.Count == chars.Count && unbought.Count > 0)
                    yield return "Buy " + Join(unbought.Select(c => CharacterName(c) + (PriceOf(c) > 0 ? $" ({PriceOf(c):N0} gold)" : "")), "or") + " first";
            }
            if (stages != null)
                yield return "Stage: " + (stages.Count == 0 ? "none of yours yet" : Join(stages.Take(4).Select(StageName), "or") + (stages.Count > 4 ? $" (+{stages.Count - 4} more)" : ""));
        }

        private IEnumerable<string> Blockers(Eval e)
        {
            if (e.Blockers.Count > 0) return e.Blockers.Distinct();
            return new[] { "None of your characters and stages can do this together yet" };
        }

        /// <summary>The characters/stages that work, or null when all of them do.</summary>
        private static List<string> Allowed(Dictionary<string, R> d, List<string> universe)
        {
            if (d == null) return null;
            var ok = universe.Where(x => Get(d, x) != R.No).ToList();
            return ok.Count == universe.Count ? null : ok;
        }

        // ---- Small helpers ----

        private void RestrictChar(Eval e, Func<string, R> f) => e.ByChar = Restrict(e.ByChar, f, _charUniverse);
        private void RestrictStage(Eval e, Func<string, R> f) => e.ByStage = Restrict(e.ByStage, f, _stageUniverse);

        private static Dictionary<string, R> Restrict(Dictionary<string, R> d, Func<string, R> f, List<string> universe)
        {
            if (d == null)
            {
                d = new Dictionary<string, R>();
                foreach (var x in universe) d[x] = R.Yes;
            }
            foreach (var x in universe) d[x] = Min(d[x], f(x));
            return d;
        }

        private static void Block(Eval e, string why)
        {
            e.Global = R.No;
            e.Blockers.Add(why);
        }

        private static void AddNote(Eval e, string note)
        {
            if (!e.Notes.Contains(note)) e.Notes.Add(note);
        }

        /// <summary>The best any of these characters can do on any of these stages.</summary>
        private static R Judge(Eval e, List<string> chars, List<string> stages)
        {
            if (e.ByPair == null) return Min(e.Global, Best(e.ByChar, chars), Best(e.ByStage, stages));
            var best = R.No;
            foreach (var c in chars)
                foreach (var s in stages)
                {
                    var r = At(e, c, s);
                    if (r > best) best = r;
                }
            return best;
        }

        /// <summary>One character on one stage.</summary>
        private static R At(Eval e, string character, string stage)
        {
            var r = Min(e.Global, Get(e.ByChar, character), Get(e.ByStage, stage));
            return e.ByPair == null ? r : Min(r, e.ByPair(character, stage));
        }

        private static R Get(Dictionary<string, R> d, string x) => d == null ? R.Yes : d.TryGetValue(x, out var r) ? r : R.No;
        private static R Best(Dictionary<string, R> d, List<string> xs) => d == null ? R.Yes : xs.Count == 0 ? R.No : xs.Max(x => Get(d, x));
        private static R Min(R a, R b) => a < b ? a : b;
        private static R Min(R a, R b, R c) => Min(Min(a, b), c);

        private int Kills(string enemy) => _p.Kills != null && enemy != null && _p.Kills.TryGetValue(enemy, out var n) ? n : 0;
        private int Pickups(string item) => _p.Pickups != null && item != null && _p.Pickups.TryGetValue(item, out var n) ? n : 0;

        /// <summary>
        /// "1,234 / 3,000 defeated". When the description names a different number than the data checks (it happens:
        /// "Find 20 Little Clovers" checks for 23), no target is shown rather than a confusing one.
        /// </summary>
        private static string ProgressText(UnlockInfo u, long have, int need, string what)
        {
            if (need <= 1) return null; // "0 / 1 defeated" says nothing
            bool mentionsNumber = false, mentionsNeed = false;
            foreach (Match m in Regex.Matches(u.Description ?? "", @"\d[\d,]*"))
            {
                long n;
                if (!long.TryParse(m.Value.Replace(",", ""), out n)) continue;
                mentionsNumber = true;
                if (n == need) mentionsNeed = true;
            }
            if (mentionsNumber && !mentionsNeed) return $"{Number(have)} {what} so far";
            return $"{Number(Math.Min(have, need))} / {Number(need)} {what}";
        }

        private static string Number(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

        private string StageList(IEnumerable<string> ids)
        {
            var list = ids.ToList();
            return Join(list.Take(3).Select(StageName), "or") + (list.Count > 3 ? $" (+{list.Count - 3} more)" : "");
        }

        private static string Join(IEnumerable<string> parts, string last = "and")
        {
            var list = parts.Where(p => !string.IsNullOrEmpty(p)).ToList();
            if (list.Count <= 1) return list.FirstOrDefault() ?? "";
            return string.Join(", ", list.Take(list.Count - 1)) + " " + last + " " + list[list.Count - 1];
        }

        private static HashSet<string> Set(IEnumerable<string> xs) => new HashSet<string>(xs ?? Enumerable.Empty<string>());

        private static void Add(Dictionary<string, HashSet<string>> d, string key, string value)
        {
            if (key == null) return;
            if (!d.TryGetValue(key, out var set)) d[key] = set = new HashSet<string>();
            set.Add(value);
        }

        private static string StripRelic(string id) => id.StartsWith("RELIC_", StringComparison.Ordinal) ? id.Substring(6) : id;
        private static string StripBoss(string id)
        {
            foreach (var p in new[] { "TP_BOSS_", "EME_GATEBOSS_", "MS_", "BOSS_" })
                if (id.StartsWith(p, StringComparison.Ordinal)) return id.Substring(p.Length);
            return id;
        }
    }
}
