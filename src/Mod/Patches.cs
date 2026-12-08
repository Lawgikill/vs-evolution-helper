using System;
using HarmonyLib;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.Objects;
using Il2CppVampireSurvivors.UI;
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
            // The grid where you pick any passive (Arma Dio) or base weapon (Candybox).
            Hook(harmony, typeof(WeaponSelectionItemUI), nameof(WeaponSelectionItemUI.SetData), nameof(SelectionItem_Postfix));
            Hook(harmony, typeof(WeaponSelectionItemUI), nameof(WeaponSelectionItemUI.SetPenshinData), nameof(SelectionItem_Postfix));
            // The merchant's shop: weapons and passives on sale, and the other things (eggs, relics) a card can sell.
            Hook(harmony, typeof(ShopItemUI), nameof(ShopItemUI.SetWeaponData), nameof(ShopWeapon_Postfix));
            Hook(harmony, typeof(ShopItemUI), nameof(ShopItemUI.SetItemData), nameof(ShopItem_Postfix));
            Hook(harmony, typeof(DataManager), nameof(DataManager.BuildConvertedData), nameof(DataChanged_Postfix));
            Hook(harmony, typeof(DataManager), nameof(DataManager.BuildConvertedDlcData), nameof(DataChanged_Postfix));
            // Unlocks: the save being applied, and new unlocks during play.
            Hook(harmony, typeof(PlayerOptions), nameof(PlayerOptions.ApplyConfig), nameof(Options_Postfix));
            Hook(harmony, typeof(PlayerOptions), nameof(PlayerOptions.ApplyUnlocksToData), nameof(Options_Postfix));
            Hook(harmony, typeof(PlayerOptions), nameof(PlayerOptions.UnlockWeapon), nameof(Options_Postfix), new[] { typeof(WeaponType) });
            Hook(harmony, typeof(PlayerOptions), nameof(PlayerOptions.UnlockWeapon), nameof(Options_Postfix), new[] { typeof(WeaponType), typeof(PlayerOptionsData) });
            // Banishes, for the companion's Banished tab.
            Hook(harmony, typeof(Il2CppVampireSurvivors.Framework.LevelUpFactory), nameof(Il2CppVampireSurvivors.Framework.LevelUpFactory.Banish), nameof(Banish_Postfix));

            // Character selection: the character shown in the info panel (for the sealed starting weapon warning).
            var panel = typeof(Il2CppVampireSurvivors.UI.CharacterSelectInfoPanel);
            var data = typeof(Il2CppVampireSurvivors.Data.Characters.CharacterData);
            Hook(harmony, panel, nameof(Il2CppVampireSurvivors.UI.CharacterSelectInfoPanel.SetWeaponIconSprite), nameof(CharacterShown_Postfix), new[] { typeof(DataManager), data });
            Hook(harmony, panel, nameof(Il2CppVampireSurvivors.UI.CharacterSelectInfoPanel.SetWeaponIconSprite), nameof(CharacterShown_Postfix),
                new[] { typeof(DataManager), data, typeof(Il2CppVampireSurvivors.Data.Characters.Skin) });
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

        private static void SelectionItem_Postfix(WeaponSelectionItemUI __instance, WeaponType t)
        {
            try { SelectionAnnotator.OnFilled(__instance, t); }
            catch (Exception ex) { CardAnnotator.LogOnce("Selection hints failed: " + ex); }
        }

        private static void ShopWeapon_Postfix(ShopItemUI __instance)
        {
            try { MerchantAnnotator.OnFilled(__instance); }
            catch (Exception ex) { CardAnnotator.LogOnce("Merchant hints failed: " + ex); }
        }

        private static void ShopItem_Postfix(ShopItemUI __instance)
        {
            try { MerchantAnnotator.Forget(__instance); } catch { }
        }

        private static void ForgetCard_Postfix(LevelUpItemUI __instance)
        {
            try { CardAnnotator.Forget(__instance); } catch { }
        }

        private static void DataChanged_Postfix(DataManager __instance)
        {
            try { CatalogBuilder.OnDataChanged(__instance); } catch { }
        }

        private static void Options_Postfix(PlayerOptions __instance)
        {
            try { Unlocks.OnOptions(__instance); } catch { }
        }

        private static void CharacterShown_Postfix(Il2CppVampireSurvivors.UI.CharacterSelectInfoPanel __instance, Il2CppVampireSurvivors.Data.Characters.CharacterData characterData)
        {
            try { SealedWarnings.OnCharacterShown(__instance, characterData); }
            catch (Exception ex) { CardAnnotator.LogOnce("Character panel note failed: " + ex.Message); }
        }

        private static void Banish_Postfix(WeaponType t)
        {
            try { BanishTracker.OnBanish(t); } catch (Exception ex) { CardAnnotator.LogOnce("Recording a banish failed: " + ex.Message); }
        }
    }
}
