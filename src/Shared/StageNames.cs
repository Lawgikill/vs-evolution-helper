// Stage names as the game's stage screen shows them, where its stage data says something else.
// Shared by the mod (the stage you're playing, on the Live tab) and the app (the Unlocks tab).
namespace EvolutionHelper.Shared
{
    public static class StageNames
    {
        /// <summary>The Ode to Castlevania stage's data calls it "Castle Dracula"; the stage screen says "Ode to Castlevania".</summary>
        public const string Castlevania = "TP_CASTLE";

        /// <summary>The name to show for stage <paramref name="id"/>, whose data name is <paramref name="name"/>.</summary>
        public static string Display(string id, string name) => id == Castlevania ? "Ode to Castlevania" : name;
    }
}
