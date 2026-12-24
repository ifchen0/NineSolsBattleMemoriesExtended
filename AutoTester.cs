using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug-only auto test (config Debug.AutoTest): enters Battle Memories from the title screen, then
    ///  - mode "points": teleports to every teleport point in turn, or
    ///  - mode "scenes": enters every gameplay scene that has no teleport point, spawning at a door
    ///    (SceneConnectionPoint) of that scene, to see which could get a map entry of their own,
    /// and records whether the player gets control back, and which StuckCutsceneFallback steps were needed. Results go to the BepInEx log as "[AutoTest]" lines; the game
    /// quits when done if Debug.AutoTestQuit is set. Saves are already blocked in memory mode (MemorySaveBlock).
    /// </summary>
    internal sealed class AutoTester : MonoBehaviour
    {
        private const float TitleWaitSeconds = 5f;
        private const float SceneChangeStartTimeout = 5f;
        private const float SceneLoadTimeout = 60f;
        private const float ControlTimeout = 30f;
        private const float StableActionSeconds = 3f;
        private const float DialogueSkipAfterSeconds = 1f;

        internal static string Filter = "";
        internal static string Mode = "points";

        /// <summary>
        /// When 0 or more, Battle Memories is started from this regular save slot (read-only, every save
        /// blocked) instead of the built-in data, to read the flags of a real playthrough.
        /// </summary>
        internal static int SourceSlot = -1;

        /// <summary>
        /// Appended to the SourceSlot folder name, e.g. "_BeforeNoReturnPoint".
        /// </summary>
        internal static string SourceSlotSuffix = "";

        /// <summary>
        /// Scenes never worth an entry: system screens, prologue and endings, story memories, tutorials.
        /// </summary>
        private static readonly string[] ExcludedScenePrefixes =
        {
            "A0_S1_", "A0_S2_", "A0_S3_", "A0_S5", "A0_S6_", "VR_", "AG_Tutorial", "結局演出", "ClearTransition", "LoadingScene", "Logo", "TitleScreenMenu",
            "A11_S3_Credit", "AG_GoHomeEnding", "A11_S0_Boss_YiGung_回蓬萊", "A7_S6_Memory_Butterfly_CutScene",
        };
        internal static bool QuitWhenDone = true;

        private readonly List<string> _results = new List<string>();

        private IEnumerator Start()
        {
            Plugin.Log.LogInfo($"[AutoTest] Enabled, mode={Mode} filter=\"{Filter}\"");

            // Title screen: start Battle Memories once the menu has settled
            StartMenuLogic menu = null;
            while (menu == null)
            {
                if (TeleportTabUnlock.InMemoryMode)
                {
                    break;
                }
                menu = FindObjectOfType<StartMenuLogic>();
                yield return new WaitForSecondsRealtime(0.5f);
            }
            if (menu != null)
            {
                yield return new WaitForSecondsRealtime(TitleWaitSeconds);
                if (SourceSlot >= 0)
                {
                    MemorySaveBlock.BlockAllSaves = true;
                    MemorySaveBlock.AllowSlot = SourceSlot;
                    MemorySaveBlock.AllowSlotSuffix = SourceSlotSuffix;
                    Plugin.Log.LogInfo($"[AutoTest] Starting Battle Memories from slot {SourceSlot} (read-only)");
                    Cysharp.Threading.Tasks.UniTaskExtensions.Forget(
                        menu.CreateOrLoadSaveSlotAndPlay(SourceSlot, false, false, true));
                }
                else
                {
                    Plugin.Log.LogInfo("[AutoTest] Starting Battle Memories");
                    menu.StartMemoryChallenge();
                }
            }
            while (!InHubReady())
            {
                yield return new WaitForSecondsRealtime(0.5f);
            }
            yield return new WaitForSecondsRealtime(2f);
            if (DamageProbe.Enabled)
            {
                DamageProbe.Run();
            }
            if (JadeProbe.Enabled)
            {
                JadeProbe.Run();
            }
            if (AttackAnalyzer.Enabled)
            {
                yield return AttackAnalyzer.Run();
            }
            if (MoveAnalyzer.Enabled)
            {
                yield return MoveAnalyzer.Run();
            }
            if (PlayerMoveMeter.Enabled)
            {
                yield return PlayerMoveMeter.Run();
            }
            if (HubYi.Enabled)
            {
                yield return HubYi.RunTest(this);
            }

            LogItems();
            if (Mode == "map")
            {
                yield return CheckMapLayout();
                Plugin.Log.LogInfo("[AutoTest] ===== Done =====");
                if (QuitWhenDone)
                {
                    Application.Quit();
                }
                yield break;
            }
            LogSceneInventory();
            var core = SingletonBehaviour<GameCore>.Instance;
            var entries = new List<KeyValuePair<string, System.Action>>();
            if (Mode == "entries")
            {
                SceneEntryButtons.EnsureEntries();
                foreach (var point in SceneEntryButtons.EntryPoints.Where(p => MatchesFilter(p.name, p.sceneName)).OrderBy(p => p.sceneName).ThenBy(p => p.name).ToList())
                {
                    entries.Add(new KeyValuePair<string, System.Action>(
                        $"{point.name} ({point.sceneName})", () => core.TeleportToSavePoint(point)));
                }
            }
            else if (Mode == "scenes")
            {
                foreach (var scene in CollectScenesWithoutPoints())
                {
                    entries.Add(new KeyValuePair<string, System.Action>(scene, () => core.ChangeScene(DoorEntry(scene))));
                }
            }
            else
            {
                foreach (var point in CollectPoints())
                {
                    entries.Add(new KeyValuePair<string, System.Action>(
                        $"{point.name} ({point.sceneName})", () => core.TeleportToSavePoint(point)));
                }
            }
            Plugin.Log.LogInfo($"[AutoTest] {entries.Count} entries to test");
            for (int i = 0; i < entries.Count; i++)
            {
                if (!TeleportTabUnlock.InMemoryMode)
                {
                    Plugin.Log.LogError("[AutoTest] Left Battle Memories, stopping");
                    break;
                }
                yield return TestEntry($"{i + 1}/{entries.Count} {entries[i].Key}", entries[i].Value);
            }
            if (TeleportTabUnlock.InMemoryMode)
            {
                // Back to the hub, so the hub return (MemoryStateReset) is covered too
                var hub = ScriptableObjectSingleton<GameConfig>.Instance.memoryChallengeStartPoint;
                yield return TestEntry("hub return", () => core.TeleportToSavePoint(hub));
            }

            Plugin.Log.LogInfo("[AutoTest] ===== Summary =====");
            foreach (var line in _results)
            {
                Plugin.Log.LogInfo("[AutoTest] " + line);
            }
            DoorProbe.LogSummary();
            Plugin.Log.LogInfo("[AutoTest] ===== Done =====");
            if (QuitWhenDone)
            {
                Application.Quit();
            }
        }

        private static bool InHubReady() =>
            TeleportTabUnlock.InMemoryMode
            && SingletonBehaviour<GameCore>.IsAvailable()
            && SingletonBehaviour<GameCore>.Instance.currentCoreState == GameCore.GameCoreState.Playing
            && SingletonBehaviour<GameCore>.Instance.player != null
            && SingletonBehaviour<GameCore>.Instance.player.playerInput.currentStateType == PlayerInputStateType.Action;

        /// <summary>
        /// Every scene in the build with its teleport points, to see which scenes the map cannot reach.
        /// </summary>
        /// <summary>
        /// Lists every item collection with its items, their type text and whether the Battle Memories data
        /// holds them, to find the key items doors and NPCs check.
        /// </summary>
        private static void LogItems()
        {
            foreach (var entry in Resources.FindObjectsOfTypeAll<EncyclopediaItem>().Where(e => e.type == EncyclepediaItemType.Enemy || e.type == EncyclepediaItemType.Character).OrderBy(e => e.name))
            {
                string title;
                try
                {
                    title = entry.Title;
                }
                catch (System.Exception e)
                {
                    title = e.GetType().Name;
                }
                Plugin.Log.LogInfo($"[Pedia] {entry.type} {entry.name} | {title} | static={(entry.staticSprite != null ? entry.staticSprite.name : "-")} ref={entry.spriteRef != null}");
            }
            foreach (var collection in Resources.FindObjectsOfTypeAll<ItemDataCollection>().OrderBy(c => c.name))
            {
                Plugin.Log.LogInfo($"[Items] collection {collection.name}: {collection.gameFlagDataList.Count} items");
                foreach (var item in collection.gameFlagDataList.Where(i => i != null))
                {
                    string title, type;
                    try
                    {
                        title = item.Title;
                        type = item.typeStr.ToString();
                    }
                    catch (System.Exception e)
                    {
                        title = type = e.GetType().Name;
                    }
                    Plugin.Log.LogInfo($"[Items]   {item.name} | {title} | type={type} | acquired={item.acquired?.CurrentValue} "
                        + $"unlocked={item.unlocked?.CurrentValue} important={item.IsImportantObject} class={item.GetType().Name}");
                }
            }
        }

        private static void LogSceneInventory()
        {
            var core = SingletonBehaviour<GameCore>.Instance;
            core.FetchScenes();
            var byScene = Resources.FindObjectsOfTypeAll<TeleportPointData>()
                .Where(p => p != null && !string.IsNullOrEmpty(p.sceneName))
                .GroupBy(p => p.sceneName)
                .ToDictionary(g => g.Key, g => g.Select(p => p.name).Distinct().OrderBy(n => n).ToList());
            int without = 0;
            Plugin.Log.LogInfo($"[Inventory] {core.allScenes.Count} scenes in build");
            foreach (var scene in core.allScenes.OrderBy(s => s))
            {
                if (byScene.TryGetValue(scene, out var names))
                {
                    Plugin.Log.LogInfo($"[Inventory] {scene}: {names.Count} | {string.Join(" | ", names)}");
                }
                else
                {
                    without++;
                    Plugin.Log.LogInfo($"[Inventory] {scene}: 0");
                }
            }
            Plugin.Log.LogInfo($"[Inventory] {without} scenes without a teleport point");
        }

        /// <summary>
        /// Filter is one or more texts separated by '|'; empty matches everything.
        /// </summary>
        private static bool MatchesFilter(params string[] names)
        {
            if (Filter.Length == 0)
            {
                return true;
            }
            var parts = Filter.Split('|');
            return names.Any(n => parts.Any(f => f.Length > 0 && n.Contains(f)));
        }

        private static List<TeleportPointData> CollectPoints()
        {
            var core = SingletonBehaviour<GameCore>.Instance;
            core.FetchScenes();
            var hub = ScriptableObjectSingleton<GameConfig>.Instance.memoryChallengeStartPoint;
            return Resources.FindObjectsOfTypeAll<TeleportPointData>()
                .Where(p => p != null && p != hub && !string.IsNullOrEmpty(p.sceneName)
                    && core.allScenes.Contains(p.sceneName)
                    && MatchesFilter(p.name, p.sceneName))
                .GroupBy(p => p.name).Select(g => g.First())
                .OrderBy(p => p.actNum).ThenBy(p => p.name)
                .ToList();
        }

        /// <summary>
        /// Gameplay scenes without a teleport point (see ExcludedScenePrefixes).
        /// </summary>
        private static List<string> CollectScenesWithoutPoints()
        {
            var core = SingletonBehaviour<GameCore>.Instance;
            core.FetchScenes();
            var withPoints = new HashSet<string>(Resources.FindObjectsOfTypeAll<TeleportPointData>()
                .Where(p => p != null && !string.IsNullOrEmpty(p.sceneName)).Select(p => p.sceneName));
            return core.allScenes
                .Where(s => !withPoints.Contains(s) && !ExcludedScenePrefixes.Any(s.StartsWith)
                    && MatchesFilter(s))
                .Distinct().OrderBy(s => s).ToList();
        }

        /// <summary>
        /// Enter a scene as if through one of its doors: spawn at its PlayerStartSpawnPoint if it has one,
        /// otherwise at its first SceneConnectionPoint. Logs the doors found, with where each one leads.
        /// </summary>
        private static SceneConnectionPoint.ChangeSceneData DoorEntry(string scene)
        {
            return new SceneConnectionPoint.ChangeSceneData
            {
                sceneName = scene,
                changeSceneMode = SceneConnectionPoint.ChangeSceneMode.Teleport,
                fadeColor = Color.black,
                playerSpawnPosition = () => SceneEntryButtons.SpawnPosition(scene),
            };
        }

        /// <summary>
        /// Doors of the loaded scene that lead to a scene with a map entry, with their world position and the
        /// scene's map ratio, to place those entries where they attach on the map.
        /// </summary>
        private static void LogDoorsToEntryScenes(GameCore core)
        {
            if (core.gameLevel == null)
            {
                return;
            }
            string current = core.gameLevel.gameObject.scene.name;
            var mapData = MapTool.FindMapSetting(core.gameLevel);
            var targets = new HashSet<string>(SceneEntryButtons.Scenes);
            // Include inactive doors: some are switched on by story state
            foreach (var door in Resources.FindObjectsOfTypeAll<SceneConnectionPoint>())
            {
                string target;
                try
                {
                    target = door.scene.SceneName;
                }
                catch (System.Exception)
                {
                    continue;
                }
                if (door.gameObject.scene.name != current || !targets.Contains(target))
                {
                    continue;
                }
                Vector3 pos = door.transform.position;
                string ratio = mapData != null ? mapData.WorldPositionToImageRatio(pos).ToString("F4") : "no map";
                Plugin.Log.LogInfo($"[Doors] {current} -> {target} {door.name} active={door.gameObject.activeInHierarchy} pos={pos} map={(mapData == null ? "null" : mapData.name)} ratio={ratio}");
            }
        }

        /// <summary>
        /// "map" mode: opens the teleport map as the save point menu does, logs the on-screen distance between
        /// every two icons closer than twice an icon's size, and takes a screenshot with each such icon selected
        /// (BepInEx/mapshots).
        /// </summary>
        private IEnumerator CheckMapLayout()
        {
            // As a player does: open the hub save point's menu, then pick the teleport map
            var savePoint = FindObjectOfType<SavePoint>();
            if (savePoint == null)
            {
                Plugin.Log.LogError("[Map] No save point in the hub");
                yield break;
            }
            Plugin.Log.LogInfo($"[Map] Opening the menu of {savePoint.name}");
            // Sit at it as the interaction does; the menu shows once the sitting animation (or the hub's
            // horn cutscene) is over
            savePoint.SaveSpawnPosition();
            yield return new WaitForSecondsRealtime(10f);
            Plugin.Log.LogInfo("[Map] Picking the teleport map");
            SingletonBehaviour<GameCore>.Instance.savePanelUiController.TeleportButton.onSubmit.Invoke();
            TeleportUIPanelController panel = null;
            for (float t = 0f; t < 8f && panel == null; t += 0.5f)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                if (t == 3f)
                {
                    // The button ignores the submit while UI input is off; open the menu as it would
                    Plugin.Log.LogInfo("[Map] Opening the teleport menu directly");
                    SingletonBehaviour<UIManager>.Instance.ShowMenu(PlayerInfoPanelType.TeleportPanel);
                }
                panel = Resources.FindObjectsOfTypeAll<TeleportUIPanelController>()
                    .FirstOrDefault(p => p.name == "TeleportPanel Tab" && p.gameObject.scene.IsValid() && p.gameObject.activeInHierarchy);
            }
            if (panel == null)
            {
                Plugin.Log.LogError("[Map] Teleport panel not shown: "
                    + string.Join(", ", Resources.FindObjectsOfTypeAll<TeleportUIPanelController>().Where(p => p.gameObject.scene.IsValid())
                        .Select(p => $"{p.name} active={p.gameObject.activeInHierarchy}")));
                yield break;
            }
            yield return new WaitForSecondsRealtime(2f);
            var canvas = panel.GetComponentInParent<Canvas>().rootCanvas;
            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var buttons = panel.teleportPointButtons.Where(b => b != null && b.gameObject.activeInHierarchy).ToList();
            var corners = new Vector3[4];
            Vector2 Screen(Vector3 world) => RectTransformUtility.WorldToScreenPoint(cam, world);
            ((RectTransform)buttons[0].transform).GetWorldCorners(corners);
            float size = Vector2.Distance(Screen(corners[0]), Screen(corners[2])) / Mathf.Sqrt(2f);
            Plugin.Log.LogInfo($"[Map] {buttons.Count} icons, icon size {size:F0}px, screen {UnityEngine.Screen.width}x{UnityEngine.Screen.height}");
            foreach (var g in buttons.GroupBy(b => (b.name.Split('_')[0], b.image != null && b.image.sprite != null ? b.image.sprite.name : "-")))
            {
                Plugin.Log.LogInfo($"[Map] icons {g.Key.Item1}: sprite {g.Key.Item2} x{g.Count()}");
            }
            var pos = buttons.Select(b => Screen(b.transform.position)).ToList();
            var close = new HashSet<int>();
            for (int i = 0; i < buttons.Count; i++)
            {
                for (int j = i + 1; j < buttons.Count; j++)
                {
                    float d = Vector2.Distance(pos[i], pos[j]);
                    if (d < size * 2f)
                    {
                        close.Add(i);
                        close.Add(j);
                        Plugin.Log.LogInfo($"[Map] close {d:F0}px ({d / size:F2} icons): {Label(buttons[i])} | {Label(buttons[j])}");
                    }
                }
            }
            // The map's drawings (tombs, trees, ...) besides the icons, to place boss icons on what the map draws
            var content = panel.scrollRect.content;
            foreach (var img in content.GetComponentsInChildren<UnityEngine.UI.Image>(true)
                .Where(i => i.sprite != null && i.GetComponentInParent<TeleportPointButton>(true) == null))
            {
                Vector2 at = content.InverseTransformPoint(img.transform.position);
                var area = img.GetComponentInParent<MinimapAreaUIButton>(true);
                Plugin.Log.LogInfo($"[MapArt] {img.sprite.name} \"{img.name}\" at ({at.x:F0},{at.y:F0}) size {img.rectTransform.rect.width:F0}x{img.rectTransform.rect.height:F0} "
                    + $"active={img.gameObject.activeInHierarchy} area={(area != null && area.mapData != null ? area.mapData.sceneID : "-")} parent={img.transform.parent?.name}");
            }
            foreach (var b in buttons)
            {
                Vector2 at = content.InverseTransformPoint(b.transform.position);
                Plugin.Log.LogInfo($"[MapIcon] {b.name} at ({at.x:F0},{at.y:F0})");
            }
            string dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "mapshots");
            System.IO.Directory.CreateDirectory(dir);
            ExportMapSprites(System.IO.Path.Combine(dir, "sprites"));
            // Every boss icon too, to check where it sits on the map's drawings
            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i].name.StartsWith("MergedBoss_"))
                {
                    close.Add(i);
                }
            }
            foreach (int i in close.OrderBy(i => i))
            {
                buttons[i].GetComponent<UnityEngine.UI.Selectable>()?.Select();
                panel.FocusOn((RectTransform)buttons[i].transform, 0f);
                yield return new WaitForSecondsRealtime(0.8f);
                string file = System.IO.Path.Combine(dir, $"{i:D3}_{buttons[i].name}.png");
                ScreenCapture.CaptureScreenshot(file);
                Plugin.Log.LogInfo($"[Map] shot {file}: {Label(buttons[i])}");
                yield return new WaitForSecondsRealtime(0.3f);
            }
        }

        /// <summary>
        /// Saves every map symbol sprite used by the teleport and map panels as a PNG (BepInEx/mapshots/sprites),
        /// to pick an icon for the entries. Atlas textures are not readable, so each sprite is copied through a
        /// render texture.
        /// </summary>
        private static void ExportMapSprites(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            var sprites = Resources.FindObjectsOfTypeAll<UnityEngine.UI.Image>()
                .Where(i => i.sprite != null && i.gameObject.scene.IsValid())
                .Select(i => i.sprite)
                .Where(sp => sp.name.StartsWith("Map_MapSymbols") || sp.name.StartsWith("Map_Icons") || sp.name.StartsWith("Map_icon") || sp.name == "Map_古樹")
                // The teleport map's area images too, to see what MapLayout reads as an area's shape
                .Concat(Resources.FindObjectsOfTypeAll<MinimapAreaUIButton>().Where(a => a.gameObject.scene.IsValid() && a.MapImage != null && a.MapImage.sprite != null)
                    .Select(a => a.MapImage.sprite))
                .GroupBy(sp => sp.name).Select(g => g.First()).ToList();
            foreach (var sprite in sprites)
            {
                var tex = sprite.texture;
                var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(tex, rt);
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var r = sprite.textureRect;
                var copy = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(r.x, r.y, r.width, r.height), 0, 0);
                copy.Apply();
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, sprite.name + ".png"), ImageConversion.EncodeToPNG(copy));
                Object.Destroy(copy);
            }
            Plugin.Log.LogInfo($"[Map] Exported {sprites.Count} map sprites to {dir}");
        }

        /// <summary>
        /// What a scene holds, to pick its map icon: enemy levels with names, and counts of components whose
        /// type names suggest chests, pickups or things to interact with.
        /// </summary>
        /// <summary>
        /// Moves the player next to each Boss or MiniBoss level monster in turn and saves a screenshot
        /// (BepInEx/mapshots/monsters), to see what those monsters are.
        /// </summary>
        private static IEnumerator ShootBosses(string scene, List<MonsterBase> monsters)
        {
            string dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "mapshots", "monsters");
            System.IO.Directory.CreateDirectory(dir);
            int n = 0;
            foreach (var m in monsters.Where(m => m != null && m.monsterStat != null && m.monsterStat.monsterLevel >= MonsterLevel.MiniBoss))
            {
                Vector3 pos = m.transform.position;
                Player.i.transform.position = pos + new Vector3(-120f, 0f, 0f);
                yield return new WaitForSecondsRealtime(2f);
                string file = System.IO.Path.Combine(dir, $"{scene}_{n++:D2}.png");
                ScreenCapture.CaptureScreenshot(file);
                Plugin.Log.LogInfo($"[Shot] {file}: {m.name} active={m.gameObject.activeInHierarchy} dead={m.IsDead()} at ({pos.x:F0},{pos.y:F0}) now ({m.transform.position.x:F0},{m.transform.position.y:F0})");
                yield return new WaitForSecondsRealtime(0.5f);
                LogBossDoors(scene, "near boss +2s");
                yield return new WaitForSecondsRealtime(10f);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, $"{scene}_{n - 1:D2}_later.png"));
                Plugin.Log.LogInfo($"[Shot] +12s: {m.name} active={m.gameObject.activeInHierarchy} dead={m.IsDead()} player ({Player.i.transform.position.x:F0},{Player.i.transform.position.y:F0})");
                LogBossDoors(scene, "near boss +12s");
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        /// <summary>
        /// Logs the door objects of a boss room (boss fight doors and Battle Memories challenge doors) with their
        /// active state and the clip their animators play, to see which doors the fight closes.
        /// </summary>
        private static void LogBossDoors(string scene, string label)
        {
            foreach (var t in Object.FindObjectsOfType<Transform>(true).Where(t => t.gameObject.scene.name == scene
                && (t.name.Contains("BossDoor") || t.name.Contains("BlastDoor") || t.name.Contains("Door6x"))
                && (t.parent == null || !(t.parent.name.Contains("BossDoor") || t.parent.name.Contains("BlastDoor") || t.parent.name.Contains("Door6x")))))
            {
                string path = t.name;
                for (var p = t.parent; p != null; p = p.parent)
                {
                    path = p.name + "/" + path;
                }
                string anims = string.Join(", ", t.GetComponentsInChildren<Animator>(true).Where(a => a.isActiveAndEnabled && a.runtimeAnimatorController != null)
                    .Select(a => a.name + ":" + string.Join("+", a.GetCurrentAnimatorClipInfo(0).Select(c => c.clip.name))));
                string comps = string.Join(",", t.GetComponents<Component>().Select(c => c.GetType().Name));
                Plugin.Log.LogInfo($"[Doors2] {label} {path} self={t.gameObject.activeSelf} inHierarchy={t.gameObject.activeInHierarchy} x={t.position.x:F0} comps={comps} anim={anims}");
            }
        }

        private static void LogSceneContent(string scene, List<MonsterBase> monsters)
        {
            string levels = string.Join(", ", monsters.GroupBy(m => m.monsterStat != null ? m.monsterStat.monsterLevel.ToString() : "?")
                .Select(g => $"{g.Key}={g.Count()}"));
            string bosses = string.Join(", ", monsters.Where(m => m.monsterStat != null && m.monsterStat.monsterLevel >= MonsterLevel.MiniBoss)
                .Select(m => $"{m.monsterStat.monsterLevel} {m.name} [{m.monsterStat.Title}] @({m.transform.position.x:F0},{m.transform.position.y:F0})").Distinct());
            var keys = new[] { "Interact", "Chest", "Crate", "Loot", "Pickup", "PickItem", "Item", "Npc", "NPC", "Dialogue", "Collect" };
            string things = string.Join(", ", Object.FindObjectsOfType<MonoBehaviour>(true)
                .Where(c => c != null && c.gameObject.scene.name == scene && keys.Any(k => c.GetType().Name.Contains(k)))
                .GroupBy(c => c.GetType().Name).OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Count()}"));
            var force = SingletonBehaviour<SaveManager>.Instance.forceSaveFlag;
            // Flags are set by FSM actions and conditions; only those are searched, shallowly, within a time budget
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var c in Object.FindObjectsOfType<MonoBehaviour>(true).Where(c => c != null && c.gameObject.scene.name == scene
                && (c.GetType().Name.EndsWith("Action") || c.GetType().Name.EndsWith("Condition"))))
            {
                if (watch.ElapsedMilliseconds > 3000)
                {
                    Plugin.Log.LogWarning($"[Content] {scene}: ForceSaveScene search stopped after 3 s");
                    break;
                }
                if (References(c, force, 0, new HashSet<object>()))
                {
                    Plugin.Log.LogInfo($"[Content] {scene}: ForceSaveScene used by {c.GetType().Name} {PathOf(c.transform)}");
                }
            }
            string named = string.Join(", ", monsters.Where(m => m.monsterStat != null && m.monsterStat.Title.Trim().Length > 0)
                .GroupBy(m => $"{m.monsterStat.monsterLevel} {m.monsterStat.Title}").Select(g => $"{g.Key} x{g.Count()} @({g.First().transform.position.x:F0},{g.First().transform.position.y:F0})"));
            Plugin.Log.LogInfo($"[Named] {scene}: {named}");
            foreach (var t in Object.FindObjectsOfType<Transform>(true).Where(t => t.gameObject.scene.name == scene && t.parent != null
                && new[] { "草人", "稻草", "Dummy", "dummy", "Scarecrow", "Training", "木人", "靶" }.Any(k => t.name.Contains(k))
                && !t.name.Contains("DummyPlayer") && !t.name.Contains("ToDummy") && !t.name.EndsWith("_Dummy")
                && (t.parent.name.IndexOfAny(new[] { '草', '稻', '木', '靶' }) < 0 && !t.parent.name.Contains("Dummy"))))
            {
                Plugin.Log.LogInfo($"[Dummy] {scene}: {PathOf(t)} @({t.position.x:F0},{t.position.y:F0}) active={t.gameObject.activeInHierarchy} [{string.Join(", ", t.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name))}]");
            }
            Plugin.Log.LogInfo($"[Monsters] {scene}: " + string.Join(", ", monsters.GroupBy(m => m.name).Select(g => $"{g.Key} x{g.Count()} @({g.First().transform.position.x:F0},{g.First().transform.position.y:F0})")));
            foreach (var door in Object.FindObjectsOfType<Collider2D>(true).Where(c => c.gameObject.scene.name == scene && c.name == "DoorCollider"))
            {
                string path = door.name;
                for (var p = door.transform.parent; p != null; p = p.parent)
                {
                    path = p.name + "/" + path;
                }
                Plugin.Log.LogInfo($"[DoorState] {path} active={door.gameObject.activeInHierarchy} enabled={door.enabled} at ({door.bounds.center.x:F0},{door.bounds.center.y:F0})");
            }
            foreach (var t in Object.FindObjectsOfType<Transform>(true).Where(t => t.gameObject.scene.name == scene
                && (t.name.Contains("MemoryChallenge") || t.name.Contains("VR"))))
            {
                foreach (var c in t.GetComponentsInChildren<Collider2D>(true).Where(c => !c.isTrigger))
                {
                    string path = c.name;
                    for (var p = c.transform.parent; p != null && p != t.parent; p = p.parent)
                    {
                        path = p.name + "/" + path;
                    }
                    Plugin.Log.LogInfo($"[DoorState] VR collider {path} active={c.gameObject.activeInHierarchy} enabled={c.enabled} at ({c.bounds.center.x:F0},{c.bounds.center.y:F0}) size ({c.bounds.size.x:F0},{c.bounds.size.y:F0})");
                }
            }
            LogBossDoors(scene, "arrival");
            Plugin.Log.LogInfo($"[DoorState] player at ({Player.i.transform.position.x:F0},{Player.i.transform.position.y:F0})");
            Plugin.Log.LogInfo($"[Content] {scene}: monsters {levels}" + (bosses.Length > 0 ? $" (mini boss/boss: {bosses})" : "") + $" | {things}");
        }

        private static bool References(object obj, object target, int depth, HashSet<object> seen)
        {
            if (obj == null || depth > 2 || (!(obj is UnityEngine.Object) && !seen.Add(obj)) )
            {
                return false;
            }
            for (var type = obj.GetType(); type != null && type != typeof(MonoBehaviour) && type != typeof(object); type = type.BaseType)
            {
                foreach (var f in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    object v;
                    try { v = f.GetValue(obj); } catch { continue; }
                    if (v == null) continue;
                    if (ReferenceEquals(v, target)) return true;
                    if (v is UnityEngine.Object || v is string || f.FieldType.IsPrimitive || f.FieldType.IsEnum) continue;
                    if (!(v is System.Collections.ICollection) && v is System.Collections.IEnumerable)
                    {
                        continue;
                    }
                    if (v is System.Collections.ICollection list)
                    {
                        int n = 0;
                        foreach (var item in list)
                        {
                            if (++n > 50) break;
                            if (ReferenceEquals(item, target) || (item != null && !(item is UnityEngine.Object) && References(item, target, depth + 1, seen))) return true;
                        }
                        continue;
                    }
                    if (!f.FieldType.IsValueType && References(v, target, depth + 1, seen)) return true;
                }
            }
            return false;
        }

        private static string PathOf(Transform t)
        {
            string path = t.name;
            for (var p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        /// <summary>
        /// When set, after arriving in a scene the player is moved next to everything DoorAutoOpen would open,
        /// one after another, and whether it opened is logged as "[OpenTest]".
        /// </summary>
        internal static bool AutoOpenVisit;

        /// <summary>
        /// When set, the door probe runs a second time with the player moved to this spot.
        /// </summary>
        internal static Vector3? ProbeAt;

        private const float VisitOffset = 150f;
        private const float VisitWaitSeconds = 2.5f;

        private static IEnumerator VisitAutoOpenTargets(string scene)
        {
            var auto = DoorAutoOpen.Instance;
            if (auto == null || !DoorAutoOpen.Enabled)
            {
                Plugin.Log.LogWarning("[OpenTest] DoorAutoOpen is off");
                yield break;
            }
            for (float t = 0f; !auto.Scanned && t < 5f; t += 0.5f)
            {
                yield return new WaitForSecondsRealtime(0.5f);
            }
            var core = SingletonBehaviour<GameCore>.Instance;
            var start = Player.i.transform.position;
            var targets = auto.TestTargets();
            Plugin.Log.LogInfo($"[OpenTest] {scene}: {targets.Count} targets");
            foreach (var target in targets)
            {
                if (core.currentCoreState != GameCore.GameCoreState.Playing || core.gameLevel == null
                    || core.gameLevel.gameObject.scene.name != scene)
                {
                    Plugin.Log.LogWarning($"[OpenTest] {scene}: left the scene, stopping");
                    yield break;
                }
                if (target.Where == null)
                {
                    continue;
                }
                // Beside it rather than on it, so an exit that opens is not walked into
                Player.i.transform.position = target.Where.position + new Vector3(-VisitOffset, 0f, 0f);
                yield return new WaitForSecondsRealtime(VisitWaitSeconds);
                bool open;
                try
                {
                    open = target.IsOpen();
                }
                catch (System.Exception e)
                {
                    Plugin.Log.LogWarning($"[OpenTest] {target.Label}: {e.GetType().Name}");
                    continue;
                }
                Plugin.Log.LogInfo($"[OpenTest] {(open ? "OPEN  " : "SHUT  ")} {scene} {target.Label}");
            }
            if (core.currentCoreState == GameCore.GameCoreState.Playing && core.gameLevel != null && core.gameLevel.gameObject.scene.name == scene)
            {
                Player.i.transform.position = start;
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        private static string Label(TeleportPointButton b) => $"{b.name} \"{b.teleportPoint?.Title}\"";

        private IEnumerator TestEntry(string label, System.Action start)
        {
            var core = SingletonBehaviour<GameCore>.Instance;
            Plugin.Log.LogInfo($"[AutoTest] >>> {label}");
            StuckCutsceneFallback.StepsTaken.Clear();
            start();

            float t = 0f;
            while (core.currentCoreState != GameCore.GameCoreState.ChangingScene && t < SceneChangeStartTimeout)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            if (core.currentCoreState != GameCore.GameCoreState.ChangingScene)
            {
                Record(label, "NO_SCENE_CHANGE");
                yield break;
            }
            t = 0f;
            while (core.currentCoreState != GameCore.GameCoreState.Playing && t < SceneLoadTimeout)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            if (core.currentCoreState != GameCore.GameCoreState.Playing)
            {
                Record(label, "LOAD_TIMEOUT");
                yield break;
            }
            core.player.health.BecomeInvincible(this);
            LogDoorsToEntryScenes(core);

            // Control is back once input stays in Action for a while. Dialogues wait for a key press, so
            // skip them the way the player's skip does (DialoguePlayer.TrySkip -> EndDialogue), or the
            // Dialogue input state is carried into the next scene.
            t = 0f;
            float actionFor = 0f;
            float dialogueFor = 0f;
            int dialoguesSkipped = 0;
            while (t < ControlTimeout && actionFor < StableActionSeconds)
            {
                var input = core.player.playerInput.currentStateType;
                bool action = core.currentCoreState == GameCore.GameCoreState.Playing && input == PlayerInputStateType.Action;
                actionFor = action ? actionFor + Time.unscaledDeltaTime : 0f;
                dialogueFor = input == PlayerInputStateType.Dialogue ? dialogueFor + Time.unscaledDeltaTime : 0f;
                if (dialogueFor >= DialogueSkipAfterSeconds)
                {
                    dialogueFor = 0f;
                    var dialogue = SingletonBehaviour<DialoguePlayer>.IsAvailable()
                        ? SingletonBehaviour<DialoguePlayer>.Instance
                        : null;
                    if (dialogue != null && dialogue.OnMission)
                    {
                        dialoguesSkipped++;
                        Plugin.Log.LogInfo("[AutoTest] Skipping dialogue");
                        dialogue.TrySkip();
                    }
                    else
                    {
                        Plugin.Log.LogWarning("[AutoTest] Input is Dialogue but no dialogue is playing");
                    }
                }
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            string steps = (StuckCutsceneFallback.StepsTaken.Count > 0
                    ? " steps=" + string.Join(",", StuckCutsceneFallback.StepsTaken)
                    : "")
                + (dialoguesSkipped > 0 ? $" dialogues={dialoguesSkipped}" : "");
            string scene = core.gameLevel != null ? core.gameLevel.gameObject.scene.name : "-";
            // Enemies in the scene (inactive ones included, as many wait for a trigger), to find entries with
            // nothing to fight
            var monsters = Object.FindObjectsOfType<MonsterBase>(true).Where(m => m.gameObject.scene.name == scene).ToList();
            steps += $" monsters={monsters.Count(m => !m.IsDead())}/{monsters.Count}";
            LogSceneContent(scene, monsters);
            DoorProbe.Probe(scene);
            BossProbe.Probe(scene);
            if (ShieldProbe.SceneEnabled)
            {
                ShieldProbe.Scene(scene);
            }
            if (JadeOnEnemy.Enabled || JadeOnEnemy.ArrowsEnabled)
            {
                yield return JadeOnEnemy.Run(scene);
            }
            if (ArenaProbe.Enabled)
            {
                yield return ArenaProbe.Run(scene);
            }
            if (YiArena.Active)
            {
                // The Yi arena ends in the hub by itself: its own check, then nothing else of the scene
                yield return YiArena.Test();
                Record(label, $"YIARENA {YiArena.TestResult}{steps}");
                yield break;
            }
            if (ProbeAt != null)
            {
                // Probe again from a given spot, so what is culled from the arrival spot is on
                Player.i.transform.position = ProbeAt.Value;
                yield return new WaitForSecondsRealtime(3f);
                Plugin.Log.LogInfo($"[DoorProbe] again from {ProbeAt.Value}");
                DoorProbe.Probe(scene, true);
            }
            if (AutoOpenVisit)
            {
                yield return VisitAutoOpenTargets(scene);
            }
            if (Filter.Length > 0)
            {
                string dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "mapshots", "arrival");
                System.IO.Directory.CreateDirectory(dir);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, scene + ".png"));
                yield return new WaitForSecondsRealtime(0.5f);
            }
            if (Filter.Length > 0)
            {
                var fightBoss = FightTrace.Enabled
                    ? monsters.FirstOrDefault(m => m.monsterStat != null && m.monsterStat.monsterLevel >= MonsterLevel.Boss && !m.IsDead())
                    : null;
                if (fightBoss != null)
                {
                    yield return FightTrace.Run(fightBoss, this);
                }
                else
                {
                    yield return ShootBosses(scene, monsters);
                }
            }
            if (actionFor >= StableActionSeconds)
            {
                string result = StuckCutsceneFallback.StepsTaken.Contains("3") ? "HUB"
                    : StuckCutsceneFallback.StepsTaken.Count > 0 ? "RECOVERED"
                    : dialoguesSkipped > 0 ? "OK_DIALOGUE" : "OK";
                Record(label, $"{result}{steps} scene={scene}");
            }
            else
            {
                Record(label, $"NO_CONTROL input={core.player.playerInput.currentStateType}{steps} scene={scene}");
            }
        }

        private void Record(string label, string result)
        {
            string line = $"{result,-12} {label}";
            _results.Add(line);
            Plugin.Log.LogInfo($"[AutoTest] <<< {line}");
        }
    }
}
