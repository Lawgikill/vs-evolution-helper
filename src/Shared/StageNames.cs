// Stage names as the game's stage screen shows them, where its stage data says something else.
// Shared by the mod (the stage you're playing, on the Live tab) and the app (the Unlocks tab).
namespace EvolutionHelper.Shared
{
    public static class StageNames
    {
        /// <summary>The Ode to Castlevania stage's data calls it "Castle Dracula"; the stage screen says "Ode to Castlevania".</summary>
        public const string Castlevania = "TP_CASTLE";
        /// <summary>Operation Guns' first stage. Its data calls it "Hectic Highway" (the other stage's name); unlock
        /// descriptions say "Galuga Jungle" (its coffin, map and bosses).</summary>
        public const string Galuga = "FB_GALUGA";
        /// <summary>Operation Guns' racing stage. Its data calls it "A highway".</summary>
        public const string Highway = "FB_HIGHWAY";

        /// <summary>The name to show for stage <paramref name="id"/>, whose data name is <paramref name="name"/>.</summary>
        public static string Display(string id, string name)
        {
            switch (id)
            {
                case Castlevania: return "Ode to Castlevania";
                case Galuga: return "Neo Galuga";
                case Highway: return "Hectic Highway";
                default: return name;
            }
        }

        /// <summary>The names unlock descriptions use for the stage (its data name, unless that's wrong).</summary>
        public static string[] InDescriptions(string id, string name)
        {
            switch (id)
            {
                case Galuga: return new[] { "Galuga Jungle", "Neo Galuga" };
                case Highway: return new[] { "Hectic Highway" };
                default: return new[] { name };
            }
        }
    }
}
