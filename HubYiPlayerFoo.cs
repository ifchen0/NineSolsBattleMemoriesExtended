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
                TakeHit(new EffectHitData(Player.i.fooEffectDealer, er), false);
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

        /// <summary>A talisman of the player's is stuck on the boss.</summary>
        private bool TalismanOnMe => playerFoo != null && playerFoo.bindingFoo != null;

        /// <summary>
        /// The player sets off the talisman on a low boss. A hit on the player cancels it (PlayerHurtState clears
        /// the talismans), except with 無懼玉, which takes hits during the detonation as internal injury
        /// (PlayerHealth.ReceiveDamage). So: close by, the hit (now and then a drink instead); further, a drink
        /// while it can, else in for the hit. Against 無懼玉: a drink, else a roll whose invincibility can take
        /// the blast.
        /// </summary>
        private void AnswerDetonate(float dx)
        {
            float dist = Mathf.Abs(dx);
            var p = Player.i;
            bool endures = p != null && p.mainAbilities.EndureFooExplodeJade.IsActivated;
            bool close = dist < DashAttackMax;
            if (CanHeal && (endures || !close || YiRandom.Value < 0.3f))
            {
                Think($"drink before the talisman goes off ({dist:F0} away)");
                StartHeal();
                return;
            }
            if (endures)
            {
                Think($"roll at the talisman detonation (無懼玉) from {dist:F0}");
                RollThrough(dx);
                return;
            }
            if (!Pursue(dx, "the talisman detonation"))
            {
                Think($"in at the talisman detonation from {dist:F0}");
                Face(dx);
                StartApproach(DashAttackReach, Then.DashAttack);
            }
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
