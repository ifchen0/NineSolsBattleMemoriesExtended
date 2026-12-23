using System.Collections.Generic;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Diagnostic: a huge white shape was seen now and then during Yi's palm. Logs any renderer in the scene
    /// that shows up drawn far larger than a character (those already that large in the first seconds, the
    /// backgrounds, are left out), with what Yi was doing then.
    /// </summary>
    internal partial class HubYi
    {
        private const float HugeSize = 260f;
        private const float WatchBaselineFor = 3f;

        private Renderer[] watched = new Renderer[0];
        private float watchListAt = -99f;
        private float watchFrom = -1f;
        private readonly HashSet<int> hugeKnown = new HashSet<int>();

        private void WatchHugeRenderers()
        {
            if (watchFrom < 0f)
            {
                watchFrom = Time.time;
            }
            if (Time.time - watchListAt > 1f)
            {
                watchListAt = Time.time;
                watched = FindObjectsOfType<Renderer>();
            }
            bool baseline = Time.time - watchFrom < WatchBaselineFor;
            foreach (var r in watched)
            {
                if (r == null || !r.enabled || !r.isVisible)
                {
                    continue;
                }
                var size = r.bounds.size;
                if (size.x < HugeSize && size.y < HugeSize)
                {
                    continue;
                }
                if (!hugeKnown.Add(r.GetInstanceID()) || baseline)
                {
                    continue;
                }
                string path = r.name;
                for (var t = r.transform.parent; t != null; t = t.parent)
                {
                    path = t.name + "/" + path;
                }
                string what = r is SpriteRenderer sr ? $"sprite={(sr.sprite != null ? sr.sprite.name : "-")}" : r.GetType().Name;
                Plugin.Log.LogWarning($"[HubYi] {Time.time:F2} HUGE renderer {path} {what} mat={(r.sharedMaterial != null ? r.sharedMaterial.name : "-")} bounds={r.bounds.center:F0} size={size:F0} yi mode={ModeName} yi x={transform.position.x:F0} facing={(puppet != null ? puppet.Facing : 0)}");
            }
        }
    }
}
