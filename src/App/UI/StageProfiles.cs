using System;
using System.Collections.Generic;
using System.Linq;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;

namespace VSEvolutionHelper.UI
{
    /// <summary>Stage names and choices for the priority picks' stage profiles (from the mod's unlock list).</summary>
    internal static class StageProfiles
    {
        /// <summary>As the stage screen shows it ("The Bone Zone"); the id, prettified, if the game hasn't said.</summary>
        public static string Name(Session session, string stageId)
        {
            var data = session?.Unlocks?.Stages?.FirstOrDefault(s => s?.Id == stageId)?.Name;
            if (string.IsNullOrWhiteSpace(data))
            {
                // The stage being played names itself even before the unlock list arrives.
                var state = session?.State;
                if (state != null && state.StageId == stageId && !string.IsNullOrWhiteSpace(state.Stage)) return state.Stage;
                data = CatalogIndex.Prettify(stageId);
            }
            return StageNames.Display(stageId, data.Trim());
        }

        /// <summary>
        /// Stages that can get a profile: the ones you've unlocked (all named ones if the save isn't known), minus those
        /// that have one already, by name.
        /// </summary>
        public static List<KeyValuePair<string, string>> Choices(Session session)
        {
            var have = new HashSet<string>(PriorityStore.Profiles);
            var unlocked = session?.Progress?.UnlockedStages;
            var known = unlocked != null && unlocked.Count > 0 ? new HashSet<string>(unlocked) : null;
            return (session?.Unlocks?.Stages ?? new List<StageInfo>())
                .Where(s => s?.Id != null && !have.Contains(s.Id) && !string.IsNullOrWhiteSpace(s.Name))
                .Where(s => known != null ? known.Contains(s.Id) : !s.Id.EndsWith("_TEST", StringComparison.Ordinal))
                .Select(s => new KeyValuePair<string, string>(s.Id, StageNames.Display(s.Id, s.Name.Trim())))
                .OrderBy(kv => kv.Value, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
    }
}
