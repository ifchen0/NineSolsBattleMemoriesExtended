using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// The talisman in the auto style (行雲流水), by PlayerFooAttackState and FooManager.AutoExplode: a palm dash
    /// (on the ground) or palm (in the air) costs two chi, or one with the style's upgrade, and 1.75 s after the
    /// palm starts the talisman, if one stuck on the player, explodes by itself with the style's damage (an
    /// explosion the player cannot parry). Nothing is held, and the timer runs on when the boss is hit.
    /// Chi comes from parries, one each, up to the player's own limit.
    /// </summary>
    internal partial class HubYi
    {
        private enum FooPhase { Dash, Hit }

        // Animation event times of the clips (AnimationDone tags: 0 Done, 1 Break, 4 CanMove, 5 Committed);
        // in the auto style the palm ends at its Break
        private const float InitDashDone = 0.333f;
        private const float HitBreak = 0.333f;
        private const float AirPalmBreak = 0.5f;
        // PlayerFooAttackState: Tween.Delay(1.75f) to FooManager.AutoExplode
        private const float AutoExplodeDelay = 1.75f;

        private FooPhase fooPhase;
        private bool fooAir;
        private float fooPhaseAt;
        private float chi;
        /// <summary>Time.time of the coming explosion, or -1.</summary>
        private float explodeAt = -1f;
        private GameObject talisman;
        private Animator talismanAnim;
        /// <summary>The talisman in the hand during the palm (PlayerSprite/Effect_Foo/FOO).</summary>
        private GameObject fooHand;
        private readonly System.Collections.Generic.List<GameObject> palmDealers = new System.Collections.Generic.List<GameObject>();

        /// <summary>Test runs take screenshots of the talisman sticking and exploding.</summary>
        internal static bool TestShots;

        private float ChiMax => Player.i != null ? Player.i.chiContainer.MaxValueInt : 5f;

        /// <summary>The palm's cost: two chi, one with the auto style's upgrade.</summary>
        private float FooCost => Player.i != null && Player.i.mainAbilities.FooExplodeAutoStyleUpgrade.IsActivated ? 1f : 2f;

        /// <summary>A talisman is out and has not exploded yet.</summary>
        internal bool FooPending => explodeAt >= 0f;

        /// <summary>Talisman parts: the palm's dealer on the clip-toggled Foo hit boxes and the hand talisman.</summary>
        private void BuildFoo(Transform rig)
        {
            // The dash on the ground switches on FooInit, the palm in the air Foo
            foreach (var path in new[] { "HitBoxManager/FooInit", "HitBoxManager/Foo" })
            {
                var d = AddDealer(rig, path, 0f);
                if (d != null)
                {
                    d.name = "YiPalm";
                    palmDealers.Add(d);
                }
            }
            fooHand = rig.Find("PlayerSprite/Effect_Foo/FOO")?.gameObject;
            Plugin.Log.LogInfo($"[HubYi] talisman: palms={palmDealers.Count} hand={fooHand != null} cost={FooCost} damage={AutoDamage:F0}");
        }

        /// <summary>A parry, accurate or late, gives one chi (PlayerParryState).</summary>
        private void GainChi(float amount = 1f)
        {
            chi = Mathf.Min(ChiMax, chi + amount);
        }

        private bool CanFoo => chi >= FooCost && talisman == null && !FooPending;

        private static float AutoDamage
        {
            get
            {
                var fm = SingletonBehaviour<FooManager>.Instance;
                return fm != null && fm.fooExplodeDamage_AutoVer != null ? fm.fooExplodeDamage_AutoVer.Value : 60f;
            }
        }

        /// <summary>Starts the palm: the chi is paid now and the explosion is timed from here.</summary>
        private void StartFoo(bool air)
        {
            fooAir = air;
            fooPhase = FooPhase.Dash;
            chi -= FooCost;
            explodeAt = Time.time + AutoExplodeDelay;
            queue.Clear();
            ClearAttack();
            SetMode(Mode.Foo);
            fooPhaseAt = 0f;
            // The clips' own movement, as PlayerFooAttackState lets the animation move the player
            puppet.MoveScale = 1f;
            SetAttackDir();
            puppet.Play(air ? "FooAttack" : "FooAttackInitDash");
            ShowHand(true);
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} talisman palm {(air ? "air" : "dash")} chi left={chi:F0}");
        }

        private void StepFoo(float dx)
        {
            float t = modeTime - fooPhaseAt;
            if (t >= (fooPhase == FooPhase.Hit ? HitBreak : fooAir ? AirPalmBreak : InitDashDone))
            {
                EndFoo();
            }
        }

        /// <summary>The explosion timer, whatever the boss is doing (the game's tween runs on its own).</summary>
        private void TickFoo()
        {
            if (FooPending && Time.time >= explodeAt)
            {
                explodeAt = -1f;
                Detonate();
            }
        }

        /// <summary>
        /// The hand talisman: the player shows it from the palm to the next idle. On the boss's copy the clips
        /// leave it off (what switches it on for the player is not in the clips), so the palm shows it here.
        /// </summary>
        private void ShowHand(bool on)
        {
            if (fooHand == null)
            {
                return;
            }
            fooHand.SetActive(on);
            if (on)
            {
                foreach (var ps in fooHand.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ps.Play(false);
                }
            }
        }

        /// <summary>The palm met the player and the hit was not parried or dodged: the talisman sticks.</summary>
        private void PalmLanded()
        {
            if (mode != Mode.Foo || fooPhase != FooPhase.Dash || talisman != null)
            {
                return;
            }
            StickTalisman();
            if (!fooAir)
            {
                // PlayerFooAttackState.InitDashHitEnemy: the dash stops into the hit clip
                fooPhase = FooPhase.Hit;
                fooPhaseAt = modeTime;
                puppet.Play("FooAttackHit");
            }
        }

        /// <summary>
        /// FooManager.AutoExplode: the stuck talisman explodes with the auto style's damage and the first level's
        /// look; nothing can parry it. Without a stuck talisman nothing happens.
        /// </summary>
        private void Detonate()
        {
            if (talisman == null)
            {
                return;
            }
            float dmg = AutoDamage;
            var pos = talisman.transform.position;
            var prefab = DepositPrefab();
            if (prefab != null && prefab.explodeEffectPlayer != null && prefab.explodeEffectPlayer.EmitPoolObject != null)
            {
                var fx = Instantiate(prefab.explodeEffectPlayer.EmitPoolObject.gameObject, pos, Quaternion.identity);
                // Its sounds play through the boss's emitter
                puppet.HookSound(fx);
                fx.SetActive(true);
                fx.GetComponent<Animator>()?.Play("Lv1", 0, 0f);
                Destroy(fx, 4f);
            }
            var go = new GameObject("YiFooExplode");
            go.SetActive(false);
            go.layer = LayerMask.NameToLayer("EffectDealer");
            go.transform.SetParent(transform, true);
            go.transform.position = pos;
            var box = go.AddComponent<BoxCollider2D>();
            box.size = new Vector2(60f, 60f);
            box.isTrigger = true;
            MakeDealer(go, box, dmg, false);
            go.SetActive(true);
            Destroy(go, 0.15f);
            if (TestShots)
            {
                StartCoroutine(ShotLater("hubyi_foo_explode", 0.1f));
            }
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} talisman explodes dmg={dmg:F0}");
            RemoveTalisman(false);
        }

        private void EndFoo()
        {
            LeaveFoo();
            if (fooAir && Airborne)
            {
                ResumeFall();
            }
            else
            {
                ToIdle(0.3f, fooPhase == FooPhase.Dash ? "RunBreak" : "Idle");
            }
        }

        /// <summary>PlayerFooAttackState.OnStateExit in the auto style, also when a hit interrupts: the talisman stays.</summary>
        private void LeaveFoo()
        {
            ShowHand(false);
        }

        /// <summary>Back to falling after an air palm, as the jump goes on from there.</summary>
        private void ResumeFall()
        {
            SetMode(Mode.Air);
            vel = Vector2.zero;
            jumpPhase = JumpPhase.Falling;
            acted = true;
            airAction = null;
            segment = null;
            moveHash = 0;
            puppet.MoveScale = 0f;
            puppet.Play("Fall");
        }

        private static FooDeposit depositPrefab;

        private static FooDeposit DepositPrefab()
        {
            if (depositPrefab == null)
            {
                depositPrefab = Resources.FindObjectsOfTypeAll<FooDeposit>().FirstOrDefault(d => !d.gameObject.scene.IsValid());
            }
            return depositPrefab;
        }

        /// <summary>A copy of the game's talisman, without its scripts, stuck on the player's body.</summary>
        private void StickTalisman()
        {
            var prefab = DepositPrefab();
            var player = Player.i;
            if (prefab == null || player == null)
            {
                Plugin.Log.LogWarning("[HubYi] no talisman prefab");
                return;
            }
            var anchor = player.CenterAnchor != null ? player.CenterAnchor : player.transform;
            talisman = Instantiate(prefab.gameObject);
            talisman.SetActive(false);
            foreach (var mb in talisman.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m is FooDeposit || m is PoolObject))
            {
                DestroyImmediate(mb);
            }
            talisman.name = "YiTalisman";
            talisman.transform.SetParent(anchor, false);
            talisman.transform.localPosition = Vector3.zero;
            talisman.SetActive(true);
            talismanAnim = talisman.GetComponentInChildren<Animator>(true);
            if (talismanAnim != null)
            {
                talismanAnim.gameObject.SetActive(true);
                talismanAnim.Play("FoocharmSprite_stick", 0, 0f);
            }
            // The game's sound for a talisman stuck on the player, from the boss who does it in the story
            PlaySfx("EnemySFX_YiGong_FooAttached");
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} talisman sticks on the player");
            if (TestShots)
            {
                StartCoroutine(ShotLater("hubyi_foo_stick", 0.15f));
            }
        }

        private void RemoveTalisman(bool expire)
        {
            if (talisman == null)
            {
                return;
            }
            if (expire && talismanAnim != null && talismanAnim.isActiveAndEnabled)
            {
                talismanAnim.Play("FoocharmSprite_remove", 0, 0f);
                Destroy(talisman, 0.3f);
            }
            else
            {
                Destroy(talisman);
            }
            talisman = null;
            talismanAnim = null;
        }

        /// <summary>A hit the palm or the kick made: DamageReceiver applies it after its parry and facing checks.</summary>
        [HarmonyPatch(typeof(DamageReceiver), nameof(DamageReceiver.ApplyDelayDamage))]
        private static class PalmPatch
        {
            private static void Postfix(DamageDealer damageDealer, bool __result)
            {
                var boss = Current;
                if (!__result || boss == null || damageDealer == null)
                {
                    return;
                }
                // The kick bounces off whatever it met (the damage it did has made the player invincible by now)
                if (damageDealer.gameObject == boss.kickDealer)
                {
                    boss.KickLanded();
                    return;
                }
                var player = Player.i;
                if (!boss.palmDealers.Contains(damageDealer.gameObject) || player == null || player.health.IsInvincible || player.health.IsDead)
                {
                    return;
                }
                boss.PalmLanded();
            }
        }
    }
}
