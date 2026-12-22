using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// The talisman in the charge style (收放自如), by PlayerFooAttackState and PlayerFooExplodeState: a palm dash
    /// (on the ground) or palm (in the air) needs one chi; a palm that lands sticks a talisman on the player, and
    /// holding on charges it one level at each of the charge clip's commit events, up to the chi there is. Letting
    /// go detonates it at that level (an explosion the player cannot parry); letting go before the first level,
    /// or being interrupted, drops the talisman and spends one chi; holding through the whole clip loses all chi.
    /// Chi comes from parries, one each, up to the player's own limit.
    /// </summary>
    internal partial class HubYi
    {
        private enum FooPhase { Dash, Hit, Charge, Release, Recovery }

        // Animation event times of the clips (AnimationDone tags: 0 Done, 1 Break, 4 CanMove, 5 Committed)
        private const float InitDashDone = 0.333f;
        private const float HitBreak = 0.333f;
        private const float HitDone = 0.5f;
        private const float AirPalmBreak = 0.5f;
        private const float AirPalmDone = 0.583f;
        // FooCharging: a level at each Committed event, Done at the end; FooChargeExplodeAll: Break
        private static readonly float[] ChargeCommits = { 0.25f, 0.45f, 0.65f, 0.85f, 1.05f };
        private const float ChargeClipEnd = 1.583f;
        private const float ReleaseBreak = 0.067f;
        private const float RecoveryLength = 0.2f;

        private FooPhase fooPhase;
        private bool fooAir;
        /// <summary>The level the boss means to release at; 0 lets go of the button after the palm.</summary>
        private int fooLevel;
        private int chargeCount;
        private bool fooExploding;
        private float fooPhaseAt;
        private float chi;
        private GameObject talisman;
        private Animator talismanAnim;
        private GameObject[] chiDots;
        private SoundPlayer fooChargeSfx;
        private readonly System.Collections.Generic.List<GameObject> palmDealers = new System.Collections.Generic.List<GameObject>();

        /// <summary>Test runs take screenshots of the talisman sticking and exploding.</summary>
        internal static bool TestShots;

        private float ChiMax => Player.i != null ? Player.i.chiContainer.MaxValueInt : 5f;

        /// <summary>Talisman parts: the palm's dealer on the clip-toggled Foo hit box, the chi dots, the charge sound.</summary>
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
            chiDots = new[] { "D1", "D2", "D3", "D4", "D5" }.Select(n => rig.Find("PlayerSprite/Effect_Foo/FooDots/" + n)?.gameObject).ToArray();
            fooChargeSfx = rig.GetComponentsInChildren<SoundPlayer>(true).FirstOrDefault(sp => sp.SoundName == "Player_SFX_FooCharge");
            Plugin.Log.LogInfo($"[HubYi] talisman: palms={palmDealers.Count} dots={chiDots.Count(d => d != null)} chargeSfx={fooChargeSfx != null}");
        }

        /// <summary>A parry, accurate or late, gives one chi (PlayerParryState).</summary>
        private void GainChi(float amount = 1f)
        {
            chi = Mathf.Min(ChiMax, chi + amount);
        }

        private bool CanFoo => chi >= 1f && talisman == null;

        /// <summary>Starts the palm; level = the charge to release a talisman that sticks at, 0 for none.</summary>
        private void StartFoo(bool air, int level)
        {
            fooAir = air;
            fooLevel = level;
            fooExploding = false;
            fooPhase = FooPhase.Dash;
            queue.Clear();
            ClearAttack();
            SetMode(Mode.Foo);
            fooPhaseAt = 0f;
            // The clips' own movement, as PlayerFooAttackState lets the animation move the player
            puppet.MoveScale = 1f;
            SetAttackDir();
            puppet.Play(air ? "FooAttack" : "FooAttackInitDash");
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} talisman palm {(air ? "air" : "dash")} level={level} chi={chi:F0}");
        }

        private void StepFoo(float dx)
        {
            float t = modeTime - fooPhaseAt;
            switch (fooPhase)
            {
                case FooPhase.Dash:
                    if (fooAir)
                    {
                        if (t >= AirPalmBreak && talisman != null && fooLevel > 0 && chi > 0f)
                        {
                            StartCharge();
                        }
                        else if (t >= AirPalmDone)
                        {
                            EndFoo();
                        }
                    }
                    else if (t >= InitDashDone)
                    {
                        EndFoo();
                    }
                    break;
                case FooPhase.Hit:
                    if (t >= HitBreak && fooLevel > 0 && chi > 0f && talisman != null)
                    {
                        StartCharge();
                    }
                    else if (t >= HitDone)
                    {
                        EndFoo();
                    }
                    break;
                case FooPhase.Charge:
                    while (chargeCount < ChargeCommits.Length && t >= ChargeCommits[chargeCount])
                    {
                        chargeCount++;
                    }
                    if (t >= ChargeClipEnd)
                    {
                        // Held through the whole clip: all the chi is lost
                        chi = 0f;
                        EndFoo();
                    }
                    else if (chargeCount >= Mathf.Min(fooLevel, (int)chi) && chargeCount > 0)
                    {
                        Release();
                    }
                    break;
                case FooPhase.Release:
                    if (t >= ReleaseBreak)
                    {
                        Detonate();
                        fooPhase = FooPhase.Recovery;
                        fooPhaseAt = modeTime;
                        puppet.Play(Airborne ? "FooExplodeRecoveryInAir" : "FooExplodeRecovery");
                    }
                    break;
                case FooPhase.Recovery:
                    if (t >= RecoveryLength)
                    {
                        EndFoo();
                    }
                    break;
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

        /// <summary>PlayerFooExplodeState in the charge style: the charge clip, with the chi shown as dots.</summary>
        private void StartCharge()
        {
            fooPhase = FooPhase.Charge;
            fooPhaseAt = modeTime;
            chargeCount = 0;
            puppet.MoveScale = 1f;
            puppet.Play("FooCharging");
            fooChargeSfx?.Play();
            ShowDots((int)chi);
        }

        /// <summary>The button let go after a level: the release clip, then the detonation at its Break.</summary>
        private void Release()
        {
            fooPhase = FooPhase.Release;
            fooPhaseAt = modeTime;
            puppet.Play("FooChargeExplodeAll");
            ShowDots(Mathf.Min(chargeCount, (int)chi));
        }

        private void ShowDots(int n)
        {
            for (int i = 0; i < chiDots.Length; i++)
            {
                chiDots[i]?.SetActive(i < n);
            }
        }

        /// <summary>
        /// PlayerFooExplodeState.ExplodeCharge: the charged levels, no more than the chi, are spent and set the
        /// level; the explosion hits where the talisman is with the player's own charge style damage for that
        /// level (FooManager.CalFooExplodeDamage), and nothing can parry it.
        /// </summary>
        private void Detonate()
        {
            int level = Mathf.Min(chargeCount, (int)chi);
            if (level <= 0 || talisman == null)
            {
                return;
            }
            fooExploding = true;
            chi -= level;
            var fm = SingletonBehaviour<FooManager>.Instance;
            bool ultimate = Player.i != null && Player.i.mainAbilities.FooExplodeConsecutiveStyleUpgrade.IsActivated;
            float dmg;
            if (fm == null)
            {
                dmg = 60f * level;
            }
            else
            {
                switch (level)
                {
                    case 1: dmg = fm.fooExplodeDamage_MultiVerLv1.ValueWithBaseRatio; break;
                    case 2: dmg = fm.fooExplodeDamage_MultiVerLv2.ValueWithBaseRatio; break;
                    case 3: dmg = fm.fooExplodeDamage_MultiVerLv3.ValueWithBaseRatio; break;
                    case 4: dmg = fm.fooExplodeDamage_MultiVerLv4.ValueWithBaseRatio; break;
                    default: dmg = ultimate ? fm.fooExplodeDamage_MultiVerUltimate.ValueWithBaseRatio : fm.fooExplodeDamage_MultiVerLv5.ValueWithBaseRatio; break;
                }
            }
            // FooDeposit.Explode: the fifth level's look needs the upgrade, else the fourth's
            int look = level == 5 && !ultimate ? 4 : level;
            var pos = talisman.transform.position;
            var prefab = DepositPrefab();
            if (prefab != null && prefab.explodeEffectPlayer != null && prefab.explodeEffectPlayer.EmitPoolObject != null)
            {
                var fx = Instantiate(prefab.explodeEffectPlayer.EmitPoolObject.gameObject, pos, Quaternion.identity);
                fx.SetActive(true);
                fx.GetComponent<Animator>()?.Play("Lv" + look, 0, 0f);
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
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} talisman explodes lv{level} dmg={dmg:F0} chi left={chi:F0}");
            RemoveTalisman(false);
        }

        /// <summary>Leaves the talisman: without a detonation the palm's chi is spent and the talisman drops off.</summary>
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

        /// <summary>PlayerFooAttackState.OnStateExit, also when a hit interrupts.</summary>
        private void LeaveFoo()
        {
            if (!fooExploding)
            {
                chi = Mathf.Max(0f, chi - 1f);
            }
            fooExploding = true;
            RemoveTalisman(true);
            fooChargeSfx?.Stop(0.2f);
            ShowDots(0);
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

        /// <summary>A hit the palm made: DamageReceiver applies a zero damage hit after its parry and facing checks.</summary>
        [HarmonyPatch(typeof(DamageReceiver), nameof(DamageReceiver.ApplyDelayDamage))]
        private static class PalmPatch
        {
            private static void Postfix(DamageDealer damageDealer, bool __result)
            {
                var boss = Current;
                if (boss != null && damageDealer != null && damageDealer.transform.IsChildOf(boss.transform))
                {
                    Plugin.Log.LogInfo($"[HubYi] apply {damageDealer.name} result={__result}");
                }
                if (!__result || boss == null || damageDealer == null || !boss.palmDealers.Contains(damageDealer.gameObject))
                {
                    return;
                }
                var player = Player.i;
                if (player == null || player.health.IsInvincible || player.health.IsDead)
                {
                    return;
                }
                boss.PalmLanded();
            }
        }
    }
}
