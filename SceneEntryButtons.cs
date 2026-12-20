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
        /// Distance between icons placed side by side, in icon widths: icons that touch cannot be told apart by
        /// the cursor or reached with the direction keys.
        /// </summary>
        internal const float IconGap = 1.5f;

        /// <summary>
        /// Part names (local, English) for entries that share their area's name with another entry, taken from
        /// the scene names; "Side n" is the scene's SG number.
        /// </summary>
        private static readonly Dictionary<string, string[]> PartNames = new Dictionary<string, string[]>
        {
            ["A9_SG1"] = new[] { "支線 1", "Side 1" },
            ["A9_SG2_SisterMemory"] = new[] { "妹妹回憶", "Sister memory" },
            ["A4_S4_Container_Final"] = new[] { "貨櫃", "Containers" },
            ["A4_SG4"] = new[] { "支線 4", "Side 4" },
            ["A4_SG6_Fifth_Container"] = new[] { "第五貨櫃", "Fifth container" },
            ["A7_S2_SectionA"] = new[] { "A 區", "Section A" },
            ["A7_S2_SectionB"] = new[] { "B 區", "Section B" },
            ["A7_S2_SectionC"] = new[] { "C 區", "Section C" },
            ["A7_S2_SectionD"] = new[] { "D 區", "Section D" },
            ["A7_S2_SectionF_MiniBossFight"] = new[] { "F 區", "Section F" },
            ["A3_SG1"] = new[] { "支線 1", "Side 1" },
            ["A3_SG2"] = new[] { "支線 2", "Side 2" },
            ["A3_SG4"] = new[] { "支線 4", "Side 4" },
            ["A10_SG1_Cave1"] = new[] { "石窟 1", "Cave 1" },
            ["A10_SG2_Cave2"] = new[] { "石窟 2", "Cave 2" },
            ["A10_SG4_Cave4"] = new[] { "石窟 4", "Cave 4" },
            ["A10_SG5_LearZone"] = new[] { "李耳", "Lear" },
            ["A10_SG6_SisterMemory"] = new[] { "妹妹回憶", "Sister memory" },
        };

        /// <summary>
        /// Entries whose scene has no enemies (auto test 2026-12-19, inactive ones counted): drawn with the
        /// magnifier symbol (the map's "something to look at") and named as such, since Battle Memories is
        /// mostly played for the fights.
        /// </summary>
        private static readonly HashSet<string> NoEnemyScenes = new HashSet<string>
        {
            "A10_SG5_LearZone", "A10_SG6_SisterMemory", "A2_SG1_ReactorControlRoom", "A3_SG2", "A3_SG4",
            "A4_S6_DaoBase_Final", "A4_SG1", "A4_SG4", "A4_SG6_Fifth_Container", "A5_S4b_HerbRoom_Remake",
            "A5_S4d_PoisonRoom", "A9_SG1", "A9_SG2_SisterMemory",
        };

        /// <summary>
        /// Entries whose scene has a mini boss (auto test 2026-12-20, MonsterLevel.MiniBoss): drawn with the
        /// map's mini boss symbol.
        /// </summary>
        private static readonly HashSet<string> MiniBossScenes = new HashSet<string>
        {
            // AG_SG1 has a MiniBoss level Double_Axe_Fat, but it has no name and is not on the wiki's mini boss
            // list (likely the Axe Guard Officer, a regular enemy there), so it keeps the default icon
            "A0_S9_AltarReturned", "A11_SG1_ShinTenRoom", "A7_S2_SectionF_MiniBossFight",
        };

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
            // Lady Ethereal's soulscape hot spring with Huanxian at its far end; entered next to him (SpawnOverrides)
            Placement.Next("A7_S2_SectionF_MiniBossFight", "A7_S2_SectionD"),
            new Placement("A9_SG1", "A9_S2_Remake_4wei", 0.2744f, 0.4180f),
            Placement.Next("A9_SG2_SisterMemory", "A9_SG1"),
            new Placement("AG_SG1", "AG_S1_SenateHall", 0.2051f, 0.2852f),
            // Peach village after the return (the village rescue); their areas are on the map but have no save point
            new Placement("A0_S7_CaveReturned", "A0_S7_CaveReturned"),
            new Placement("A0_S8_VillageReturned", "A0_S8_VillageReturned"),
            new Placement("A0_S9_AltarReturned", "A0_S9_AltarReturned"),
        };

        /// <summary>
        /// A second entry for a scene that has a teleport point, entering it in another story state: a copy of
        /// the scene's own teleport point, one icon to its right, entered with the given flag values
        /// (see <see cref="ScenePresets.VariantSpawn"/>), which stay while the player is in one of
        /// <see cref="Scenes"/>. With <see cref="AtForceSave"/> the player spawns where the values' forced save
        /// point puts them (ForceSaveScene with CurrentScene / CurrentPosX / CurrentPosY), as the game's own
        /// respawn after a death there does.
        /// </summary>
        private sealed class Variant
        {
            public string Scene;
            public string Name;
            public string LocalName;
            public string[][] Values;
            public string[] Scenes;
            public bool AtForceSave;
            /// <summary>Parent (part of its name) of a tomb symbol the entry goes on; the scene's own save point
            /// then goes on the mirror place, across the middle of the area (null: next to the save point).</summary>
            public string TombParent;
        }

        private const string VariantPrefix = "SceneVariant_";
        private static readonly Color VariantTint = new Color(1f, 0.55f, 0.35f, 1f);

        private static readonly Variant[] Variants =
        {
            // Just after waking up from the Eigong memory (sleep pod), the start of the escape, in the state a
            // death there respawns into: the wake-up cutscene and its dialogue are already done
            new Variant
            {
                Scene = "A11_S2_Laboratory_remake", Name = "Escape", LocalName = "逃出研究所", Values = WakePreset.Values,
                Scenes = new[] { "A11_S2_Laboratory_remake", "A11_S1_Hospital_remake" },
                AtForceSave = true,
                TombParent = "A11_S2 Symbol",
            },
        };

        /// <summary>Icons placed on a drawing of the map, kept there by the layout.</summary>
        private static readonly HashSet<GameObject> Pinned = new HashSet<GameObject>();

        private static readonly Dictionary<TeleportPointData, Variant> VariantPoints = new Dictionary<TeleportPointData, Variant>();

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

            // After every prefix, so the merged boss buttons (BossButtonMerge) are on the map too
            private static void Postfix(TeleportUIPanelController __instance)
            {
                if (__instance.name == TeleportPanelName && TeleportTabUnlock.InMemoryMode && !_spread && Clones.Count > 0)
                {
                    _spread = true;
                    Clones.RemoveAll(c => c == null);
                    var groups = Clones.Where(c => c.name.StartsWith(ClonePrefix + DreamPrefix)).ToDictionary(c => c, c => DreamGroup);
                    MapLayout.GroupSlots[DreamGroup] = DreamSlots;
                    MapLayout.Arrange(__instance, HomeAreas.Where(p => p.Key != null).ToDictionary(p => p.Key, p => p.Value), Clones,
                        new HashSet<GameObject>(BossButtonMerge.Pinned.Concat(Pinned)), groups);
                }
            }
        }

        private static bool _spread;

        /// <summary>
        /// Colours every layer of an icon: the button's own image is only its backing, the symbol on it is a
        /// child image. The "player is here" face keeps its colours.
        /// </summary>
        private static void Tint(TeleportPointButton button, Color color)
        {
            foreach (var image in button.GetComponentsInChildren<UnityEngine.UI.Image>(true))
            {
                if (button.catFaceImage == null || !image.transform.IsChildOf(button.catFaceImage.transform))
                {
                    image.color = color;
                }
            }
        }

        /// <summary>
        /// The area each added entry belongs to (the area its door is on; for a chained entry, its first
        /// entry's), which <see cref="MapLayout"/> keeps it inside.
        /// </summary>
        private static readonly Dictionary<GameObject, MinimapAreaUIButton> HomeAreas = new Dictionary<GameObject, MinimapAreaUIButton>();

        /// <summary>
        /// Lady Ethereal's soulscape sections: a dream with no place of its own on the map and one door for all,
        /// so the entries are laid out as one group in their area.
        /// </summary>
        private const string DreamPrefix = "A7_S2_Section";

        private const string DreamGroup = "A7 soulscape";

        /// <summary>
        /// The soulscape group goes like the six of a die, two columns of three, spread evenly over the tall left
        /// part of the L-shaped A7_S1 room (Map_A7_S1 515x299: inside of the left part x 12-210, full height).
        /// </summary>
        private static readonly Vector2[] DreamSlots =
        {
            new Vector2(0.119f, 0.833f), new Vector2(0.312f, 0.833f),
            new Vector2(0.119f, 0.5f), new Vector2(0.312f, 0.5f),
            new Vector2(0.119f, 0.167f), new Vector2(0.312f, 0.167f),
        };

        [HarmonyPatch(typeof(TeleportUIPanelController), "UpdateView")]
        private static class UpdateViewPatch
        {
            private static void Postfix(TeleportUIPanelController __instance)
            {
                if (__instance.name != TeleportPanelName || TeleportTabUnlock.InMemoryMode)
                {
                    return;
                }
                MapLayout.Restore(__instance);
                _spread = false;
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
                else if (VariantPoints.TryGetValue(__instance, out var variant))
                {
                    var spawn = __result.playerSpawnPosition;
                    if (variant.AtForceSave)
                    {
                        // Read once the values are applied (VariantSpawn applies them before asking the position)
                        var fallback = spawn;
                        spawn = () => ForceSavePosition(variant) ?? fallback();
                    }
                    __result.playerSpawnPosition = new ScenePresets.VariantSpawn(
                        $"{variant.Scene} ({variant.Name})", variant.Values, variant.Scenes, spawn).Position;
                }
            }
        }

        /// <summary>
        /// The forced save point's position, as PlayerSpawnPointManager places a respawn: relative to the level.
        /// </summary>
        private static Vector3? ForceSavePosition(Variant variant)
        {
            var save = SingletonBehaviour<SaveManager>.Instance;
            var level = SingletonBehaviour<GameCore>.Instance.gameLevel;
            if (!save.forceSaveFlag.CurrentValue || save.forceSaveLevel.CurrentValue != variant.Scene
                || level == null || level.SceneName != variant.Scene)
            {
                Plugin.Log.LogWarning($"[Entries] {variant.Scene} {variant.Name}: no forced save point here, using the teleport point");
                return null;
            }
            var origin = level.gameObject.transform.position;
            return new Vector3(origin.x + save.forceSaveScenePositionX.CurrentValue, origin.y + save.forceSaveScenePositionY.CurrentValue, 0f);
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
                    bool cjk = __result.Any(c => c >= 0x2E80);
                    if (PartNames.TryGetValue(scene, out var part))
                    {
                        __result += cjk ? "・" + part[0] : " - " + part[1];
                    }
                }
                else if (VariantPoints.TryGetValue(__instance, out var variant))
                {
                    bool cjk = __result != null && __result.Any(c => c >= 0x2E80);
                    __result = $"{__result} ({(cjk ? variant.LocalName : variant.Name)})";
                }
            }
        }

        /// <summary>
        /// The entry points created so far (for the auto test).
        /// </summary>
        internal static IEnumerable<TeleportPointData> EntryPoints => EntryScenes.Keys.Concat(VariantPoints.Keys);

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
            _spread = false;
            HomeAreas.Clear();
            Pinned.Clear();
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
            // First, so the entries placed in their areas can take their pictures
            try
            {
                AddHiddenPoints(panel, content, areas, skipped, template);
            }
            catch (System.Exception e)
            {
                // Never leave the teleport map half built
                Plugin.Log.LogError($"[Entries] Hidden points failed: {e}");
            }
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
                var pictureArea = area ?? (HomeAreas.TryGetValue(after, out var chainArea) ? chainArea : null);
                CopyPicture(point, pictureArea != null ? pictureArea.mapData.sceneID : after.GetComponent<TeleportPointButton>().teleportPoint.sceneName);
                EntryScenes[point] = scene;

                GameObject clone = Object.Instantiate(template.gameObject, content, worldPositionStays: false);
                clone.name = ClonePrefix + scene;
                var button = clone.GetComponent<TeleportPointButton>();
                button.teleportPoint = point;
                button.bindingUIPanel = panel;
                AutoAttributeManager.AutoReferenceAllChildren(clone);
                string symbol = NoEnemyScenes.Contains(scene) ? "Map_Icons_1" : MiniBossScenes.Contains(scene) ? "Map_Icons_2" : null;
                var framed = symbol != null && button.image != null ? MapIcons.Framed(button.image.sprite, symbol) : null;
                if (framed != null)
                {
                    button.image.sprite = framed;
                    Tint(button, MiniBossScenes.Contains(scene) ? BossButtonMerge.BossTint : Color.white);
                }
                else
                {
                    Tint(button, EntryTint);
                }
                if (after != null)
                {
                    // Just right of the previous entry; MapLayout spreads the chain out inside its area, in order
                    var afterRect = (RectTransform)after.transform;
                    ((RectTransform)clone.transform).anchoredPosition =
                        afterRect.anchoredPosition + new Vector2(Mathf.Max(afterRect.rect.width, 30f) * 0.3f, 0f);
                    if (HomeAreas.TryGetValue(after, out var afterArea))
                    {
                        HomeAreas[clone] = afterArea;
                    }
                }
                else
                {
                    clone.transform.position = placement.Ratio.x >= 0f ? AreaPoint(area, placement.Ratio) : AreaPoint(area, new Vector2(0.5f, 0.5f));
                    HomeAreas[clone] = area;
                }
                placed[scene] = clone;
                Plugin.Log.LogInfo($"[Entries] {scene}: \"{point.Title}\" at {((RectTransform)clone.transform).anchoredPosition}");
                panel.teleportPointButtons.Add(button);
                Clones.Add(clone);
            }
            AddVariants(panel, content, skipped);
            Plugin.Log.LogInfo($"[Entries] Added {Clones.Count} scene entries to the teleport map");
            if (skipped.Count > 0)
            {
                Plugin.Log.LogWarning($"[Entries] Not placed: {string.Join(", ", skipped)}");
            }
        }

        /// <summary>
        /// Areas whose teleport points all show the WIP placeholder (or that have none): the entries there take
        /// the picture of the area next to them instead.
        /// </summary>
        private static readonly Dictionary<string, string> PictureFallback = new Dictionary<string, string>
        {
            ["AG_S1_SenateHall"] = "AG_S2_YiBase",
            ["A4_S6_DaoBase_Final"] = "A4_S3_ControlRoom_Final",
            ["A0_S7_CaveReturned"] = "A0_S10_SpaceshipYard",
            ["A0_S8_VillageReturned"] = "A0_S10_SpaceshipYard",
            ["A0_S9_AltarReturned"] = "A0_S10_SpaceshipYard",
        };

        /// <summary>
        /// The placeholder the game gives teleport points it never shows (elevators, test points).
        /// </summary>
        private const string PlaceholderPicture = "WIP";

        private static bool HasPicture(TeleportPointData t)
        {
            return t.staticSprite != null
                || (t.spriteRef != null && t.spriteRef.IsRuntimeKeyValid && t.spriteRef.AssetName != PlaceholderPicture);
        }

        /// <summary>
        /// Gives an entry the preview picture of the area it is placed in (that area's save point, otherwise
        /// another of its teleport points, never a boss figure or the WIP placeholder) instead of the copied
        /// template's. Areas without one use <see cref="PictureFallback"/>.
        /// </summary>
        private static void CopyPicture(TeleportPointData point, string areaScene)
        {
            var all = Resources.FindObjectsOfTypeAll<TeleportPointData>()
                .Where(t => t != null && t != point && !t.name.StartsWith(BossClonePrefix) && !t.name.StartsWith(ClonePrefix)
                    && !t.name.StartsWith(VariantPrefix) && !t.name.StartsWith("VR_Challenge") && HasPicture(t))
                .ToList();
            string scene = areaScene;
            TeleportPointData from = null;
            while (scene != null)
            {
                from = all.Where(t => t.sceneName == scene)
                    .OrderBy(t => t.name.Contains("SavePoint") ? 0 : 1)
                    .ThenBy(t => t.name, System.StringComparer.Ordinal)
                    .FirstOrDefault();
                if (from != null || !PictureFallback.TryGetValue(scene, out scene))
                {
                    break;
                }
            }
            if (from == null)
            {
                Plugin.Log.LogInfo($"[Entries] {point.name}: no picture in {areaScene}, keeping the default");
                return;
            }
            Plugin.Log.LogInfo($"[Entries] {point.name}: picture of {from.name} ({from.sceneName})");
            point.staticSprite = from.staticSprite;
            point.spriteRef = from.spriteRef;
            point.smallSpriteRef = from.smallSpriteRef;
        }

        /// <summary>
        /// The game's own teleport points that the teleport map never shows (giant elevator arrivals), added as
        /// entries at their own map position. Teleporting uses the point itself, so the game's arrival runs as usual.
        /// AG_S1's giant elevator (2026-12-20): the Central Hall has no save point, and its other way in (A2_S6's
        /// alarm door, or AG_SG1 behind a turret) is shut in Battle Memories; the player walks out of the elevator.
        /// </summary>
        private static readonly string[] HiddenPoints = { "AG_S1_Elevator_Interactable_TeleportPoint" };

        private const string HiddenPrefix = "HiddenPoint_";

        private static void AddHiddenPoints(TeleportUIPanelController panel, RectTransform content, MinimapAreaUIButton[] areas, List<string> skipped,
            TeleportPointButton template)
        {
            var all = Resources.FindObjectsOfTypeAll<TeleportPointData>();
            foreach (string name in HiddenPoints)
            {
                var point = all.FirstOrDefault(t => t != null && t.name == name);
                var area = point == null ? null : areas.FirstOrDefault(a => a.mapData != null && a.mapData.sceneID == point.sceneName);
                var source = point == null ? null : panel.teleportPointButtons
                    .Where(b => b != null && b.teleportPoint != null && b.teleportPoint.sceneName == point.sceneName
                        && !b.name.StartsWith(BossClonePrefix) && !b.name.StartsWith(ClonePrefix) && !b.name.StartsWith(VariantPrefix))
                    .FirstOrDefault() ?? template;
                if (point == null || area == null || area.MapImage == null || source == null)
                {
                    skipped.Add($"{name} (point {(point != null)}, area {(area != null)}, button {(source != null)})");
                    continue;
                }
                if (panel.teleportPointButtons.Any(b => b != null && b.teleportPoint == point))
                {
                    continue;
                }
                if (point.levelMapData == null)
                {
                    // Elevator points have none; the teleport map reads it for every button (position,
                    // description), so it is filled in memory only, never saved
                    point.levelMapData = area.mapData;
                }
                if (!HasPicture(point))
                {
                    CopyPicture(point, point.sceneName);
                }
                GameObject clone = Object.Instantiate(source.gameObject, content, worldPositionStays: false);
                clone.name = HiddenPrefix + name;
                var button = clone.GetComponent<TeleportPointButton>();
                button.teleportPoint = point;
                button.bindingUIPanel = panel;
                AutoAttributeManager.AutoReferenceAllChildren(clone);
                Tint(button, EntryTint);
                // The point's own map data can be missing (elevator points), so its position is read through its area
                clone.transform.position = AreaPoint(area, area.mapData.WorldPositionToImageRatio(point.TeleportPosition));
                HomeAreas[clone] = area;
                Plugin.Log.LogInfo($"[Entries] {name}: map={(point.levelMapData != null ? point.levelMapData.name : "none")} at {((RectTransform)clone.transform).anchoredPosition}");
                panel.teleportPointButtons.Add(button);
                Clones.Add(clone);
            }
        }

        /// <summary>
        /// Add the <see cref="Variants"/> entries, each next to the scene's own teleport button.
        /// </summary>
        private static void AddVariants(TeleportUIPanelController panel, RectTransform content, List<string> skipped)
        {
            foreach (var variant in Variants)
            {
                var source = panel.teleportPointButtons
                    .Where(b => b != null && b.teleportPoint != null && b.teleportPoint.sceneName == variant.Scene
                        && !b.name.StartsWith(BossClonePrefix) && !b.name.StartsWith(ClonePrefix) && !b.name.StartsWith(VariantPrefix))
                    .OrderBy(b => b.teleportPoint.name.Contains("SavePoint") ? 0 : 1)
                    .FirstOrDefault();
                if (source == null)
                {
                    skipped.Add($"{variant.Scene} {variant.Name} (no teleport point of the scene)");
                    continue;
                }
                var point = Object.Instantiate(source.teleportPoint);
                point.name = VariantPrefix + variant.Scene;
                VariantPoints[point] = variant;
                if (!HasPicture(point))
                {
                    CopyPicture(point, variant.Scene);
                }

                GameObject clone = Object.Instantiate(source.gameObject, content, worldPositionStays: false);
                clone.name = VariantPrefix + variant.Scene;
                var button = clone.GetComponent<TeleportPointButton>();
                button.teleportPoint = point;
                button.bindingUIPanel = panel;
                AutoAttributeManager.AutoReferenceAllChildren(clone);
                Tint(button, VariantTint);
                var sourceRect = (RectTransform)source.transform;
                ((RectTransform)clone.transform).anchoredPosition =
                    sourceRect.anchoredPosition + new Vector2(Mathf.Max(sourceRect.rect.width, 30f) * IconGap, 0f);
                if (variant.TombParent != null)
                {
                    PlaceOnTomb(panel, content, variant, clone, source);
                }
                Plugin.Log.LogInfo($"[Entries] {variant.Scene} {variant.Name}: \"{point.Title}\" from {source.teleportPoint.name} "
                    + $"at {((RectTransform)clone.transform).anchoredPosition}");
                panel.teleportPointButtons.Add(button);
                Clones.Add(clone);
            }
        }

        /// <summary>
        /// Put a variant entry on its tomb symbol and the scene's own save point on the mirror place across the
        /// middle of the area; both stay there (<see cref="Pinned"/>).
        /// </summary>
        private static void PlaceOnTomb(TeleportUIPanelController panel, RectTransform content, Variant variant, GameObject clone, TeleportPointButton source)
        {
            var area = panel.GetComponentsInChildren<MinimapAreaUIButton>(true).FirstOrDefault(a => a.mapData == source.teleportPoint.levelMapData);
            if (area == null || area.MapImage == null
                || !BossButtonMerge.ArtPoint(panel, "Map_MapSymbols Big_3", variant.TombParent, BossButtonMerge.TombCentre, out var tomb))
            {
                Plugin.Log.LogWarning($"[Entries] {variant.Scene} {variant.Name}: no tomb under {variant.TombParent} or no area, kept next to the save point");
                return;
            }
            clone.transform.position = tomb;
            Vector3 middle = AreaPoint(area, new Vector2(0.5f, 0.5f));
            MapLayout.MoveHome(source.transform, new Vector3(2f * middle.x - tomb.x, tomb.y, tomb.z), content);
            Pinned.Add(clone);
            Pinned.Add(source.gameObject);
            Plugin.Log.LogInfo($"[Entries] {variant.Scene} {variant.Name}: on the tomb of {variant.TombParent}, {source.name} across the area");
        }

        /// <summary>
        /// World position of a map-image ratio (0..1 from the bottom left) inside an area of the teleport map.
        /// </summary>
        internal static Vector3 AreaPoint(MinimapAreaUIButton area, Vector2 ratio)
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
        /// Where the player appears in a scene without a teleport point: the level's SpawnPoint, otherwise its
        /// PlayerStartSpawnPoint, otherwise
        /// its first SceneConnectionPoint. Called once the scene has loaded. Logs the doors and where they lead.
        /// </summary>
        /// <summary>
        /// Entries that start next to their mini boss instead of at the level's spawn, which is a whole level
        /// away (auto test 2026-12-20: Huanxian at (7968, 572), the level spawn at x 5899).
        /// </summary>
        private static readonly Dictionary<string, Vector3> SpawnOverrides = new Dictionary<string, Vector3>
        {
            ["A7_S2_SectionF_MiniBossFight"] = new Vector3(7668f, 592f, 0f),
        };

        internal static Vector3 SpawnPosition(string scene)
        {
            if (SpawnOverrides.TryGetValue(scene, out var at))
            {
                Plugin.Log.LogInfo($"[Entries] {scene}: spawn at {at} (next to the mini boss)");
                return at;
            }
            var doors = Object.FindObjectsOfType<SceneConnectionPoint>()
                .Where(d => d.gameObject.scene.name == scene).OrderBy(d => d.name).ToList();
            Plugin.Log.LogInfo($"[Entries] {scene}: {doors.Count} doors: "
                + string.Join(" | ", doors.Select(d => $"{d.name} -> {SafeTarget(d)}")));
            // The level's own default spawn, the game's last fallback for placing the player in the level
            // (PlayerSpawnPointManager.GetPlayerSpawnPosition)
            var level = SingletonBehaviour<GameCore>.Instance.gameLevel;
            if (level != null && level.gameObject.scene.name == scene && level.SpawnPoint != null)
            {
                Plugin.Log.LogInfo($"[Entries] {scene}: spawn at level SpawnPoint {level.SpawnPoint.name} {level.SpawnPoint.transform.position}");
                return level.SpawnPoint.transform.position;
            }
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
