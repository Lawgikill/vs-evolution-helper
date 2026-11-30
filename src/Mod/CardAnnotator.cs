using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.Framework;
using MelonLoader;

namespace EvolutionHelper
{
    /// <summary>
    /// Tracks the options on the level-up screen and adds evolution hints under their descriptions.
    /// Hints are re-applied every frame while the page is open in case the game rewrites the text.
    /// </summary>
    internal static class CardAnnotator
    {
        private const string Marker = "<link=\"evohelper\">";
        private const int MaxHintLines = 3;

        private sealed class Card
        {
            public LevelUpItemUI Ui;
            public int Index;
            public string Offered;
            public string Hint;
        }

        private static readonly Dictionary<IntPtr, Card> Cards = new();
        private static bool _loggedError;

        public static void OnCardFilled(LevelUpItemUI ui, WeaponType type, int index)
        {
            if (ui == null) return;
            var id = type.ToString();
            string hint = null;
            if (Mod.AnnotateCards.Value)
            {
                var idx = CatalogBuilder.EnsureBuilt();
                var player = ui._page != null ? ui._page.GetCharacterControllingUi() : null;
                if (player == null) player = GameState.MainPlayer();
                hint = RichText.CardHint(idx, id, GameState.HeldMap(player), MaxHintLines);
            }
            Cards[ui.Pointer] = new Card { Ui = ui, Index = index, Offered = id, Hint = hint };
            if (hint != null) Apply(ui, hint);
        }

        /// <summary>The card now shows something that isn't a weapon or passive (gold, chicken, limit break).</summary>
        public static void Forget(LevelUpItemUI ui)
        {
            if (ui != null) Cards.Remove(ui.Pointer);
        }

        public static List<string> OfferedIds() =>
            Cards.Values.Where(Alive).OrderBy(c => c.Index).Select(c => c.Offered).ToList();

        private static bool Alive(Card c) => c.Ui != null && !c.Ui.WasCollected;

        private static void Apply(LevelUpItemUI ui, string hint)
        {
            var tmp = ui._Description;
            if (tmp == null) return;
            var text = tmp.text ?? string.Empty;
            if (text.Contains(Marker)) return;
            tmp.text = text + "\n" + Marker + "<size=85%>" + hint + "</size></link>";
        }

        public static void LateUpdate()
        {
            if (Cards.Count == 0) return;
            try
            {
                var gm = GM.Core;
                if (gm == null || !gm.IsLevelUpPageOpen) { Cards.Clear(); return; }
                List<IntPtr> dead = null;
                foreach (var (ptr, card) in Cards)
                {
                    if (!Alive(card)) { (dead ??= new()).Add(ptr); continue; }
                    if (card.Hint != null) Apply(card.Ui, card.Hint);
                }
                if (dead != null) foreach (var p in dead) Cards.Remove(p);
            }
            catch (Exception ex)
            {
                Cards.Clear();
                LogOnce("Card annotation refresh failed: " + ex.Message);
            }
        }

        public static void LogOnce(string message)
        {
            if (_loggedError) return;
            _loggedError = true;
            MelonLogger.Warning(message);
        }
    }
}
