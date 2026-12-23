using System.Collections;
using System.Collections.Generic;
using System.Linq;
using InControl;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only: makes the real player perform Yi's moves in the hub through simulated button presses, and logs
    /// every frame what they do: animator state, player state, position (the movement curve a puppet can replay),
    /// objects and colliders switched on or off, and objects spawned in the scene.
    /// </summary>
    internal static class MoveAnalyzer
    {
        internal static bool Enabled;

        private enum Op { Tap, Hold, Release }

        private sealed class Step
        {
            internal float At;
            internal Op Op;
            internal string Action;
        }

        private sealed class Move
        {
            internal string Label;
            internal float Duration;
            /// <summary>Arrow type to equip first (index in the acquired weapons), or -1.</summary>
            internal int Weapon = -1;
            internal readonly List<Step> Steps = new List<Step>();

            internal Move At(float t, Op op, string action)
            {
                Steps.Add(new Step { At = t, Op = op, Action = action });
                return this;
            }
        }

        private static Move M(string label, float duration, int weapon = -1) => new Move { Label = label, Duration = duration, Weapon = weapon };

        /// <summary>When not empty, only the moves whose label starts with one of these are recorded.</summary>
        private static readonly string[] Only = { };

        private static IEnumerable<Move> Moves()
        {
            yield return M("Run", 1.4f).At(0f, Op.Hold, "Right").At(0.8f, Op.Release, "Right");
            yield return M("TurnRun", 1.0f).At(0f, Op.Hold, "Left").At(0.4f, Op.Release, "Left");
            yield return M("Dash", 1.0f).At(0f, Op.Tap, "Dodge");
            yield return M("DashAttack", 1.2f).At(0f, Op.Tap, "Dodge").At(0.15f, Op.Tap, "Attack");
            yield return M("JumpTap", 1.5f).At(0f, Op.Tap, "Jump");
            yield return M("JumpHold", 1.6f).At(0f, Op.Hold, "Jump").At(0.6f, Op.Release, "Jump");
            yield return M("JumpForward", 1.6f).At(0f, Op.Hold, "Jump").At(0f, Op.Hold, "Right").At(0.6f, Op.Release, "Jump").At(1.2f, Op.Release, "Right");
            yield return M("DoubleJump", 2.0f).At(0f, Op.Hold, "Jump").At(0.3f, Op.Release, "Jump").At(0.45f, Op.Hold, "Jump").At(0.9f, Op.Release, "Jump");
            yield return M("AirAttacks", 2.0f).At(0f, Op.Hold, "Jump").At(0.5f, Op.Release, "Jump").At(0.2f, Op.Tap, "Attack").At(0.5f, Op.Tap, "Attack").At(0.8f, Op.Tap, "Attack");
            yield return M("AirAttackUp", 1.8f).At(0f, Op.Hold, "Jump").At(0.5f, Op.Release, "Jump").At(0.2f, Op.Hold, "Up").At(0.3f, Op.Tap, "Attack").At(0.6f, Op.Release, "Up");
            yield return M("AirDash", 1.8f).At(0f, Op.Hold, "Jump").At(0.4f, Op.Release, "Jump").At(0.3f, Op.Tap, "Dodge");
            yield return M("DownDash", 1.8f).At(0f, Op.Hold, "Jump").At(0.5f, Op.Release, "Jump").At(0.4f, Op.Hold, "Down").At(0.45f, Op.Tap, "Dodge").At(0.8f, Op.Release, "Down");
            yield return M("JumpForwardAttack", 1.8f).At(0f, Op.Hold, "Jump").At(0f, Op.Hold, "Right").At(0.6f, Op.Release, "Jump").At(0.2f, Op.Tap, "Attack").At(0.5f, Op.Tap, "Attack").At(1.0f, Op.Release, "Right");
            yield return M("JumpForwardCharge", 3.0f).At(0f, Op.Hold, "Attack").At(1.6f, Op.Hold, "Jump").At(1.6f, Op.Hold, "Right").At(1.9f, Op.Release, "Jump").At(2.0f, Op.Release, "Attack").At(2.4f, Op.Release, "Right");
            yield return M("Charge", 2.4f).At(0f, Op.Hold, "Attack").At(1.7f, Op.Release, "Attack");
            yield return M("Parry", 1.0f).At(0f, Op.Tap, "Parry");
            yield return M("AirParry", 1.6f).At(0f, Op.Hold, "Jump").At(0.4f, Op.Release, "Jump").At(0.3f, Op.Tap, "Parry");
            yield return M("FooTap", 1.5f).At(0f, Op.Tap, "Foo");
            yield return M("FooAir", 1.8f).At(0f, Op.Hold, "Jump").At(0.4f, Op.Release, "Jump").At(0.3f, Op.Tap, "Foo");
            yield return M("FooHold", 2.5f).At(0f, Op.Hold, "Foo").At(2.0f, Op.Release, "Foo");
            yield return M("FooThenHold", 3.5f).At(0f, Op.Tap, "Foo").At(1.2f, Op.Hold, "Foo").At(3.0f, Op.Release, "Foo");
            yield return M("SpinKick", 2.0f).At(0f, Op.Hold, "Jump").At(0.5f, Op.Release, "Jump").At(0.35f, Op.Hold, "Down").At(0.4f, Op.Tap, "Attack").At(1.2f, Op.Release, "Down");
            yield return M("CounterHold", 2.5f).At(0f, Op.Hold, "Parry").At(0.8f, Op.Release, "Parry");
            yield return M("CounterLong", 3.0f).At(0f, Op.Hold, "Parry").At(1.6f, Op.Release, "Parry");
            yield return M("Heal", 3.0f).At(0f, Op.Tap, "Heal");
            yield return M("ChargeJump", 2.8f).At(0f, Op.Hold, "Attack").At(1.3f, Op.Hold, "Jump").At(1.6f, Op.Release, "Jump").At(1.7f, Op.Release, "Attack");
        }

        /// <summary>Feeds simulated presses to the game's input actions (InControl reads SimulateValue once per update).</summary>
        internal class InputSim : MonoBehaviour
        {
            internal static readonly HashSet<PlayerAction> Held = new HashSet<PlayerAction>();
            internal static readonly HashSet<PlayerAction> Taps = new HashSet<PlayerAction>();

            private void Update()
            {
                // PlayerInputBinder.OnApplicationFocus switches all input off while the window is in the background
                InputManager.Enabled = true;
                foreach (var a in Held)
                {
                    a.SimulateValue = 1f;
                }
                foreach (var a in Taps)
                {
                    a.SimulateValue = 1f;
                }
                Taps.Clear();
            }
        }

        internal static PlayerAction Action(Player player, string name)
        {
            var g = player.playerInput.gameplayActions;
            switch (name)
            {
                case "Right": return g.MoveRight;
                case "Left": return g.MoveLeft;
                case "Up": return g.MoveUp;
                case "Down": return g.MoveDown;
                case "Jump": return g.Jump;
                case "Attack": return g.Attack;
                case "Dodge": return g.Dodge;
                case "Parry": return g.Parry;
                case "Foo": return g.FooAttack;
                case "Arrow": return g.WeaponAttack;
                case "Heal": return g.Heal;
                default: return null;
            }
        }

        internal static IEnumerator Run()
        {
            var player = Player.i;
            if (player == null)
            {
                yield break;
            }
            var sim = Plugin.Instance.gameObject.GetComponent<InputSim>() ?? Plugin.Instance.gameObject.AddComponent<InputSim>();
            // InControl stops updating while the window is in the background, and an auto test window often is
            bool suspend = InputManager.SuspendInBackground;
            InputManager.SuspendInBackground = false;
            Plugin.Log.LogInfo($"[Move] InControl SuspendInBackground was {suspend}, focused={Application.isFocused}");
            var names = StateNames(player.animator);
            Plugin.Log.LogInfo("[Move] states: " + string.Join(", ", names.Values.OrderBy(x => x)));
            var root = player.transform;
            Vector3 start = root.position;
            SoundLog.On = true;
            SkillProbe.Log();
            foreach (var move in Moves().Where(m => Only.Length == 0 || Only.Any(o => m.Label.StartsWith(o))))
            {
                // Talismans cost chi and arrows ammo; the recording starts with both full
                player.chiContainer.GainFull();
                player.ammo.GainFull();
                if (move.Weapon >= 0)
                {
                    var wc = player.weaponDataCollection;
                    if (move.Weapon < wc.currentAcquiredList.Count)
                    {
                        wc.SetCurrent(wc.currentAcquiredList[move.Weapon]);
                    }
                    Plugin.Log.LogInfo($"[Move] weapon {(wc.current != null ? wc.current.name : "-")} bind={(wc.current?.bindObject != null ? wc.current.bindObject.name : "-")}");
                }
                InputSim.Held.Clear();
                InputSim.Taps.Clear();
                yield return new WaitForSeconds(0.8f);
                if (player.CurrentStateType != PlayerStateType.Normal)
                {
                    yield return new WaitForSeconds(1.0f);
                }
                root.position = start;
                player.Facing = Facings.Right;
                yield return new WaitForSeconds(0.3f);
                Plugin.Log.LogInfo($"[Move] ===== {move.Label}");
                var pooledBefore = new HashSet<PoolObject>(Object.FindObjectsOfType<PoolObject>());
                var tracked = new List<PoolObject>();
                var sceneBefore = new HashSet<GameObject>(Object.FindObjectsOfType<Transform>().Where(t => t.parent == null).Select(t => t.gameObject));
                var prev = AttackAnalyzer.Take(root);
                Vector3 p0 = root.position;
                string lastAnim = "", lastState = "";
                var pending = move.Steps.OrderBy(s => s.At).ToList();
                float t0 = Time.time;
                while (Time.time - t0 < move.Duration)
                {
                    float t = Time.time - t0;
                    while (pending.Count > 0 && pending[0].At <= t)
                    {
                        var st = pending[0];
                        pending.RemoveAt(0);
                        var a = Action(player, st.Action);
                        if (a == null)
                        {
                            continue;
                        }
                        if (st.Op == Op.Tap)
                        {
                            InputSim.Taps.Add(a);
                        }
                        else if (st.Op == Op.Hold)
                        {
                            InputSim.Held.Add(a);
                        }
                        else
                        {
                            InputSim.Held.Remove(a);
                        }
                        Plugin.Log.LogInfo($"[Move] {move.Label} {t:F3} input {st.Op} {st.Action}");
                    }
                    yield return null;
                    t = Time.time - t0;
                    var info = player.animator.GetCurrentAnimatorStateInfo(0);
                    string anim = names.TryGetValue(info.shortNameHash, out var n) ? n : "#" + info.shortNameHash;
                    string state = player.CurrentStateType.ToString();
                    var d = root.position - p0;
                    Plugin.Log.LogInfo($"[MoveCurve] {move.Label} {t:F3} {d.x:F1} {d.y:F1} {info.shortNameHash} {anim} {info.normalizedTime:F2} v=({player.Velocity.x:F0},{player.Velocity.y:F0}) ground={player.IsOnGround}");
                    if (anim != lastAnim || state != lastState)
                    {
                        Plugin.Log.LogInfo($"[Move] {move.Label} {t:F3} state={state} anim={anim} dx={d.x:F1} dy={d.y:F1}");
                        lastAnim = anim;
                        lastState = state;
                    }
                    var now = AttackAnalyzer.Take(root);
                    AttackAnalyzer.LogDiff($"{move.Label} {t:F3}", prev, now, root, "[Move]", sprites: false);
                    prev = now;
                    foreach (var po in Object.FindObjectsOfType<PoolObject>())
                    {
                        if (po.transform.root.name.StartsWith("GameLevel"))
                        {
                            continue;
                        }
                        if (pooledBefore.Add(po) || (!tracked.Contains(po) && po.gameObject.activeInHierarchy && tracked.Count < 12 && po.transform.root != root.root))
                        {
                            if (!tracked.Contains(po))
                            {
                                tracked.Add(po);
                                Plugin.Log.LogInfo($"[Move] {move.Label} {t:F3} POOL {po.name} path={Path(po.transform)} at {po.transform.position - root.position}");
                            }
                        }
                    }
                    foreach (var po in tracked)
                    {
                        if (po != null && po.gameObject.activeInHierarchy)
                        {
                            var pp = po.transform.position - root.position;
                            Plugin.Log.LogInfo($"[MovePool] {move.Label} {t:F3} {po.name} {pp.x:F1} {pp.y:F1} rot={po.transform.eulerAngles.z:F0} sx={po.transform.lossyScale.x:F2}");
                        }
                    }
                    foreach (var go in Object.FindObjectsOfType<Transform>().Where(x => x.parent == null).Select(x => x.gameObject))
                    {
                        if (sceneBefore.Add(go))
                        {
                            Plugin.Log.LogInfo($"[Move] {move.Label} {t:F3} NEW scene object {go.name} at {go.transform.position - root.position}");
                        }
                    }
                }
                InputSim.Held.Clear();
                Plugin.Log.LogInfo($"[Move] {move.Label} end state={player.CurrentStateType} d={root.position - p0}");
            }
            InputSim.Held.Clear();
            InputManager.SuspendInBackground = suspend;
            Object.Destroy(sim);
            SoundLog.On = false;
            Plugin.Log.LogInfo("[Move] done");
        }

        private static string Path(Transform t)
        {
            var parts = new List<string>();
            for (; t != null; t = t.parent)
            {
                parts.Add(t.name);
            }
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>Animator state names: the clips' names plus the state names the game's code plays.</summary>
        internal static Dictionary<int, string> StateNames(Animator animator)
        {
            var list = new List<string>
            {
                "Idle", "Run", "RunStart", "RunBreak", "TurnAround", "Walk", "Jump", "Fall", "FallToGround", "FastFallToGround",
                "FastFallToGround_Forward", "AirJump", "Attack1", "Attack2", "Attack3", "AttackCharged", "AirAttack", "AirAttack2",
                "AirAttack3", "AttackUp", "AirAttackUp", "AirChargeAttack", "DashRoll", "DashRollAirDown", "DashRollWallUp", "Dodge",
                "DodgeAttack", "Parry", "ParryAir", "Parry_0", "Parry_1", "Parry_2", "ParryDeflect", "ParryDeflect_0", "ParryDeflect_1",
                "ParryDeflect_2", "AttackParried", "ParriedKnockback", "ParriedKnockbackInAir", "FallLoop", "Fall_Loop", "FallingLoop",
                "FallToGround_Forward", "JumpFallLoop", "Landing", "LandForward", "HurtInAirKnockBack", "HurtInAirLarge", "HurtHitToGround",
                "LieDownLoop", "ParryCounterPrepare", "ParryCounterDefense", "ParryCounterDeflectAttack", "Absorbing", "ParryAirSpinNormalHit", "ParryDefending", "ParryDeflect", "Hurt", "HurtNotMove", "HurtOnGroundKnockBack",
                "HurtLargeBackflip", "LieDown", "GetUp", "Die", "Preattack", "FastFall", "Charging", "JumpSpinKick", "Heal",
                "Shoot", "ShootExplode", "ShootLong", "Shoot_Charging", "Shoot_ChargeRelease", "FooAttack", "FooAttackInitDash", "FooAttackHit", "FooExplodeAll", "FooExplode", "FooExplodeCharge", "FooCharge",
            };
            if (animator.runtimeAnimatorController != null)
            {
                list.AddRange(animator.runtimeAnimatorController.animationClips.Where(c => c != null).Select(c => c.name));
            }
            var d = new Dictionary<int, string>();
            foreach (var n in list)
            {
                int h = Animator.StringToHash(n);
                if (!d.ContainsKey(h) && animator.HasState(0, h))
                {
                    d[h] = n;
                }
            }
            return d;
        }
    }
}
