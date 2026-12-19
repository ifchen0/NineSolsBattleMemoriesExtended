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

            LogSceneInventory();
            var core = SingletonBehaviour<GameCore>.Instance;
            var entries = new List<KeyValuePair<string, System.Action>>();
            if (Mode == "entries")
            {
                SceneEntryButtons.EnsureEntries();
                foreach (var point in SceneEntryButtons.EntryPoints.OrderBy(p => p.sceneName).ThenBy(p => p.name).ToList())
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
