using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug probe: what the game's monster shields are made of (receivers, their FX and sound material tags,
    /// break effects), to give Yi a shield that looks and sounds like them. Runs in a scene of the auto test when
    /// HubYiTestOnly holds "shieldscene".
    /// </summary>
    internal static class ShieldProbe
    {
        internal static bool SceneEnabled => HubYi.TestOnly.Split(',').Any(x => x.Trim() == "shieldscene");

        internal static void Scene(string scene)
        {
            Plugin.Log.LogInfo($"[ShieldProbe] ===== scene {scene}");
            foreach (var s in Resources.FindObjectsOfTypeAll<MonsterShield>())
            {
                Plugin.Log.LogInfo($"[ShieldProbe] shield {Where(s)} active={s.gameObject.activeInHierarchy} normalHit={s.BreakWithNormalHit} hp={s.ShieldMaxHP} extraDmg={s.BreakShieldDealExtraDamageToOwner} parryAnim={s.HasParryAnimation} knock={s.HasKnockback} interrupt={s.IsInterruptWhenBreak} resetCd={s.ResetShieldCoolDown}");
                Plugin.Log.LogInfo($"[ShieldProbe]   brokenFx={Name(s.brokenFxPlayer)} brokenSFX={(s.brokenSFX != null ? s.brokenSFX.SoundName : "-")} shooter={Name(s.shooter)} flasher={Name(s.flasher)} disable=[{string.Join(",", s.disableAfterBreak.Where(g => g != null).Select(g => g.name))}] enable=[{string.Join(",", s.enableAfterBreak.Where(g => g != null).Select(g => g.name))}]");
                if (s.brokenFxPlayer != null)
                {
                    Plugin.Log.LogInfo($"[ShieldProbe]   brokenFx fields: {Fields(s.brokenFxPlayer)}");
                }
                if (s.shooter != null)
                {
                    Plugin.Log.LogInfo($"[ShieldProbe]   shooter fields: {Fields(s.shooter)}");
                }
                foreach (var r in new[] { s.shieldBreakerReceiver, s.parryReceiver })
                {
                    Receiver(r, "  receiver");
                }
                foreach (var an in s.GetComponentsInChildren<Animator>(true))
                {
                    var clips = an.runtimeAnimatorController != null ? string.Join(",", an.runtimeAnimatorController.animationClips.Select(c => $"{c.name}({c.length:F2})").Distinct()) : "-";
                    Plugin.Log.LogInfo($"[ShieldProbe]   animator {Rel(an.transform, s.transform)} clips=[{clips}]");
                }
                foreach (var t in s.GetComponentsInChildren<Transform>(true))
                {
                    var sr = t.GetComponent<SpriteRenderer>();
                    var comps = string.Join(",", t.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name));
                    Plugin.Log.LogInfo($"[ShieldProbe]   node {Rel(t, s.transform)} active={t.gameObject.activeSelf} {(sr != null && sr.sprite != null ? "sprite=" + sr.sprite.name : "")} [{comps}]");
                }
            }
            // Sounds that may go with raising a shield, and every sound under a shield's owner
            foreach (var sp in Resources.FindObjectsOfTypeAll<SoundPlayer>().Where(x => x.gameObject.scene.IsValid() && x.SoundName != null && System.Text.RegularExpressions.Regex.IsMatch(x.SoundName + x.name, "shield|mask|protect|totem", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
            {
                Plugin.Log.LogInfo($"[ShieldProbe] sound {Where(sp)} = {sp.SoundName} onEnable={sp.playOnEnable}");
            }
            foreach (var s in Resources.FindObjectsOfTypeAll<MonsterShield>().Where(x => x.gameObject.scene.IsValid()))
            {
                var owner = s.transform.root;
                foreach (var sp in owner.GetComponentsInChildren<SoundPlayer>(true))
                {
                    Plugin.Log.LogInfo($"[ShieldProbe] owner sound {Rel(sp.transform, owner)} = {sp.SoundName} onEnable={sp.playOnEnable}");
                }
            }
            Tags();
        }

        /// <summary>The material tags loaded, the player's sword tags, and the endure jade shield's receivers.</summary>
        internal static void Tags()
        {
            foreach (var t in Resources.FindObjectsOfTypeAll<SoundReceiverMaterialTag>())
            {
                Plugin.Log.LogInfo($"[ShieldProbe] sound receiver tag {t.name} = {t.SoundTagName} fallback={t.FallbackSoundName}");
            }
            foreach (var t in Resources.FindObjectsOfTypeAll<FxReceiverMaterialTag>().Where(t => t.name.ToLower().Contains("shield") || t.name.Contains("盾")))
            {
                Plugin.Log.LogInfo($"[ShieldProbe] fx receiver tag {t.name} default={Name(t.defaultFx)} entries={t.entries?.Count}");
            }
            var player = Player.i;
            if (player == null)
            {
                return;
            }
            foreach (var d in player.GetComponentsInChildren<EffectDealer>(true).Where(d => d.transform.parent != null && (d.transform.parent.name.StartsWith("Attack") || d.transform.parent.name.Contains("Charged"))).Take(8))
            {
                Plugin.Log.LogInfo($"[ShieldProbe] player dealer {Rel(d.transform, player.transform)} fx={Name(d.FxMaterialTag)} sound={(d.SoundMaterialTag != null ? d.SoundMaterialTag.name + "=" + d.SoundMaterialTag.SoundTagName : "-")}");
            }
            var endure = player.animator.transform.Find("Foo Endure Jade");
            if (endure != null)
            {
                foreach (var r in endure.GetComponentsInChildren<EffectReceiver>(true))
                {
                    Receiver(r, "endure");
                }
            }
        }

        private static void Receiver(EffectReceiver r, string label)
        {
            if (r == null)
            {
                return;
            }
            var fx = r.FxMaterialTag;
            var sd = r.SoundMaterialTag;
            Plugin.Log.LogInfo($"[ShieldProbe] {label} {r.name} type={r.effectType} fx={Name(fx)} (default={(fx != null ? Name(fx.defaultFx) : "-")} cancel={(fx != null ? fx.CancelDealerAfterHit.ToString() : "-")}) sound={(sd != null ? sd.name + "=" + sd.SoundTagName : "-")}");
            if (fx != null && fx.entries != null)
            {
                foreach (var e in fx.entries.Where(e => e != null))
                {
                    Plugin.Log.LogInfo($"[ShieldProbe]   {label} fx entry {Name(e.tag)} -> {Name(e.resultObj)}");
                }
            }
        }

        private static string Fields(Object o)
        {
            var parts = new List<string>();
            foreach (var f in o.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                var v = f.GetValue(o);
                if (v is Object uo)
                {
                    parts.Add($"{f.Name}={(uo != null ? uo.name : "null")}");
                }
                else if (v is System.Collections.IEnumerable list && !(v is string))
                {
                    parts.Add($"{f.Name}=[{string.Join(",", list.Cast<object>().Take(6).Select(x => x is Object xo ? (xo != null ? xo.name : "null") : x?.ToString()))}]");
                }
                else if (v != null && (v.GetType().IsPrimitive || v is string || v.GetType().IsEnum))
                {
                    parts.Add($"{f.Name}={v}");
                }
            }
            return string.Join(" ", parts);
        }

        private static string Name(Object o) => o != null ? o.name : "-";

        private static string Where(Component c) => (c.gameObject.scene.IsValid() ? c.gameObject.scene.name : "prefab") + ":" + Full(c.transform);

        private static string Full(Transform t)
        {
            var names = new List<string>();
            for (var x = t; x != null; x = x.parent)
            {
                names.Add(x.name);
            }
            names.Reverse();
            return string.Join("/", names);
        }

        private static string Rel(Transform t, Transform root)
        {
            if (t == root)
            {
                return ".";
            }
            var names = new List<string>();
            for (var x = t; x != null && x != root; x = x.parent)
            {
                names.Add(x.name);
            }
            names.Reverse();
            return string.Join("/", names);
        }
    }
}
