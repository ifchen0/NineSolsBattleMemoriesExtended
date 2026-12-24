using System.Linq;
using System.Text;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only: dumps the player's animator clips and, for each Boss-level monster in the scene, its animator
    /// clips, states and damage parts, to compare the two rigs.
    /// </summary>
    internal static class BossProbe
    {
        internal static bool Enabled;

        internal static void Probe(string scene)
        {
            if (!Enabled)
            {
                return;
            }
            var player = Player.i;
            if (player != null)
            {
                DumpAnimator("Player", player.animator);
                Plugin.Log.LogInfo($"[BossProbe] Player renderers={player.GetComponentsInChildren<SpriteRenderer>(true).Length} "
                    + $"dealers={player.GetComponentsInChildren<EffectDealer>(true).Length} "
                    + $"damageDealers={player.GetComponentsInChildren<DamageDealer>(true).Length}");
                var stateTypes = player.GetComponentsInChildren<MonoBehaviour>(true)
                    .Select(b => b.GetType().Name).Where(n => n.StartsWith("Player") && n.EndsWith("State")).Distinct().OrderBy(n => n);
                Plugin.Log.LogInfo("[BossProbe] Player state types: " + string.Join(", ", stateTypes));
            }
            foreach (var m in Object.FindObjectsOfType<MonsterBase>(true).Where(m => m.gameObject.scene.name == scene))
            {
                Plugin.Log.LogInfo($"[BossProbe] Monster {m.name} level={(m.monsterStat != null ? m.monsterStat.monsterLevel.ToString() : "-")} "
                    + $"renderers={m.GetComponentsInChildren<SpriteRenderer>(true).Length} "
                    + $"sensors={m.GetComponentsInChildren<AttackSensor>(true).Length} "
                    + $"dealers={m.GetComponentsInChildren<EffectDealer>(true).Length} "
                    + $"damageDealers={m.GetComponentsInChildren<DamageDealer>(true).Length} "
                    + $"shooters={m.GetComponentsInChildren<BulletShooter>(true).Length} "
                    + $"spawners={m.GetComponentsInChildren<ProjectileSpawner>(true).Length}");
                if (m.monsterStat == null || m.monsterStat.monsterLevel < MonsterLevel.Boss)
                {
                    continue;
                }
                DumpAnimator(m.name, m.animator);
                foreach (var s in m.GetComponentsInChildren<MonsterState>(true))
                {
                    var g = s as BossGeneralState;
                    Plugin.Log.LogInfo($"[BossProbe]   state {s.GetType().Name} '{s.name}' type={s.GetStateType()} anim={s.BindingAnimation}"
                        + (g != null ? $" queued={g.QueuedAttacks.Count} links={g.linkNextMoveStateWeights.Count} sensor={(g.bindSensor != null ? g.bindSensor.name : "-")}" : ""));
                }
                var other = m.GetComponentsInChildren<MonoBehaviour>(true).Select(b => b.GetType().Name)
                    .GroupBy(n => n).OrderByDescending(gr => gr.Count()).Select(gr => $"{gr.Key}x{gr.Count()}");
                Plugin.Log.LogInfo("[BossProbe]   components: " + string.Join(", ", other));
                foreach (var d in m.GetComponentsInChildren<DamageDealer>(true))
                {
                    LogFacing("  dealer", d, m.transform);
                }
            }
            // Dealers not under a monster: pooled bullets in the scene and prefab assets (projectiles)
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var d in Resources.FindObjectsOfTypeAll<DamageDealer>())
            {
                if (d.GetComponentInParent<MonsterBase>(true) != null || (player != null && d.transform.IsChildOf(player.transform)))
                {
                    continue;
                }
                string where = d.gameObject.scene.IsValid() ? "scene" : "asset";
                if (seen.Add(where + "|" + d.transform.root.name + "|" + d.name))
                {
                    LogFacing(" other " + where, d, d.transform.root);
                }
            }
        }

        /// <summary>A damage dealer's facing rule, attack direction and parry binding.</summary>
        private static void LogFacing(string tag, DamageDealer d, Transform root)
        {
            Plugin.Log.LogInfo($"[BossProbe] {tag} facing={d.facingDetectionRule} dir={d.GlobalAttackDir} parriable={d.parriable} "
                + $"bindParry={(d.bindingParry != null)} dmg={d.damageAmount} {Rel(d.transform, root)}");
        }

        private static string Rel(Transform t, Transform root)
        {
            var parts = new System.Collections.Generic.List<string>();
            for (var x = t; x != null && x != root.parent; x = x.parent)
            {
                parts.Add(x.name);
            }
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static void DumpAnimator(string owner, Animator animator)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                Plugin.Log.LogInfo($"[BossProbe] {owner}: no animator");
                return;
            }
            var ctrl = animator.runtimeAnimatorController;
            var clips = ctrl.animationClips.Where(c => c != null).GroupBy(c => c.name).Select(g => g.First()).OrderBy(c => c.name).ToList();
            var sb = new StringBuilder();
            foreach (var c in clips)
            {
                sb.Append($" {c.name}({c.length:F2}s{(c.events.Length > 0 ? ",ev" + c.events.Length : "")})");
            }
            Plugin.Log.LogInfo($"[BossProbe] {owner} animator '{animator.name}' controller '{ctrl.name}' ({ctrl.GetType().Name}) clips={clips.Count} params={animator.parameterCount}:{sb}");
        }
    }
}
