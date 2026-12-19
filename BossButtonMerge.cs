using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Merge the Battle Memories boss list ("交戰") into the regular teleport map ("神遊") in memory mode.
    /// Both panels are TeleportUIPanelController instances whose map content uses the same coordinates,
    /// so the boss buttons are cloned onto the regular map at the same position and keep their own
    /// VR_Challenge_* teleport points (spawn inside the arena, challenge flow, return to hub).
    /// Bosses whose icon would sit on a save point icon of the same area are shifted by one icon width,
    /// and boss icons are tinted so the two kinds can be told apart.
    /// The original "交戰" entries (save point menu button and menu tab) are hidden in memory mode.
    /// </summary>
    internal static class BossButtonMerge
    {
        private const string BossPanelName = "Boss Challenge Panel";
        private const string TeleportPanelName = "TeleportPanel Tab";
        private const string BossTabName = "Boss Challenge Tab";
        private const string ClonePrefix = "MergedBoss_";
        private const float OverlapDistance = 10f;
        // The gold of the HUD frame (sampled from a screenshot, 248,232,152)
        internal static readonly Color BossTint = new Color(0.97f, 0.91f, 0.6f, 1f);

        private static readonly List<GameObject> Clones = new List<GameObject>();

        private static bool InMemoryMode =>
            PlayerGamePlayData.Instance != null
            && PlayerGamePlayData.Instance.memoryMode != null
            && PlayerGamePlayData.Instance.memoryMode.CurrentValue;

        [HarmonyPatch(typeof(TeleportUIPanelController), "ShowInit")]
        private static class ShowInitPatch
        {
            private static void Prefix(TeleportUIPanelController __instance)
            {
                if (__instance.name == TeleportPanelName && InMemoryMode)
                {
                    EnsureClones(__instance);
                }
            }
        }

        /// <summary>
        /// UpdateView shows every listed button whose point is acquired; keep the clones hidden outside memory mode.
        /// </summary>
        [HarmonyPatch(typeof(TeleportUIPanelController), "UpdateView")]
        private static class UpdateViewPatch
        {
            private static void Postfix(TeleportUIPanelController __instance)
            {
                if (__instance.name != TeleportPanelName || InMemoryMode)
                {
                    return;
                }
                foreach (var clone in Clones)
                {
                    if (clone != null)
                    {
                        clone.SetActive(false);
                    }
                }
            }
        }

        private static void EnsureClones(TeleportUIPanelController teleportPanel)
        {
            Clones.RemoveAll(c => c == null);
            if (Clones.Count > 0)
            {
                return;
            }

            TeleportUIPanelController bossPanel = null;
            foreach (var panel in Resources.FindObjectsOfTypeAll<TeleportUIPanelController>())
            {
                if (panel.name == BossPanelName && panel.gameObject.scene.IsValid())
                {
                    bossPanel = panel;
                    break;
                }
            }
            if (bossPanel == null)
            {
                Plugin.Log.LogWarning("[Merge] Boss Challenge Panel not found");
                return;
            }

            // Make sure the panel has collected its own buttons first, so the clones are added exactly once
            Traverse.Create(teleportPanel).Method("Init").GetValue();

            RectTransform content = teleportPanel.scrollRect.content;
            var savePointButtons = new List<TeleportPointButton>(teleportPanel.teleportPointButtons);
            foreach (var source in bossPanel.GetComponentsInChildren<TeleportPointButton>(includeInactive: true))
            {
                var sourceRect = (RectTransform)source.transform;
                GameObject clone = Object.Instantiate(source.gameObject, content, worldPositionStays: false);
                clone.name = ClonePrefix + source.name;
                var rect = (RectTransform)clone.transform;
                rect.anchoredPosition = sourceRect.anchoredPosition;

                foreach (var savePoint in savePointButtons)
                {
                    var saveRect = (RectTransform)savePoint.transform;
                    if (Vector2.Distance(saveRect.anchoredPosition, rect.anchoredPosition) < OverlapDistance)
                    {
                        float shift = Mathf.Max(rect.rect.width, 30f) * SceneEntryButtons.IconGap;
                        rect.anchoredPosition += new Vector2(shift, 0f);
                        break;
                    }
                }

                var button = clone.GetComponent<TeleportPointButton>();
                button.bindingUIPanel = teleportPanel;
                ResolveAutoFields(clone);
                if (button.image != null)
                {
                    // The boss faction symbol (eye in a circle) in the save point frame; its lines are thin,
                    // so it is drawn larger and more opaque than the other symbols
                    var framed = MapIcons.Framed(button.image.sprite, "Map_MapSymbols Big_7", 0.7f, 2f);
                    if (framed != null)
                    {
                        button.image.sprite = framed;
                    }
                    button.image.color = BossTint;
                }
                teleportPanel.teleportPointButtons.Add(button);
                Clones.Add(clone);
            }
            Plugin.Log.LogInfo($"[Merge] Added {Clones.Count} boss buttons to the teleport map");
        }

        /// <summary>
        /// Fields marked [Auto], [AutoChildren] and [AutoParent] (the button's Selectable, animator, conditions,
        /// cursor provider, ...) are not serialized: the game fills them when a scene loads or a pooled object
        /// is prepared. A runtime clone skips that pass, so run the game's own resolver on it, after it has
        /// been parented under the teleport map so parent lookups find that panel.
        /// </summary>
        private static void ResolveAutoFields(GameObject clone)
        {
            AutoAttributeManager.AutoReferenceAllChildren(clone);
        }

        /// <summary>
        /// Hide the original "交戰" entries in memory mode: conditions directly under the boss challenge tab,
        /// or under the save point menu's memory button, report false.
        /// </summary>
        [HarmonyPatch(typeof(IsBattleMemoryChallengeCondition), "isValid", MethodType.Getter)]
        private static class HideBossEntryPatch
        {
            private static void Postfix(IsBattleMemoryChallengeCondition __instance, ref bool __result)
            {
                if (!__result || __instance.FinalResultInverted)
                {
                    return;
                }
                var parent = __instance.transform.parent;
                if (parent == null)
                {
                    return;
                }
                if (parent.name == BossTabName || IsMemoryButton(parent))
                {
                    __result = false;
                }
            }
        }

        /// <summary>
        /// Fallback in case the save point menu's memory button has no condition to override.
        /// </summary>
        [HarmonyPatch(typeof(SavePanel), "ShowInit")]
        private static class SavePanelPatch
        {
            private static void Postfix(SavePanel __instance)
            {
                if (InMemoryMode && __instance.MemoryButton != null)
                {
                    __instance.MemoryButton.gameObject.SetActive(false);
                }
            }
        }

        private static bool IsMemoryButton(Transform t)
        {
            if (!SingletonBehaviour<GameCore>.IsAvailable())
            {
                return false;
            }
            var savePanel = SingletonBehaviour<GameCore>.Instance.savePanelUiController;
            return savePanel != null && savePanel.MemoryButton != null && t == savePanel.MemoryButton.transform;
        }
    }
}
