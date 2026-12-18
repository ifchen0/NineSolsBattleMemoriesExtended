using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Temporary diagnostics: logs scene, GameCore state, black cover level and player input state
    /// whenever one of them changes, to find where a black screen gets stuck.
    /// </summary>
    internal sealed class DebugStateLogger : MonoBehaviour
    {
        private string _last;

        private void Update()
        {
            // The game turns the Unity logger off after startup ("Production Build"); keep it on
            if (!Debug.unityLogger.logEnabled)
            {
                Debug.unityLogger.logEnabled = true;
                Plugin.Log.LogInfo("[State] Unity logger re-enabled");
            }
            if (!SingletonBehaviour<GameCore>.IsAvailable())
            {
                return;
            }
            var core = SingletonBehaviour<GameCore>.Instance;
            string scene = core.gameLevel != null ? core.gameLevel.gameObject.scene.name : "-";
            string cover = "-";
            var black = core.blackCover;
            if (black != null)
            {
                float a = black.gameObject.activeInHierarchy ? black.color.a : 0f;
                cover = a <= 0.01f ? "off" : a >= 0.99f ? "black" : "fading";
            }
            string input = core.player != null ? core.player.playerInput.currentStateType.ToString() : "-";
            string memory = TeleportTabUnlock.InMemoryMode ? "mem" : "normal";
            string state = $"scene={scene} core={core.currentCoreState} cover={cover} input={input} mode={memory}";
            if (state != _last)
            {
                _last = state;
                Plugin.Log.LogInfo($"[State t={Time.realtimeSinceStartup:F1}] {state}");
            }
        }
    }
}
