using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using EvolutionHelper.Shared;
using Il2CppVampireSurvivors.Data;
using MelonLoader;
using UnityEngine;
using CharacterInfo = EvolutionHelper.Shared.CharacterInfo;

namespace EvolutionHelper
{
    /// <summary>
    /// Reads the game's unlock list ("achievements"), stages, characters, items, arcanas and power-ups from the JSON the
    /// game loaded (base game and every installed DLC), plus the player's progress from the save, for the companion's
    /// Unlocks tab. The data is rebuilt only when the game's data changes; progress is re-read every few seconds and
    /// only sent when it changed.
    /// </summary>
    internal static class UnlockGuideBuilder
    {
        private static string _builtFrom, _seenKey;
        private static float _seenAt;
        private static float _nextProgress;
        private static bool _loggedError, _loggedProgressError;

        public static UnlockGuide Guide { get; private set; }
        /// <summary>Bumped every time <see cref="Guide"/> is rebuilt.</summary>
        public static int Version { get; private set; }

        /// <summary>Re-read the save soon (something got unlocked or the save was applied).</summary>
        public static void ProgressSoon() => _nextProgress = 0;

        /// <summary>Main thread, every frame.</summary>
        public static void Tick(bool inRun)
        {
            var dm = CatalogBuilder.Source;
            if (dm == null) return;
            try
            {
                // DLC data arrives in steps over a few seconds at startup: wait until it has settled.
                var key = Key(dm);
                if (key != _seenKey) { _seenKey = key; _seenAt = Time.unscaledTime; }
                else if (key != null && key != _builtFrom && Time.unscaledTime - _seenAt >= 1.5f)
                {
                    _builtFrom = key;
                    Build(dm);
                }
            }
            catch (Exception ex)
            {
                if (!_loggedError) { _loggedError = true; MelonLogger.Warning("Couldn't read the unlock list: " + ex); }
            }

            if (Time.unscaledTime < _nextProgress) return;
            _nextProgress = Time.unscaledTime + (inRun ? 10f : 3f);
            try
            {
                var progress = ReadProgress();
                if (progress != null) Bridge.PublishProgress(progress);
            }
            catch (Exception ex)
            {
                if (!_loggedProgressError) { _loggedProgressError = true; MelonLogger.Warning("Couldn't read unlock progress: " + ex.Message); }
            }
        }

        /// <summary>Changes when the game (re)loads its data, e.g. a DLC: which objects hold it and how many entries.</summary>
        private static string Key(DataManager dm)
        {
            var a = dm._allAchievementsJson;
            var s = dm._allStagesJson;
            var c = dm._allCharactersJson;
            if (a == null || s == null || c == null || a.Count == 0) return null;
            return $"{a.Pointer}:{a.Count}|{s.Pointer}:{s.Count}|{c.Pointer}:{c.Count}";
        }

        private static JsonDocument Parse(Il2CppNewtonsoft.Json.Linq.JObject json)
        {
            if (json == null) return null;
            var text = json.ToString();
            return string.IsNullOrEmpty(text) ? null : JsonDocument.Parse(text);
        }

        private static void Build(DataManager dm)
        {
            var watch = Stopwatch.StartNew();
            var guide = new UnlockGuide();

            var loaded = new HashSet<string>();
            try
            {
                var set = dm.AllLoadedAchievements;
                if (set != null) foreach (var t in set) loaded.Add(t.ToString());
            }
            catch { /* older game version: take everything */ }

            using (var doc = Parse(dm._allAchievementsJson))
                if (doc != null)
                    foreach (var p in doc.RootElement.EnumerateObject())
                    {
                        if (loaded.Count > 0 && !loaded.Contains(p.Name)) continue; // DLC not installed
                        if (p.Value.ValueKind == JsonValueKind.Object) guide.Unlocks.Add(ReadUnlock(p.Name, p.Value));
                    }

            using (var doc = Parse(dm._allStagesJson))
                if (doc != null)
                    foreach (var p in doc.RootElement.EnumerateObject())
                    {
                        var stage = ReadStage(p.Name, p.Value);
                        if (stage != null) guide.Stages.Add(stage);
                    }

            using (var doc = Parse(dm._allCharactersJson))
                if (doc != null)
                    foreach (var p in doc.RootElement.EnumerateObject())
                    {
                        var first = First(p.Value);
                        if (first.ValueKind != JsonValueKind.Object) continue;
                        var parts = new List<string>();
                        foreach (var part in new[] { Str(first, "prefix"), Str(first, "charName"), Str(first, "surname") })
                            if (!string.IsNullOrWhiteSpace(part)) parts.Add(part.Trim());
                        var name = string.Join(" ", parts);
                        var extra = new List<string>();
                        extra.AddRange(Strs(first, "exWeapons") ?? new List<string>());
                        extra.AddRange(Strs(first, "hiddenWeapons") ?? new List<string>());
                        guide.Characters.Add(new CharacterInfo
                        {
                            Id = p.Name,
                            Name = name.Length > 0 ? name : CatalogIndex.Prettify(p.Name),
                            FirstName = Str(first, "charName"),
                            StartingWeapon = Str(first, "startingWeapon"),
                            ExtraWeapons = extra.Count > 0 ? extra : null,
                            Price = Int(first, "price"),
                        });
                    }

            using (var doc = Parse(dm._allItemsJson))
                if (doc != null)
                    foreach (var p in doc.RootElement.EnumerateObject())
                    {
                        var o = First(p.Value);
                        if (o.ValueKind != JsonValueKind.Object) continue;
                        guide.Items.Add(new NamedInfo { Id = p.Name, Name = Str(o, "name"), Drop = Num(o, "rarity") > 0 });
                    }

            using (var doc = Parse(dm._allArcanasJson))
                if (doc != null)
                    foreach (var p in doc.RootElement.EnumerateObject())
                    {
                        var o = First(p.Value);
                        if (o.ValueKind != JsonValueKind.Object) continue;
                        string number = o.TryGetProperty("arcanaType", out var at) && at.ValueKind == JsonValueKind.Number
                            ? at.GetRawText() : (int.TryParse(p.Name, out _) ? p.Name : null);
                        guide.Arcanas.Add(new NamedInfo { Id = p.Name, Name = Str(o, "name"), Number = number });
                    }

            using (var doc = Parse(dm._allPowerUpsJson))
                if (doc != null)
                    foreach (var p in doc.RootElement.EnumerateObject())
                    {
                        var o = First(p.Value);
                        if (o.ValueKind != JsonValueKind.Object) continue;
                        guide.PowerUps.Add(new NamedInfo { Id = p.Name, Name = Str(o, "name") });
                    }

            Guide = guide;
            Version++;
            Bridge.PublishUnlocks(guide);
            MelonLogger.Msg($"Unlock list read: {guide.Unlocks.Count} unlocks ({(loaded.Count > 0 ? loaded.Count + " loaded" : "all")}), " +
                            $"{guide.Stages.Count} stages, {guide.Characters.Count} characters in {watch.ElapsedMilliseconds} ms.");
        }

        private static UnlockInfo ReadUnlock(string id, JsonElement o)
        {
            var u = new UnlockInfo
            {
                Id = id,
                Description = Str(o, "description"),
                Secret = Bool(o, "mistery"),
                Group = Str(o, "contentGroup"),
                Weapon = Str(o, "weaponToUnlock"),
                Character = Str(o, "characterToUnlock"),
                Characters = Strs(o, "charactersToUnlock"),
                Stage = Str(o, "stageToUnlock"),
                Hyper = Str(o, "hyperToUnlock"),
                Arcana = Str(o, "arcanaToUnlock"),
                Relic = Str(o, "relicToUnlock"),
                PowerUp = Str(o, "powerUpToUnlock"),
                Gold = Int(o, "goldPrize"),
                RequiresCharacter = Str(o, "requiresChar"),
                RequiresStage = Str(o, "requiresStage"),
                RequiresItem = Str(o, "requiresItem"),
                RequiresWeapon = Str(o, "requiresWeapon"),
            };
            if (o.TryGetProperty("skinsToUnlock", out var skins) && skins.ValueKind == JsonValueKind.Array)
            {
                u.Skins = new List<string>();
                foreach (var s in skins.EnumerateArray())
                    if (s.ValueKind == JsonValueKind.Object && Str(s, "character") is string who) u.Skins.Add(who);
                if (u.Skins.Count == 0) u.Skins = null;
            }
            if (o.TryGetProperty("UnlockConditions", out var conds) && conds.ValueKind == JsonValueKind.Array)
            {
                u.Conditions = new List<UnlockCondition>();
                foreach (var c in conds.EnumerateArray())
                {
                    if (c.ValueKind != JsonValueKind.Object) continue;
                    u.Conditions.Add(new UnlockCondition
                    {
                        Type = Str(c, "AchievementUnlockType"),
                        Character = Str(c, "RequiredCharacterType"),
                        Stage = Str(c, "RequiredStageType"),
                        Seconds = (int)Math.Round(Num(c, "RequiredSurvivedSeconds")),
                        Level = Int(c, "RequiredLevel"),
                        Count = Math.Max(Int(c, "RequiredNumEnemiesKilled"), Int(c, "RequiredNumberOfItems")),
                        Weapons = Strs(c, "RequiredWeapons"),
                        EvolvedWeapons = Strs(c, "RequiredEvolvedWeapons"),
                        Items = Strs(c, "RequiredItems"),
                        Enemies = Strs(c, "RequiredEnemyTypes"),
                        Modifiers = Strs(c, "RequiredMofiers"),
                    });
                }
                if (u.Conditions.Count == 0) u.Conditions = null;
            }
            return u;
        }

        private static StageInfo ReadStage(string id, JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Array) return null;
            StageInfo stage = null;
            var enemies = new HashSet<string>();
            var bosses = new HashSet<string>();
            foreach (var entry in value.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) continue;
                if (stage == null)
                {
                    stage = new StageInfo { Id = id, Name = Str(entry, "stageName"), Coffin = Str(entry, "cff") };
                    foreach (var key in new[] { "relics", "relics2", "yellowRelics" })
                        foreach (var r in Strs(entry, key) ?? new List<string>())
                            if (!stage.Relics.Contains(r)) stage.Relics.Add(r);
                    var drops = Strs(entry, "LootTable");
                    stage.Drops = drops != null && drops.Count > 0 ? drops : null;
                }
                foreach (var e in Strs(entry, "enemies") ?? new List<string>()) enemies.Add(e);
                foreach (var b in Strs(entry, "bosses") ?? new List<string>()) bosses.Add(b);
            }
            if (stage == null) return null;
            stage.Enemies = new List<string>(enemies);
            stage.Bosses = new List<string>(bosses);
            return stage;
        }

        private static UnlockProgress ReadProgress()
        {
            var cfg = Unlocks.Options?.Config;
            if (cfg == null) return null;
            var p = new UnlockProgress
            {
                Done = L(cfg.Achievements),
                UnlockedCharacters = L(cfg.UnlockedCharacters),
                BoughtCharacters = L(cfg.BoughtCharacters),
                UnlockedStages = L(cfg.UnlockedStages),
                UnlockedHypers = L(cfg.UnlockedHypers),
                CollectedWeapons = L(cfg.CollectedWeapons),
                CollectedItems = L(cfg.CollectedItems),
                OpenedCoffins = L(cfg.OpenedCoffins),
                Sealed = L(cfg.SealedWeapons),
                SelectedCharacter = cfg.SelectedCharacter.ToString(),
                SelectedStage = cfg.SelectedStage.ToString(),
            };
            if (cfg.KillCount != null) foreach (var kv in cfg.KillCount) p.Kills[kv.Key.ToString()] = kv.Value;
            if (cfg.PickupCount != null) foreach (var kv in cfg.PickupCount) p.Pickups[kv.Key.ToString()] = kv.Value;
            return p;
        }

        private static List<string> L<T>(Il2CppSystem.Collections.Generic.List<T> list)
        {
            var result = new List<string>();
            if (list != null) for (int i = 0; i < list.Count; i++) result.Add(list[i].ToString());
            return result;
        }

        // ---- JSON helpers: the game's data mixes types, so read leniently ----

        /// <summary>Stages, characters and power-ups are arrays of per-level entries; the first one describes it.</summary>
        private static JsonElement First(JsonElement v)
        {
            if (v.ValueKind != JsonValueKind.Array) return v;
            foreach (var e in v.EnumerateArray()) return e;
            return default;
        }

        private static string Str(JsonElement o, string name)
        {
            if (!o.TryGetProperty(name, out var v)) return null;
            switch (v.ValueKind)
            {
                case JsonValueKind.String: var s = v.GetString(); return string.IsNullOrEmpty(s) ? null : s;
                case JsonValueKind.Number: return v.GetRawText();
                default: return null;
            }
        }

        private static List<string> Strs(JsonElement o, string name)
        {
            if (!o.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array) return null;
            var list = new List<string>();
            foreach (var e in v.EnumerateArray())
                if (e.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(e.GetString())) list.Add(e.GetString());
            return list;
        }

        private static double Num(JsonElement o, string name) =>
            o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : 0;

        private static int Int(JsonElement o, string name)
        {
            var d = Num(o, name);
            return d > int.MaxValue ? int.MaxValue : (int)Math.Round(d);
        }

        private static bool Bool(JsonElement o, string name) =>
            o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    }
}
