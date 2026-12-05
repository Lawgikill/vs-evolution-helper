namespace EvolutionHelper.Shared
{
    /// <summary>Character names as the character selection screen shows them, where the game's data says more.</summary>
    public static class CharacterNames
    {
        /// <summary>Operation Guns' Bahamut: the data says "Colonel Bahamut", the character selection screen (and its
        /// alphabetical order) just "Bahamut".</summary>
        public const string Bahamut = "FB_COLONEL";

        /// <summary>The name to show for character <paramref name="id"/>, whose data name is <paramref name="name"/>.</summary>
        public static string Display(string id, string name) => id == Bahamut ? "Bahamut" : name;
    }
}
