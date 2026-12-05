using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using MelonLoader;
using CharacterController = Il2CppVampireSurvivors.Objects.Characters.CharacterController;

namespace EvolutionHelper
{
    /// <summary>
    /// What the mod says about a choice on the level-up cards and the Arma Dio / Candybox grid, from the priority picks,
    /// the items lying on the stage and the free weapon / passive slots.
    /// </summary>
    internal static class Advice
    {
        /// <summary>A reason not to take a choice: "LAST WEAPON SLOT" + "keep it for Pentagram (Gorgeous Moon)".</summary>
        internal sealed class Warning
        {
            public string Head;
            public string Text;
            /// <summary>For the grid's small cells: "Last slot: keep it for Pentagram (Gorgeous Moon)", and the shortest
            /// form for when that doesn't fit ("Last slot").</summary>
            public string Cell;
            public string Short;
        }

        private static IntPtr _loggedFor;

        /// <summary>How many weapons and passives the character can carry (0 when it can't be read).</summary>
        public static SlotLimits Limits(CharacterController player)
        {
            var limits = new SlotLimits();
            if (player == null) return limits;
            try
            {
                // The property may or may not include the bonus (extra slots): take whichever is more.
                limits.Weapons = Math.Max(player.MaxWeaponCount, player._maxWeaponCount + player.MaxWeaponBonus);
                limits.Passives = Math.Max(player.MaxAccessoryCount, player._maxAccessoryCount + player.MaxAccessoryBonus);
                if (_loggedFor != player.Pointer)
                {
                    _loggedFor = player.Pointer;
                    MelonLogger.Msg($"Slots: {limits.Weapons} weapons (field {player._maxWeaponCount}, bonus {player.MaxWeaponBonus}), " +
                                    $"{limits.Passives} passives (field {player._maxAccessoryCount}, bonus {player.MaxAccessoryBonus}); " +
                                    $"holding {player.WeaponsManager?.ActiveEquipment?.Count} weapons, {player.AccessoriesManager?.ActiveEquipment?.Count} passives");
                }
            }
            catch (Exception ex) { CardAnnotator.LogOnce("Reading the slot limits failed: " + ex.Message); }
            return limits;
        }

        /// <summary>The priority picks that can still be made: one that needs a slot that's no longer there, or a piece
        /// that can't show up this run (a Metaglio on a stage without one), stops lighting up its ingredients.</summary>
        public static HashSet<string> Priorities(CatalogIndex idx, Dictionary<string, HeldItem> held, CharacterController player) =>
            SlotLogic.Reachable(idx, PriorityPicks.Ids, held, FloorItems.CurrentIds, Limits(player), GameState.AvailabilityNow(idx, held));

        /// <summary>Why not to take <paramref name="offered"/>, if anything: it's lying on the stage (new: it would take
        /// a slot; held: the copies there max it, so this level is lost), and/or it would take a slot the priority picks
        /// (or, when slots run short, the weapons and passives you hold or that lie on the stage) still need.</summary>
        public static List<Warning> For(CatalogIndex idx, string offered, Dictionary<string, HeldItem> held, CharacterController player,
                                        HashSet<string> priorities, Availability availability)
        {
            var list = new List<Warning>();
            if (idx == null || offered == null) return list;
            if (FloorLogic.SuggestSkip(idx, offered, held, FloorItems.CurrentIds, priorities))
                list.Add(new Warning { Head = "ON THIS STAGE", Text = "pick it up there instead", Cell = "On stage: skip it", Short = "On stage" });
            int copies = FloorItems.Copies(offered);
            if (FloorLogic.LevelWasted(idx, offered, held, copies, priorities))
                list.Add(new Warning
                {
                    Head = "ON THIS STAGE",
                    // One line on the card with the head and its mark (about 60 characters fit).
                    Text = copies == 1 ? "the one there maxes it, pick that up instead" : $"the {copies} there max it, pick those up instead",
                    Cell = "On stage: it maxes it",
                    Short = "On stage",
                });
            var slot = SlotLogic.Warning(idx, offered, held, FloorItems.CurrentIds, priorities, Limits(player), availability);
            if (slot != null)
                list.Add(new Warning
                {
                    Head = SlotLogic.Headline(slot),
                    Text = SlotLogic.Detail(idx, slot),
                    Cell = (slot.Free == 1 ? "Last slot: " : slot.Free + " slots left: ") + SlotLogic.Detail(idx, slot),
                    Short = slot.Free == 1 ? "Last slot" : slot.Free + " slots left",
                });
            return list;
        }

        public static bool Same(List<Warning> a, List<Warning> b)
        {
            int na = a == null ? 0 : a.Count, nb = b == null ? 0 : b.Count;
            if (na != nb) return false;
            for (int i = 0; i < na; i++)
                if (a[i].Head != b[i].Head || a[i].Text != b[i].Text) return false;
            return true;
        }
    }
}
