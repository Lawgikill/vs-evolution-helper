using System.Collections.Generic;

// Shared between the mod (net6.0, inside the game) and the companion app (net48).
// Keep to plain properties and List<T> so both System.Text.Json and JavaScriptSerializer handle it.
namespace EvolutionHelper.Shared
{
    public static class PipeInfo
    {
        /// <summary>Local named pipe: the app is the server, the mod connects as a client.</summary>
        public const string Name = "VSEvolutionHelper.v1";
    }

    public static class MessageTypes
    {
        public const string Hello = "hello";
        public const string Catalog = "catalog";
        public const string State = "state";
        public const string Ping = "ping";
    }

    /// <summary>One line of JSON on the pipe.</summary>
    public sealed class Message
    {
        public string Type { get; set; }
        public string ModVersion { get; set; }
        public string GameVersion { get; set; }
        public Catalog Catalog { get; set; }
        public LiveState State { get; set; }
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
        public List<HeldItem> Held { get; set; } = new List<HeldItem>();
        public bool LevelUpOpen { get; set; }
        /// <summary>Weapon/passive ids currently offered on the level-up screen, in card order.</summary>
        public List<string> Offered { get; set; } = new List<string>();
    }
}
