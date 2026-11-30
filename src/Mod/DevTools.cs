using System;
using System.IO;
using System.Text;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.UI;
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
    ///   EvolutionHelper.xp      gives the player XP in a run (the file may hold the amount), to reach a level-up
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
                if (Take("EvolutionHelper.xp", out var amount))
                {
                    var player = GameState.MainPlayer();
                    if (player == null) MelonLogger.Msg("[dev] xp: not in a run");
                    else
                    {
                        float xp = float.TryParse(amount, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : 20f;
                        player.AddXp(xp);
                        MelonLogger.Msg($"[dev] gave {xp} xp");
                    }
                }
            }
            catch (Exception ex) { MelonLogger.Warning("[dev] " + ex.Message); }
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
