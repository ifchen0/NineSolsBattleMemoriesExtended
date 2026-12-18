using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug-only auto test (config Debug.AutoTest): enters Battle Memories from the title screen, teleports
    /// to every teleport point in turn and records whether the player gets control back, and which
    /// StuckCutsceneFallback steps were needed. Results go to the BepInEx log as "[AutoTest]" lines; the game
    /// quits when done if Debug.AutoTestQuit is set. Saves are already blocked in memory mode (MemorySaveBlock).
    /// </summary>
    internal sealed class AutoTester : MonoBehaviour
    {
        private const float TitleWaitSeconds = 5f;
        private const float SceneChangeStartTimeout = 5f;
        private const float SceneLoadTimeout = 60f;
        private const float ControlTimeout = 30f;
        private const float StableActionSeconds = 3f;

        internal static string Filter = "";
        internal static bool QuitWhenDone = true;

        private readonly List<string> _results = new List<string>();

        private IEnumerator Start()
        {
            Plugin.Log.LogInfo($"[AutoTest] Enabled, filter=\"{Filter}\"");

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

            var points = CollectPoints();
            Plugin.Log.LogInfo($"[AutoTest] {points.Count} teleport points to test");
            for (int i = 0; i < points.Count; i++)
            {
                if (!TeleportTabUnlock.InMemoryMode)
                {
                    Plugin.Log.LogError("[AutoTest] Left Battle Memories, stopping");
                    break;
                }
                yield return TestPoint(points[i], i + 1, points.Count);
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

        private IEnumerator TestPoint(TeleportPointData point, int index, int total)
        {
            var core = SingletonBehaviour<GameCore>.Instance;
            string label = $"{index}/{total} {point.name} ({point.sceneName})";
            Plugin.Log.LogInfo($"[AutoTest] >>> {label}");
            StuckCutsceneFallback.StepsTaken.Clear();
            core.TeleportToSavePoint(point);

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

            // Control is back once input stays in Action for a while
            t = 0f;
            float actionFor = 0f;
            while (t < ControlTimeout && actionFor < StableActionSeconds)
            {
                bool action = core.currentCoreState == GameCore.GameCoreState.Playing
                    && core.player.playerInput.currentStateType == PlayerInputStateType.Action;
                actionFor = action ? actionFor + Time.unscaledDeltaTime : 0f;
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            string steps = StuckCutsceneFallback.StepsTaken.Count > 0
                ? " steps=" + string.Join(",", StuckCutsceneFallback.StepsTaken)
                : "";
            string scene = core.gameLevel != null ? core.gameLevel.gameObject.scene.name : "-";
            if (actionFor >= StableActionSeconds)
            {
                string result = StuckCutsceneFallback.StepsTaken.Contains("3") ? "HUB"
                    : StuckCutsceneFallback.StepsTaken.Count > 0 ? "RECOVERED" : "OK";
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
