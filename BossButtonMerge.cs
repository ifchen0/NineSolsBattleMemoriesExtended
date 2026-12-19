using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Merge the Battle Memories boss list ("交戰") into the regular teleport map ("神遊") in memory mode.
    /// Both panels are TeleportUIPanelController instances whose map content uses the same coordinates,
    /// so the boss buttons are cloned onto the regular map at the same position and keep their own
    /// VR_Challenge_* teleport points (spawn inside the arena, challenge flow, return to hub).
    /// The Sols go on their tomb drawing (<see cref="MapArtSpots"/>) and Eigong in his room's box (<see cref="SharedRooms"/>), kept there
    /// while MapLayout spreads the other icons. Boss icons are tinted so the two kinds can be told apart.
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
            Pinned.Clear();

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

                if (PlaceInRoom(clone, source.name, teleportPanel) || PlaceOnMapArt(clone, source.name, teleportPanel))
                {
                    Pinned.Add(clone);
                }
                else
                {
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
        /// Boss icons put on a drawing of the map and kept there by MapLayout (other icons move instead).
        /// </summary>
        internal static readonly HashSet<GameObject> Pinned = new HashSet<GameObject>();

        /// <summary>
        /// The map's drawing each boss goes on (map dump 2026-12-19): boss button name part, the drawing's sprite,
        /// a part of its parent's name (null: any), and the point inside the drawing as a ratio from its bottom
        /// left. The Sols go on their tomb symbol (Map_MapSymbols Big_3); Ji's tomb is drawn in its area's own
        /// image (the bounds of its opaque lines).
        /// </summary>
        // The middle of the tomb's opaque lines in Map_MapSymbols Big_3 (113x77, lines 12-103 x 9-63)
        internal static readonly Vector2 TombCentre = new Vector2(0.5133f, 0.526f);

        private static readonly (string Key, string Sprite, string Parent, Vector2 Ratio)[] MapArtSpots =
        {
            ("A2_S5", "Map_MapSymbols Big_3", "A2_S5 Symbol", TombCentre),
            ("A3_S5", "Map_MapSymbols Big_3", "A3_S5 Symobol", TombCentre),
            ("A4_S5", "Map_MapSymbols Big_3", "A4_S6 Symbol", TombCentre),
            ("A5_S5", "Map_MapSymbols Big_3", "Symbol A5_S5", TombCentre),
            ("A7_S5", "Map_MapSymbols Big_3", "A7_S1 Symbol", TombCentre),
            ("A9_S5", "Map_MapSymbols Big_3", "A9_S5 Symbol", TombCentre),
            ("A10_S5", "Map_A10_S5", null, new Vector2(0.5147f, 0.5054f)),
        };

        /// <summary>
        /// Bosses whose room is drawn as a box of its own on the map (the tree draws a line out to Eigong's room,
        /// the control hub's box): key, and the area's scene. The boss and the area's save points go side by
        /// side in the middle of the box.
        /// </summary>
        private static readonly (string Key, string Scene)[] SharedRooms =
        {
            ("A11_S5", "AG_ST_Hub"),
        };

        private static bool PlaceInRoom(GameObject icon, string buttonName, TeleportUIPanelController panel)
        {
            var room = SharedRooms.FirstOrDefault(r => buttonName.Trim().EndsWith("_" + r.Key));
            if (room.Key == null)
            {
                return false;
            }
            var area = panel.GetComponentsInChildren<MinimapAreaUIButton>(true).FirstOrDefault(a => a.mapData != null && a.mapData.sceneID == room.Scene);
            if (area == null || area.MapImage == null)
            {
                Plugin.Log.LogWarning($"[Merge] {buttonName}: no area {room.Scene} on the map");
                return false;
            }
            var content = panel.scrollRect.content;
            var row = panel.teleportPointButtons.Where(b => b != null && b.teleportPoint != null
                && b.teleportPoint.levelMapData == area.mapData && !b.name.StartsWith(ClonePrefix)).Select(b => b.gameObject).ToList();
            row.Add(icon);
            Vector3 centre = content.InverseTransformPoint(SceneEntryButtons.AreaPoint(area, new Vector2(0.5f, 0.5f)));
            float gap = ((RectTransform)icon.transform).rect.width * 1.3f;
            for (int k = 0; k < row.Count; k++)
            {
                var at = content.TransformPoint(centre + new Vector3((k - (row.Count - 1) / 2f) * gap, 0f, 0f));
                if (row[k] == icon)
                {
                    icon.transform.position = at;
                }
                else
                {
                    MapLayout.MoveHome(row[k].transform, at, content);
                    Pinned.Add(row[k]);
                }
            }
            Plugin.Log.LogInfo($"[Merge] {buttonName}: in the middle of {room.Scene} with {row.Count - 1} save points");
            return true;
        }

        /// <summary>
        /// World position of a point of a drawing on the teleport map: the image showing sprite (under a parent
        /// whose name contains parent, null: any), at ratio of the drawing from its bottom left.
        /// </summary>
        internal static bool ArtPoint(TeleportUIPanelController panel, string sprite, string parent, Vector2 ratio, out Vector3 world)
        {
            world = Vector3.zero;
            var art = panel.scrollRect.content.GetComponentsInChildren<UnityEngine.UI.Image>(true).FirstOrDefault(i => i.sprite != null
                && i.sprite.name == sprite && (parent == null || (i.transform.parent != null && i.transform.parent.name.Contains(parent))));
            if (art == null)
            {
                return false;
            }
            var r = art.rectTransform.rect;
            if (art.type == UnityEngine.UI.Image.Type.Tiled && art.sprite.rect.height > 0f)
            {
                // A tiled image draws the sprite at its own size from the top of the rectangle and repeats it
                // below (the tree: 512x512 in 512x700, its trunk continued under it); the art is the top tile
                var tile = art.sprite.rect.size / art.pixelsPerUnit;
                r = new Rect(r.xMin, r.yMax - tile.y, tile.x, tile.y);
            }
            else if (art.preserveAspect && art.sprite.rect.height > 0f)
            {
                // The sprite is drawn at its own aspect, centred in the rectangle
                float aspect = art.sprite.rect.width / art.sprite.rect.height;
                var drawn = r.width / r.height > aspect ? new Vector2(r.height * aspect, r.height) : new Vector2(r.width, r.width / aspect);
                r = new Rect(r.center - drawn / 2f, drawn);
            }
            world = art.rectTransform.TransformPoint(new Vector2(r.xMin + r.width * ratio.x, r.yMin + r.height * ratio.y));
            return true;
        }

        private static bool PlaceOnMapArt(GameObject icon, string buttonName, TeleportUIPanelController panel)
        {
            var content = panel.scrollRect.content;
            var spot = MapArtSpots.FirstOrDefault(s => buttonName.Trim().EndsWith("_" + s.Key));
            if (spot.Key == null)
            {
                Plugin.Log.LogInfo($"[Merge] {buttonName}: kept the boss panel's place");
                return false;
            }
            if (!ArtPoint(panel, spot.Sprite, spot.Parent, spot.Ratio, out var at))
            {
                Plugin.Log.LogWarning($"[Merge] {buttonName}: no {spot.Sprite} under {spot.Parent} on the map");
                return false;
            }
            icon.transform.position = at;
            Plugin.Log.LogInfo($"[Merge] {buttonName}: on {spot.Sprite} of {spot.Parent ?? "its area"} at {spot.Ratio}");
            AlignArea(icon.transform.position, buttonName, panel);
            return true;
        }

        /// <summary>
        /// Boss fights in a scene that is an area of the map: area scene and the boss monster's world position
        /// (auto test [Named] logs; A9_S5 is the middle of Fuxi and Nuwa). The other bosses fight in a scene of
        /// their own, with no position shared with an area's icons.
        /// </summary>
        private static readonly (string Key, string Scene, Vector2 At)[] BossFights =
        {
            ("A2_S5", "A2_S5_BossHorseman_Final", new Vector2(-4400f, -2288f)),
            ("A3_S5", "A3_S5_BossGouMang_Final", new Vector2(-4757f, -2138f)),
            ("A5_S5", "A5_S5_JieChuanHall", new Vector2(-4788f, -2288f)),
            ("A9_S5", "A9_S5_風氏", new Vector2(-2697f, -1177f)),
            ("A10_S5", "A10_S5_Boss_Jee", new Vector2(160f, 118f)),
        };

        /// <summary>
        /// The game's icons of the boss's area keep their real position relative to the boss: placed at the boss
        /// icon plus their offset from the boss on the area's map (MapLayout then spreads them from there).
        /// </summary>
        private static void AlignArea(Vector3 bossIcon, string buttonName, TeleportUIPanelController panel)
        {
            var fight = BossFights.FirstOrDefault(f => buttonName.Trim().EndsWith("_" + f.Key));
            if (fight.Scene == null)
            {
                return;
            }
            var area = panel.GetComponentsInChildren<MinimapAreaUIButton>(true).FirstOrDefault(a => a.mapData != null && a.mapData.sceneID == fight.Scene);
            if (area == null || area.MapImage == null)
            {
                Plugin.Log.LogWarning($"[Merge] {buttonName}: no area {fight.Scene} on the map");
                return;
            }
            Vector3 boss = SceneEntryButtons.AreaPoint(area, area.mapData.WorldPositionToImageRatio(fight.At));
            foreach (var b in panel.teleportPointButtons.Where(b => b != null && b.teleportPoint != null
                && b.teleportPoint.levelMapData == area.mapData && !b.name.StartsWith(ClonePrefix)))
            {
                Vector3 at = bossIcon + (SceneEntryButtons.AreaPoint(area, b.teleportPoint.GetMapImagePositionRatioVector2) - boss);
                MapLayout.MoveHome(b.transform, at, panel.scrollRect.content);
                Plugin.Log.LogInfo($"[Merge] {b.name}: placed relative to the {fight.Key} boss");
            }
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
