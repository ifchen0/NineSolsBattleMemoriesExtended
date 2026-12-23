using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// The player's talisman on the boss, by the game's own rules: as MonsterDecreasePostureReceiver does, a
    /// talisman receiver on the body is bound with FooAttachable.BindFooHitEvent, so the palm sticks a FooDeposit
    /// that FooManager explodes in whatever style the player uses. As MonsterBase.OnDeposit and OnExplode, the
    /// stick hits with the player's palm dealer and the explosion with the explode dealer.
    /// </summary>
    internal partial class HubYi
    {
        private FooAttachable playerFoo;
        private FxPlayer playerFooFx;
        // The talisman sits at the body's middle, as on the player (CenterAnchor)
        private Transform playerFooAnchor;
        private Collider2D playerFooBody;

        private void BuildPlayerFoo(Transform rig, string path)
        {
            var node = rig.Find(path);
            var deposit = DepositPrefab();
            var pool = deposit != null ? deposit.GetComponent<PoolObject>() : null;
            if (node == null || pool == null)
            {
                Plugin.Log.LogWarning($"[HubYi] player talisman not bound: body={node != null} deposit={pool != null}");
                return;
            }
            var go = new GameObject("YiFooReceiver");
            go.SetActive(false);
            go.layer = LayerMask.NameToLayer("EffectReceiver");
            go.transform.SetParent(node, false);
            var col = CopyShape(node.GetComponent<Collider2D>(), go);
            TrackShape(node.GetComponent<Collider2D>(), col);
            var er = go.AddComponent<EffectReceiver>();
            er.effectType = EffectType.FooEffect;
            er.groupTag = "";
            er.facingRule = FacingDetectionRule.IgnoreFacing;
            er.Owner = this;
            InitEvents(er);
            AccessTools.Field(typeof(EffectReceiver), "myCollider2D").SetValue(er, col);

            playerFooBody = col;
            playerFooAnchor = new GameObject("YiFooAnchor").transform;
            playerFooAnchor.SetParent(go.transform, false);
            SyncPlayerFooAnchor();

            // The talisman's emitter, as a monster's: emits the talisman prefab, which then follows the body.
            // Switched off, so it emits only when the palm sticks: FxPlayer.OnEnable would emit one at once
            var fxGo = new GameObject("YiFooFX");
            fxGo.SetActive(false);
            fxGo.transform.SetParent(go.transform, false);
            playerFooFx = fxGo.AddComponent<FxPlayer>();
            playerFooFx.enabled = false;
            playerFooFx.EmitPoolObject = pool;
            playerFooFx.clearFXPlayer = new System.Collections.Generic.List<FxPlayer>();
            playerFooFx.setPositionConstraint = playerFooAnchor;
            fxGo.SetActive(true);

            playerFoo = go.AddComponent<FooAttachable>();
            playerFoo.fooFXPlayer = playerFooFx;
            playerFoo.events = new FooAttachableEvents
            {
                depositEvent = new UnityEngine.Events.UnityEvent<EffectHitData>(),
                explodeEvent = new UnityEngine.Events.UnityEvent<ExplodeData>(),
                expiredEvent = new UnityEngine.Events.UnityEvent(),
            };
            playerFoo.BindFooHitEvent(er, er, _ => mode != Mode.Dead);
            playerFoo.events.depositEvent.AddListener(d =>
            {
                Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} player talisman stuck");
                TakeHit(new EffectHitData(Player.i.fooEffectDealer, er), true);
            });
            playerFoo.events.explodeEvent.AddListener(d =>
            {
                Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} player talisman exploded lv{d._level}");
                TakeHit(new EffectHitData(d._dealer, d._receiver), true);
            });
            go.SetActive(true);
            parts.Add(go);
            Plugin.Log.LogInfo($"[HubYi] player talisman bound, emits {pool.name} canBePlayByFXplayer={pool.canBePlayByFXplayer}");
        }

        /// <summary>Keeps the talisman anchor at the middle of the body box, which the clips move.</summary>
        private void SyncPlayerFooAnchor()
        {
            if (playerFooAnchor != null && playerFooBody != null)
            {
                playerFooAnchor.localPosition = playerFooBody.offset;
            }
        }

        /// <summary>Health share under which a detonation of a talisman on the boss is answered.</summary>
        private const float DetonateHp = 0.4f;

        /// <summary>
        /// From the player entering the detonation to the blast: 0.75 s with real pad input (palm, then the
        /// talisman button held; holding it longer did not delay it).
        /// </summary>
        private const float DetonateBlastAt = 0.75f;

        /// <summary>The roll starts this long before the blast, so its invincibility (DashRoll, about 0.26 s) is on it.</summary>
        private const float BlastRollLead = 0.13f;

        /// <summary>When the player entered the detonation, and when Yi's roll from its blast is due (-1: none).</summary>
        private float detonateFrom = -9f;
        private float blastRollAt = -1f;

        /// <summary>A talisman of the player's is stuck on the boss.</summary>
        /// <summary>The player's talisman palm (its ground or air box, HitBoxManager/FooInit or Foo).</summary>
        private static bool IsPlayerPalm(EffectDealer d)
        {
            var p = Player.i;
            return p != null && d != null && (d.name == "Foo" || d.name == "FooInit" || d == p.fooEffectDealer) && d.transform.IsChildOf(p.transform);
        }

        private bool TalismanOnMe => playerFoo != null && playerFoo.bindingFoo != null;

        /// <summary>
        /// The player sets off the talisman on a low boss. A hit on the player cancels it (PlayerHurtState clears
        /// the talismans), except with 無懼玉, which takes hits during the detonation as internal injury
        /// (PlayerHealth.ReceiveDamage). So without 無懼玉 and close enough to land a hit first, the hit; else a
        /// roll timed for its invincibility to be on at the blast. No drink: it takes 0.83 s, longer than the
        /// detonation.
        /// </summary>
        private void AnswerDetonate(float dx)
        {
            float dist = Mathf.Abs(dx);
            var p = Player.i;
            bool endures = p != null && p.mainAbilities.EndureFooExplodeJade.IsActivated;
            float left = detonateFrom + DetonateBlastAt - Time.time;
            // The hit has to land before the blast: the swing from close, the dash attack from further, each
            // only with the time for it (a jump attack or a kick is too slow)
            if (!endures && dist < DashAttackMax && LeadFor(dist) + 0.05f < left)
            {
                Think($"break the detonation at {dist:F0} ({left:F2}s left)");
                Face(dx);
                if (dist < ComboRange + 10f)
                {
                    Combo(1f);
                }
                else
                {
                    DashAttack(dist);
                }
                return;
            }
            ScheduleBlastRoll(dist, endures);
        }

        private void ScheduleBlastRoll(float dist, bool endures)
        {
            blastRollAt = detonateFrom + DetonateBlastAt - BlastRollLead;
            float wait = Mathf.Max(0f, blastRollAt - Time.time);
            Think($"wait {wait:F2}s to roll from the blast{(endures ? " (無懼玉)" : "")} at {dist:F0}");
            ToIdle(wait);
        }

        /// <summary>From Decide: the roll from the blast when it is due; dropped if the player left the detonation.</summary>
        private bool BlastRoll(float dx)
        {
            if (blastRollAt < 0f)
            {
                return false;
            }
            var p = Player.i;
            if (p != null && p.CurrentStateType == PlayerStateType.FooExplode && Time.time < blastRollAt)
            {
                // Not yet: waits for it
                ToIdle(blastRollAt - Time.time);
                return true;
            }
            blastRollAt = -1f;
            if (p == null || p.CurrentStateType != PlayerStateType.FooExplode || !TalismanOnMe)
            {
                return false;
            }
            // Away from the player, or through it with a wall behind; no attack after, so the roll stays a roll
            int back = dx > 0f ? -1 : 1;
            puppet.Facing = WallWithin(back, 110f) ? -back : back;
            Think("roll from the blast");
            StartMove("Dash", 1f, 0.15f, true);
            return true;
        }

        /// <summary>A talisman of the player's still on the boss comes off with it.</summary>
        private void ExpirePlayerFoo()
        {
            if (playerFoo != null && playerFoo.bindingFoo != null)
            {
                playerFoo.bindingFoo.FooExpired();
            }
        }
    }
}
