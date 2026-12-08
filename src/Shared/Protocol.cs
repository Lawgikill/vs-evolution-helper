using System;
using System.Collections.Generic;
using System.Globalization;

// Shared between the mod (net6.0, inside the game) and the companion app (net48).
// Keep to plain properties and List<T> so both System.Text.Json and JavaScriptSerializer handle it.
namespace EvolutionHelper.Shared
{
    public static class PipeInfo
    {
        /// <summary>Local named pipe: the app is the server, the mod connects as a client.</summary>
        public const string Name = "VSEvolutionHelper.v1";
    }

    /// <summary>
    /// Commands from the companion to the mod (the pipe only carries the mod's messages): a one-line file next to the
    /// companion's settings, "command ticks" (ticks = when it was given, UTC). The mod carries it out within a quarter
    /// second and deletes the file; a command older than a few seconds is ignored, so one left behind while the game
    /// was closed can't act later.
    /// </summary>
    public static class CompanionCommands
    {
        public const string FileName = "command.txt";
        public const string Pause = "pause";
        public const string Resume = "resume";
        /// <summary>"minimap:on=1,width=300,opacity=0.9,zoom=1": every minimap setting at once (sliders send often, and the
        /// file only keeps the latest command).</summary>
        public const string Minimap = "minimap";
        public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(5);

        public static string Format(string command, DateTime utc) => command + " " + utc.Ticks.ToString(CultureInfo.InvariantCulture);

        public static string MinimapCommand(MinimapState m) =>
            Minimap + ":on=" + (m.On ? "1" : "0") + ",width=" + F(m.Width) + ",opacity=" + F(m.Opacity) + ",zoom=" + F(m.Zoom);

        /// <summary>The settings in a <see cref="MinimapCommand"/>; null if it isn't one.</summary>
        public static MinimapState ParseMinimap(string command)
        {
            if (command == null || !command.StartsWith(Minimap + ":", StringComparison.Ordinal)) return null;
            var m = new MinimapState { On = true, Width = 300f, Opacity = 0.9f, Zoom = 1f };
            foreach (var pair in command.Substring(Minimap.Length + 1).Split(','))
            {
                var kv = pair.Split('=');
                if (kv.Length != 2 || !float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) continue;
                switch (kv[0])
                {
                    case "on": m.On = v != 0f; break;
                    case "width": m.Width = v; break;
                    case "opacity": m.Opacity = v; break;
                    case "zoom": m.Zoom = v; break;
                }
            }
            return m;
        }

        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        public static bool TryParse(string text, out string command, out DateTime utc)
        {
            command = null;
            utc = DateTime.MinValue;
            var parts = (text ?? "").Trim().Split(' ');
            if (parts.Length != 2 || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)) return false;
            if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks) return false;
            command = parts[0];
            utc = new DateTime(ticks, DateTimeKind.Utc);
            return true;
        }
    }

    public static class MessageTypes
    {
        public const string Hello = "hello";
        public const string Catalog = "catalog";
        public const string State = "state";
        public const string Ping = "ping";
        /// <summary>The unlock list and what stages and characters hold (changes when game data loads).</summary>
        public const string Unlocks = "unlocks";
        /// <summary>The player's progress from the save (small; sent whenever it changes).</summary>
        public const string Progress = "progress";
    }

    /// <summary>One line of JSON on the pipe.</summary>
    public sealed class Message
    {
        public string Type { get; set; }
        public string ModVersion { get; set; }
        public string GameVersion { get; set; }
        public Catalog Catalog { get; set; }
        public LiveState State { get; set; }
        public UnlockGuide Unlocks { get; set; }
        public UnlockProgress Progress { get; set; }
    }

    /// <summary>A weapon or passive item, as the game's data describes it.</summary>
    public sealed class ItemInfo
    {
        public string Id { get; set; }          // WeaponType enum name, e.g. "WHIP"
        public string Name { get; set; }        // localized display name
        public string Description { get; set; }
        public bool Passive { get; set; }
        public bool Evolved { get; set; }
        public int MaxLevel { get; set; }
        public string Group { get; set; }       // ContentGroupType: BASE, MOONSPELL, FOSCARI, ...
        public bool Hidden { get; set; }
        /// <summary>Never offered on level-ups (the game's isSpecialOnly): found lying on some stages (Metaglio Left,
        /// Silver Ring), dropped (Weapon Power-Up) or sold by a merchant. See <see cref="FloorOnly"/>.</summary>
        public bool SpecialOnly { get; set; }
    }

    /// <summary>An evolution or union: hold every ingredient (NeedMax ones at max level) and open a chest.</summary>
    public sealed class RecipeInfo
    {
        public string Result { get; set; }
        public List<string> Ingredients { get; set; } = new List<string>();
        public List<string> NeedMax { get; set; } = new List<string>();
    }

    public sealed class Catalog
    {
        public int Schema { get; set; } = 1;
        public string GameVersion { get; set; }
        public List<ItemInfo> Items { get; set; } = new List<ItemInfo>();
        public List<RecipeInfo> Recipes { get; set; } = new List<RecipeInfo>();
        /// <summary>
        /// Items unlocked in the save and not sealed (incl. DLC content switched off), or null if unknown: what decides
        /// whether an evolution can be made at all, outside a run.
        /// </summary>
        public List<string> Unlocked { get; set; }
        /// <summary>Changes whenever the mod writes a new icon export (see IconFiles).</summary>
        public string IconsVersion { get; set; }
    }

    /// <summary>
    /// Item icons exported by the mod for the app: %LOCALAPPDATA%\VSEvolutionHelper\icons\icons.json plus one raw
    /// RGBA file per texture sheet (8-byte header: width, height as little-endian ints; rows top to bottom).
    /// </summary>
    public sealed class IconIndex
    {
        public string Version { get; set; }
        public List<IconSheet> Sheets { get; set; } = new List<IconSheet>();
        public List<IconRect> Icons { get; set; } = new List<IconRect>();
    }

    public sealed class IconSheet
    {
        public string File { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    /// <summary>Where an item's icon sits in a sheet, in pixels from the top-left.</summary>
    public sealed class IconRect
    {
        public string Id { get; set; }
        public int Sheet { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }
    }

    public sealed class HeldItem
    {
        public string Id { get; set; }
        public int Level { get; set; }
        public int MaxLevel { get; set; }
        public bool IsMax { get; set; }
    }

    public sealed class LiveState
    {
        public bool InRun { get; set; }
        public string Character { get; set; }
        /// <summary>The stage's name, as the game shows it ("Mad Forest").</summary>
        public string Stage { get; set; }
        /// <summary>The game's id for the stage ("BONEZONE"); null from older mods.</summary>
        public string StageId { get; set; }
        public List<HeldItem> Held { get; set; } = new List<HeldItem>();
        /// <summary>How many weapons / passives the character can carry (0 = unknown, e.g. an older mod).</summary>
        public int MaxWeapons { get; set; }
        public int MaxPassives { get; set; }
        public bool LevelUpOpen { get; set; }
        /// <summary>Weapon/passive ids currently offered on the level-up screen, in card order.</summary>
        public List<string> Offered { get; set; } = new List<string>();
        /// <summary>The weapon or passive on the "Weapon Found!" screen, or null when it isn't open.</summary>
        public string Found { get; set; }
        /// <summary>Weapons and passives lying on the stage (not yet picked up), with which way and how far.</summary>
        public List<FloorItem> FloorItems { get; set; }
        /// <summary>The minimap's settings (also outside runs, so the companion's Minimap tab can show them).</summary>
        public MinimapState Minimap { get; set; }
        /// <summary>The run is held by the quick pause (P in the game, or the companion's Pause button).</summary>
        public bool QuickPaused { get; set; }
        /// <summary>A quick pause would work right now (in a run, and nothing else has paused the game).</summary>
        public bool CanQuickPause { get; set; }
        /// <summary>What an open pick-any-one screen offers (Arma Dio: any passive; Candybox: any weapon), in the game's
        /// order, or null when none is open.</summary>
        public List<string> PickOffered { get; set; }
        /// <summary>
        /// Items that can be offered this run (the game's weighted level-up store: unlocked, not banished or sealed,
        /// allowed for this stage and character), or null if unknown.
        /// </summary>
        public List<string> Pool { get; set; }
        /// <summary>What was banished this run (on level-ups), in the order it happened; null from older mods.</summary>
        public List<string> Banished { get; set; }
    }

    /// <summary>
    /// The banishes of the last few runs, newest first: %LOCALAPPDATA%\VSEvolutionHelper\banished.json. The mod writes it
    /// as a run goes (so it's kept even when the companion isn't open); the companion only reads it.
    /// </summary>
    public sealed class BanishLog
    {
        public const string FileName = "banished.json";
        public const int MaxRuns = 50;
        public int Schema { get; set; } = 1;
        public List<BanishedRun> Runs { get; set; } = new List<BanishedRun>();
    }

    public sealed class BanishedRun
    {
        /// <summary>When the run started, UTC, round-trip format ("o").</summary>
        public string Started { get; set; }
        public string Character { get; set; }
        /// <summary>The stage's name, as the game shows it.</summary>
        public string Stage { get; set; }
        /// <summary>Weapon and passive ids, in the order they were banished.</summary>
        public List<string> Banished { get; set; } = new List<string>();
    }

    /// <summary>A weapon or passive lying on the stage. Rounded, so it only changes when the answer does.</summary>
    public sealed class FloorItem
    {
        public string Id { get; set; }
        /// <summary>Which way it is from you: one of → ↗ ↑ ↖ ← ↙ ↓ ↘.</summary>
        public string Direction { get; set; }
        /// <summary>How far, in screens of the game's view (to the nearest half); 0 when unknown.</summary>
        public float Screens { get; set; }
        /// <summary>It's in view right now.</summary>
        public bool OnScreen { get; set; }
    }

    /// <summary>The in-game minimap's settings, kept by the mod (the M key and its +/- buttons change them too).</summary>
    public sealed class MinimapState
    {
        public bool On { get; set; }
        /// <summary>Width in the game's UI units (300 by default).</summary>
        public float Width { get; set; }
        /// <summary>0 to 1.</summary>
        public float Opacity { get; set; }
        /// <summary>The game's map zoom factor: bigger shows more of the map (1 = the game's default).</summary>
        public float Zoom { get; set; }
        /// <summary>The game's limits for <see cref="Zoom"/>: closest and widest.</summary>
        public float ZoomMin { get; set; }
        public float ZoomMax { get; set; }
        /// <summary>A minimap is on screen right now (in a run, with the map).</summary>
        public bool Shown { get; set; }
    }

    // ---- Unlocks ("achievements" in the game's data) ------------------------------------------------------------

    /// <summary>
    /// The game's unlock list plus what the stages and characters hold, read from the game's data so DLCs and game
    /// updates are covered. The player's progress travels separately (<see cref="UnlockProgress"/>).
    /// </summary>
    public sealed class UnlockGuide
    {
        public int Schema { get; set; } = 1;
        public List<UnlockInfo> Unlocks { get; set; } = new List<UnlockInfo>();
        public List<StageInfo> Stages { get; set; } = new List<StageInfo>();
        public List<CharacterInfo> Characters { get; set; } = new List<CharacterInfo>();
        /// <summary>Relics and pickups (the game's ItemType), for names and where they come from.</summary>
        public List<NamedInfo> Items { get; set; } = new List<NamedInfo>();
        public List<NamedInfo> Arcanas { get; set; } = new List<NamedInfo>();
        public List<NamedInfo> PowerUps { get; set; } = new List<NamedInfo>();
    }

    public sealed class NamedInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>Items: dropped by light sources (Floor Chicken, Little Clover...) rather than placed on a map.</summary>
        public bool Drop { get; set; }
        /// <summary>Arcanas: the number the unlock list refers to them by.</summary>
        public string Number { get; set; }
    }

    /// <summary>One entry of the game's unlock list: what to do, what it gives, and what it needs first.</summary>
    public sealed class UnlockInfo
    {
        public string Id { get; set; }
        /// <summary>The game's own wording, e.g. "Survive 5 minutes with Gennaro." (may be empty or "___").</summary>
        public string Description { get; set; }
        /// <summary>Hidden in the game's list until done (coffins, secrets).</summary>
        public bool Secret { get; set; }
        public string Group { get; set; }

        // Rewards
        public string Weapon { get; set; }
        public string Character { get; set; }
        public List<string> Characters { get; set; }
        public string Stage { get; set; }
        public string Hyper { get; set; }
        public string Arcana { get; set; }
        public string Relic { get; set; }
        public string PowerUp { get; set; }
        public int Gold { get; set; }
        /// <summary>Characters that get a new skin.</summary>
        public List<string> Skins { get; set; }

        // Needed before it can be done at all
        public string RequiresCharacter { get; set; }
        public string RequiresStage { get; set; }
        public string RequiresItem { get; set; }
        public string RequiresWeapon { get; set; }

        /// <summary>What the game checks; null when it checks this one in its own code (only the description says).</summary>
        public List<UnlockCondition> Conditions { get; set; }
    }

    /// <summary>One part of an unlock's requirement, as the game's data describes it (Type = AchievementUnlockType).</summary>
    public sealed class UnlockCondition
    {
        public string Type { get; set; }
        public string Character { get; set; }
        public string Stage { get; set; }
        public int Seconds { get; set; }
        public int Level { get; set; }
        /// <summary>Enemies to defeat, or items to find.</summary>
        public int Count { get; set; }
        public List<string> Weapons { get; set; }
        public List<string> EvolvedWeapons { get; set; }
        public List<string> Items { get; set; }
        public List<string> Enemies { get; set; }
        public List<string> Modifiers { get; set; }
    }

    public sealed class StageInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>Whose coffin is hidden here.</summary>
        public string Coffin { get; set; }
        /// <summary>Relics placed on the map.</summary>
        public List<string> Relics { get; set; } = new List<string>();
        /// <summary>Every enemy type that spawns here, and the bosses.</summary>
        public List<string> Enemies { get; set; } = new List<string>();
        public List<string> Bosses { get; set; } = new List<string>();
        /// <summary>What light sources drop here; null means the game's usual drops.</summary>
        public List<string> Drops { get; set; }
    }

    public sealed class CharacterInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>Just the name descriptions use, e.g. "Gennaro" (Name is "Gennaro Belpaese").</summary>
        public string FirstName { get; set; }
        public string StartingWeapon { get; set; }
        /// <summary>Weapons only this character can get.</summary>
        public List<string> ExtraWeapons { get; set; }
        public int Price { get; set; }
    }

    /// <summary>The player's progress, from the save.</summary>
    public sealed class UnlockProgress
    {
        /// <summary>Unlocks done (achievement ids).</summary>
        public List<string> Done { get; set; } = new List<string>();
        public List<string> UnlockedCharacters { get; set; } = new List<string>();
        public List<string> BoughtCharacters { get; set; } = new List<string>();
        public List<string> UnlockedStages { get; set; } = new List<string>();
        public List<string> UnlockedHypers { get; set; } = new List<string>();
        /// <summary>Weapons and items found at least once (the Collection).</summary>
        public List<string> CollectedWeapons { get; set; } = new List<string>();
        public List<string> CollectedItems { get; set; } = new List<string>();
        public List<string> OpenedCoffins { get; set; } = new List<string>();
        /// <summary>Lifetime totals per enemy type and per pickup.</summary>
        public Dictionary<string, int> Kills { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> Pickups { get; set; } = new Dictionary<string, int>();
        /// <summary>Weapons and passives sealed in the Collection (not DLC content switched off); null from older mods.</summary>
        public List<string> Sealed { get; set; }
        /// <summary>What the character and stage screens last had selected.</summary>
        public string SelectedCharacter { get; set; }
        public string SelectedStage { get; set; }
    }
}
