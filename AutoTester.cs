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
        /// Scenes never worth an entry: system screens, prologue and endings, story memories, tutorials.
        /// </summary>
        private static readonly string[] ExcludedScenePrefixes =
        {
            "A0_", "VR_", "AG_Tutorial", "結局演出", "ClearTransition", "LoadingScene", "Logo", "TitleScreenMenu",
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
                Plugin.Log.LogInfo("[AutoTest] Starting Battle Memories");
                menu.StartMemoryChallenge();
            }
            while (!InHubReady())
            {
                yield return new WaitForSecondsRealtime(0.5f);
            }
            yield return new WaitForSecondsRealtime(2f);

            LogSceneInventory();
            var core = SingletonBehaviour<GameCore>.Instance;
            var entries = new List<KeyValuePair<string, System.Action>>();
            if (Mode == "scenes")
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

        private static List<TeleportPointData> CollectPoints()
        {
            var core = SingletonBehaviour<GameCore>.Instance;
            core.FetchScenes();
            var hub = ScriptableObjectSingleton<GameConfig>.Instance.memoryChallengeStartPoint;
            return Resources.FindObjectsOfTypeAll<TeleportPointData>()
                .Where(p => p != null && p != hub && !string.IsNullOrEmpty(p.sceneName)
                    && core.allScenes.Contains(p.sceneName)
                    && (Filter.Length == 0 || p.name.Contains(Filter) || p.sceneName.Contains(Filter)))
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
                    && (Filter.Length == 0 || s.Contains(Filter)))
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
                playerSpawnPosition = () => SpawnPosition(scene),
            };
        }

        private static Vector3 SpawnPosition(string scene)
        {
            var doors = FindObjectsOfType<SceneConnectionPoint>()
                .Where(d => d.gameObject.scene.name == scene).OrderBy(d => d.name).ToList();
            Plugin.Log.LogInfo($"[AutoTest] {scene}: {doors.Count} doors: "
                + string.Join(" | ", doors.Select(d => $"{d.name} -> {SafeTarget(d)}")));
            var start = FindObjectsOfType<PlayerStartSpawnPoint>().FirstOrDefault(p => p.gameObject.scene.name == scene);
            if (start != null)
            {
                Plugin.Log.LogInfo($"[AutoTest] {scene}: spawn at PlayerStartSpawnPoint {start.name}");
                return start.transform.position;
            }
            if (doors.Count > 0)
            {
                Plugin.Log.LogInfo($"[AutoTest] {scene}: spawn at door {doors[0].name}");
                return doors[0].transform.position;
            }
            Plugin.Log.LogWarning($"[AutoTest] {scene}: no spawn found");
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
