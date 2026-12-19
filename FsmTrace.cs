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
                }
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
