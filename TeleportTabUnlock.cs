using HarmonyLib;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Show the regular teleport tab, and the teleport ("神遊") button of the save point menu, during Battle Memories.
    /// The tab (UITabsItem "TeleportPanel Tab") needs every active child condition to pass. In memory mode
    /// two of them fail:
    ///  - an inverted IsBattleMemoryChallengeCondition ("not in Battle Memories"), and
    ///  - "[Condition] match YiBase" (TeleportPointMatchSavePanelCondition), active because of the story
    ///    flags in the Battle Memories save, which only lets the tab open at the YiBase save point.
    /// Both are overridden only for conditions directly under that tab and only in memory mode; the same
    /// condition types elsewhere (map, inventory, encyclopedia tabs) are left unchanged.
    /// The teleport panel itself already unlocks all of its points in memory mode (TeleportUIPanelController.UpdateView).
    /// </summary>
    internal static class TeleportTabUnlock
    {
        private const string TeleportTabName = "TeleportPanel Tab";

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

        internal static bool InMemoryMode =>
            PlayerGamePlayData.Instance != null
            && PlayerGamePlayData.Instance.memoryMode != null
            && PlayerGamePlayData.Instance.memoryMode.CurrentValue;

        [HarmonyPatch(typeof(IsBattleMemoryChallengeCondition), "isValid", MethodType.Getter)]
        private static class MemoryConditionPatch
        {
            private static void Postfix(IsBattleMemoryChallengeCondition __instance, ref bool __result)
            {
                // The tab uses this condition inverted, so report "not in memory mode"
                if (__result && IsOnTeleportTab(__instance))
                {
                    __result = false;
                }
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
