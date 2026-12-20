using HarmonyLib;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Show the regular teleport tab, and the teleport ("神遊") button of the save point menu, during Battle Memories,
    /// and the map, inventory and encyclopedia tabs of the pause menu.
    /// The tab (UITabsItem "TeleportPanel Tab") needs every active child condition to pass. In memory mode
    /// two of them fail:
    ///  - an inverted IsBattleMemoryChallengeCondition ("not in Battle Memories"), and
    ///  - "[Condition] match YiBase" (TeleportPointMatchSavePanelCondition), active because of the story
    ///    flags in the Battle Memories save, which only lets the tab open at the YiBase save point.
    /// Both are overridden only for conditions directly under that tab and only in memory mode.
    /// The map, inventory and encyclopedia tabs carry the same inverted IsBattleMemoryChallengeCondition
    /// next to "not sitting at a save point". In memory mode the first is overridden for all three, the second
    /// for the inventory and encyclopedia only, so those two open from the save point menu too (the original
    /// game hides them there); the map stays out of it, as the teleport tab shows the same map.
    /// Other uses of these condition types (e.g. the Boss Challenge tab) are left unchanged.
    /// The teleport panel itself already unlocks all of its points in memory mode (TeleportUIPanelController.UpdateView).
    /// </summary>
    internal static class TeleportTabUnlock
    {
        private const string TeleportTabName = "TeleportPanel Tab";

        /// <summary>
        /// Pause menu tabs hidden in Battle Memories only by "not in Battle Memories".
        /// </summary>
        private static readonly System.Collections.Generic.HashSet<string> MenuTabNames =
            new System.Collections.Generic.HashSet<string> { "MapTab", "Inventory Tab", "Encyclopedia TabItem" };

        /// <summary>
        /// Of those, the tabs also shown in the save point menu; the map is left out, as the teleport tab there
        /// already shows it.
        /// </summary>
        private static readonly System.Collections.Generic.HashSet<string> SavePointTabNames =
            new System.Collections.Generic.HashSet<string> { "Inventory Tab", "Encyclopedia TabItem" };

        /// <summary>
        /// True for conditions directly under the teleport tab, or directly under the save point menu's
        /// teleport ("神遊") button, which uses the same depth-one condition check (UIControlButton.EnableCheck).
        /// </summary>
        private static bool IsOnTeleportTab(UnityEngine.Component condition)
        {
            var parent = condition.transform.parent;
            if (parent == null)
            {
                return false;
            }
            if (parent.name == TeleportTabName)
            {
                return true;
            }
            var savePanel = SingletonBehaviour<GameCore>.IsAvailable()
                ? SingletonBehaviour<GameCore>.Instance.savePanelUiController
                : null;
            return savePanel != null && savePanel.TeleportButton != null && parent == savePanel.TeleportButton.transform;
        }

        private static bool IsOnMenuTab(UnityEngine.Component condition)
        {
            var parent = condition.transform.parent;
            return parent != null && MenuTabNames.Contains(parent.name);
        }

        internal static bool InMemoryMode =>
            PlayerGamePlayData.Instance != null
            && PlayerGamePlayData.Instance.memoryMode != null
            && PlayerGamePlayData.Instance.memoryMode.CurrentValue;

        [HarmonyPatch(typeof(IsBattleMemoryChallengeCondition), "isValid", MethodType.Getter)]
        private static class MemoryConditionPatch
        {
            private static void Postfix(IsBattleMemoryChallengeCondition __instance, ref bool __result)
            {
                // The tabs use this condition inverted, so report "not in memory mode"
                if (__result && (IsOnTeleportTab(__instance) || IsOnMenuTab(__instance)))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(PlayerSitAtSavePointCondition), "isValid", MethodType.Getter)]
        private static class SitAtSavePointPatch
        {
            private static void Postfix(PlayerSitAtSavePointCondition __instance, ref bool __result)
            {
                // The tabs use this condition inverted, so report "not sitting" to show them at save points too
                var parent = __instance.transform.parent;
                if (__result && InMemoryMode && parent != null && SavePointTabNames.Contains(parent.name))
                {
                    __result = false;
                }
            }
        }

        /// <summary>
        /// MenuUIPanel.ShowTab sends a request for the map (the M key, UIManager.ShowMenu) to the status tab in
        /// Battle Memories, so the map tab had to be picked by hand. With the map tab shown again, the map is
        /// opened as in the regular game.
        /// </summary>
        [HarmonyPatch(typeof(MenuUIPanel), nameof(MenuUIPanel.ShowTab))]
        private static class ShowMapTabPatch
        {
            private static bool Prefix(MenuUIPanel __instance, PlayerInfoPanelType panelType)
            {
                if (!InMemoryMode || (panelType != PlayerInfoPanelType.Map && panelType != PlayerInfoPanelType.WorldMap))
                {
                    return true;
                }
                Traverse.Create(__instance).Method("ShowUIEasy").GetValue();
                __instance.GoToTab(panelType);
                return false;
            }
        }

        [HarmonyPatch(typeof(TeleportPointMatchSavePanelCondition), "isValid", MethodType.Getter)]
        private static class MatchSavePointPatch
        {
            private static void Postfix(TeleportPointMatchSavePanelCondition __instance, ref bool __result)
            {
                if (!__result && InMemoryMode && IsOnTeleportTab(__instance))
                {
                    __result = true;
                }
            }
        }
    }
}
