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
        private bool _tabsDumped;

        private static readonly HarmonyLib.AccessTools.FieldRef<UITabsItem, AbstractConditionComp[]> TabConditionsRef =
            HarmonyLib.AccessTools.FieldRefAccess<UITabsItem, AbstractConditionComp[]>("conditions");

        /// <summary>
        /// Every menu tab with its conditions and their current results, once per session in memory mode.
        /// </summary>
        private static void DumpTabConditions()
        {
            foreach (var tab in Resources.FindObjectsOfTypeAll<UITabsItem>())
            {
                if (tab == null || !tab.gameObject.scene.IsValid())
                {
                    continue;
                }
                var conditions = TabConditionsRef(tab);
                var parts = new System.Collections.Generic.List<string>();
                foreach (var c in conditions ?? new AbstractConditionComp[0])
                {
                    if (c != null)
                    {
                        parts.Add($"{c.GetType().Name}:{c.name}={c.FinalResult}{(c.FinalResultInverted ? "(inv)" : "")}");
                    }
                }
                string path = tab.name;
                for (var p = tab.transform.parent; p != null; p = p.parent)
                {
                    path = p.name + "/" + path;
                }
                Plugin.Log.LogInfo($"[Tabs] {path} panel={tab.PanelType} conditions={(conditions == null ? "null" : conditions.Length.ToString())} "
                    + string.Join(" ; ", parts));
            }
        }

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
            if (!_tabsDumped && TeleportTabUnlock.InMemoryMode && core.currentCoreState == GameCore.GameCoreState.Playing)
            {
                _tabsDumped = true;
                DumpTabConditions();
            }
            if (state != _last)
            {
                _last = state;
                Plugin.Log.LogInfo($"[State t={Time.realtimeSinceStartup:F1}] {state}");
            }
        }
    }
}
