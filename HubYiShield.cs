using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Yi's shield, a move the player never had: the game's monster shield (the sphere Jiequan wears, a copy of
    /// the player's unused 無懼玉 node) raised with the hack end clip when Yi has room to drink but no need to.
    /// While it is up only the game's shield breakers get through (the charged attack, 穿雲箭 Lv2/Lv3, the
    /// counter's strike): they break it and hurt as they would; every other hit only clinks on it.
    /// The shield is a state of Yi's, not a target of its own: the sphere is only drawn, every hit comes to his
    /// body, and TakeHit tries his parry and counter first, then the shield, then the hurt.
    /// </summary>
    internal partial class HubYi
    {
        /// <summary>The copy of the player's shield node, under Yi's rig (renamed, so no clip keys it off).</summary>
        private GameObject shieldRoot;
        private Animator shieldAnim;
        private FxPlayer shieldBreakFx;
        private SpriteFlasher shieldFlasher;
        private Transform shieldHolo;
        private SpriteRenderer shieldSphere;
        private SpriteRenderer shieldGlow;

        /// <summary>
        /// The copy's sword receiver, switched off: its shield material tags and hit router play the clink
        /// (effect and sound) for a hit that came to the body.
        /// </summary>
        private EffectReceiver shieldClink;
        private EffectReceivedPlayerRouter shieldClinkRouter;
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
        private bool ShieldAllowed => shieldRoot != null && (testPick == "shield" || (!NoShield && caseEvents == null));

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
            // The player's copy stands for the player: no ability checker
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
            // Nothing of the copy takes hits: no collider, no receiver on
            foreach (var col in go.GetComponentsInChildren<Collider2D>(true))
            {
                col.enabled = false;
            }
            foreach (var r in go.GetComponentsInChildren<EffectReceiver>(true))
            {
                r.enabled = false;
                if (r.effectType != EffectType.ShieldBreak && shieldClink == null)
                {
                    shieldClink = r;
                }
            }
            shieldClinkRouter = shieldClink != null ? shieldClink.GetComponentInChildren<EffectReceivedPlayerRouter>(true) : null;
            AutoAttributeManager.AutoReferenceAllChildren(go);
            puppet.HookSound(go);
            // The node's own raising sound stays silent on the copy: played by code in RaiseShield instead
            foreach (var sp in go.GetComponentsInChildren<SoundPlayer>(true).Where(x => x.SoundName == ShieldUpSound))
            {
                Destroy(sp);
            }
            shieldRoot = go;
            parts.Add(go);
            Plugin.Log.LogInfo($"[HubYi] shield built: clink={(shieldClink != null ? shieldClink.name : "none")} router={shieldClinkRouter != null} breakFx={shieldBreakFx != null} flasher={shieldFlasher != null} holo={shieldHolo != null}");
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
        /// A charge the player holds stops the raise only this close: the charged attack's reach (200) and the
        /// ground the player covers in the 0.8 s the raise takes. Farther out the shield is up before the charge
        /// can reach it (play: a player charging while backing off never saw the shield).
        /// </summary>
        private const float ShieldChargeNear = 300f;

        /// <summary>
        /// The least chi the shield is raised with. Coming up it takes all there is, not only this: his chi moves
        /// cost one or two, so any left over would let him go straight from the shield into one.
        /// </summary>
        private const float ShieldChi = 1f;

        /// <summary>The last refusal logged and when, so a run of idle decisions logs it once.</summary>
        private string shieldNoWhy;
        private float shieldNoAt = -1f;

        /// <summary>
        /// Raises the shield when there is room to drink but no need to (the drink comes first when it is needed).
        /// Full strength only (half health and under, revived, or the potions all drunk), so the early fight
        /// stays fair. Not against a charge the player holds near enough to break
        /// it as it rose, nor while Yi holds his own (raising it would drop the charge), nor without chi.
        /// </summary>
        private bool RaisesShield(float dist, PlayerStateType ps)
        {
            if (shieldUp || !ShieldAllowed || Ease > 0f || dist < HealFar)
            {
                return false;
            }
            bool charging = ChargeShows(Player.i) || Player.i.IsCharging;
            string why = IsThreat(ps) ? $"player in {ps}"
                : charging && dist < ShieldChargeNear ? "player charging"
                : Holding ? "own charge held"
                : HomingOut ? "a homing arrow is out"
                : chi < ShieldChi ? "no chi"
                : null;
            if (why != null)
            {
                // Logged once per reason and second: the decisions come every tenth of a second at the stand
                if (why != shieldNoWhy || Time.time - shieldNoAt >= 1f)
                {
                    Think($"no shield at {dist:F0}: {why}");
                    shieldNoWhy = why;
                    shieldNoAt = Time.time;
                }
                return false;
            }
            Think($"raise the shield at {dist:F0} (chi {chi:F0}){(charging ? " (player charging, out of reach)" : "")}");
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
            // Paid as it comes up: a raise that was stopped costs no chi
            float spent = chi;
            chi = 0f;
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
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} SHIELD UP (chi {spent:F0} spent)");
        }

        /// <summary>Every frame: the grow in.</summary>
        private void ShieldTick()
        {
            if (!shieldUp || shieldRoot == null)
            {
                return;
            }
            float t = (Time.time - shieldUpAt) / ShieldGrow;
            float s = t >= 1f ? 1f : t < 0.6f ? Mathf.Lerp(0f, 1.12f, t / 0.6f) : Mathf.Lerp(1.12f, 1f, (t - 0.6f) / 0.4f);
            shieldRoot.transform.localScale = new Vector3(s, s, 1f);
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
            // A clip of the node's that switches the sphere off (ShieldDestroy does) never hides a shield that is up
            if (shieldSmall != null && !shieldSmall.gameObject.activeSelf)
            {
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

        /// <summary>A hit that came past Yi's guard while the shield was up: the break, or a clink.</summary>
        private void OnShieldHit(EffectHitData data)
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
            if (IsShieldBreaker(dealer))
            {
                BreakShield(data);
                return;
            }
            // The game's clink for the shield material, placed where the hit met the body
            if (shieldClink != null && shieldClinkRouter != null && shieldClinkRouter.isActiveAndEnabled)
            {
                if (hurtCol != null)
                {
                    shieldClink.SetCollider2D(hurtCol);
                }
                shieldClinkRouter.ReceivingEffect(new EffectHitData(dealer, shieldClink));
            }
            // The hit pulse played as a state: the node's Hit trigger leads to ShieldDestroy (the player's copy
            // breaks at one hit), which switches the sphere off and holds there
            if (shieldAnim != null && shieldAnim.isActiveAndEnabled)
            {
                shieldAnim.Play("ShieldHitted", 0, 0f);
            }
            shieldFlasher?.BlinkHitColor();
            Rec("SHIELD BLOCK " + dealer.name);
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} SHIELD BLOCK {dealer.name} type={dealer.type} in {ModeName}");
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
        /// box comes a frame after the sword) must not break the shield as he comes out of the guard.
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

        /// <summary>
        /// The talisman does not stick through the shield, and clinks on it: Yi's talisman receiver is apart from
        /// his body's, so the palm never comes to TakeHit.
        /// </summary>
        private bool ShieldStopsTalisman(EffectHitData data)
        {
            if (!shieldUp)
            {
                return false;
            }
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} shield stops the player's talisman sticking");
            OnShieldHit(data);
            return true;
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
