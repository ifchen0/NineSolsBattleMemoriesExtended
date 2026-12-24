using System.Collections.Generic;
using RCGFSM.Projectiles;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    internal partial class HubYi
    {
        // ---- Homing arrows on their way ----
        //
        // 追蹤箭 Lv3 lets several arrows go with one shot, arriving 0.4, 1.4 and 2 s after it (test A-28). The
        // shot is read once, when the player starts it; the arrows after the first came in unseen, and the shot's
        // end was read as a whiff and run at. Each arrow that chases Yi is now watched as it comes.

        /// <summary>Homing arrows that took Yi as their target (ArrowFollowPatch).</summary>
        private static readonly List<PlayerArrowProjectileFollower> chasingArrows = new List<PlayerArrowProjectileFollower>();

        private readonly Dictionary<PlayerArrowProjectileFollower, Vector3> arrowLastPos = new Dictionary<PlayerArrowProjectileFollower, Vector3>();

        /// <summary>
        /// The parry is started this long before the arrow's hit: inside the accurate window (0.133 s), and
        /// early enough for the frame steps (the arrow flies near 950 a second).
        /// </summary>
        private const float HomingParryLead = 0.12f;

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
                if (eta < soonestEta)
                {
                    soonestEta = eta;
                    soonest = a;
                }
            }
            if (soonest == null || soonestEta > HomingParryLead || IsBlocking)
            {
                return;
            }
            float side = soonest.transform.position.x - transform.position.x;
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
            bool free = mode == Mode.Idle || mode == Mode.Approach || mode == Mode.Space || mode == Mode.Parry
                // A parry's own deflect is parried out of at once, as the player parries again from it
                || (mode == Mode.Hurt && lie == Lie.None && (modeTime >= HurtCancelAt || (hurtAnim != null && hurtAnim.StartsWith("ParryDeflect"))));
            if (!free)
            {
                return;
            }
            Think($"parry the homing arrow from the {(Mathf.Sign(side) == puppet.Facing ? "front" : "back")} ({soonestEta:F2}s off)");
            hurtVel = 0f;
            StartParry(side);
        }
    }
}
