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
            var gm = GM.Core;
            if (gm == null) return state;
            var player = MainPlayer();
            if (player == null) return state;

            state.InRun = true;
            state.Held = Held(player);
            state.Character = CharacterName(player);
            state.LevelUpOpen = gm.IsLevelUpPageOpen;
            if (state.LevelUpOpen) state.Offered = CardAnnotator.OfferedIds();
            return state;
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
