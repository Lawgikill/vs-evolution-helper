using System.Collections.Generic;
using System.Linq;
using EvolutionHelper.Shared;

namespace VSEvolutionHelper.UI
{
    /// <summary>
    /// Weapon and passive slots in the current run (set by the Live tab from each update): which priority picks can't be
    /// made anymore for lack of a slot, and whether a choice would take a slot they still need. Outside a run, or with
    /// a mod that doesn't send the limits, nothing is out of reach and nothing is warned about.
    /// </summary>
    internal static class RunSlots
    {
        private static CatalogIndex _idx;
        private static Dictionary<string, HeldItem> _held = new Dictionary<string, HeldItem>();
        private static Availability _availability;

        public static SlotLimits Limits { get; private set; } = new SlotLimits();

        /// <summary>Weapons / passives that can't come anymore: every slot of their kind is taken.</summary>
        public static HashSet<string> Shut { get; private set; } = new HashSet<string>();

        /// <summary>Priority picks out of reach: id → why ("no weapon slot left for Pentagram").</summary>
        public static Dictionary<string, string> OutOfReach { get; private set; } = new Dictionary<string, string>();

        /// <summary>The priority picks that can still be made (all of them outside a run), keeping the whole list for
        /// Arma Dio.</summary>
        public static ReachablePicks Priorities =>
            new ReachablePicks(PriorityStore.Ids.Where(id => !OutOfReach.ContainsKey(id)), PriorityStore.Ids);

        public static void Set(CatalogIndex idx, LiveState state, Availability availability)
        {
            bool live = idx != null && state != null && state.InRun;
            _idx = live ? idx : null;
            _held = live ? EvolutionLogic.HeldMap(state.Held) : new Dictionary<string, HeldItem>();
            _availability = availability;
            Limits = live ? new SlotLimits { Weapons = state.MaxWeapons, Passives = state.MaxPassives } : new SlotLimits();
            OutOfReach = live ? SlotLogic.OutOfReach(idx, PriorityStore.Ids.ToList(), _held, StageItems.Ids, Limits, availability) : new Dictionary<string, string>();
            Shut = live ? SlotLogic.Shut(idx, _held, StageItems.Ids, Limits) : new HashSet<string>();
        }

        /// <summary>Taking <paramref name="offered"/> would leave too few slots for what the priority picks, or the
        /// weapons and passives you hold or that lie on the stage, still need (see <see cref="SlotLogic.Warning"/>).</summary>
        public static SlotWarning Warning(string offered) =>
            _idx == null ? null : SlotLogic.Warning(_idx, offered, _held, StageItems.Ids, Priorities, Limits, _availability);

        /// <summary>"Last weapon slot: keep it for Pentagram (Gorgeous Moon)" when the priority picks and what your
        /// build needs to evolve take every free slot of a kind (null if not), for the build's Weapons / Passives line.</summary>
        public static string Squeeze(bool passive)
        {
            if (_idx == null) return null;
            var w = SlotLogic.Squeeze(_idx, _held, StageItems.Ids, Priorities, Limits, _availability, passive, build: true);
            return w == null ? null : SlotLogic.Sentence(_idx, w);
        }

        /// <summary>A passive slot is free (true outside a run, or when the limits aren't known).</summary>
        public static bool PassiveSlotFree => _idx == null || SlotLogic.Free(_idx, _held, Limits, true) != 0;

        /// <summary>"5/6", or null if the limit isn't known.</summary>
        public static string Count(bool passive)
        {
            int max = Limits.Of(passive);
            if (_idx == null || max <= 0) return null;
            return $"{_held.Keys.Count(id => _idx.IsPassive(id) == passive)}/{max}";
        }
    }
}
