using System.Collections.Generic;
using RCGFSM.Projectiles;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    internal partial class HubYi
    {
        // ---- Homing arrows on their way ----
        //
        // A 追蹤箭 Lv3 arrow circles back at Yi after each hit, about once a second (test A-28: one arrow, hits at
        // 0.1, 0.9 and 1.9 s), and shots fired one after another stay on screen together. The shot is read once,
        // when the player starts it; the returns came in unseen, and the shot's end was read as a whiff and run
        // at. Each arrow that chases Yi is now watched as it comes.

        /// <summary>Homing arrows that took Yi as their target (ArrowFollowPatch).</summary>
        private static readonly List<PlayerArrowProjectileFollower> chasingArrows = new List<PlayerArrowProjectileFollower>();

        private readonly Dictionary<PlayerArrowProjectileFollower, Vector3> arrowLastPos = new Dictionary<PlayerArrowProjectileFollower, Vector3>();

        /// <summary>
        /// The parry is started this long before the arrow's hit: inside the accurate window (0.133 s), and
        /// early enough for the frame steps (the arrow flies near 950 a second).
        /// </summary>
        private const float HomingParryLead = 0.12f;

        /// <summary>
        /// Arrows from both sides within this of each other are met with one air parry, which takes every side
        /// and blocks for 0.35 s (from the first arrow's parry the second still lands in it). Further apart, the
        /// ground parry turns to each in its turn (it starts 0.12 s ahead, after the first one's deflect).
        /// </summary>
        private const float CrossfireGap = 0.2f;

        /// <summary>How soon the first of the two arrows is looked at for the jump: the jump plus the parry lead.</summary>
        private const float CrossfireLook = 0.25f;

        /// <summary>Homing arrows still chasing Yi.</summary>
        private bool ArrowsChasing
        {
            get
            {
                PruneArrows();
                return chasingArrows.Count > 0;
            }
        }

        private void PruneArrows()
        {
            var target = arrowTarget;
            for (int i = chasingArrows.Count - 1; i >= 0; i--)
            {
                var a = chasingArrows[i];
                if (a == null || !a.isActiveAndEnabled || target == null || a.FollowTarget != target)
                {
                    if (a != null)
                    {
                        arrowLastPos.Remove(a);
                    }
                    chasingArrows.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Every frame: the homing arrow about to hit is parried, from wherever it comes (Yi turns to it: the
        /// ground parry faces one way), in the air with the air parry.
        /// </summary>
        private void ParryHomingArrows()
        {
            if (!ArrowsChasing || mode == Mode.Dead)
            {
                return;
            }
            var target = arrowTarget;
            PlayerArrowProjectileFollower soonest = null;
            float soonestEta = float.MaxValue;
            var etas = new List<(float eta, float side)>();
            foreach (var a in chasingArrows)
            {
                var pos = a.transform.position;
                bool seen = arrowLastPos.TryGetValue(a, out var last);
                arrowLastPos[a] = pos;
                if (!seen || Time.deltaTime <= 0f)
                {
                    continue;
                }
                var d = target.position - pos;
                d.z = 0f;
                var v = (pos - last) / Time.deltaTime;
                v.z = 0f;
                float closing = d.sqrMagnitude > 0.01f ? Vector3.Dot(v, d.normalized) : 0f;
                if (closing <= 1f)
                {
                    continue;
                }
                float eta = d.magnitude / closing;
                etas.Add((eta, pos.x - transform.position.x));
                if (eta < soonestEta)
                {
                    soonestEta = eta;
                    soonest = a;
                }
            }
            if (soonest == null || IsBlocking)
            {
                return;
            }
            float side = soonest.transform.position.x - transform.position.x;
            if (!Airborne && soonestEta <= CrossfireLook && HomingParryFree && Crossfire(etas, soonestEta, side))
            {
                Think($"air parry the homing arrows from both sides ({soonestEta:F2}s off)");
                Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} homing crossfire: {string.Join(", ", etas.ConvertAll(e => $"{e.eta:F2}s at {e.side:F0}"))}");
                hurtVel = 0f;
                Face(side);
                StartAir(new AirPlan { Name = "AirParry", Steer = Steer.None, Hold = 0.4f, Act = AirAct.Parry, ActAt = Mathf.Max(0.02f, soonestEta - HomingParryLead) });
                return;
            }
            if (soonestEta > HomingParryLead)
            {
                return;
            }
            if (Airborne)
            {
                if (mode == Mode.Air && segment == null && airAction == null)
                {
                    Think($"air parry the homing arrow ({soonestEta:F2}s off)");
                    Face(side);
                    StartSegment("AirParry");
                }
                return;
            }
            if (!HomingParryFree)
            {
                return;
            }
            Think($"parry the homing arrow from the {(Mathf.Sign(side) == puppet.Facing ? "front" : "back")} ({soonestEta:F2}s off)");
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} homing parry: {chasingArrows.Count} chasing, soonest {HomingArrowWhere(soonest)}");
            hurtVel = 0f;
            StartParry(side);
        }
        /// <summary>On the ground, free to parry a homing arrow.</summary>
        private bool HomingParryFree => mode == Mode.Idle || mode == Mode.Approach || mode == Mode.Space || mode == Mode.Parry
            // A parry's own deflect is parried out of at once, as the player parries again from it
            || (mode == Mode.Hurt && lie == Lie.None && (modeTime >= HurtCancelAt || (hurtAnim != null && hurtAnim.StartsWith("ParryDeflect"))));

        /// <summary>Another arrow coming from the other side soon after the first.</summary>
        private static bool Crossfire(List<(float eta, float side)> etas, float firstEta, float firstSide)
        {
            foreach (var (eta, side) in etas)
            {
                if (Mathf.Abs(side) >= FrontSlack && Mathf.Sign(side) != Mathf.Sign(firstSide) && eta - firstEta <= CrossfireGap)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Log: which homing arrow, where it is from Yi and which way it flies (facing and the arrow's step this frame).</summary>
        private string HomingArrowWhere(Component c)
        {
            var a = c != null ? c.GetComponentInParent<PlayerArrowProjectileFollower>() : null;
            if (a == null)
            {
                return "arrow ?";
            }
            var pos = a.transform.position;
            string step = arrowLastPos.TryGetValue(a, out var last) && Time.deltaTime > 0f ? $"{(pos.x - last.x) / Time.deltaTime:F0},{(pos.y - last.y) / Time.deltaTime:F0}" : "?";
            return $"arrow #{a.GetInstanceID()} at {pos.x - transform.position.x:F0},{pos.y - transform.position.y:F0} v {step} facing {puppet.Facing}";
        }
    }
}
