using System;
using Il2CppVampireSurvivors.Framework;
using MelonLoader;
using UnityEngine;

namespace EvolutionHelper
{
    /// <summary>
    /// P (or the Pause key) freezes the run where it is, without the pause screen: the game's own PauseGame(), which
    /// its pause menu calls before it shows its page. Press again to carry on. Not in online co-op (the other players
    /// would go out of sync). If you open the pause menu meanwhile, resuming from it resumes the run as usual.
    /// </summary>
    internal static class QuickPause
    {
        private static bool _paused;
        private static GUIStyle _style;
        private static GUIContent _content;

        public static bool Paused => _paused;

        public static void Toggle()
        {
            var gm = GM.Core;
            if (gm == null || GameState.MainPlayer() == null) return;
            if (_paused)
            {
                _paused = false;
                if (gm.IsPaused && !gm.IsInPauseGameState) gm.ResumeGame();
                MelonLogger.Msg("Quick pause: resumed");
                return;
            }
            if (!CanPauseNow(gm))
            {
                MelonLogger.Msg($"Quick pause: not now (paused {gm.IsPaused}, pause menu {gm.IsInPauseGameState}, level-up {gm.IsLevelUpPageOpen}, " +
                                $"can pause {gm.CanPause}, online {gm.IsOnlineMultiplayer})");
                return;
            }
            gm.PauseGame();
            _paused = true;
            MelonLogger.Msg("Quick pause: paused");
        }

        /// <summary>
        /// Whether a quick pause would work now: nothing else has paused the game, not online. CanPause is the game's
        /// own "not right now" (false for a while as a run starts).
        /// </summary>
        public static bool CanPauseNow(GameManager gm) =>
            gm != null && !gm.IsPaused && !gm.IsInPauseGameState && !gm.IsLevelUpPageOpen && gm.CanPause && !gm.IsOnlineMultiplayer;

        /// <summary>The companion's Pause / Resume button.</summary>
        public static void Set(bool pause)
        {
            if (pause != _paused) Toggle();
        }

        /// <summary>Every frame: forget our pause if the game carried on by itself (resumed from the pause menu, run ended).</summary>
        public static void Tick()
        {
            if (!_paused) return;
            var gm = GM.Core;
            if (gm == null || !gm.IsPaused || GameState.MainPlayer() == null) _paused = false;
        }

        /// <summary>OnGUI: a small "PAUSED" under the timer while we hold the run (not over the pause menu).</summary>
        public static void Draw()
        {
            if (!_paused) return;
            var gm = GM.Core;
            if (gm != null && gm.IsInPauseGameState) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { richText = true, alignment = TextAnchor.MiddleCenter, fontSize = 22 };
                _style.normal.textColor = Color.white;
                _content = new GUIContent();
            }
            var key = Mod.PauseKey.Value == KeyCode.None ? "Pause" : Mod.PauseKey.Value.ToString();
            _content.text = $"<b>PAUSED</b>   <size=15><color=#C8C8C8>{key} to carry on</color></size>";
            var size = _style.CalcSize(_content);
            var box = new Rect((Screen.width - size.x) / 2f - 14f, Screen.height * 0.13f, size.x + 28f, size.y + 12f);
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(box, _content, _style);
        }
    }
}
