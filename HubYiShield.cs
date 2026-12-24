using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Yi's shield, a move the player never had: the game's monster shield (the sphere Jiequan wears, a copy of
    /// the player's unused 無懼玉 node) raised with the hack end clip when Yi has room to drink but no need to.
    /// While it is up only the game's shield breakers get through (the charged attack, 穿雲箭 Lv2/Lv3, the
    /// counter's strike): they break it and hurt as they would; every other hit only clinks on it.
    /// </summary>
    internal partial class HubYi
    {
        /// <summary>The copy of the player's shield node, under Yi's rig (renamed, so no clip keys it off).</summary>
        private GameObject shieldRoot;
        private Animator shieldAnim;
        private FxPlayer shieldBreakFx;
        private SpriteFlasher shieldFlasher;
        private Collider2D shieldCol;
        private Transform shieldHolo;
        private SpriteRenderer shieldSphere;
        private SpriteRenderer shieldGlow;
        private readonly List<EffectReceiver> shieldReceivers = new List<EffectReceiver>();
        private bool shieldUp;
        private float shieldUpAt = -1f;

        /// <summary>The attack that broke the shield and until when its other hit boxes are not taken again.</summary>
        private Transform shieldBreakAttack;
        private float shieldBreakUntil = -1f;

        /// <summary>An attack Yi's own parry or counter took, and until when its other hit boxes are its.</summary>
        private Transform guardedAttack;
        private float guardedUntil = -1f;

        /// <summary>The hologram rings Jiequan's shield shows (Shield Fx); off by default, the plainer sphere.</summary>
        internal static bool ShieldHolo;

        /// <summary>Tests other than the shield's own keep the shield out of the way.</summary>
        internal static bool NoShield;

        /// <summary>Seconds into the hack end clip where the shield comes up: the hand signs done, the turn back begins.</summary>
        private const float ShieldRaiseAt = 0.8f;

        /// <summary>
        /// Seconds into the hack end clip where it ends, at its AnimationDone event, as the player's does: Yi has
        /// turned back to the side. The frames after it are another hand sign the game never shows.
        /// </summary>
        private const float ShieldClipEnd = 1.02f;

        /// <summary>The sphere grows in over this long (the game's start clip shows it whole from the first frame).</summary>
        private const float ShieldGrow = 0.25f;

        private const string ShieldClip = "Hackend";

        /// <summary>The game's monster shield raising sound (Jiequan's shield plays it from its own node).</summary>
        private const string ShieldUpSound = "EnemySFX_Totem_ProvidingShield_OnEnemy";

        /// <summary>Its bank, not loaded in the hub.</summary>
        private const string ShieldBank = "Other_Totem";

        /// <summary>The small sphere's node, which the game's clips switch off (a break leaves it off).</summary>
        private Transform shieldSmall;

        /// <summary>Not in the answer table's cases, which test other answers.</summary>
        private bool ShieldAllowed => shieldRoot != null && !NoShield && caseEvents == null;

        private void BuildShield(Transform rig)
        {
            var src = Player.i.animator.transform.Find("Foo Endure Jade");
            if (src == null)
            {
                Plugin.Log.LogWarning("[HubYi] no shield node on the player");
                return;
            }
            // The raising clip is the player's hack ending: keep its hand sign whoosh, not the hack panel's
            // success chimes, which belong to the minigame
            foreach (var sp in rig.GetComponentsInChildren<SoundPlayer>(true).Where(x => x.SoundName == "UISFX_HackSuceed" || x.SoundName == "IntSFX_HackPanel_Suceed"))
            {
                Destroy(sp);
            }
            var go = Instantiate(src.gameObject, rig, false);
            go.SetActive(false);
            go.name = "Yi Shield";
            // The player's copy stands for the player: no ability checker, the receivers retyped for an enemy
            foreach (var c in go.GetComponents<Component>().Where(c => c is AbilityActivateChecker || c.GetType().Name == "GameObjectInitialActivator" || c.GetType().Name == "AnimatorResetWrapper"))
            {
                DestroyImmediate(c);
            }
            var view = go.transform.Find("Foo Shield_dont_key/Animator/View");
            if (view != null)
            {
                SetActive(view.Find("_ForceShield"), false);
                var small = view.Find("ForceShield");
                shieldSmall = small;
                ShowSmall();
                if (small != null)
                {
                    shieldHolo = small.Find("Shield Fx");
                    shieldSphere = small.Find("Shield")?.GetComponent<SpriteRenderer>();
                    shieldGlow = small.Find("Glow")?.GetComponent<SpriteRenderer>();
                    shieldFlasher = small.GetComponentInChildren<SpriteFlasher>(true);
                }
                shieldBreakFx = view.Find("FXPlayer_Break")?.GetComponent<FxPlayer>();
            }
            shieldAnim = go.GetComponentInChildren<Animator>(true);
            shieldCol = go.transform.Find("Foo Shield_dont_key")?.GetComponent<Collider2D>();
            foreach (var r in go.GetComponentsInChildren<EffectReceiver>(true))
            {
                r.gameObject.SetActive(true);
                foreach (var ignore in r.GetComponents<EffectReceiverIgnoreOwnerTag>())
                {
                    DestroyImmediate(ignore);
                }
                AccessTools.Field(typeof(EffectReceiver), "_ignoreOwnerTag").SetValue(r, null);
                // As on Jiequan's: the breaker takes ShieldBreak, the other one the sword, talismans and arrows
                if (r.effectType != EffectType.ShieldBreak)
                {
                    r.effectType = EffectType.FooEffect | EffectType.PostureDecreaseEffect;
                }
                r.groupTag = "";
                r.facingRule = FacingDetectionRule.IgnoreFacing;
                r.Owner = this;
                InitEvents(r);
                if (shieldCol != null)
                {
                    AccessTools.Field(typeof(EffectReceiver), "myCollider2D").SetValue(r, shieldCol);
                }
                bool breaker = r.effectType == EffectType.ShieldBreak;
                r.OnHitEnterEvent.AddListener(d => OnShieldHit(d, true, breaker));
                shieldReceivers.Add(r);
            }
            AutoAttributeManager.AutoReferenceAllChildren(go);
            puppet.HookSound(go);
            // The node's own raising sound stays silent on the copy: played by code in RaiseShield instead
            foreach (var sp in go.GetComponentsInChildren<SoundPlayer>(true).Where(x => x.SoundName == ShieldUpSound))
            {
                Destroy(sp);
            }
            shieldRoot = go;
            parts.Add(go);
            Plugin.Log.LogInfo($"[HubYi] shield built: receivers={shieldReceivers.Count} col={(shieldCol != null ? shieldCol.GetType().Name + " layer " + LayerMask.LayerToName(shieldCol.gameObject.layer) : "none")} breakFx={shieldBreakFx != null} flasher={shieldFlasher != null} holo={shieldHolo != null}");
        }

        private int shieldReshown;

        private string ShieldStateName()
        {
            if (shieldAnim == null || !shieldAnim.isActiveAndEnabled)
            {
                return "-";
            }
            var st = shieldAnim.GetCurrentAnimatorStateInfo(0);
            foreach (var n in new[] { "ShieldStart", "ShieldLoop", "ShieldHitted", "ShieldDestroy" })
            {
                if (st.IsName(n))
                {
                    return $"{n}@{st.normalizedTime:F2}";
                }
            }
            return st.shortNameHash.ToString();
        }

        /// <summary>The small sphere and its parts on, the hologram rings off (RaiseShield sets those).</summary>
        private void ShowSmall()
        {
            if (shieldSmall == null)
            {
                return;
            }
            shieldSmall.gameObject.SetActive(true);
            foreach (Transform c in shieldSmall)
            {
                c.gameObject.SetActive(c.name != "Shield Fx" || ShieldHolo);
            }
        }

        private static void SetActive(Transform t, bool on)
        {
            if (t != null)
            {
                t.gameObject.SetActive(on);
            }
        }

        /// <summary>
        /// Raises the shield when there is room to drink but no need to (the drink comes first when it is needed).
        /// Full strength only (half health and under, or revived), so the early fight stays fair. Not against a
        /// charge the player holds (answered as before: the charged attack would break it as it rose), nor
        /// while Yi holds his own (raising it would drop the charge).
        /// </summary>
        private bool RaisesShield(float dist, PlayerStateType ps)
        {
            if (shieldUp || !ShieldAllowed || Ease > 0f || IsThreat(ps) || dist < HealFar || ChargeShows(Player.i) || Player.i.IsCharging || Holding)
            {
                return false;
            }
            Think($"raise the shield at {dist:F0}");
            StartShield();
            return true;
        }

        private void StartShield()
        {
            SetMode(Mode.Shield);
            puppet.MoveScale = 0f;
            puppet.Play(ShieldClip);
        }

        /// <summary>The hack end clip: the shield comes up near its end; a hit before that (any mode change) stops it.</summary>
        private void StepShield()
        {
            var info = puppet.Animator.GetCurrentAnimatorStateInfo(0);
            float at = info.IsName(ShieldClip) ? info.normalizedTime * info.length : 0f;
            if (!shieldUp && at >= ShieldRaiseAt)
            {
                RaiseShield();
            }
            if (at >= ShieldClipEnd || modeTime > 1.6f)
            {
                if (!shieldUp)
                {
                    RaiseShield();
                }
                ToIdle(0.1f);
            }
        }

        private void RaiseShield()
        {
            if (shieldRoot == null)
            {
                return;
            }
            PlaySfx(ShieldUpSound);
            shieldUp = true;
            shieldUpAt = Time.time;
            // Switched on again each time: a break's clip leaves the sphere's node off
            ShowSmall();
            SetActive(shieldHolo, ShieldHolo);
            shieldRoot.transform.localScale = Vector3.zero;
            shieldRoot.SetActive(true);
            if (shieldAnim != null && shieldAnim.isActiveAndEnabled)
            {
                shieldAnim.Play("ShieldStart", 0, 0f);
            }
            Rec("SHIELD UP");
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} SHIELD UP");
        }

        /// <summary>Every frame: the grow in, and the shield's receivers off for a roll as the body's are.</summary>
        private void ShieldTick(bool open)
        {
            if (!shieldUp || shieldRoot == null)
            {
                return;
            }
            float t = (Time.time - shieldUpAt) / ShieldGrow;
            float s = t >= 1f ? 1f : t < 0.6f ? Mathf.Lerp(0f, 1.12f, t / 0.6f) : Mathf.Lerp(1.12f, 1f, (t - 0.6f) / 0.4f);
            shieldRoot.transform.localScale = new Vector3(s, s, 1f);
            // Yi's own parry and counter come first: while he guards, hits go past the shield to the body, where
            // TakeHit tries the guard before the shield
            bool on = open && !IsBlocking && !InCounterWindow;
            if (shieldCol != null && shieldCol.enabled != on)
            {
                shieldCol.enabled = on;
            }
        }

        /// <summary>Lowest alpha of the sphere and its glow: the game's loop fades the sphere to a thin rim
        /// (alpha 0.2), which in a fight at full screen is not seen; the loop's pulse stays above this.</summary>
        private const float ShieldSphereMinAlpha = 0.7f;
        private const float ShieldGlowMinAlpha = 0.1f;

        /// <summary>After the shield's animator: the sphere kept visible.</summary>
        private void ShieldLate()
        {
            if (!shieldUp)
            {
                return;
            }
            // Never left in the destroy state while up (it holds the sphere off): back to the loop
            if (shieldAnim != null && shieldAnim.isActiveAndEnabled && shieldAnim.GetCurrentAnimatorStateInfo(0).IsName("ShieldDestroy"))
            {
                Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} shield animator in ShieldDestroy while up: back to the loop");
                shieldAnim.Play("ShieldLoop", 0, 0f);
            }
            // Any clip that still switches the sphere's node off: on again while the shield is up
            if (shieldSmall != null && !shieldSmall.gameObject.activeSelf)
            {
                shieldReshown++;
                if (shieldReshown <= 3 || shieldReshown % 60 == 0)
                {
                    Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} shield sphere switched off in {ShieldStateName()}: on again ({shieldReshown})");
                }
                ShowSmall();
            }
            Floor(shieldSphere, ShieldSphereMinAlpha);
            Floor(shieldGlow, ShieldGlowMinAlpha);
        }

        private static void Floor(SpriteRenderer r, float min)
        {
            if (r != null && r.color.a < min)
            {
                var c = r.color;
                c.a = min;
                r.color = c;
            }
        }

        /// <summary>
        /// A hit on the shield, through its receivers (fromReceiver: the game played the hit's own effect and
        /// sound for the shield material) or one that came to the body while the shield was up.
        /// </summary>
        private void OnShieldHit(EffectHitData data, bool fromReceiver, bool breakerReceiver)
        {
            if (!shieldUp || data == null || data.dealer == null || mode == Mode.Dead)
            {
                return;
            }
            var dealer = data.dealer;
            if (GuardedSibling(dealer))
            {
                Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} shield ignores {dealer.name}: its attack was guarded");
                return;
            }
            if (breakerReceiver || IsShieldBreaker(dealer))
            {
                BreakShield(data);
                return;
            }
            if (!fromReceiver)
            {
                var router = shieldReceivers.FirstOrDefault(r => r.effectType != EffectType.ShieldBreak)?.GetComponentInChildren<EffectReceivedPlayerRouter>(true);
                if (router != null && router.isActiveAndEnabled)
                {
                    router.ReceivingEffect(data);
                }
            }
            // The hit pulse played as a state: the node's Hit trigger leads to ShieldDestroy (the player's copy
            // breaks at one hit), which switches the sphere off and holds there
            if (shieldAnim != null && shieldAnim.isActiveAndEnabled)
            {
                shieldAnim.Play("ShieldHitted", 0, 0f);
            }
            shieldFlasher?.BlinkHitColor();
            Rec("SHIELD BLOCK " + dealer.name);
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} SHIELD BLOCK {dealer.name} type={dealer.type} from={(fromReceiver ? "shield" : "body")} in {ModeName}");
        }

        /// <summary>The game's shield breakers: dealers of type ShieldBreak, and the attacks they come with (the
        /// charged attack's and the counter's other hit boxes, which reach the shield at the same time).</summary>
        private static bool IsShieldBreaker(EffectDealer d)
        {
            if ((d.type & EffectType.ShieldBreak) != 0)
            {
                return true;
            }
            var root = AttackRoot(d);
            return root != null && (root.name == "ChargedAttackFront" || root.name == "CounterAttack");
        }

        /// <summary>The attack a dealer belongs to: its node under the hit box manager, else its own root (a projectile).</summary>
        private static Transform AttackRoot(EffectDealer d)
        {
            for (var t = d.transform; t != null; t = t.parent)
            {
                if (t.parent != null && t.parent.name == "HitBoxManager")
                {
                    return t;
                }
            }
            return d.transform.root;
        }

        /// <summary>The hit box of the breaking attack that carries its damage (the ShieldBreak boxes of the
        /// charged attack and the counter carry little: 18).</summary>
        private static EffectDealer FullDealer(EffectDealer d)
        {
            var root = AttackRoot(d);
            if (root == null || (root.name != "ChargedAttackFront" && root.name != "CounterAttack"))
            {
                return d;
            }
            var dealers = root.GetComponentsInChildren<EffectDealer>(false).Where(x => x.isActiveAndEnabled && (x.type & EffectType.ShieldBreak) == 0 && (x.type & EffectType.PostureDecreaseEffect) != 0).ToList();
            // The big sword's box when it is on (爆劍玉 with chi), else the plain one
            return dealers.FirstOrDefault(x => x.name.Contains("蓄力斬")) ?? dealers.FirstOrDefault() ?? d;
        }

        private void BreakShield(EffectHitData data)
        {
            var dealer = data.dealer;
            var full = FullDealer(dealer);
            DropShield(true);
            Rec("SHIELD BREAK " + dealer.name);
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} SHIELD BREAK by {dealer.name} (damage from {full.name} {full.FinalValue:F0}) in {ModeName}");
            var receiver = hurtCol != null ? hurtCol.GetComponent<EffectReceiver>() : null;
            var hit = full == dealer || receiver == null ? data : new EffectHitData(full, receiver);
            // Past any parry: it has already landed on the shield
            TakeHit(hit, true);
            // The attack's other hit boxes reaching the body after the break are the same hit
            shieldBreakAttack = AttackRoot(dealer);
            shieldBreakUntil = Time.time + 0.4f;
        }

        /// <summary>The player's counter landed (no hit box reaches Yi: PlayerParryState has no monster bound).</summary>
        private void CounterBreaksShield()
        {
            if (!shieldUp)
            {
                return;
            }
            DropShield(true);
            Rec("SHIELD BREAK counter");
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} SHIELD BREAK by the player's counter in {ModeName}");
        }

        /// <summary>
        /// Yi's parry or counter took this attack: its other hit boxes (the charged attack's shield breaking
        /// box comes a frame after the sword) must not reach the shield as he comes out of the guard.
        /// </summary>
        private void NoteGuarded(EffectDealer d)
        {
            guardedAttack = AttackRoot(d);
            guardedUntil = Time.time + 0.4f;
        }

        private bool GuardedSibling(EffectDealer d)
        {
            return Time.time < guardedUntil && guardedAttack != null && AttackRoot(d) == guardedAttack;
        }

        /// <summary>A body hit already taken as the shield's break.</summary>
        private bool TakenAsBreak(EffectDealer d)
        {
            return Time.time < shieldBreakUntil && shieldBreakAttack != null && AttackRoot(d) == shieldBreakAttack;
        }

        private void DropShield(bool broken)
        {
            if (!shieldUp)
            {
                return;
            }
            shieldUp = false;
            if (broken && shieldBreakFx != null)
            {
                shieldBreakFx.PlayCustomObject();
            }
            if (shieldRoot != null)
            {
                shieldRoot.SetActive(false);
            }
            if (!broken)
            {
                Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} shield dropped");
            }
        }
    }
}
