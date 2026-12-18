using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Map entries for scenes that have no teleport point of their own (side rooms, A7 sections, ...),
    /// one icon per scene, in memory mode only. The scenes are those the auto test ("scenes" mode) entered
    /// cleanly through their spawn point; story scenes and ones that needed the cutscene fallback are left out.
    ///  - Each entry is a clone of a regular teleport button with a cloned TeleportPointData that points at
    ///    the scene, tinted. Side rooms have no area of their own on the teleport map, so the entry sits where
    ///    the door into the room is on the neighbouring area (positions measured by the auto test, see
    ///    <see cref="Placements"/>); rooms reached only through other side rooms sit next to those.
    ///  - The spawn position is only known once the scene has loaded: PlayerStartSpawnPoint, else the first
    ///    SceneConnectionPoint (see <see cref="SpawnPosition"/>), supplied through ChangeSceneData.
    ///  - The title shown on the map is the scene's own area name.
    /// </summary>
    internal static class SceneEntryButtons
    {
        private const string TeleportPanelName = "TeleportPanel Tab";
        private const string ClonePrefix = "SceneEntry_";
        private const string BossClonePrefix = "MergedBoss_";
        private static readonly Color EntryTint = new Color(0.45f, 0.85f, 1f, 1f);

        /// <summary>
        /// Auto test 2026-12-19: OK when entered through the spawn point.
        /// </summary>
        internal static string[] Scenes => Placements.Select(p => p.Scene).ToArray();

        /// <summary>
        /// Where an entry goes on the teleport map.
        /// Area + Ratio: the door into the scene, as a ratio of that area's map image
        /// (GameLevelMapData.WorldPositionToImageRatio of the door position, measured 2026-12-19).
        /// Area only: the centre of that area. After: one icon to the right of that entry.
        /// </summary>
        private sealed class Placement
        {
            public string Scene;
            public string Area;
            public Vector2 Ratio = new Vector2(-1f, -1f);
            public string After;

            public Placement(string scene, string area, float x, float y)
            {
                Scene = scene;
                Area = area;
                Ratio = new Vector2(x, y);
            }

            public Placement(string scene, string area)
            {
                Scene = scene;
                Area = area;
            }

            public static Placement Next(string scene, string after) => new Placement(scene, null) { After = after };
        }

        /// <summary>
        /// Scenes the auto test ("scenes" mode, 2026-12-19) entered cleanly through their spawn point.
        /// </summary>
        private static readonly Placement[] Placements =
        {
            new Placement("A10_SG1_Cave1", "A10_S3_HistoryTomb_Right", 0.6152f, 0.5664f),
            new Placement("A10_SG2_Cave2", "A10_S3_HistoryTomb_Right", 0.3770f, 0.6016f),
            new Placement("A10_SG4_Cave4", "A10_S4_HistoryTomb_Left", 0.5430f, 0.5977f),
            new Placement("A10_SG5_LearZone", "A10_S4_HistoryTomb_Left", 0.6114f, 0.2227f),
            new Placement("A10_SG6_SisterMemory", "A10_S4_HistoryTomb_Left", 0.7993f, 0.6406f),
            new Placement("A11_SG1_ShinTenRoom", "A11_S1_Hospital_remake", 0.2637f, 0.6523f),
            new Placement("A2_SG1_ReactorControlRoom", "A2_S1_ReactorMiddle_Final", 0.5273f, 0.2754f),
            new Placement("A3_SG1", "A3_S1_GardenRuins_Final", 0.4135f, 0.3838f),
            new Placement("A3_SG2", "A3_S1_GardenRuins_Final", 0.6742f, 0.4209f),
            new Placement("A3_SG4", "A3_S1_GardenRuins_Final", 0.3638f, 0.5234f),
            new Placement("A4_S4_Container_Final", "A4_S3_ControlRoom_Final", 0.3594f, 0.2813f),
            new Placement("A4_S6_DaoBase_Final", "A4_S6_DaoBase_Final"),
            new Placement("A4_SG1", "A4_S2_RouteToControlRoom_Final", 0.2900f, 0.3799f),
            new Placement("A4_SG4", "A4_S3_ControlRoom_Final", 0.4453f, 0.4895f),
            new Placement("A4_SG6_Fifth_Container", "A4_S3_ControlRoom_Final", 0.8008f, 0.2813f),
            new Placement("A4_SG7_ZRoom_Arena", "A4_S1_NewBridgeToWarehouse_Final", 0.4355f, 0.5088f),
            new Placement("A5_S4b_HerbRoom_Remake", "A5_S1_CastleHub_remake", 0.6763f, 0.6118f),
            new Placement("A5_S4d_PoisonRoom", "A5_S4_CastleMid_Remake_5wei", 0.4638f, 0.5754f),
            new Placement("A7_S2_SectionA", "A7_S1_BrainRoom_Remake", 0.6445f, 0.2813f),
            Placement.Next("A7_S2_SectionB", "A7_S2_SectionA"),
            Placement.Next("A7_S2_SectionC", "A7_S2_SectionB"),
            Placement.Next("A7_S2_SectionD", "A7_S2_SectionC"),
            new Placement("A9_SG1", "A9_S2_Remake_4wei", 0.2744f, 0.4180f),
            Placement.Next("A9_SG2_SisterMemory", "A9_SG1"),
            new Placement("AG_SG1", "AG_S1_SenateHall", 0.2051f, 0.2852f),
        };

        private static readonly Dictionary<TeleportPointData, string> EntryScenes = new Dictionary<TeleportPointData, string>();
        private static readonly List<GameObject> Clones = new List<GameObject>();

        [HarmonyPatch(typeof(TeleportUIPanelController), "ShowInit")]
        private static class ShowInitPatch
        {
            private static void Prefix(TeleportUIPanelController __instance)
            {
                if (__instance.name == TeleportPanelName && TeleportTabUnlock.InMemoryMode)
                {
                    EnsureEntries(__instance);
                }
            }
        }

        [HarmonyPatch(typeof(TeleportUIPanelController), "UpdateView")]
        private static class UpdateViewPatch
        {
            private static void Postfix(TeleportUIPanelController __instance)
            {
                if (__instance.name != TeleportPanelName || TeleportTabUnlock.InMemoryMode)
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

        [HarmonyPatch(typeof(TeleportPointData), nameof(TeleportPointData.ChangeSceneData), MethodType.Getter)]
        private static class ChangeSceneDataPatch
        {
            private static void Postfix(TeleportPointData __instance, ref SceneConnectionPoint.ChangeSceneData __result)
            {
                if (EntryScenes.TryGetValue(__instance, out var scene))
                {
                    __result.playerSpawnPosition = () => SpawnPosition(scene);
                }
            }
        }

        [HarmonyPatch(typeof(TeleportPointData), nameof(TeleportPointData.Title), MethodType.Getter)]
        private static class TitlePatch
        {
            private static void Postfix(TeleportPointData __instance, ref string __result)
            {
                if (EntryScenes.TryGetValue(__instance, out var scene))
                {
                    string area = __instance.levelMapData != null ? __instance.levelMapData.MinimapSceneName.ToString() : "";
                    __result = area.Trim().Length > 0 ? area : scene;
                }
            }
        }

        /// <summary>
        /// The entry points created so far (for the auto test).
        /// </summary>
        internal static IEnumerable<TeleportPointData> EntryPoints => EntryScenes.Keys;

        /// <summary>
        /// Create the entries without opening the map (for the auto test).
        /// </summary>
        internal static void EnsureEntries()
        {
            var panel = Resources.FindObjectsOfTypeAll<TeleportUIPanelController>()
                .FirstOrDefault(p => p.name == TeleportPanelName && p.gameObject.scene.IsValid());
            if (panel == null)
            {
                Plugin.Log.LogWarning("[Entries] Teleport panel not found");
                return;
            }
            EnsureEntries(panel);
        }

        private static void EnsureEntries(TeleportUIPanelController panel)
        {
            Clones.RemoveAll(c => c == null);
            if (Clones.Count > 0)
            {
                return;
            }
            Traverse.Create(panel).Method("Init").GetValue();
            var template = panel.teleportPointButtons.FirstOrDefault(b =>
                b != null && b.teleportPoint != null && !b.name.StartsWith(BossClonePrefix) && !b.name.StartsWith(ClonePrefix));
            if (template == null)
            {
                Plugin.Log.LogWarning("[Entries] No teleport button to copy");
                return;
            }
            var areas = panel.GetComponentsInChildren<MinimapAreaUIButton>(includeInactive: true);
            foreach (var a in areas)
            {
                var d = a.mapData;
                Plugin.Log.LogInfo($"[Entries] Area {a.name}: map={(d == null ? "null" : d.name)} "
                    + $"sceneID={(d == null ? "" : d.sceneID)} title={(d == null ? "" : d.MinimapSceneName.ToString())}");
            }
            RectTransform content = panel.scrollRect.content;
            var skipped = new List<string>();
            CheckRatioPlacement(panel, areas);
            var placed = new Dictionary<string, GameObject>();
            foreach (var placement in Placements)
            {
                string scene = placement.Scene;
                MinimapAreaUIButton area = null;
                GameObject after = null;
                if (placement.After != null)
                {
                    placed.TryGetValue(placement.After, out after);
                }
                else
                {
                    area = areas.FirstOrDefault(a => a.mapData != null && a.mapData.sceneID == placement.Area);
                }
                if ((placement.After != null && after == null) || (placement.After == null && (area == null || area.MapImage == null)))
                {
                    skipped.Add($"{scene} (no {(placement.After ?? placement.Area)} on the map)");
                    continue;
                }
                var mapData = MapTool.FindMapSetting(scene) ?? area?.mapData ?? after.GetComponent<TeleportPointButton>().teleportPoint.levelMapData;

                var point = Object.Instantiate(template.teleportPoint);
                point.name = ClonePrefix + scene;
                point.sceneName = scene;
                point.sceneGuid = "";
                point.levelMapData = mapData;
                EntryScenes[point] = scene;

                GameObject clone = Object.Instantiate(template.gameObject, content, worldPositionStays: false);
                clone.name = ClonePrefix + scene;
                var button = clone.GetComponent<TeleportPointButton>();
                button.teleportPoint = point;
                button.bindingUIPanel = panel;
                AutoAttributeManager.AutoReferenceAllChildren(clone);
                if (button.image != null)
                {
                    button.image.color = EntryTint;
                }
                if (after != null)
                {
                    var afterRect = (RectTransform)after.transform;
                    ((RectTransform)clone.transform).anchoredPosition =
                        afterRect.anchoredPosition + new Vector2(Mathf.Max(afterRect.rect.width, 30f), 0f);
                }
                else
                {
                    clone.transform.position = placement.Ratio.x >= 0f ? AreaPoint(area, placement.Ratio) : AreaPoint(area, new Vector2(0.5f, 0.5f));
                }
                placed[scene] = clone;
                Plugin.Log.LogInfo($"[Entries] {scene}: \"{point.Title}\" at {((RectTransform)clone.transform).anchoredPosition}");
                panel.teleportPointButtons.Add(button);
                Clones.Add(clone);
            }
            Plugin.Log.LogInfo($"[Entries] Added {Clones.Count} scene entries to the teleport map");
            if (skipped.Count > 0)
            {
                Plugin.Log.LogWarning($"[Entries] Not placed: {string.Join(", ", skipped)}");
            }
        }

        /// <summary>
        /// World position of a map-image ratio (0..1 from the bottom left) inside an area of the teleport map.
        /// </summary>
        private static Vector3 AreaPoint(MinimapAreaUIButton area, Vector2 ratio)
        {
            var corners = new Vector3[4];
            area.MapImage.rectTransform.GetWorldCorners(corners);
            return new Vector3(
                Mathf.Lerp(corners[0].x, corners[2].x, ratio.x),
                Mathf.Lerp(corners[0].y, corners[2].y, ratio.y),
                corners[0].z);
        }

        /// <summary>
        /// Self-check of the ratio placement: where AreaPoint puts a few of the game's own teleport buttons,
        /// against where they are, in teleport map units.
        /// </summary>
        private static void CheckRatioPlacement(TeleportUIPanelController panel, MinimapAreaUIButton[] areas)
        {
            var content = panel.scrollRect.content;
            int n = 0;
            foreach (var b in panel.teleportPointButtons)
            {
                if (n >= 6 || b == null || b.teleportPoint == null || b.teleportPoint.levelMapData == null
                    || b.name.StartsWith(BossClonePrefix) || b.name.StartsWith(ClonePrefix))
                {
                    continue;
                }
                var area = areas.FirstOrDefault(a => a.mapData == b.teleportPoint.levelMapData);
                if (area == null || area.MapImage == null)
                {
                    continue;
                }
                Vector3 predicted = AreaPoint(area, b.teleportPoint.GetMapImagePositionRatioVector2);
                Vector2 delta = (Vector2)(content.InverseTransformPoint(predicted) - content.InverseTransformPoint(b.transform.position));
                Plugin.Log.LogInfo($"[Entries] Check {b.teleportPoint.name}: predicted - actual = {delta}");
                n++;
            }
        }

        /// <summary>
        /// Where the player appears in a scene without a teleport point: its PlayerStartSpawnPoint, otherwise
        /// its first SceneConnectionPoint. Called once the scene has loaded. Logs the doors and where they lead.
        /// </summary>
        internal static Vector3 SpawnPosition(string scene)
        {
            var doors = Object.FindObjectsOfType<SceneConnectionPoint>()
                .Where(d => d.gameObject.scene.name == scene).OrderBy(d => d.name).ToList();
            Plugin.Log.LogInfo($"[Entries] {scene}: {doors.Count} doors: "
                + string.Join(" | ", doors.Select(d => $"{d.name} -> {SafeTarget(d)}")));
            var start = Object.FindObjectsOfType<PlayerStartSpawnPoint>().FirstOrDefault(p => p.gameObject.scene.name == scene);
            if (start != null)
            {
                Plugin.Log.LogInfo($"[Entries] {scene}: spawn at PlayerStartSpawnPoint {start.name} {start.transform.position}");
                return start.transform.position;
            }
            if (doors.Count > 0)
            {
                Plugin.Log.LogInfo($"[Entries] {scene}: spawn at door {doors[0].name} {doors[0].transform.position}");
                return doors[0].transform.position;
            }
            Plugin.Log.LogWarning($"[Entries] {scene}: no spawn found");
            return Vector3.zero;
        }

        private static string SafeTarget(SceneConnectionPoint door)
        {
            try
            {
                return door.scene.SceneName;
            }
            catch (System.Exception)
            {
                return "?";
            }
        }
    }
}
