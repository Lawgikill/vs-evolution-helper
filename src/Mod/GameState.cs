using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using Il2CppVampireSurvivors.Framework;
using Il2CppVampireSurvivors.Objects;
using CharacterController = Il2CppVampireSurvivors.Objects.Characters.CharacterController;

namespace EvolutionHelper
{
    /// <summary>Reads the current run from the game (main thread only).</summary>
    internal static class GameState
    {
        private static IntPtr _namedPlayer;
        private static string _characterName;

        public static CharacterController MainPlayer()
        {
            var gm = GM.Core;
            if (gm == null) return null;
            var mains = gm.MainPlayers;
            if (mains != null && mains.Count > 0) return mains[0];
            var all = gm.AllPlayers;
            return all != null && all.Count > 0 ? all[0] : null;
        }

        public static List<HeldItem> Held(CharacterController c)
        {
            var held = new List<HeldItem>();
            if (c == null) return held;
            void Add(EquipmentManager m)
            {
                var list = m?.ActiveEquipment;
                if (list == null) return;
                for (int i = 0; i < list.Count; i++)
                {
                    var e = list[i];
                    if (e == null) continue;
                    held.Add(new HeldItem { Id = e.Type.ToString(), Level = e.Level, MaxLevel = e.LevelsNumber, IsMax = e.IsMaxLevel() });
                }
            }
            Add(c.WeaponsManager);
            Add(c.AccessoriesManager);
            return held;
        }

        public static Dictionary<string, HeldItem> HeldMap(CharacterController c) => EvolutionLogic.HeldMap(Held(c));

        public static LiveState Capture()
        {
            var state = new LiveState();
            try { state.Minimap = Minimap.State(); } catch { }
            var gm = GM.Core;
            if (gm == null) return state;
            var player = MainPlayer();
            if (player == null) return state;

            state.InRun = true;
            state.QuickPaused = QuickPause.Paused;
            state.CanQuickPause = QuickPause.Paused || QuickPause.CanPauseNow(gm);
            state.Held = Held(player);
            var limits = Advice.Limits(player);
            state.MaxWeapons = limits.Weapons;
            state.MaxPassives = limits.Passives;
            state.Character = CharacterName(player);
            state.Stage = StageName(gm);
            state.StageId = StageId(gm);
            try { state.FloorItems = FloorItems.Read(gm, player); } catch (Exception ex) { CardAnnotator.LogOnce("Reading the stage's floor items failed: " + ex.Message); }
            state.LevelUpOpen = gm.IsLevelUpPageOpen;
            if (state.LevelUpOpen) state.Offered = CardAnnotator.OfferedIds();
            try { Screens.Fill(state); } catch (Exception ex) { CardAnnotator.LogOnce("Reading the pick screens failed: " + ex.Message); }
            state.Pool = Unlocks.Pool();
            return state;
        }

        /// <summary>
        /// What can still be had right now: held items plus the run's store. Items on the level-up screen count too
        /// (the game may hold offered items out of the store while they're on screen).
        /// </summary>
        public static Availability AvailabilityNow(CatalogIndex idx, Dictionary<string, HeldItem> held, IEnumerable<string> onScreen = null)
        {
            if (idx == null) return Availability.Everything;
            var pool = Unlocks.Pool();
            // Items only found lying on some stages (Metaglio Left) come from this stage or a pick screen; so do the choices
            // on screen (the game may hold them out of its store meanwhile).
            var extra = new List<string>(FloorItems.CurrentIds);
            if (onScreen != null) extra.AddRange(onScreen);
            // Nothing new of a kind whose slots are all taken can come (except what's lying on the stage).
            var limits = Advice.Limits(MainPlayer());
            var shut = SlotLogic.Shut(idx, held, FloorItems.CurrentIds, limits);
            return Availability.ForRun(idx, held?.Keys, pool, idx.Catalog.Unlocked)
                .WithoutFloorOnly(idx, held?.Keys)
                .With(idx, extra)
                .Without(idx, shut)
                .WithRoom(idx, held, FloorItems.CurrentIds, limits);
        }

        /// <summary>The game's id for the stage being played ("BONEZONE"), or null outside a run.</summary>
        public static string StageId(Il2CppVampireSurvivors.Framework.GameManager gm)
        {
            try
            {
                var stage = gm?.Stage;
                return stage == null ? null : stage.StageType.ToString();
            }
            catch { return null; }
        }

        private static string StageName(Il2CppVampireSurvivors.Framework.GameManager gm)
        {
            try
            {
                var stage = gm.Stage;
                if (stage == null) return null;
                var name = stage.ActiveStageData?.stageName;
                var id = stage.StageType.ToString();
                return StageNames.Display(id, string.IsNullOrWhiteSpace(name) ? id : name.Trim());
            }
            catch { return null; }
        }

        private static string CharacterName(CharacterController c)
        {
            if (c.Pointer == _namedPlayer) return _characterName;
            _namedPlayer = c.Pointer;
            _characterName = null;
            try
            {
                var data = c.CurrentCharacterData;
                if (data != null)
                {
                    try { _characterName = data.GetFullName(c.CharacterType); } catch { }
                    if (string.IsNullOrWhiteSpace(_characterName)) _characterName = data.charName;
                }
            }
            catch { }
            _characterName = string.IsNullOrWhiteSpace(_characterName) ? null : _characterName.Trim();
            return _characterName;
        }
    }
}
