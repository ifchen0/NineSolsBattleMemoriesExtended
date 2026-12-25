using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Yi's own jades, the ones that show on screen, built after the player's: the game's jade flags are shared
    /// with the player, so each effect is done here for Yi alone.
    /// 爆劍 (charged attack spends a chi for the big sword), 劍氣 (third swing spends two chi for the sword wave),
    /// 無懼 (the talisman is not interrupted; on the player it shows nothing more), 神手 (counters chain),
    /// 替死 (one death turned into a revive), 定身 (the talisman freezes the player a moment) and 化傷 (part of
    /// each hit is internal injury, which recovers over time as the player's does).
    /// Damage of the jade versions is the same as the plain ones: only the look and reach change.
    /// </summary>
    internal partial class HubYi
    {
        // Damage of the charged attack and the third swing, jade or not
        private const float ChargedDamage = 80f;
        private const float ThirdDamage = 55f;
        // 化傷玉: the share of a hit taken as internal injury (Hurt Internal Dmg Ratio with the jade)
        private const float HurtInternalRatio = 0.4f;
        // 爆劍玉 / 劍氣玉: chi spent, and how often the AI spends it when it can
        private const int BigSwordChi = 1;
        private const int SwordWaveChi = 2;
        private const float BigSwordRate = 1f;
        private const float SwordWaveRate = 1f;
        // 爆劍玉: how far a ground charged attack reaches from where it is decided, its own lunge included
        // (measured, test phase jades Reach*): plain 166, big sword 184. No margin for the player's body: the
        // charges test hit from 166 and 184 and missed from 176 and 194
        private const float PlainChargeReach = 166f;
        private const float BigChargeReach = 184f;
        private const float ChargeReachMargin = 0f;
        // 劍氣玉: the player has got away after the second swing: how often the boss stays and sends the wave
        // after them instead of closing in, and up to how far (the blade flies about 0.25 s, some 230 from the
        // boss: a test at 249 fell short)
        private const float WaveFleeRate = 0.6f;
        private const float WaveFleeMax = 200f;
        // 神手玉: how often the boss counters again while the player keeps attacking, and from when in the deflect
        private const float MultiCounterRate = 0.7f;
        private const float MultiCounterFrom = 0.1f;

        // The counter just made: when, and the player's clip then (a combo's next swing is a new clip)
        private float counteredAt = -99f;
        private int counteredAnim;
        // 替死玉: the health it comes back to, the invincibility (Player.DeadCheck) and the health orbs
        private const float ReviveTo = 0.25f;
        private const float ReviveInvincible = 0.5f;
        private const int ReviveOrbs = 4;
        // 定身玉: how long the talisman holds the player (monsters: boss 0.25, mini boss 0.5, others 1)
        private const float FreezeTime = 0.5f;
        // 劍氣玉: the flying chi blade's own damage, on top of the swing's
        private const float BladeDamage = 40f;

        private GameObject bigSwordDealer;
        private GameObject plainChargeDealer;
        private GameObject swordWaveDealer;
        /// <summary>The charged attack under way spends its chi on the big sword.</summary>
        private bool bigSword;
        private bool reviveUsed;
        private float reviveUntil = -1f;
        private bool multiCounter;
        private float internalSince;
        private bool frozePlayer;
        private SpriteRenderer bodySprite;

        /// <summary>The jade parts on the rig: the jade branch of the charged attack's hit boxes, the third swing's
        /// wave. Nodes of jades Yi does not have are switched off.</summary>
        private void BuildJades(Transform rig)
        {
            plainChargeDealer = rig.Find("HitBoxManager/ChargedAttackFront/Posture Decrease/YiDamage")?.gameObject;
            bigSwordDealer = AddDealer(rig, "HitBoxManager/ChargedAttackFront/[Dealer]蓄力斬 符爆", ChargedDamage);
            strongParriable = MakeStrongParriable();
            SetBigSword(false);
            swordWaveDealer = AddDealer(rig, "HitBoxManager/Third Attack withFooCharge", ThirdDamage);
            // The copy keeps the jade nodes as the player's jades left them when it was made
            // 無懼玉 shows nothing on the player: its shield node draws none of its sprites (checked on the real
            // player, test phase playershield)
            SetNode(rig, "Foo Endure Jade", false);
            SetNode(rig, "背水效果/node(可關掉)", false);
            SetNode(rig, "Lucky Jade AbilityChecker/ItemPickerCircle", false);
            bodySprite = rig.Find("PlayerSprite")?.GetComponent<SpriteRenderer>();
            Plugin.Log.LogInfo($"[HubYi] jades: bigSword={bigSwordDealer != null}/{plainChargeDealer != null} wave={swordWaveDealer != null}");
        }

        private static void SetNode(Transform rig, string path, bool on)
        {
            var t = rig.Find(path);
            if (t != null)
            {
                t.gameObject.SetActive(on);
            }
        }

        // ---- Chi moves first ----

        /// <summary>With chi, the share of decisions that go to a move spending it (the big sword, the wave combo, the palm).</summary>
        private const float ChiMoveRate = 0.5f;

        /// <summary>
        /// With chi, a move that spends it, picked among those this gap allows: the palm (30-110), the big sword
        /// charge (within its reach) on the ground or from the air, the full combo with the sword wave (close, two
        /// chi). False when none fits.
        /// </summary>
        private bool ChiMove(float dx)
        {
            float dist = Mathf.Abs(dx);
            var picks = new System.Collections.Generic.List<string>();
            if (CanFoo && dist > 30f && dist < PalmFrom)
            {
                picks.Add("palm");
            }
            if (chi >= BigSwordChi && dist > 60f && ChargeFits(dist))
            {
                picks.Add("bigsword");
            }
            if (chi >= SwordWaveChi && dist < ComboRange + 20f)
            {
                picks.Add("wave");
            }
            // The charged slash from the air (the air palm comes from the air slashes themselves: AirChiAct)
            if (chi >= BigSwordChi && dist > 60f && ChargeFits(dist))
            {
                picks.Add("aircharge");
            }
            if (picks.Count == 0)
            {
                bigSwordForReach = false;
                return false;
            }
            string pick = picks[YiRandom.Range(0, picks.Count)];
            if (pick != "bigsword" && pick != "aircharge")
            {
                bigSwordForReach = false;
            }
            Think($"chi move at {dist:F0} (chi {chi:F0}): {pick}");
            Face(dx);
            switch (pick)
            {
                case "palm":
                    StartFoo(false, PickFooLevel());
                    break;
                case "bigsword":
                    StartCharge(false);
                    break;
                case "aircharge":
                    StartCharge(true);
                    break;
                default:
                    Combo(1f);
                    break;
            }
            return true;
        }

        /// <summary>An air slash about to go, with chi: now and then the air palm or the air charged big sword instead.</summary>
        private AirAct AirChiAct()
        {
            if (plan == null || plan.Name.StartsWith("JumpMeet") || chi < 1f || YiRandom.Value >= ChiMoveRate)
            {
                return AirAct.Attack;
            }
            return CanFoo && YiRandom.Value < 0.5f ? AirAct.Foo : AirAct.Charge;
        }

        // ---- 爆劍玉 ----

        /// <summary>A charged attack starts: with chi, now and then, it is the big sword.</summary>
        private void PickBigSword()
        {
            bool must = bigSwordForReach;
            bigSwordForReach = false;
            // With health to trade, the last chi is kept for the palm taken through a move on 無懼玉 (Tanks)
            // unless the reach needs the big sword: high health plays the talisman, low health the big sword
            float spare = Trades && !must && !forceJades ? 1f : 0f;
            bigSword = chi >= BigSwordChi + spare && (must || forceJades || YiRandom.Value < BigSwordRate);
            if (bigSword)
            {
                chi -= BigSwordChi;
                Think($"big sword (chi {chi:F0} left)");
            }
            SetBigSword(bigSword);
        }

        /// <summary>The ground charged attack decided now must be the big sword to reach.</summary>
        private bool bigSwordForReach;

        /// <summary>
        /// A ground charged attack from this far gets to the player: within the plain one's reach always, within
        /// the big sword's only with the chi for it, which it then spends on it.
        /// </summary>
        private bool ChargeFits(float dist)
        {
            bigSwordForReach = false;
            if (dist <= PlainChargeReach + ChargeReachMargin)
            {
                return true;
            }
            if (dist <= BigChargeReach + ChargeReachMargin && chi >= BigSwordChi)
            {
                bigSwordForReach = true;
                Think($"charge from {dist:F0}: the big sword reaches");
                return true;
            }
            return false;
        }

        /// <summary>
        /// 爆劍 as a strong attack (強擊) when it is not parried: the player is knocked away and down, as the
        /// game's Player.OnTakeDamage does for HurtType.HurtLarge (back 320, up 100, HurtLargeBackflip, then
        /// PlayerLieDownState). A parry is as before: PlayerParryState reads only the knock back value and the
        /// lift, never hurtLiftType. Yi's dealers take the parriable from Yi (DamageDealer.bindParriable goes
        /// through the owner), so Yi hands this one out while the big sword swing is under way (StrongHitNow).
        /// </summary>
        private ParriableAttackEffect strongParriable;

        private ParriableAttackEffect MakeStrongParriable()
        {
            var go = new GameObject("YiParriableStrong");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var pa = go.AddComponent<ParriableAttackEffect>();
            InitEvents(pa);
            AccessTools.Field(typeof(ParriableAttackEffect), "_parriableOwner").SetValue(pa, this);
            var param = parriable.param;
            param.hurtLiftType = HurtType.HurtLarge;
            pa.param = param;
            go.SetActive(true);
            parts.Add(go);
            return pa;
        }

        /// <summary>
        /// The player knocked down (HurtType.HurtLarge: flying back, then lying until it gets up or rolls out):
        /// Yi does not hit a player on the ground, he waits for the get up (a held charge may be started).
        /// </summary>
        private static bool PlayerDown(Player p)
        {
            return p != null && (p.CurrentStateType == PlayerStateType.LieDown || (p.CurrentStateType == PlayerStateType.Hurt && p.IsHurtLieDown));
        }

        /// <summary>From Decide and NextAttack: with the player down, nothing is started at it.</summary>
        private bool WaitsForGetUp(float dx)
        {
            if (!PlayerDown(Player.i))
            {
                return false;
            }
            queue.Clear();
            if (Ease <= 0f && !Holding && mode != Mode.ChargeUp && (testPick == "hold" || YiRandom.Value < HoldStartRate))
            {
                Think($"player down at {Mathf.Abs(dx):F0}: holds a charge for the get up");
                StartCharge(false);
                return true;
            }
            ToIdle(0.1f);
            return true;
        }

        /// <summary>
        /// A hit of the player's big sword (爆劍玉): the charged attack's jade dealer, named as on Yi's own copy of
        /// the rig; the plain charged attack is the "Posture Decrease" one.
        /// </summary>
        private static bool IsPlayerBigSword(EffectDealer d)
        {
            return d != null && d.name == "[Dealer]蓄力斬 符爆" && d.GetComponentInParent<Player>() != null;
        }

        /// <summary>The big sword's swing is under way: the ground charged attack or the air one, with the chi spent on it.</summary>
        private bool StrongHitNow => bigSword && strongParriable != null
            && ((mode == Mode.Attack && playing == "AttackCharged") || (mode == Mode.Air && segment != null && segmentName == "AirCharge"));

        private void SetBigSword(bool on)
        {
            bigSwordDealer?.SetActive(on);
            plainChargeDealer?.SetActive(!on);
        }

        // ---- 劍氣玉 ----

        /// <summary>The third swing of a combo: with two chi, now and then, the charged swing with the wave.</summary>
        private string ThirdSwing(string swing)
        {
            bool flee = waveAtFleeing;
            waveAtFleeing = false;
            if (swing != "Attack3" || chi < SwordWaveChi || (!flee && !forceJades && YiRandom.Value >= SwordWaveRate))
            {
                return swing;
            }
            chi -= SwordWaveChi;
            Think($"sword wave (chi {chi:F0} left)");
            return "Attack3Charged";
        }

        // ---- Hit explosions of 爆劍玉 and 劍氣玉 ----

        private static GameObject chargedExplodeFx;

        /// <summary>
        /// The hit effect a sword dealer of the player's leaves on a monster: its FXDealerMaterialTag's entry for
        /// flesh, else the tag's default. Yi's own dealers carry no tag, so his jade hits play it from here.
        /// </summary>
        private static GameObject HitFxOf(FXDealerMaterialTag tag)
        {
            if (tag == null)
            {
                return null;
            }
            var e = tag.entries?.FirstOrDefault(x => x != null && x.tag != null && x.tag.name.Contains("Flesh") && x.resultObj != null);
            var po = e != null ? e.resultObj : tag.defaultFx;
            return po != null ? po.gameObject : null;
        }

        /// <summary>The explosion of the player's jade charged slash and charged third swing (FooExplode 劍氣).</summary>
        private static GameObject ChargedExplodeFx()
        {
            if (chargedExplodeFx == null && Player.i != null)
            {
                var d = Player.i.GetComponentsInChildren<EffectDealer>(true).FirstOrDefault(x => x.name == "[Dealer]蓄力斬 符爆");
                chargedExplodeFx = HitFxOf(d != null ? d.FxMaterialTag : null);
            }
            return chargedExplodeFx;
        }

        /// <summary>A hit of Yi's landed on the player: the jade swings and the chi blade explode on them.</summary>
        internal void OnPlayerHit(DamageDealer dealer)
        {
            var go = dealer.gameObject;
            if (go == bigSwordDealer || go == swordWaveDealer)
            {
                PlayHitFx(ChargedExplodeFx(), dealer.GetComponent<Collider2D>(), go == bigSwordDealer ? "big sword" : "wave swing");
            }
            dealer.GetComponentInParent<YiBlade>()?.Spend("hit");
            HitRecover(dealer);
            if (mode == Mode.Attack || mode == Mode.Move)
            {
                landedAt = Time.time;
            }
        }

        /// <summary>Plays a hit effect where a hit box meets the player's body, facing the way Yi does.</summary>
        internal void PlayHitFx(GameObject fx, Collider2D from, string what)
        {
            if (fx == null)
            {
                Plugin.Log.LogWarning($"[HubYi] no hit effect for {what}");
                return;
            }
            var player = Player.i;
            var bodyCol = player.GetComponentsInChildren<EffectReceiver>(true).FirstOrDefault(r => r.name == "DamageReceiver")?.GetComponent<Collider2D>();
            Vector3 p = player.transform.position;
            if (bodyCol != null)
            {
                var body = bodyCol.bounds;
                p = from != null ? body.ClosestPoint(from.bounds.ClosestPoint(body.center)) : body.center;
            }
            p.z = player.transform.position.z;
            var go = SingletonBehaviour<PoolManager>.Instance.BorrowOrInstantiate(fx, p, Quaternion.identity);
            if (go == null)
            {
                return;
            }
            var sc = go.transform.localScale;
            go.transform.localScale = new Vector3(Mathf.Abs(sc.x) * puppet.Facing, sc.y, sc.z);
            // The player's explosion is an attack on monsters: Yi's copy only shows
            int muted = YiBlade.Borrow(go, null).Muted;
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} hit effect {fx.name} for {what} at {p} (dealers muted {muted})");
            TestShotOnce("hubyi_jade_fx_" + what.Replace(' ', '_') + (what == "chi blade" && farBlade ? "_far" : ""), 0.08f);
            if (what == "chi blade" && farBlade)
            {
                TestShotOnce("hubyi_jade_fx_chi_blade_far_after", 0.35f);
            }
        }

        private static readonly HashSet<string> testShotsTaken = new HashSet<string>();
        /// <summary>Test runs: the blade under way was shot from afar, its hit gets a screenshot of its own.</summary>
        internal static bool farBlade;

        /// <summary>Test runs: one screenshot of a jade look, the first time it shows.</summary>
        private void TestShotOnce(string name, float delay)
        {
            if (TestShots && testShotsTaken.Add(name))
            {
                StartCoroutine(ShotLater(name, delay));
            }
        }

        // ---- 劍氣玉: the flying chi blade ----

        /// <summary>
        /// The chi blade the player's third swing wave shoots (Yee 氣刃 chi blade) only hits monsters. Shot by
        /// Yi's wave, its own dealers are switched off and a dealer of Yi's on its ray cast box hits the player
        /// once, exploding on them; the blade flies on through and fades as the player's does on a monster.
        /// </summary>
        internal void TakeBlade(GameObject blade)
        {
            var det = blade.transform.Find("Projectile FSM/FSM Animator/LogicRoot/HitFXProvider/rayCastDetector");
            var src = det != null ? det.GetComponent<BoxCollider2D>() : null;
            if (src == null || blade.GetComponent<YiBlade>() != null)
            {
                Plugin.Log.LogWarning($"[HubYi] chi blade not taken: {blade.name} box={src != null}");
                return;
            }
            var postureDealer = det.Find("Posture Dealer");
            var fx = HitFxOf(postureDealer != null ? postureDealer.GetComponent<EffectDealer>()?.FxMaterialTag : null);
            var b = YiBlade.Borrow(blade, this);
            var go = new GameObject("YiBladeDamage");
            go.SetActive(false);
            go.layer = LayerMask.NameToLayer("EffectDealer");
            go.transform.SetParent(det, false);
            var col = CopyShape(src, go);
            var pa = go.AddComponent<ParriableAttackEffect>();
            InitEvents(pa);
            AccessTools.Field(typeof(ParriableAttackEffect), "_parriableOwner").SetValue(pa, b);
            MakeDealer(go, col, BladeDamage, pa, b);
            go.SetActive(true);
            b.Arm(go, fx, pa);
            float far = Mathf.Abs(blade.transform.position.x - Player.i.transform.position.x);
            TestShotOnce(far > 80f ? "hubyi_jade_blade_fly_far" : "hubyi_jade_blade_fly", 0.12f);
            farBlade = far > 80f;
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} chi blade taken at {blade.transform.position} (muted {b.Muted}, fx={(fx != null ? fx.name : "-")})");
        }

        /// <summary>The third swing waiting sends the wave from here.</summary>
        private bool waveAtFleeing;

        /// <summary>
        /// The player has got out of reach after the second swing: now and then, with the chi for it, the
        /// third swing is the wave from where the boss stands, as a player would send it after a fleeing
        /// enemy, instead of closing in first. The chi blade is weak; it only adds a little damage.
        /// </summary>
        private bool WaveAtFleeing(float gap)
        {
            if (queue.Count == 0 || queue.Peek() != "Attack3" || playing != "Attack2" || closeIns > 0
                || chi < SwordWaveChi || gap > WaveFleeMax || Airborne)
            {
                return false;
            }
            if (!forceJades && YiRandom.Value >= WaveFleeRate)
            {
                return false;
            }
            waveAtFleeing = true;
            Think($"wave after the player at {gap:F0}");
            return true;
        }

        // ---- 無懼玉 ----

        /// <summary>Yi has 無懼玉.</summary>
        private const bool EndureJade = true;

        /// <summary>The talisman's charge and release (PlayerFooExplodeState): a hit is taken as internal injury only.</summary>
        private bool EnduresAll => mode == Mode.Foo && (fooPhase == FooPhase.Charge || fooPhase == FooPhase.Release || fooPhase == FooPhase.Recovery);

        /// <summary>The palm (PlayerFooAttackState): a hit is taken, but does not knock the boss out of it.</summary>
        private bool EnduresKnock => mode == Mode.Foo;

        // ---- 化傷玉 and internal injury ----

        /// <summary>Takes internal injury, never below one health, as PlayerHealth.ReceiveRecoverableDamage.</summary>
        private void TakeInternal(float amount)
        {
            float lost = Mathf.Min(amount, Mathf.Max(0f, hp - 1f));
            hp -= lost;
            internalInjury += lost;
            internalSince = Time.time;
            if (lost > 0f)
            {
                InternalHurtLook();
            }
        }

        private float flashUntil = -1f;
        private Color flashColor;

        /// <summary>
        /// PlayerHealth.ReceiveRecoverableDamage: the body blinks the internal hurt colour (SpriteFlasher on the
        /// _2dxFX_ColorRGB values of the body's material, which Yi's copy has without the script) and the
        /// animator's second layer plays InternalHurt.
        /// </summary>
        private void InternalHurtLook()
        {
            var stat = SingletonBehaviour<GameCore>.Instance.gameStat;
            flashColor = stat.InternalHurt_Hit;
            flashUntil = Time.time + stat.ColorDuration;
            SetBodyColor(flashColor);
            PlayLayer1("InternalHurt", true);
            TestShotOnce("hubyi_jade_internal_flash", 0.02f);
        }

        /// <summary>The blink fades back to no tint after its hold, as SpriteFlasher's tween does.</summary>
        private void UpdateFlash()
        {
            if (flashUntil < 0f)
            {
                return;
            }
            var stat = SingletonBehaviour<GameCore>.Instance.gameStat;
            float t = (Time.time - flashUntil) / Mathf.Max(0.01f, stat.ColorTweenBackTime);
            if (t < 0f)
            {
                return;
            }
            var c = Color.Lerp(flashColor, new Color(0f, 0f, 0f, 1f), t);
            SetBodyColor(c);
            if (t >= 1f)
            {
                flashUntil = -1f;
            }
        }

        private void SetBodyColor(Color c)
        {
            SetTint(bodySprite != null ? bodySprite.sharedMaterial : null, c);
        }

        /// <summary>The body's _2dxFX_ColorRGB tint; (0, 0, 0, 1) is none, where a blink fades back to.</summary>
        private static void SetTint(Material m, Color c)
        {
            if (m == null || !m.HasProperty("_ColorR"))
            {
                return;
            }
            m.SetFloat("_ColorR", c.r);
            m.SetFloat("_ColorG", c.g);
            m.SetFloat("_ColorB", c.b);
            m.SetFloat("_Alpha", 1f - c.a);
        }

        private static readonly Dictionary<string, bool> layer1States = new Dictionary<string, bool>();

        /// <summary>Plays a state of the animator's second layer, if the copied controller has it.</summary>
        private void PlayLayer1(string state, bool restart)
        {
            var an = puppet.Animator;
            if (an == null || an.layerCount < 2)
            {
                return;
            }
            if (!layer1States.TryGetValue(state, out bool has))
            {
                has = an.HasState(1, Animator.StringToHash(state));
                layer1States[state] = has;
                Plugin.Log.LogInfo($"[HubYi] layer 1 state {state}: {has}");
            }
            if (!has)
            {
                return;
            }
            if (restart)
            {
                an.Play(state, 1, 0f);
            }
            else
            {
                an.Play(state, 1);
            }
        }

        /// <summary>
        /// Internal injury heals back by itself after a while without a new injury (InternalDamageUpdater), at
        /// the player's base rate scaled to the boss's health.
        /// </summary>
        private void RecoverInternal(float dt)
        {
            if (internalInjury <= 0f || mode == Mode.Dead || Time.time - internalSince < InternalStartAfter)
            {
                return;
            }
            float n = Mathf.Min(internalInjury, InternalPerSecond * dt);
            internalInjury -= n;
            hp = Mathf.Min(MaxHp, hp + n);
            // PlayerHealth.RecoverInternalInjury
            PlayLayer1("Internal Injury Healing", false);
        }

        private static float internalPerSecond = -1f;
        private static float internalStartAfter = -1f;

        private float InternalPerSecond
        {
            get
            {
                ReadInternalRates();
                return internalPerSecond;
            }
        }

        private float InternalStartAfter
        {
            get
            {
                ReadInternalRates();
                return internalStartAfter;
            }
        }

        /// <summary>The player's internal injury rates without its jades (恢復玉 changes them), per boss health.</summary>
        private static void ReadInternalRates()
        {
            if (internalPerSecond >= 0f)
            {
                return;
            }
            internalPerSecond = 30f * ScaleHp / 240f;
            internalStartAfter = 3f;
            var player = Player.i;
            var up = player != null ? Traverse.Create(player.health).Field("_internalDamageUpdater").GetValue<InternalDamageUpdater>() : null;
            if (up != null)
            {
                if (up.RecoverPerSecondStat != null)
                {
                    internalPerSecond = up.RecoverPerSecondStat.Stat.BaseValue / player.health.maxHealth.Value * ScaleHp;
                }
                if (up.StartRecoverAfterStat != null)
                {
                    internalStartAfter = up.StartRecoverAfterStat.Stat.BaseValue;
                }
            }
            Plugin.Log.LogInfo($"[HubYi] internal injury heals {internalPerSecond:F1}/s after {internalStartAfter:F1}s");
        }

        // ---- 快攻玉 and hit recovery (NormalAttackHitRecoverInternalInjury) ----

        /// <summary>
        /// 快攻玉 (PlayerAttackState: melee cooldown 0.3332 -> 0.2499 s, each swing 5 recoverable damage). Measured
        /// on the player (test "chains", 0AAA / Q0AAA): next swing at 0.34-0.35 s without, 0.25 s with; the
        /// third swing frees at 0.67 s either way. Yi chained only at each clip's end before (Attack1 0.6 s).
        /// </summary>
        private const float QuickSwingGap = 0.25f;
        private const float QuickSwingCost = 5f;

        /// <summary>The player's hit recovery per swing hit (PlayerAttackState.AttackChipDamageRecovery), the third x2.</summary>
        private static float hitRecovery = -1f;

        private static float HitRecovery
        {
            get
            {
                if (hitRecovery < 0f && Player.i != null)
                {
                    var atk = Player.i.GetComponentsInChildren<PlayerAttackState>(true).FirstOrDefault();
                    hitRecovery = atk != null && atk.AttackChipDamageRecovery != null ? atk.AttackChipDamageRecovery.Value : 7f;
                    Plugin.Log.LogInfo($"[HubYi] swing hit recovery {hitRecovery:F1} (player health)");
                }
                return hitRecovery < 0f ? 7f : hitRecovery;
            }
        }

        /// <summary>The next ground swing of a combo may start now (快攻玉), before the clip ends.</summary>
        private bool QuickChainReady => (playing == "Attack1" || playing == "Attack2") && modeTime >= QuickSwingGap
            && queue.Count > 0 && queue.Peek() != "AttackCharged";

        /// <summary>快攻玉's price at each swing: internal injury, in player health scaled to Yi's.</summary>
        private void QuickSwingPaid()
        {
            TakeInternal(QuickSwingCost / PlayerScale);
        }

        private static bool UnderNode(Transform t, string name)
        {
            for (; t != null; t = t.parent)
            {
                if (t.name == name)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A sword hit on the player gives internal injury back, as PlayerAttackState.Hitted with the jade: the
        /// swings and the charged attack, the third swing twice. Only hits the player took (no parried ones).
        /// </summary>
        private void HitRecover(DamageDealer dealer)
        {
            var t = dealer.transform;
            bool third = UnderNode(t, "Third Attack") || UnderNode(t, "Third Attack withFooCharge");
            if (internalInjury <= 0f || dealer.GetComponentInParent<YiBlade>() != null
                || !(third || UnderNode(t, "AttackFront") || UnderNode(t, "ChargedAttackFront")))
            {
                return;
            }
            float back = Mathf.Min(internalInjury, HitRecovery * (third ? 2f : 1f) / PlayerScale);
            internalInjury -= back;
            hp = Mathf.Min(MaxHp, hp + back);
            PlayLayer1("Internal Injury Healing", false);
        }

        // ---- 刺蝟玉 ----

        /// <summary>
        /// 刺蝟玉 (ReflectJade), as HubYiParry does it for the player: an accurate parry sends the player's reflect
        /// damage (Player.parryReflectDealer) back as internal injury; not for arrows.
        /// </summary>
        private void ReflectOnParry(EffectHitData data)
        {
            var player = Player.i;
            var reflect = player != null ? player.parryReflectDealer : null;
            if (reflect == null || player.health.IsDead || FromAfar(data.dealer))
            {
                return;
            }
            float value = reflect.FinalValue;
            player.health.ReceiveRecoverableDamage(value);
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} REFLECT (刺蝟玉) internal {value:F0} player hp={player.health.CurrentHealthValue:F0}");
        }

        // ---- 奉還玉 ----

        /// <summary>
        /// Share of the parries Yi turns into the counter stance while his internal injury is worth moving: its
        /// first 0.333 s parry as the plain parry does, and the counter that follows carries the injury over.
        /// </summary>
        private const float CounterForParryRate = 0.7f;

        /// <summary>The counter stance from the decision at 40-100 (8% without injury to move).</summary>
        private const float CounterStanceRateInjured = 0.3f;

        /// <summary>The player's health per boss health (ScaleHp): internal injury is moved in the player's units.</summary>
        private float PlayerScale => Player.i != null ? Player.i.health.maxHealth.Value / ScaleHp : 1f;

        /// <summary>The most a counter moves over (PlayerStatData.JadeTransferChipDamage), in player health.</summary>
        private float TransferCap => Player.i != null && Player.i.statData.JadeTransferChipDamage != null ? Player.i.statData.JadeTransferChipDamage.Value : 0f;

        /// <summary>What a counter now would move over, in player health.</summary>
        private float TransferNow => Mathf.Min(internalInjury * PlayerScale, TransferCap);

        /// <summary>Internal injury worth a counter, in player health: a tenth of the player's, or the cap if lower.</summary>
        private const float InternalHighShare = 0.1f;

        private bool InternalHigh => TransferCap > 0f && Player.i != null
            && TransferNow >= Mathf.Min(TransferCap, Player.i.health.maxHealth.Value * InternalHighShare);

        /// <summary>
        /// 奉還玉 (CounterTransferInternalDamageJade), as HubYiParry does it for the player: the counter takes Yi's
        /// own internal injury along, up to the cap, and that much comes back to his health. Returns the amount
        /// added to the counter's injury on the player.
        /// </summary>
        private float TransferOnCounter()
        {
            float moved = TransferNow;
            if (moved <= 0f)
            {
                return 0f;
            }
            float back = moved / PlayerScale;
            internalInjury = Mathf.Max(0f, internalInjury - back);
            hp = Mathf.Min(MaxHp, hp + back);
            PlayLayer1("Internal Injury Healing", false);
            return moved;
        }

        /// <summary>
        /// With internal injury to move over and the player this close, Yi takes the counter stance of his own
        /// accord: at a decision, or as his combo ends (bots: the injury ran high only mid combo, never at a
        /// parry, so the parry swap alone never came).
        /// </summary>
        private const float CounterStanceNear = 110f;
        private const float CounterStanceRateDecide = 0.5f;
        private const float CounterStanceRateAfterCombo = 0.7f;

        private bool CounterStanceForTransfer(float dx, float rate, string why)
        {
            // The palm goes through the stance (play 2026-12-25: 4 of 4)
            if (Airborne || Holding || !InternalHigh || Mathf.Abs(dx) >= CounterStanceNear || PalmPossible(Mathf.Abs(dx)) || YiRandom.Value >= rate)
            {
                return false;
            }
            queue.Clear();
            Face(dx);
            Think($"counter stance {why} for 奉還玉 at {Mathf.Abs(dx):F0} (internal {internalInjury:F0}, moves {TransferNow:F0})");
            StartCounter();
            return true;
        }

        /// <summary>
        /// A parry taken as the counter stance instead, with internal injury to move over. Not against homing
        /// arrows: they come one after another, and past the stance's parry no arrow is blocked (test A-28-injured).
        /// </summary>
        private bool CounterForParry(float dx)
        {
            if (Airborne || chargeKept || Holding || mode == Mode.Counter || !InternalHigh || PalmPossible(Mathf.Abs(dx)) || (!forceJades && YiRandom.Value >= CounterForParryRate))
            {
                return false;
            }
            if (HomingOut || (ArrowParriable && Time.time - lastPlayerArrowAt < HomingShotFresh))
            {
                return false;
            }
            Face(dx);
            Think($"counter stance for 奉還玉 (internal {internalInjury:F0}, moves {TransferNow:F0})");
            StartCounter();
            return true;
        }

        // ---- 神手玉 ----

        /// <summary>
        /// In the counter's deflect, the player still attacking: back into the counter window, as
        /// PlayerCounterAttackState goes to ParryCounterDefense on a new parry press.
        /// </summary>
        private bool MultiCounterCheck(Player player, float dx)
        {
            if (!multiCounter || modeTime < MultiCounterFrom || Airborne)
            {
                return false;
            }
            if (!IsThreat(player.CurrentStateType) || Mathf.Abs(dx) > 130f)
            {
                return false;
            }
            // Only a new attack: the swing just countered goes on a moment (play: countered again 0.1 s in, the
            // counter's own attack cut short and the stance held in its place, which looked frozen)
            if (playerAttackFrom <= counteredAt && player.animator.GetCurrentAnimatorStateInfo(0).shortNameHash == counteredAnim)
            {
                return false;
            }
            multiCounter = false;
            if (!forceJades && YiRandom.Value >= MultiCounterRate)
            {
                return false;
            }
            Think("counter again");
            Face(dx);
            hurtVel = 0f;
            SetMode(Mode.Counter);
            puppet.MoveScale = 0f;
            CounterTo(CounterPhase.Defense, "ParryCounterDefense");
            return true;
        }

        // ---- 替死玉 ----

        /// <summary>
        /// The first killing blow leaves one health and a moment of invincibility (Player.DeadCheck); health orbs
        /// burst out of the body and fly back in, bringing the boss to a quarter of its health.
        /// </summary>
        private bool TryRevive()
        {
            if (reviveUsed)
            {
                return false;
            }
            reviveUsed = true;
            hp = 1f;
            internalInjury = 0f;
            reviveUntil = Time.time + ReviveInvincible;
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} REVIVE");
            StartCoroutine(ReviveOrbsRun());
            return true;
        }

        private static GameObject orbPrefab;

        /// <summary>The player's revive health drop (loot Spawner ReviveJade's Drop Health Variant).</summary>
        private static GameObject OrbPrefab()
        {
            if (orbPrefab == null && Player.i != null && Player.i.reviveLootSpawnerHealth != null)
            {
                var list = Traverse.Create(Player.i.reviveLootSpawnerHealth).Field("dropItemPrefabs").GetValue<IList>();
                if (list != null)
                {
                    foreach (var o in list)
                    {
                        if (o is Component c && c != null)
                        {
                            orbPrefab = c.gameObject;
                            break;
                        }
                    }
                }
            }
            return orbPrefab;
        }

        /// <summary>
        /// Orbs as the loot spawner throws them: out of the body, then after 0.2 s pulled back in
        /// (acceleration 1200, at most 800). Each one that arrives heals its share.
        /// </summary>
        private IEnumerator ReviveOrbsRun()
        {
            var prefab = OrbPrefab();
            var center = hurtCol != null ? (Transform)hurtCol.transform : transform;
            float share = (MaxHp * ReviveTo - 1f) / ReviveOrbs;
            var orbs = new List<GameObject>();
            var vels = new List<Vector2>();
            for (int i = 0; i < ReviveOrbs; i++)
            {
                var go = prefab != null ? MakeOrb(prefab, center.position) : null;
                orbs.Add(go);
                float a = Mathf.Lerp(40f, 140f, (i + YiRandom.Value * 0.5f) / ReviveOrbs) * Mathf.Deg2Rad;
                vels.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * YiRandom.Range(250f, 350f));
            }
            Plugin.Log.LogInfo($"[HubYi] revive orbs: prefab={(prefab != null ? prefab.name : "-")}");
            var pos = orbs.Select(o => (Vector2)center.position).ToList();
            var done = new bool[ReviveOrbs];
            float t = 0f;
            while (done.Any(d => !d) && t < 3f)
            {
                float dt = Time.deltaTime;
                t += dt;
                Vector2 target = center.position;
                for (int i = 0; i < ReviveOrbs; i++)
                {
                    if (done[i])
                    {
                        continue;
                    }
                    var v = vels[i];
                    if (t < 0.2f)
                    {
                        v *= 1f - 4f * dt;
                    }
                    else
                    {
                        v += (target - pos[i]).normalized * 1200f * dt * 4f;
                        v = Vector2.ClampMagnitude(v, 800f);
                    }
                    vels[i] = v;
                    pos[i] += v * dt;
                    if (orbs[i] != null)
                    {
                        orbs[i].transform.position = pos[i];
                    }
                    if (t >= 0.2f && (Vector2.Distance(pos[i], target) < 15f || t > 2.5f))
                    {
                        done[i] = true;
                        if (orbs[i] != null)
                        {
                            Destroy(orbs[i]);
                        }
                        if (mode != Mode.Dead)
                        {
                            hp = Mathf.Min(MaxHp, hp + share);
                            if (puppet.Animator.layerCount > 1)
                            {
                                puppet.Animator.Play("PlayerEffect Healing", 1, 0f);
                            }
                            PlaySfx("IntSFX_Gain_Health");
                        }
                    }
                }
                yield return null;
            }
            foreach (var o in orbs.Where(o => o != null))
            {
                Destroy(o);
            }
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} revive done hp={hp:F0}");
        }

        /// <summary>A look-only copy of a health orb: no scripts, no colliders, nothing drawn without a material.</summary>
        private GameObject MakeOrb(GameObject prefab, Vector3 at)
        {
            var holder = new GameObject("YiOrbHolder");
            holder.SetActive(false);
            var go = Instantiate(prefab, holder.transform);
            go.name = "YiReviveOrb";
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    try
                    {
                        DestroyImmediate(mb);
                    }
                    catch
                    {
                    }
                }
            }
            foreach (var col in go.GetComponentsInChildren<Collider2D>(true))
            {
                col.enabled = false;
            }
            foreach (var rb in go.GetComponentsInChildren<Rigidbody2D>(true))
            {
                rb.simulated = false;
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>(true).Where(r => r.sharedMaterial == null))
            {
                r.enabled = false;
            }
            go.transform.SetParent(null, false);
            go.transform.position = at;
            Destroy(holder);
            go.SetActive(true);
            return go;
        }

        // ---- 定身玉 ----

        /// <summary>The talisman that sticks shows the freeze effect and holds the player still a moment.</summary>
        private void FreezeOnStick()
        {
            if (talisman != null)
            {
                var node = talisman.GetComponentsInChildren<AbilityActivateChecker>(true).FirstOrDefault(c => c.name == "定身玉");
                if (node != null)
                {
                    var child = node.childNode;
                    Destroy(node);
                    child?.SetActive(true);
                }
            }
            var player = Player.i;
            if (player == null || player.health.IsDead)
            {
                return;
            }
            StartCoroutine(FreezePlayer(player));
        }

        /// <summary>As MonsterBase.FreezeFor: the player's update stops (input, state, movement) and the body holds its pose.</summary>
        private IEnumerator FreezePlayer(Player player)
        {
            frozePlayer = true;
            player.FreezeWithVote(true, this);
            player.VelX = 0f;
            player.VelY = 0f;
            float speed = player.animator.speed;
            player.animator.speed = 0f;
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} player frozen {FreezeTime}s");
            float until = Time.time + FreezeTime;
            while (Time.time < until && player != null && !player.health.IsDead && mode != Mode.Dead)
            {
                yield return null;
            }
            Unfreeze(player, speed);
        }

        private void Unfreeze(Player player, float speed = 1f)
        {
            if (!frozePlayer || player == null)
            {
                return;
            }
            frozePlayer = false;
            player.FreezeWithVote(false, this);
            if (player.animator.speed == 0f)
            {
                player.animator.speed = speed > 0f ? speed : 1f;
            }
        }

        /// <summary>Test runs: every jade chance taken, so each shows once.</summary>
        private static bool forceJades;

        /// <summary>
        /// Auto test phase "jades": each jade once against a player standing still, with screenshots: big sword,
        /// sword wave, talisman shield and freeze, counter chain, internal injury healing back, revive.
        /// </summary>
        private static IEnumerator JadeTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase jades");
            forceJades = true;
            if (parry != null)
            {
                parry.AutoParry = false;
            }
            var shield = boss.puppet.Animator.transform.Find("Foo Endure Jade");
            foreach (var what in new[] { "ReachPlain", "ReachBig", "ChargeFarChi", "ChargeFarNoChi", "BigSword", "AirBigSword", "Wave", "WaveFar", "WaveFlee", "Endure", "MultiCounter", "Revive" })
            {
                if (Current != boss)
                {
                    break;
                }
                boss.ToIdle(999f);
                float w = Time.time;
                while ((player.CurrentStateType != PlayerStateType.Normal || boss.FooPending) && Time.time - w < 3f)
                {
                    yield return null;
                }
                yield return new WaitForSeconds(0.3f);
                player.health.GainFull();
                boss.hp = MaxHp;
                boss.internalInjury = 0f;
                boss.chi = boss.ChiMax;
                player.Facing = Facings.Right;
                float gap = what == "Endure" ? 80f : what == "MultiCounter" ? 45f : what == "Revive" ? 50f : 150f;
                boss.transform.position = new Vector3(player.transform.position.x + gap, boss.groundY, boss.transform.position.z);
                yield return null;
                Plugin.Log.LogInfo($"[HubYi] jade test {what} start chi={boss.chi}");
                float t0 = Time.time;
                bool shot = false;
                bool endureHit = false;
                bool shieldSeen = false;
                bool fled = false;
                int swings = 0;
                float nextSwing = 0f;
                float reachFrom = boss.transform.position.x;
                var reachMax = new Dictionary<string, float>();
                switch (what)
                {
                    case "ReachPlain":
                    case "ReachBig":
                        // Out of the player's way: how far the charged attack reaches from where it is decided
                        boss.chi = what == "ReachBig" ? boss.ChiMax : 0;
                        boss.transform.position = new Vector3(player.transform.position.x + 300f, boss.groundY, boss.transform.position.z);
                        reachFrom = boss.transform.position.x;
                        boss.Demo("Charge");
                        break;
                    case "ChargeFarChi":
                    case "ChargeFarNoChi":
                        // Past the plain charged attack's reach, within the big sword's
                        boss.chi = what == "ChargeFarChi" ? boss.ChiMax : 0;
                        boss.transform.position = new Vector3(player.transform.position.x + 178f, boss.groundY, boss.transform.position.z);
                        boss.Demo("ChargeFar");
                        break;
                    case "BigSword":
                        boss.Demo("Charge");
                        break;
                    case "AirBigSword":
                        boss.Demo("AirCharge");
                        break;
                    case "Wave":
                        boss.transform.position = new Vector3(player.transform.position.x + 60f, boss.groundY, boss.transform.position.z);
                        boss.Demo("Combo");
                        break;
                    case "WaveFlee":
                        boss.transform.position = new Vector3(player.transform.position.x + 60f, boss.groundY, boss.transform.position.z);
                        boss.Demo("Combo");
                        break;
                    case "WaveFar":
                        // Out of the swings' reach: only the chi blade gets to the player
                        boss.transform.position = new Vector3(player.transform.position.x - 180f, boss.groundY, boss.transform.position.z);
                        boss.Demo("Third");
                        break;
                    case "Endure":
                        boss.Demo("Foo");
                        break;
                    case "MultiCounter":
                        boss.Demo("Counter");
                        break;
                    case "Revive":
                        boss.hp = 30f;
                        boss.ToIdle(999f);
                        break;
                }
                boss.idleFor = 999f;
                while (Current == boss && Time.time - t0 < 6f && (boss.mode != Mode.Idle || Time.time - t0 < (what == "Revive" ? 4f : 0.5f)))
                {
                    yield return null;
                    string m = boss.ModeName;
                    // The player gets away during the second swing
                    if (what == "WaveFlee" && !fled && m == "Attack2" && boss.modeTime > 0.25f)
                    {
                        fled = true;
                        float away = player.transform.position.x < boss.transform.position.x ? -1f : 1f;
                        player.transform.position += new Vector3(away * 150f, 0f, 0f);
                        Plugin.Log.LogInfo($"[HubYi] jade test: player moved away to {player.transform.position.x - boss.transform.position.x:F0}");
                    }
                    if (what.StartsWith("Reach"))
                    {
                        foreach (var d in new[] { boss.bigSwordDealer, boss.plainChargeDealer })
                        {
                            var c = d != null ? d.GetComponent<Collider2D>() : null;
                            if (c != null && c.enabled && c.gameObject.activeInHierarchy)
                            {
                                float r = boss.puppet.Facing > 0 ? c.bounds.max.x - reachFrom : reachFrom - c.bounds.min.x;
                                string key = d == boss.bigSwordDealer ? "big" : "plain";
                                if (!reachMax.TryGetValue(key, out float rm) || r > rm)
                                {
                                    reachMax[key] = r;
                                }
                            }
                        }
                    }
                    if (shield != null && shield.gameObject.activeInHierarchy)
                    {
                        shieldSeen = true;
                    }
                    if (!shot && ((what.Contains("BigSword") && (m == "AttackCharged" || (boss.mode == Mode.Air && boss.moveHash == AirChargeHash))) || (what.StartsWith("Wave") && m == "Attack3Charged")))
                    {
                        shot = true;
                        boss.StartCoroutine(ShotLater($"hubyi_jade_{what}", 0.15f));
                    }
                    if (what == "Endure" && boss.mode == Mode.Foo && boss.fooPhase == FooPhase.Charge && !endureHit && player.CurrentStateType == PlayerStateType.Normal)
                    {
                        endureHit = true;
                        boss.StartCoroutine(ShotLater("hubyi_jade_shield", 0.2f));
                        player.Facing = boss.transform.position.x >= player.transform.position.x ? Facings.Right : Facings.Left;
                        player.ChangeState(PlayerStateType.Attack, true);
                    }
                    if ((what == "MultiCounter" && swings < 6) || (what == "Revive" && swings < 4))
                    {
                        // The stance lets go the moment before the swing, so the swing meets the counter window
                        if (what == "MultiCounter" && swings == 0 && boss.mode == Mode.Counter && boss.counterPhase == CounterPhase.Prepare && boss.PhaseTime > 0.3f && boss.counterReleaseAt < 0f)
                        {
                            boss.counterReleaseAt = boss.PhaseTime;
                        }
                        bool ready = what == "Revive" || (boss.mode == Mode.Counter && boss.counterPhase == CounterPhase.Defense) || swings > 0;
                        if (ready && Time.time >= nextSwing && player.CurrentStateType == PlayerStateType.Normal)
                        {
                            swings++;
                            nextSwing = Time.time + 0.4f;
                            player.Facing = boss.transform.position.x >= player.transform.position.x ? Facings.Right : Facings.Left;
                            player.ChangeState(PlayerStateType.Attack, true);
                        }
                    }
                    if (what == "Revive" && boss.reviveUsed && !shot)
                    {
                        shot = true;
                        boss.StartCoroutine(ShotLater("hubyi_jade_revive", 0.3f));
                    }
                }
                if (what.StartsWith("Reach"))
                {
                    Plugin.Log.LogInfo($"[HubYi] jade test {what} reach from the decision point: " + string.Join(", ", reachMax.Select(kv => $"{kv.Key}={kv.Value:F0}")) + $", moved {Mathf.Abs(boss.transform.position.x - reachFrom):F0}");
                }
                Plugin.Log.LogInfo($"[HubYi] jade test {what} end: mode={boss.ModeName} hp={boss.hp:F0} internal={boss.internalInjury:F0} chi={boss.chi} shield={shieldSeen} revived={boss.reviveUsed}");
                if (what == "Endure" || what == "MultiCounter")
                {
                    // Internal injury heals back after a while
                    float i0 = boss.internalInjury;
                    yield return new WaitForSeconds(boss.InternalStartAfter + 1f);
                    Plugin.Log.LogInfo($"[HubYi] jade test internal heal: {i0:F0} -> {boss.internalInjury:F0} hp={boss.hp:F0}");
                }
            }
            forceJades = false;
            boss.reviveUsed = false;
            boss.hp = MaxHp;
        }

        /// <summary>
        /// Auto test phase "shieldlook" (explicit only): the shield node the game never shows, switched on on Yi
        /// with all its parts, to see how it looks standing, in the talisman and when hit. Logs the node's parts
        /// (renderers, sprites, animators and their clips) first.
        /// </summary>
        private static IEnumerator ShieldLookTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase shieldlook");
            var root = boss.puppet.Animator.transform.Find("Foo Endure Jade");
            if (root == null)
            {
                Plugin.Log.LogInfo("[HubYi] shieldlook: no Foo Endure Jade node on Yi");
                yield break;
            }
            DumpShield(root, "as built");
            bool oldAuto = parry != null && parry.AutoParry;
            if (parry != null)
            {
                parry.AutoParry = false;
            }
            boss.ToIdle(999f);
            player.health.GainFull();
            player.Facing = Facings.Right;
            boss.transform.position = new Vector3(player.transform.position.x + 120f, boss.groundY, boss.transform.position.z);
            yield return new WaitForSeconds(0.5f);
            AttackAnalyzer.Shot("shieldlook_0_off");
            // The rig copy lost the shield's sprites (no material at clone time), and the clips key the node off
            // every frame: a fresh copy of the player's node, renamed so no clip binds to it, look only
            var src = player.animator.transform.Find("Foo Endure Jade");
            if (src == null)
            {
                Plugin.Log.LogInfo("[HubYi] shieldlook: no Foo Endure Jade node on the player");
                yield break;
            }
            DumpShield(src, "player's");
            var rigRoot = root.parent;
            foreach (var variant in new[] { "small" })
            {
                if (Current != boss)
                {
                    break;
                }
                yield return ShieldVariant(boss, player, src, rigRoot, variant);
                yield return new WaitForSeconds(0.5f);
            }
            if (parry != null)
            {
                parry.AutoParry = oldAuto;
            }
            boss.hp = MaxHp;
        }

        /// <summary>
        /// Auto test phase "shieldprobe" (explicit only): which loaded dealers break shields, what the shield
        /// receivers play when hit, the monster shields loaded, and the player's hack clips played on Yi.
        /// </summary>
        private static IEnumerator ShieldProbe(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase shieldprobe");
            string Where(Component c) => (c.gameObject.scene.IsValid() ? c.gameObject.scene.name : "prefab") + ":" + FullPath(c.transform);
            foreach (var d in Resources.FindObjectsOfTypeAll<EffectDealer>())
            {
                if ((d.type & EffectType.ShieldBreak) != 0 || d.detailType == EffectDetailType.ShieldBreaker)
                {
                    Plugin.Log.LogInfo($"[ShieldProbe] breaker {Where(d)} type={d.type} detail={d.detailType} value={d.FinalValue:F0}");
                }
            }
            foreach (var d in player.GetComponentsInChildren<EffectDealer>(true).Where(d => d.name.Contains("蓄力") || d.transform.parent != null && d.transform.parent.name.Contains("Charged")))
            {
                Plugin.Log.LogInfo($"[ShieldProbe] charged dealer {Where(d)} type={d.type} detail={d.detailType}");
            }
            foreach (var s in Resources.FindObjectsOfTypeAll<MonsterShield>())
            {
                Plugin.Log.LogInfo($"[ShieldProbe] monster shield {Where(s)} normalHit={s.BreakWithNormalHit} hp={s.ShieldMaxHP} extraDmg={s.BreakShieldDealExtraDamageToOwner} breaker={(s.shieldBreakerReceiver != null ? s.shieldBreakerReceiver.effectType.ToString() : "-")} parry={(s.parryReceiver != null ? s.parryReceiver.effectType.ToString() : "-")} brokenSFX={(s.brokenSFX != null ? s.brokenSFX.SoundName : "-")}");
                foreach (var r in new[] { s.shieldBreakerReceiver, s.parryReceiver })
                {
                    if (r != null)
                    {
                        DumpSounds(r.transform, "  " + r.name);
                    }
                }
            }
            var endure = player.animator.transform.Find("Foo Endure Jade");
            if (endure != null)
            {
                foreach (var r in endure.GetComponentsInChildren<EffectReceiver>(true))
                {
                    Plugin.Log.LogInfo($"[ShieldProbe] endure receiver {r.name} type={r.effectType} comps=[{string.Join(",", r.GetComponents<Component>().Select(c => c.GetType().Name))}]");
                    DumpSounds(r.transform, "  " + r.name);
                }
            }
            // The hack clips
            var ctrl = player.animator.runtimeAnimatorController;
            var clips = ctrl.animationClips.Where(c => c != null && new[] { "hack", "qte", "interact", "absorb", "unlock" }.Any(k => c.name.ToLower().Contains(k))).Distinct().ToList();
            foreach (var c in clips)
            {
                Plugin.Log.LogInfo($"[ShieldProbe] clip {c.name} len={c.length:F2} loop={c.isLooping} state={player.animator.HasState(0, Animator.StringToHash(c.name))}");
            }
            foreach (var s in new[] { "HackInteract", "HackEnd", "HackCancel", "HackStart", "HackLoop", "Hack", "HackSuccess", "YeeHack", "YeeHackStart", "YeeHackEnd", "YeeHackLoop", "Interact", "InteractStart", "InteractEnd" })
            {
                if (player.animator.HasState(0, Animator.StringToHash(s)))
                {
                    Plugin.Log.LogInfo($"[ShieldProbe] state {s}");
                }
            }
            player.Facing = Facings.Right;
            boss.transform.position = new Vector3(player.transform.position.x + 120f, boss.groundY, boss.transform.position.z);
            foreach (var c in clips.Where(c => player.animator.HasState(0, Animator.StringToHash(c.name))))
            {
                if (Current != boss)
                {
                    yield break;
                }
                boss.ToIdle(999f, c.name);
                float len = Mathf.Min(c.length, 4f);
                float t0 = Time.time;
                foreach (var f in new[] { 0.1f, 0.35f, 0.6f, 0.9f })
                {
                    yield return new WaitForSeconds(f * len - (Time.time - t0));
                    var st = boss.puppet.Animator.GetCurrentAnimatorStateInfo(0);
                    Plugin.Log.LogInfo($"[ShieldProbe] yi plays {c.name} at {f:F2}: {(st.IsName(c.name) ? "on" : "OFF")} t={st.normalizedTime:F2}");
                    AttackAnalyzer.Shot($"hackclip_{c.name}_{f:F2}");
                }
                yield return new WaitForSeconds(0.3f);
            }
            boss.ToIdle(999f);
        }

        private static string FullPath(Transform t)
        {
            var names = new List<string>();
            for (var x = t; x != null; x = x.parent)
            {
                names.Add(x.name);
            }
            names.Reverse();
            return string.Join("/", names);
        }

        private static void DumpSounds(Transform root, string label)
        {
            foreach (var sp in root.GetComponentsInChildren<SoundPlayer>(true))
            {
                Plugin.Log.LogInfo($"[ShieldProbe] {label} sound {RelPath(sp.transform, root) ?? "."} = {sp.SoundName} onEnable={sp.playOnEnable}");
            }
            foreach (var c in root.GetComponentsInChildren<Component>(true).Where(c => c != null && (c.GetType().Name.Contains("Material") || c.GetType().Name.Contains("Tag") || c.GetType().Name.Contains("FxPlayer"))))
            {
                Plugin.Log.LogInfo($"[ShieldProbe] {label} comp {RelPath(c.transform, root) ?? "."} {c.GetType().Name} {(c is Object o ? o.name : "")}");
            }
        }

        /// <summary>One size of the shield sphere switched on, then left to its own clips: start, loop, hit, break.</summary>
        private static IEnumerator ShieldVariant(HubYi boss, Player player, Transform src, Transform rigRoot, string variant)
        {
            Transform root;
            boss.ToIdle(999f);
            float w = Time.time;
            while (player.CurrentStateType != PlayerStateType.Normal && Time.time - w < 3f)
            {
                yield return null;
            }
            boss.transform.position = new Vector3(player.transform.position.x + 120f, boss.groundY, boss.transform.position.z);
            yield return new WaitForSeconds(0.3f);
            var look = Object.Instantiate(src.gameObject, rigRoot, false);
            look.name = "Yi Shield Look";
            // The clips only fade colours: what shows has to be switched on (small = character sized, big = wide)
            var view = look.transform.Find("Foo Shield_dont_key/Animator/View");
            var small = view != null ? view.Find("ForceShield") : null;
            var big = view != null ? view.Find("_ForceShield") : null;
            if (small != null)
            {
                small.gameObject.SetActive(variant != "big");
                foreach (Transform c in small)
                {
                    c.gameObject.SetActive(c.name != "Shield Fx");
                }
            }
            if (big != null)
            {
                big.gameObject.SetActive(variant != "small");
            }
            foreach (var c in look.GetComponentsInChildren<Collider2D>(true))
            {
                c.enabled = false;
            }
            foreach (var t in look.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("ShieldReceiver")).ToList())
            {
                Object.Destroy(t.gameObject);
            }
            look.SetActive(true);
            root = look.transform;
            var shieldAnim = root.GetComponentInChildren<Animator>(true);
            foreach (var s in new[] { "ShieldStart", "ShieldLoop", "ShieldHitted", "ShieldDestroy", "Start", "Loop", "Hitted", "Hit", "Destroy", "Idle" })
            {
                if (shieldAnim != null && shieldAnim.HasState(0, Animator.StringToHash(s)))
                {
                    Plugin.Log.LogInfo($"[HubYi] shieldlook animator state {s}");
                }
            }
            // The shield's own sequence: start, loop, hit, break
            float s0 = Time.time;
            foreach (var at in new[] { 0.03f, 0.08f, 0.15f, 0.3f, 0.6f, 1.1f, 2.2f })
            {
                yield return new WaitForSeconds(at - (Time.time - s0));
                ShieldShot(root, shieldAnim, $"shieldlook_{variant}_a_{at:F2}");
            }
            // Hit by the player
            boss.ToIdle(999f);
            player.health.GainFull();
            boss.hp = MaxHp;
            boss.transform.position = new Vector3(player.transform.position.x + 45f, boss.groundY, boss.transform.position.z);
            player.Facing = Facings.Right;
            yield return new WaitForSeconds(0.3f);
            player.ChangeState(PlayerStateType.Attack, true);
            yield return new WaitForSeconds(0.1f);
            PlayShield(shieldAnim, "ShieldHitted");
            s0 = Time.time;
            foreach (var at in new[] { 0.03f, 0.12f, 0.25f, 0.6f })
            {
                yield return new WaitForSeconds(at - (Time.time - s0));
                ShieldShot(root, shieldAnim, $"shieldlook_{variant}_b_hit_{at:F2}");
            }
            // Broken
            PlayShield(shieldAnim, "ShieldDestroy");
            // The game's break: MonsterShield.RemoveShield plays the break FX player (a pooled burst)
            var breakFx = root.GetComponentsInChildren<FxPlayer>(true).FirstOrDefault(f => f.name == "FXPlayer_Break");
            Plugin.Log.LogInfo($"[HubYi] shieldlook break fx {(breakFx != null ? breakFx.name : "none")}");
            breakFx?.PlayCustomObject();
            s0 = Time.time;
            foreach (var at in new[] { 0.03f, 0.08f, 0.15f, 0.25f, 0.4f, 0.7f })
            {
                yield return new WaitForSeconds(at - (Time.time - s0));
                ShieldShot(root, shieldAnim, $"shieldlook_{variant}_c_break_{at:F2}");
            }
            yield return new WaitForSeconds(0.3f);
            Object.Destroy(root.gameObject);
        }

        private static void ShieldShot(Transform root, Animator an, string name)
        {
            var on = root.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).Select(r => RelPath(r.transform, root));
            var st = an != null ? an.GetCurrentAnimatorStateInfo(0) : default;
            Plugin.Log.LogInfo($"[HubYi] shieldlook shot {name} state={st.shortNameHash}@{st.normalizedTime:F2} shown=[{string.Join(", ", on)}]");
            AttackAnalyzer.Shot(name);
        }

        private static void PlayShield(Animator an, string state)
        {
            bool has = an != null && an.HasState(0, Animator.StringToHash(state));
            Plugin.Log.LogInfo($"[HubYi] shieldlook play {state} has={has}");
            if (has)
            {
                an.Play(state, 0, 0f);
            }
        }

        private static void DumpShield(Transform root, string when)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string path = t == root ? "." : RelPath(t, root);
                var parts = new List<string> { $"active={t.gameObject.activeSelf}/{t.gameObject.activeInHierarchy}", $"scale={t.lossyScale.x:F2}" };
                var sr = t.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    parts.Add($"sprite={(sr.sprite != null ? sr.sprite.name : "-")} on={sr.enabled} color={sr.color} mat={(sr.sharedMaterial != null ? sr.sharedMaterial.name : "-")} order={sr.sortingLayerName}/{sr.sortingOrder} size={(sr.sprite != null ? sr.bounds.size.ToString("F0") : "-")}");
                }
                var ps = t.GetComponent<ParticleSystem>();
                if (ps != null)
                {
                    parts.Add($"particles playing={ps.isPlaying} count={ps.particleCount}");
                }
                var an = t.GetComponent<Animator>();
                if (an != null)
                {
                    var clips = an.runtimeAnimatorController != null ? string.Join(",", an.runtimeAnimatorController.animationClips.Select(c => $"{c.name}({c.length:F2}{(c.isLooping ? " loop" : "")})").Distinct()) : "-";
                    var st = an.isActiveAndEnabled ? an.GetCurrentAnimatorStateInfo(0) : default;
                    parts.Add($"animator on={an.enabled} state={st.shortNameHash}@{st.normalizedTime:F2} clips=[{clips}]");
                }
                var others = t.GetComponents<Component>().Where(c => c != null && !(c is Transform) && !(c is SpriteRenderer) && !(c is ParticleSystem) && !(c is ParticleSystemRenderer) && !(c is Animator)).Select(c => c.GetType().Name);
                if (others.Any())
                {
                    parts.Add($"comps=[{string.Join(",", others)}]");
                }
                Plugin.Log.LogInfo($"[HubYi] shieldlook {when} {path}: {string.Join(" ", parts)}");
            }
        }

        /// <summary>
        /// Auto test phase "playershield": the real player holds a talisman on the boss with 無懼玉, to see what
        /// of the shield the player's own rig shows and when (the ground truth for Yi's).
        /// </summary>
        private static IEnumerator PlayerShieldTest(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase playershield");
            var main = player.mainAbilities;
            Plugin.Log.LogInfo($"[HubYi] player endure jade equipped={main.EndureFooExplodeJade.IsEquipped} activated={main.EndureFooExplodeJade.IsActivated}");
            var root = player.animator.transform.Find("Foo Endure Jade");
            boss.ToIdle(999f);
            player.health.GainFull();
            player.chiContainer.GainFull();
            player.Facing = Facings.Right;
            boss.transform.position = new Vector3(player.transform.position.x + 70f, boss.groundY, boss.transform.position.z);
            yield return new WaitForSeconds(0.3f);
            float t0 = Time.time;
            var run = boss.StartCoroutine(PlayerMoveMeter.Perform("FooHold"));
            string last = "";
            int shot = 0;
            while (Time.time - t0 < 2.8f)
            {
                var on = root == null ? "no root" : string.Join(" ", root.GetComponentsInChildren<Transform>(false).Select(t => RelPath(t, root)).Where(x => x != null));
                var an = root?.GetComponentInChildren<Animator>(false);
                string st = an != null ? $"{an.GetCurrentAnimatorStateInfo(0).shortNameHash}@{an.GetCurrentAnimatorStateInfo(0).normalizedTime:F2}" : "-";
                string line = $"state={player.CurrentStateType} root={(root != null && root.gameObject.activeSelf)} anim={st.Split('@')[0]} on=[{on}]";
                if (line != last)
                {
                    last = line;
                    Plugin.Log.LogInfo($"[HubYi] player shield {Time.time - t0:F2} {line} t={st}");
                    if (shot < 6 && root != null && root.gameObject.activeInHierarchy)
                    {
                        shot++;
                        AttackAnalyzer.Shot($"player_shield_{shot}");
                    }
                }
                yield return null;
            }
            yield return run;
            boss.ExpirePlayerFoo();
            boss.hp = MaxHp;
        }

        /// <summary>Yi's charge effect is the player's prefab: its big sword node follows Yi's own choice, and
        /// never takes the player's chi.</summary>
        private static bool YiBigSwordNode(AbilityActivateChecker checker)
        {
            var boss = Current;
            var main = Player.i != null ? Player.i.mainAbilities : null;
            if (boss == null || main == null || checker.abilityData != main.ChargedAttackChiPowerJade.AbilityData || checker.childNode == null)
            {
                return false;
            }
            checker.childNode.SetActive(boss.bigSword);
            Plugin.Log.LogInfo($"[HubYi] big sword node {(boss.bigSword ? "on" : "off")}");
            return true;
        }
    }
}
