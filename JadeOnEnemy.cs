using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only: the real player, with 爆劍玉 and 劍氣玉, swings at the tutorial dummy (which never hits back),
    /// to see what these jades look like on an enemy: every pooled object borrowed meanwhile, the chi blade's
    /// states until it goes back to the pool, the dummy's health and posture, and screenshots.
    /// </summary>
    internal static class JadeOnEnemy
    {
        internal static bool Enabled;
        internal const string Scene = "A0_S4_tutorial";

        private static bool watching;
        private static float t0;

        internal static IEnumerator Run(string scene)
        {
            var player = Player.i;
            if (scene != Scene || player == null)
            {
                yield break;
            }
            var dummy = Object.FindObjectsOfType<MonsterBase>(true).FirstOrDefault(m => m.gameObject.scene.name == scene && m.name.Contains("TutorialDummy"));
            if (dummy == null)
            {
                Plugin.Log.LogWarning("[JadeEnemy] no dummy");
                yield break;
            }
            var ab = player.mainAbilities;
            var jades = new[] { ab.ChargedAttackChiPowerJade.AbilityData, ab.ThirdAttackPowerJade.AbilityData };
            var saved = jades.Select(j => (j.acquired.CurrentValue, j.equipped.CurrentValue)).ToArray();
            foreach (var j in jades)
            {
                j.acquired.CurrentValue = true;
                j.equipped.CurrentValue = true;
            }
            Plugin.Log.LogInfo($"[JadeEnemy] dummy {dummy.name} at {dummy.transform.position} jades {string.Join(", ", jades.Select(j => $"{j.name}={j.IsActivated}"))}");
            var attack = player.GetComponentsInChildren<PlayerAttackState>(true).FirstOrDefault();
            try
            {
                foreach (var (what, gap) in new[] { ("charged_plain", 70f), ("charged", 70f), ("third", 70f), ("third_far", 200f), ("third_far2", 260f) })
                {
                    // The plain charged attack: 爆劍玉 off for this one
                    jades[0].equipped.CurrentValue = what != "charged_plain";
                    yield return Place(player, dummy, gap);
                    Fill(player);
                    watching = true;
                    t0 = Time.time;
                    var mon = dummy.StartCoroutine(Watch(dummy, what));
                    if (what.StartsWith("charged"))
                    {
                        dummy.StartCoroutine(Reach(player, what));
                        attack?.SetChargedAttack();
                        player.ChangeState(PlayerStateType.Attack, true);
                        Plugin.Log.LogInfo($"[JadeEnemy] {what}: charged attack, chi={player.chiContainer.Value}");
                        foreach (float at in new[] { 0.2f, 0.3f, 0.4f, 0.55f, 0.8f })
                        {
                            dummy.StartCoroutine(ShotAt($"jadeenemy_{what}_{at:F2}", at));
                        }
                    }
                    else
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            float s = Time.time;
                            player.ChangeState(PlayerStateType.Attack, true);
                            Plugin.Log.LogInfo($"[JadeEnemy] {what}: swing {i + 1} at {Time.time - t0:F2} chi={player.chiContainer.Value}");
                            if (i == 2)
                            {
                                foreach (float at in new[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.55f, 0.8f })
                                {
                                    dummy.StartCoroutine(ShotAt($"jadeenemy_{what}_{at:F2}", at));
                                }
                                break;
                            }
                            yield return null;
                            while (player.CurrentStateType == PlayerStateType.Attack && Time.time - s < 1.0f)
                            {
                                yield return null;
                            }
                        }
                    }
                    yield return new WaitForSeconds(1.5f);
                    watching = false;
                    dummy.StopCoroutine(mon);
                }
            }
            finally
            {
                watching = false;
                for (int i = 0; i < jades.Length; i++)
                {
                    jades[i].acquired.CurrentValue = saved[i].Item1;
                    jades[i].equipped.CurrentValue = saved[i].Item2;
                }
                Plugin.Log.LogInfo($"[JadeEnemy] done, jades back: {string.Join(", ", jades.Select(j => $"{j.name}={j.IsActivated}"))}");
            }
        }

        private static IEnumerator Place(Player player, MonsterBase dummy, float gap)
        {
            float w = Time.time;
            while (player.CurrentStateType != PlayerStateType.Normal && Time.time - w < 3f)
            {
                yield return null;
            }
            player.transform.position = new Vector3(dummy.transform.position.x - gap, dummy.transform.position.y + 10f, player.transform.position.z);
            player.Facing = Facings.Right;
            yield return new WaitForSeconds(0.6f);
            player.Facing = Facings.Right;
        }

        private static void Fill(Player player)
        {
            while (player.chiContainer.Value < player.chiContainer.MaxValue)
            {
                float v = player.chiContainer.Value;
                player.chiContainer.Gain();
                if (player.chiContainer.Value <= v)
                {
                    break;
                }
            }
        }

        private static IEnumerator ShotAt(string name, float at)
        {
            yield return new WaitForSeconds(at);
            AttackAnalyzer.Shot(name);
        }

        /// <summary>
        /// How far ahead of the player each hit box of the charged attack reaches while it is on (both branches:
        /// the plain one and 爆劍玉's), frame by frame for a second.
        /// </summary>
        private static IEnumerator Reach(Player player, string what)
        {
            var front = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "ChargedAttackFront");
            if (front == null)
            {
                Plugin.Log.LogWarning("[JadeEnemy] no ChargedAttackFront");
                yield break;
            }
            var cols = front.GetComponentsInChildren<BoxCollider2D>(true);
            var max = new Dictionary<BoxCollider2D, float>();
            float start = Time.time;
            while (Time.time - start < 1.0f)
            {
                foreach (var c in cols)
                {
                    if (c.enabled && c.gameObject.activeInHierarchy)
                    {
                        float x = player.transform.position.x;
                        float r = player.Facing == Facings.Right ? c.bounds.max.x - x : x - c.bounds.min.x;
                        float back = player.Facing == Facings.Right ? c.bounds.min.x - x : x - c.bounds.max.x;
                        if (!max.TryGetValue(c, out float m) || r > m + 0.5f)
                        {
                            Plugin.Log.LogInfo($"[JadeEnemy] {what} {Time.time - t0:F3} reach {c.name}: {back:F0} to {r:F0} (box {c.size} off {c.offset})");
                            max[c] = r;
                        }
                    }
                }
                yield return null;
            }
            Plugin.Log.LogInfo($"[JadeEnemy] {what} max reach: " + string.Join(", ", cols.Select(c => $"{c.name}={(max.TryGetValue(c, out float m) ? m.ToString("F0") : "off")}")));
        }

        /// <summary>The dummy's health and posture as they change.</summary>
        private static IEnumerator Watch(MonsterBase dummy, string what)
        {
            float hp = -1f, posture = -1f;
            while (true)
            {
                float h = dummy.health != null ? dummy.health.currentValue : -1f;
                float p = dummy.postureSystem != null ? dummy.postureSystem.PostureValue : -1f;
                if (h != hp || p != posture)
                {
                    Plugin.Log.LogInfo($"[JadeEnemy] {what} {Time.time - t0:F3} dummy hp={h:F1} posture={p:F1} internal={(dummy.postureSystem != null ? dummy.postureSystem.InternalInjury : -1f):F1}");
                    hp = h;
                    posture = p;
                }
                yield return null;
            }
        }

        /// <summary>Every pooled object borrowed while a swing is watched, and how a chi blade ends.</summary>
        [HarmonyPatch(typeof(PoolManager), nameof(PoolManager.BorrowOrInstantiate), typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(Transform), typeof(System.Action<PoolObject>))]
        private static class BorrowPatch
        {
            private static void Postfix(GameObject __result)
            {
                if (!watching || __result == null)
                {
                    return;
                }
                var dealers = __result.GetComponentsInChildren<EffectDealer>(true);
                Plugin.Log.LogInfo($"[JadeEnemy] {Time.time - t0:F3} borrowed {__result.name} at {__result.transform.position} scale={__result.transform.localScale}"
                    + (dealers.Length > 0 ? " dealers: " + string.Join("; ", dealers.Select(d => $"{d.name} type={d.type} on={d.isActiveAndEnabled}")) : ""));
                if (__result.GetComponent<Projectile>() != null)
                {
                    Player.i.StartCoroutine(Follow(__result));
                }
            }
        }

        private static IEnumerator Follow(GameObject blade)
        {
            var debug = blade.GetComponent<DebugProvider>();
            string last = null;
            float start = Time.time;
            var startPos = blade.transform.position;
            while (blade != null && blade.activeInHierarchy && Time.time - start < 3f)
            {
                string st = Safe(() => debug != null && debug.currentState != null ? debug.currentState.name : "-");
                if (st != last)
                {
                    Plugin.Log.LogInfo($"[JadeEnemy] {Time.time - t0:F3} blade state {st} at {blade.transform.position} (flown {blade.transform.position.x - startPos.x:F0})");
                    last = st;
                }
                yield return null;
            }
            Plugin.Log.LogInfo($"[JadeEnemy] {Time.time - t0:F3} blade gone after {Time.time - start:F3}s, flown {(blade != null ? blade.transform.position.x - startPos.x : 0f):F0}");
        }

        private static string Safe(System.Func<string> f)
        {
            try
            {
                return f();
            }
            catch (System.Exception e)
            {
                return "<" + e.GetType().Name + ">";
            }
        }
    }
}
