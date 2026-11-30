using System;
using System.IO;
using System.Text;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.UI;
using Il2CppVampireSurvivors.Framework;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>
    /// Developer aids, each started by creating a file in the game's UserData folder while it runs:
    ///   EvolutionHelper.shot    saves a screenshot as EvolutionHelper_shot.png
    ///   EvolutionHelper.layout  logs how the open level-up page lays out its cards
    /// </summary>
    internal static class DevTools
    {
        private static float _nextCheck;

        private static string File(string name) => Path.Combine(MelonEnvironment.UserDataDirectory, name);

        private static bool Take(string name, out string content)
        {
            content = null;
            var path = File(name);
            if (!System.IO.File.Exists(path)) return false;
            try { content = System.IO.File.ReadAllText(path).Trim(); } catch { }
            try { System.IO.File.Delete(path); } catch { }
            return true;
        }

        public static void Tick()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            try
            {
                if (Take("EvolutionHelper.shot", out _))
                {
                    ScreenCapture.CaptureScreenshot(File("EvolutionHelper_shot.png"));
                    MelonLogger.Msg("[dev] screenshot saved");
                }
                if (Take("EvolutionHelper.layout", out _)) DumpLevelUpLayout();
                if (Take("EvolutionHelper.unlocks", out _)) DumpUnlocks();
            }
            catch (Exception ex) { MelonLogger.Warning("[dev] " + ex.Message); }
        }

        /// <summary>Writes the game's achievement (unlock) and secret data as the game loaded it, plus how the
        /// achievement objects read once parsed, to UserData\EvolutionHelper_unlocks*.txt.</summary>
        private static void DumpUnlocks()
        {
            var dm = CatalogBuilder.Source;
            if (dm == null) { MelonLogger.Msg("[dev] unlocks: no game data yet"); return; }
            if (dm._allAchievementsJson != null) System.IO.File.WriteAllText(File("EvolutionHelper_unlocks_raw.json"), dm._allAchievementsJson.ToString());
            if (dm._allSecretsJson != null) System.IO.File.WriteAllText(File("EvolutionHelper_secrets_raw.json"), dm._allSecretsJson.ToString());
            if (dm._allStagesJson != null) System.IO.File.WriteAllText(File("EvolutionHelper_stages_raw.json"), dm._allStagesJson.ToString());
            if (dm._allCharactersJson != null) System.IO.File.WriteAllText(File("EvolutionHelper_characters_raw.json"), dm._allCharactersJson.ToString());
            if (dm._allItemsJson != null) System.IO.File.WriteAllText(File("EvolutionHelper_items_raw.json"), dm._allItemsJson.ToString());
            var sb = new StringBuilder();
            int n = 0;
            if (dm.AllAchievements != null)
                foreach (var kv in dm.AllAchievements)
                {
                    var a = kv.Value;
                    if (a == null) continue;
                    n++;
                    sb.Append(kv.Key).Append(" | achieved ").Append(a.achieved).Append(" | ").Append(a.description)
                      .Append(" | weapon ").Append(a.weaponToUnlock).Append(" | char ").Append(a.characterToUnlock)
                      .Append(" | stage ").Append(a.stageToUnlock).Append(" | arcana ").Append(a.arcanaToUnlock)
                      .Append(" | relic ").Append(a.relicToUnlock).Append(" | powerup ").Append(a.powerUpToUnlock)
                      .Append(" | conditions ").Append(a.UnlockConditions?.Count ?? 0).AppendLine();
                }
            System.IO.File.WriteAllText(File("EvolutionHelper_unlocks.txt"), sb.ToString());
            MelonLogger.Msg($"[dev] unlocks: {n} achievements written");

            // The player's own progress, from the save.
            var cfg = Unlocks.Options?.Config;
            if (cfg == null) { MelonLogger.Msg("[dev] unlocks: save not available"); return; }
            var p = new StringBuilder();
            void List<T>(string name, Il2CppSystem.Collections.Generic.List<T> l)
            {
                p.Append(name).Append(" (").Append(l?.Count ?? 0).Append("): ");
                if (l != null) for (int i = 0; i < l.Count; i++) p.Append(l[i]).Append(' ');
                p.AppendLine();
            }
            List("Achievements", cfg.Achievements);
            List("Secrets", cfg.Secrets);
            List("UnlockedCharacters", cfg.UnlockedCharacters);
            List("BoughtCharacters", cfg.BoughtCharacters);
            List("UnlockedStages", cfg.UnlockedStages);
            List("UnlockedHypers", cfg.UnlockedHypers);
            List("UnlockedArcanas", cfg.UnlockedArcanas);
            List("UnlockedWeapons", cfg.UnlockedWeapons);
            List("CollectedWeapons", cfg.CollectedWeapons);
            List("CollectedItems", cfg.CollectedItems);
            List("OpenedCoffins", cfg.OpenedCoffins);
            p.Append("LifetimeSurvived ").Append(cfg.LifetimeSurvived).AppendLine();
            if (cfg.StageCompletionLog != null)
                foreach (var kv in cfg.StageCompletionLog)
                {
                    p.Append("StageCompletion ").Append(kv.Key).Append(": ");
                    if (kv.Value != null) for (int i = 0; i < kv.Value.Count; i++) p.Append(kv.Value[i]).Append(' ');
                    p.AppendLine();
                }
            if (cfg.CharacterSurvivedMinutes != null)
                foreach (var kv in cfg.CharacterSurvivedMinutes) p.Append("SurvivedMinutes ").Append(kv.Key).Append(' ').Append(kv.Value).AppendLine();
            if (cfg.KillCount != null) p.Append("KillCount entries ").Append(cfg.KillCount.Count).AppendLine();
            System.IO.File.WriteAllText(File("EvolutionHelper_progress.txt"), p.ToString());
            MelonLogger.Msg("[dev] unlocks: progress written");
        }

        private static void DumpLevelUpLayout()
        {
            var page = UnityEngine.Object.FindObjectOfType<LevelUpPage>();
            if (page == null) { MelonLogger.Msg("[dev] layout: no level-up page"); return; }
            var sb = new StringBuilder();
            sb.AppendLine("[dev] level-up layout, Container and up:");
            for (Transform t = page.Container; t != null; t = t.parent)
            {
                Describe(sb, t, "  ^ ");
                if (t.GetComponent<Canvas>() != null) break;
            }
            sb.AppendLine("  Container children:");
            foreach (var child in page.Container)
            {
                var ct = child.Cast<Transform>();
                Describe(sb, ct, "    - ");
                var card = ct.GetComponent<LevelUpItemUI>();
                if (card != null && card._Description != null)
                    for (Transform t = card._Description.transform; t != null && t != ct; t = t.parent)
                        Describe(sb, t, "        desc^ ");
            }
            if (page._Panel != null) Describe(sb, page._Panel, "  Panel: ");
            foreach (var go in new[] { page._SkipButton, page._RerollButton, page._BanishButton, page._luck })
                if (go != null) Describe(sb, go.transform, "  other: ");
            MelonLogger.Msg(sb.ToString());
        }

        private static void Describe(StringBuilder sb, Transform t, string prefix)
        {
            var rt = t.TryCast<RectTransform>();
            sb.Append(prefix).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (inactive)");
            if (rt != null)
                sb.Append($" size {rt.rect.width:0.#}x{rt.rect.height:0.#} pos {rt.anchoredPosition.x:0.#},{rt.anchoredPosition.y:0.#}" +
                          $" anchors {rt.anchorMin.x:0.##},{rt.anchorMin.y:0.##}-{rt.anchorMax.x:0.##},{rt.anchorMax.y:0.##} pivot {rt.pivot.x:0.##},{rt.pivot.y:0.##}");
            sb.Append(" [");
            foreach (var c in t.GetComponents<Component>())
            {
                if (c == null) continue;
                var name = c.GetIl2CppType().Name;
                if (name == "RectTransform" || name == "Transform" || name == "CanvasRenderer") continue;
                sb.Append(name);
                var v = c.TryCast<VerticalLayoutGroup>();
                if (v != null)
                    sb.Append($"(spacing {v.spacing}, pad {v.padding.top}/{v.padding.bottom}, ctrlH {v.childControlHeight}, expandH {v.childForceExpandHeight}, align {v.childAlignment})");
                var f = c.TryCast<ContentSizeFitter>();
                if (f != null) sb.Append($"(v {f.verticalFit})");
                var le = c.TryCast<LayoutElement>();
                if (le != null) sb.Append($"(min {le.minHeight}, pref {le.preferredHeight}, flex {le.flexibleHeight}, ignore {le.ignoreLayout})");
                sb.Append(' ');
            }
            sb.AppendLine("]");
        }
    }
}
