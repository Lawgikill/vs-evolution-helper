using System;
using HarmonyLib;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.Objects;
using MelonLoader;

namespace EvolutionHelper
{
    /// <summary>
    /// Game hooks, applied one by one so that a hook broken by a game update only disables
    /// its own feature instead of the whole mod.
    /// </summary>
    internal static class Patches
    {
        public static void Apply(HarmonyLib.Harmony harmony)
        {
            Hook(harmony, typeof(LevelUpItemUI), nameof(LevelUpItemUI.SetWeaponData), nameof(SetWeaponData_Postfix));
            Hook(harmony, typeof(LevelUpItemUI), nameof(LevelUpItemUI.SetItemData), nameof(ForgetCard_Postfix));
            Hook(harmony, typeof(LevelUpItemUI), nameof(LevelUpItemUI.SetLimitBreakData), nameof(ForgetCard_Postfix));
            Hook(harmony, typeof(DataManager), nameof(DataManager.BuildConvertedData), nameof(DataChanged_Postfix));
            Hook(harmony, typeof(DataManager), nameof(DataManager.BuildConvertedDlcData), nameof(DataChanged_Postfix));
        }

        private static void Hook(HarmonyLib.Harmony harmony, Type type, string method, string postfix, Type[] parameters = null)
        {
            try
            {
                var original = AccessTools.Method(type, method, parameters);
                if (original == null) { MelonLogger.Warning($"Hook target not found: {type.Name}.{method}"); return; }
                harmony.Patch(original, postfix: new HarmonyMethod(typeof(Patches), postfix));
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"Could not hook {type.Name}.{method}: {ex.Message}");
            }
        }

        private static void SetWeaponData_Postfix(LevelUpItemUI __instance, WeaponType type, int index)
        {
            try { CardAnnotator.OnCardFilled(__instance, type, index); }
            catch (Exception ex) { CardAnnotator.LogOnce("Card annotation failed: " + ex); }
        }

        private static void ForgetCard_Postfix(LevelUpItemUI __instance)
        {
            try { CardAnnotator.Forget(__instance); } catch { }
        }

        private static void DataChanged_Postfix(DataManager __instance)
        {
            try { CatalogBuilder.OnDataChanged(__instance); } catch { }
        }
    }
}
