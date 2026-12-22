using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only: lists the damage parts loaded in the hub, to know what a hub Yi boss can borrow: every effect
    /// dealer in memory (scene objects and prefab assets), the player's effect receivers, and the parts of the
    /// player's own attack dealers.
    /// </summary>
    internal static class DamageProbe
    {
        internal static bool Enabled;

        internal static void Run()
        {
            var player = Player.i;
            if (player == null)
            {
                return;
            }
            var proot = player.transform;

            foreach (var r in player.GetComponentsInChildren<EffectReceiver>(true))
            {
                var col = r.GetComponentInParent<Collider2D>();
                Plugin.Log.LogInfo($"[Dmg] player receiver {Path(r.transform)} type={r.effectType} group='{r.groupTag}' facing={r.facingRule} warning={r.IsReceiveWarning}"
                    + $" layer={LayerMask.LayerToName(r.gameObject.layer)} col={(col == null ? "-" : col.GetType().Name + "@" + col.name)} comps={Comps(r.gameObject)}");
            }

            var seen = new HashSet<string>();
            int assets = 0;
            foreach (var d in Resources.FindObjectsOfTypeAll<EffectDealer>())
            {
                bool inScene = d.gameObject.scene.IsValid();
                bool underPlayer = d.transform.IsChildOf(proot);
                string where = underPlayer ? "player" : inScene ? "scene:" + d.gameObject.scene.name : "asset";
                var dmg = d.GetComponent<DamageDealer>();
                string key = where + "|" + d.transform.root.name + "|" + d.type + "|" + (dmg != null);
                if (!underPlayer && !seen.Add(key))
                {
                    continue;
                }
                if (!inScene)
                {
                    assets++;
                }
                string dmgInfo = dmg == null ? "" : $" dmg={dmg.damageAmount} parriable={dmg.parriable} bindParry={(dmg.bindingParry != null)} dtype={dmg.type}";
                Plugin.Log.LogInfo($"[Dmg] dealer {where} {Path(d.transform)} type={d.type} group='{d.groupTag}' warning={d.IsWarning} layer={LayerMask.LayerToName(d.gameObject.layer)}{dmgInfo} comps={Comps(d.gameObject)}");
            }
            Plugin.Log.LogInfo($"[Dmg] dealer assets listed: {assets}");

            int n = 0;
            foreach (var r in Object.FindObjectsOfType<EffectReceiver>(true))
            {
                if (r.transform.IsChildOf(proot) || n++ >= 40)
                {
                    continue;
                }
                Plugin.Log.LogInfo($"[Dmg] scene receiver {Path(r.transform)} type={r.effectType} group='{r.groupTag}' layer={LayerMask.LayerToName(r.gameObject.layer)} comps={Comps(r.gameObject)}");
            }

            foreach (var m in Resources.FindObjectsOfTypeAll<MonsterBase>())
            {
                Plugin.Log.LogInfo($"[Dmg] monster {(m.gameObject.scene.IsValid() ? "scene" : "asset")} {Path(m.transform)}");
            }
            foreach (var h in Resources.FindObjectsOfTypeAll<Health>())
            {
                if (!h.transform.IsChildOf(proot))
                {
                    Plugin.Log.LogInfo($"[Dmg] health {(h.gameObject.scene.IsValid() ? "scene" : "asset")} {Path(h.transform)} type={h.GetType().Name}");
                }
            }
        }

        private static string Comps(GameObject go)
        {
            return string.Join(",", go.GetComponents<Component>().Skip(1).Select(c => c == null ? "null" : c.GetType().Name));
        }

        private static string Path(Transform t)
        {
            var parts = new List<string>();
            for (var x = t; x != null; x = x.parent)
            {
                parts.Add(x.name);
            }
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
