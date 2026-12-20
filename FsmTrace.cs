using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug: logs every change of the current state of every FSM in the loaded level, with the player's
    /// position, to compare what a mechanism does when used by hand and when used by DoorAutoOpen.
    /// </summary>
    internal sealed class FsmTrace : MonoBehaviour
    {
        private const float Interval = 0.1f;

        /// <summary>
        /// Config Debug.FsmGraphFilter: texts separated by '|'; FSMs whose path contains one of them have their
        /// graph logged as soon as their scene is loaded, without waiting for a change.
        /// </summary>
        internal static string GraphFilter = "";

        private readonly Dictionary<StateMachineOwner, string> _last = new Dictionary<StateMachineOwner, string>();
        private List<StateMachineOwner> _owners = new List<StateMachineOwner>();
        private string _scene;
        private float _next;

        private void Update()
        {
            if (Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + Interval;
            var core = GameCore.IsAvailable() ? GameCore.Instance : null;
            if (core == null || core.gameLevel == null)
            {
                return;
            }
            string scene = core.gameLevel.gameObject.scene.name;
            if (scene != _scene)
            {
                _scene = scene;
                _last.Clear();
                _owners = Resources.FindObjectsOfTypeAll<StateMachineOwner>().Where(o => o != null && o.gameObject.scene.name == scene).ToList();
                Plugin.Log.LogInfo($"[FsmTrace] {scene}: {_owners.Count} FSMs");
            }
            bool first = _last.Count == 0;
            if (first && GraphFilter.Length > 0)
            {
                var parts = GraphFilter.Split('|').Where(x => x.Length > 0).ToArray();
                foreach (var o in _owners.Where(o => o != null && parts.Any(x => Path(o.transform).Contains(x))))
                {
                    var cur = o.FsmContext?.GetAllStates()?.FirstOrDefault(x => x != null && x.IsCurrentPlaying);
                    Plugin.Log.LogInfo($"[FsmGraph] {Path(o.transform)} active={o.gameObject.activeInHierarchy} current={(cur != null ? cur.name : "-")}");
                    LogGraph(o);
                }
            }
            foreach (var o in _owners)
            {
                if (o == null)
                {
                    continue;
                }
                var cur = o.FsmContext?.GetAllStates()?.FirstOrDefault(x => x != null && x.IsCurrentPlaying);
                string name = (cur != null ? cur.name : "-") + (o.gameObject.activeInHierarchy ? "" : " (off)");
                if (_last.TryGetValue(o, out string old) && old == name)
                {
                    continue;
                }
                _last[o] = name;
                if (!first && old != null)
                {
                    var p = Player.i != null ? Player.i.transform.position : Vector3.zero;
                    Plugin.Log.LogInfo($"[FsmTrace] t={Time.unscaledTime:F1} player=({p.x:F0},{p.y:F0}) {Path(o.transform)}: {old} -> {name}");
                    LogGraph(o);
                }
            }
        }

        private readonly HashSet<StateMachineOwner> _described = new HashSet<StateMachineOwner>();

        /// <summary>
        /// Once per FSM, on its first change: every state's transitions with their conditions and the flags
        /// they read, to see why a state was chosen.
        /// </summary>
        private void LogGraph(StateMachineOwner o)
        {
            if (!_described.Add(o))
            {
                return;
            }
            var states = o.FsmContext?.GetAllStates();
            if (states == null)
            {
                return;
            }
            foreach (var st in states.Where(x => x != null))
            {
                var flags = new HashSet<GameFlagBase>();
                string parts = string.Join(" ; ", (st.Transitions ?? new AbstractStateTransition[0]).Where(t => t != null)
                    .Select(t => $"{(t.target != null ? t.target.name : "?")} [{DoorProbe.ConditionText(t, flags)}]"));
                Plugin.Log.LogInfo($"[FsmGraph]   {o.name} {st.name}: -> {(parts.Length > 0 ? parts : "none")}");
            }
        }

        private static string Path(Transform t)
        {
            string path = t.name;
            for (var p = t.parent; p != null; p = p.parent)
            {
                path = p.name + "/" + path;
            }
            return path;
        }
    }
}
