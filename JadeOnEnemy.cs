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
        /// <summary>Also (or only) shoot each of the player's arrows at the dummy, to see how the homing one chases.</summary>
        internal static bool ArrowsEnabled;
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
            if (ArrowsEnabled)
            {
                yield return Arrows(player, dummy);
            }
            if (!Enabled)
            {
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

        /// <summary>
        /// Each arrow the player has, shot at the dummy facing it and facing away: every pooled object, and for
        /// a homing arrow (PlayerArrowProjectileFollower) its target, position and speed as it flies.
        /// </summary>
        private static IEnumerator Arrows(Player player, MonsterBase dummy)
        {
            var weapons = player.weaponDataCollection;
            var saved = weapons.current;
            bool lockSaved = dummy.monsterStat.IsLockPostureInvincible;
            Plugin.Log.LogInfo($"[ArrowEnemy] dummy {dummy.name} lockPosture={lockSaved}");
            foreach (var c in dummy.GetComponentsInChildren<Collider2D>(true))
            {
                Plugin.Log.LogInfo($"[ArrowEnemy] dummy collider {c.name} {c.GetType().Name} layer={LayerMask.LayerToName(c.gameObject.layer)} trigger={c.isTrigger} on={c.enabled && c.gameObject.activeInHierarchy} actor={c.GetComponent<Actor>() != null} body={c.GetComponent<ActorBody>() != null} bounds={c.bounds.size}");
            }
            Plugin.Log.LogInfo($"[ArrowEnemy] arrows: {string.Join(", ", weapons.currentAcquiredList.Select(w => w != null ? w.name : "-"))} current={(saved != null ? saved.name : "-")}");
            try
            {
                foreach (var w in weapons.currentAcquiredList.ToList())
                {
                    if (w == null)
                    {
                        continue;
                    }
                    weapons.SetCurrent(w);
                    bool homing = w.name.Contains("追蹤");
                    foreach (int pass in homing ? new[] { 0, 1, 2, 3 } : new[] { 0, 1 })
                    {
                        bool away = (pass & 1) != 0;
                        // Passes 2 and 3 clear the dummy's posture lock, which the homing arrow refuses to chase.
                        bool unlock = pass >= 2;
                        dummy.monsterStat.IsLockPostureInvincible = !unlock && lockSaved;
                        string what = $"{Short(w.name)}_{(away ? "away" : "toward")}{(unlock ? "_unlocked" : "")}";
                        yield return Place(player, dummy, 150f);
                        player.Facing = away ? Facings.Left : Facings.Right;
                        FillAmmo(player);
                        watching = true;
                        t0 = Time.time;
                        arrowTag = what;
                        player.ChangeState(PlayerStateType.ShootArrow, true);
                        Plugin.Log.LogInfo($"[ArrowEnemy] {what}: shoot, state={player.CurrentStateType} ammo={player.ammo.Value}");
                        for (int i = 1; i <= 8; i++)
                        {
                            dummy.StartCoroutine(ShotAt($"arrowenemy_{what}_{i * 0.15f:F2}", i * 0.15f));
                        }
                        yield return new WaitForSeconds(2.5f);
                        watching = false;
                    }
                }
            }
            finally
            {
                watching = false;
                arrowTag = null;
                if (saved != null)
                {
                    weapons.SetCurrent(saved);
                }
                dummy.monsterStat.IsLockPostureInvincible = lockSaved;
                Plugin.Log.LogInfo("[ArrowEnemy] done");
            }
        }

        private static string arrowTag;

        private static string LayerNames(LayerMask mask)
        {
            var names = new List<string>();
            for (int i = 0; i < 32; i++)
            {
                if ((mask.value & (1 << i)) != 0)
                {
                    names.Add(LayerMask.LayerToName(i));
                }
            }
            return string.Join("|", names);
        }

        private static string Short(string name)
        {
            var s = new string(name.Where(c => char.IsLetterOrDigit(c) && c < 128).ToArray());
            return s.Length > 24 ? s.Substring(0, 24) : s;
        }

        private static void FillAmmo(Player player)
        {
            for (int i = 0; i < 20 && player.ammo.Value < player.ammo.MaxValue; i++)
            {
                float v = player.ammo.Value;
                player.ammo.Gain();
                if (player.ammo.Value <= v)
                {
                    break;
                }
            }
        }

        /// <summary>A homing arrow in flight: what it follows, where it is and how fast, until it is gone.</summary>
        private static IEnumerator FollowArrow(GameObject arrow, RCGFSM.Projectiles.PlayerArrowProjectileFollower f)
        {
            var tr = Traverse.Create(f);
            var proj = arrow.GetComponent<Projectile>();
            foreach (var c in arrow.GetComponentsInChildren<ActorSensor>(true))
            {
                var col = c.GetComponent<Collider2D>();
                Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} sensor {c.name} active={c.gameObject.activeInHierarchy} col={(col != null ? col.GetType().Name + " " + col.bounds.size : "-")} layer={LayerMask.LayerToName(c.gameObject.layer)}");
            }
            Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} follower: followPlayer={f.IsEnableFollowPlayer} ratio={f.RedirectionRatio} speed {f.minSpeed}-{f.MaxSpeed} acc={f.SpeedAcc} reduce={f.SpeedReduce} forceAcc={f.ForceStartAccTime} maxFollow={f.maxFollowTime} maxRot={f.MaxRotateSpeed} dot={f.dotThreasHold}");
            float start = Time.time;
            float next = 0f;
            string lastTarget = null;
            while (arrow != null && arrow.activeInHierarchy && Time.time - start < 3f)
            {
                string target = f.FollowTarget != null ? f.FollowTarget.name + "@" + f.FollowTarget.root.name : f.FollowActor != null ? f.FollowActor.name : "-";
                if (Time.time >= next || target != lastTarget)
                {
                    var set = tr.Field("followingSet").GetValue<HashSet<MonsterBase>>();
                    Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} {Time.time - t0:F3} at {arrow.transform.position} v={(proj != null ? proj.Velocity.ToString() : "-")} target={target} set={(set != null ? set.Count : -1)} state={f.state} on={f.isOn} enabled={f.enabled}");
                    next = Time.time + 0.1f;
                    lastTarget = target;
                }
                yield return null;
            }
            Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} {Time.time - t0:F3} arrow gone after {Time.time - start:F2}s");
        }

        [HarmonyPatch(typeof(RCGFSM.Projectiles.PlayerArrowProjectileFollower), nameof(RCGFSM.Projectiles.PlayerArrowProjectileFollower.ChaseMonsterTarget))]
        private static class ChasePatch
        {
            private static void Prefix(Actor actor)
            {
                if (arrowTag != null)
                {
                    var m = actor as MonsterBase;
                    Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} {Time.time - t0:F3} ChaseMonsterTarget {(actor != null ? actor.name : "-")} at {(actor != null ? actor.transform.position.ToString() : "-")} lockPosture={(m != null ? m.monsterStat.IsLockPostureInvincible.ToString() : "-")} from:\n{System.Environment.StackTrace}");
                }
            }
        }

        /// <summary>Every collider that enters a sensor wired to a homing arrow, while one flies.</summary>
        [HarmonyPatch(typeof(ActorSensor), "OnTriggerEnter2D")]
        private static class SensorPatch
        {
            private static readonly HashSet<ActorSensor> described = new HashSet<ActorSensor>();

            private static void Prefix(ActorSensor __instance, Collider2D other)
            {
                if (arrowTag == null || !ToArrow(__instance))
                {
                    return;
                }
                if (described.Add(__instance))
                {
                    var col = __instance.theCollider2D;
                    string shape = col is CircleCollider2D cc ? $"circle r={cc.radius * __instance.transform.lossyScale.x:F0}" : col != null ? $"{col.GetType().Name} bounds={col.bounds.size}" : "-";
                    Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} sensor {Path(__instance.transform)} {shape} at {__instance.transform.position} include={(col != null ? LayerNames(col.includeLayers) : "-")} exclude={(col != null ? LayerNames(col.excludeLayers) : "-")}");
                }
                Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} {Time.time - t0:F3} sensor enter {Path(other.transform)} layer={LayerMask.LayerToName(other.gameObject.layer)}");
            }

            private static bool ToArrow(ActorSensor s)
            {
                for (int i = 0; i < s.ActorEnterEvent.GetPersistentEventCount(); i++)
                {
                    if (s.ActorEnterEvent.GetPersistentTarget(i) is RCGFSM.Projectiles.PlayerArrowProjectileFollower)
                    {
                        return true;
                    }
                }
                return false;
            }

            private static string Path(Transform t)
            {
                var parts = new List<string>();
                for (int i = 0; t != null && i < 5; i++, t = t.parent)
                {
                    parts.Insert(0, t.name);
                }
                return string.Join("/", parts);
            }
        }

        [HarmonyPatch(typeof(RCGFSM.Projectiles.PlayerArrowProjectileFollower), nameof(RCGFSM.Projectiles.PlayerArrowProjectileFollower.GetNextFollowTarget))]
        private static class NextPatch
        {
            private static void Postfix(RCGFSM.Projectiles.PlayerArrowProjectileFollower __instance)
            {
                if (arrowTag != null)
                {
                    Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} {Time.time - t0:F3} GetNextFollowTarget -> {(__instance.FollowTarget != null ? __instance.FollowTarget.name : "-")}");
                }
            }
        }

        [HarmonyPatch(typeof(RCGFSM.Projectiles.PlayerArrowProjectileFollower), nameof(RCGFSM.Projectiles.PlayerArrowProjectileFollower.ResetFollowPlayer))]
        private static class ResetPatch
        {
            private static void Postfix()
            {
                if (arrowTag != null)
                {
                    Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} {Time.time - t0:F3} ResetFollowPlayer");
                }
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
                foreach (var sensor in __result.GetComponentsInChildren<ActorSensor>(true))
                {
                    var col = sensor.theCollider2D != null ? sensor.theCollider2D : sensor.GetComponent<Collider2D>();
                    string shape = col is CircleCollider2D cc ? $"circle r={cc.radius * sensor.transform.lossyScale.x:F0}" : col != null ? $"{col.GetType().Name} bounds={col.bounds.size}" : "-";
                    Plugin.Log.LogInfo($"[ArrowEnemy] {arrowTag} sensor {sensor.name} under {__result.name} active={sensor.gameObject.activeInHierarchy} {shape} at {sensor.transform.position}"
                        + $" include={(col != null ? LayerNames(col.includeLayers) : "-")} layer={LayerMask.LayerToName(sensor.gameObject.layer)}"
                        + $" listeners={sensor.ActorEnterEvent.GetPersistentEventCount()}");
                }
                var follower = __result.GetComponentInChildren<RCGFSM.Projectiles.PlayerArrowProjectileFollower>(true);
                if (follower != null)
                {
                    Player.i.StartCoroutine(FollowArrow(__result, follower));
                }
                else if (__result.GetComponent<Projectile>() != null)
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
