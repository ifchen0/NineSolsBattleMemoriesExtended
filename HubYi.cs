using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using Random = UnityEngine.Random;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Prototype: a Yi boss spawned in the Battle Memories hub, built from scratch on a YiPuppet. The game's own
    /// damage parts are added to the puppet: damage dealers on the hit box objects the attack clips switch on (so
    /// hits land on the clips' own frames), a parriable attack effect owned by this boss (so the player's parry
    /// works as against a monster), and an effect receiver on the body for the player's sword.
    /// </summary>
    internal class HubYi : MonoBehaviour, IEffectOwner, IParriableOwner
    {
        internal static bool Enabled;
        internal static KeyCode SpawnKey = KeyCode.F9;
        internal static HubYi Current;
        internal const string HubScene = "VR_Challenge_Hub";

        private const float MaxHp = 1500f;
        private const float RunSpeed = 260f;
        private const float ComboRange = 60f;
        private const float ChargeRange = 120f;
        private const float ChargeTime = 0.9f;
        private const float StepTime = 0.1f;

        private enum Mode { Idle, Approach, Attack, ChargeUp, Hurt, Dead }

        private YiPuppet puppet;
        private Animator chargeFx;
        private readonly List<GameObject> parts = new List<GameObject>();
        private ParriableAttackEffect parriable;
        private Mode mode = Mode.Idle;
        private float modeTime;
        private float idleFor = 1f;
        private readonly Queue<string> queue = new Queue<string>();
        private string playing = "";
        private float hp = MaxHp;
        private bool chargedShown;
        private SpriteRenderer[] bodyRenderers;
        private UIBossHP hpUi;
        private float shownHp = MaxHp;
        private float stepFrom;
        private float stepTo;
        private float hurtVel;
        private string hurtAnim = "HurtNotMove";
        private static readonly Color Tint = new Color(0.8f, 0.68f, 1f);

        public AllianceType allianceType => AllianceType.Enemy;
        public ParriableAttackEffect GetParriable => parriable;
        public MonsterBase BindMonster => null;

        internal string ModeName => mode == Mode.Attack ? playing : mode.ToString();
        internal float Hp => hp;

        /// <summary>Spawns the boss at a world position, replacing the one already there.</summary>
        internal static HubYi Spawn(Vector3 position)
        {
            if (Current != null)
            {
                Destroy(Current.gameObject);
                Current = null;
            }
            var puppet = YiPuppet.Create(position);
            if (puppet == null)
            {
                return null;
            }
            puppet.gameObject.name = "HubYi";
            var boss = puppet.gameObject.AddComponent<HubYi>();
            boss.Build(puppet);
            Current = boss;
            return boss;
        }

        private void Build(YiPuppet p)
        {
            puppet = p;
            var rig = puppet.Animator.transform;
            puppet.MoveScale = 0f;

            var parryGo = new GameObject("YiParriable");
            parryGo.SetActive(false);
            parryGo.transform.SetParent(transform, false);
            parriable = parryGo.AddComponent<ParriableAttackEffect>();
            InitEvents(parriable);
            AccessTools.Field(typeof(ParriableAttackEffect), "_parriableOwner").SetValue(parriable, this);
            parryGo.SetActive(true);
            parts.Add(parryGo);

            AddDealer(rig, "HitBoxManager/AttackFront", 40f);
            AddDealer(rig, "HitBoxManager/Third Attack", 55f);
            AddDealer(rig, "HitBoxManager/ChargedAttackFront/Posture Decrease", 80f);
            AddHurtbox(rig, "Health(Don'tKey)");

            var player = Player.i;
            if (player != null && player.chargeAttackParticleAnim != null)
            {
                string path = RelPath(player.chargeAttackParticleAnim.transform, player.animator.transform);
                chargeFx = path == null ? null : rig.Find(path)?.GetComponent<Animator>();
                Plugin.Log.LogInfo($"[HubYi] charge effect animator {path ?? "(not under the sprite rig)"} found={chargeFx != null}");
            }
            var sprite = rig.Find("PlayerSprite");
            bodyRenderers = sprite != null ? sprite.GetComponentsInChildren<SpriteRenderer>(true) : new SpriteRenderer[0];
            ShowHpBar();
            Plugin.Log.LogInfo($"[HubYi] spawned at {transform.position} hp={hp}");
            ToIdle(1.0f);
        }

        /// <summary>
        /// A damage dealer that follows a hit box object of the rig: the attack clips switch that object on and
        /// off, so the dealer is live exactly on the clip's hit frames. Its collider copies the hit box's shape.
        /// </summary>
        private void AddDealer(Transform rig, string path, float damage)
        {
            var node = rig.Find(path);
            if (node == null)
            {
                Plugin.Log.LogWarning($"[HubYi] no hit box {path}");
                return;
            }
            var go = new GameObject("YiDamage");
            go.SetActive(false);
            go.layer = LayerMask.NameToLayer("EffectDealer");
            go.transform.SetParent(node, false);
            var col = CopyShape(node.GetComponent<Collider2D>(), go);
            AddBody(go);
            var ed = go.AddComponent<EffectDealer>();
            ed.type = EffectType.EnemyAttack;
            ed.groupTag = "";
            var dd = go.AddComponent<DamageDealer>();
            dd.damageAmount = damage;
            dd.type = DamageType.MonsterAttack;
            dd.parriable = true;
            dd.bindingParry = parriable;
            dd.effectDealer = ed;
            var td = go.AddComponent<TriggerDetector>();
            InitEvents(ed);
            InitEvents(dd);
            InitEvents(td);
            AccessTools.Field(typeof(EffectDealer), "_myCollider").SetValue(ed, col);
            // ICustomEffectDealer is internal to the game: build the array from the field's own type
            var customField = AccessTools.Field(typeof(EffectDealer), "customDealers");
            var custom = Array.CreateInstance(customField.FieldType.GetElementType(), 1);
            custom.SetValue(dd, 0);
            customField.SetValue(ed, custom);
            AccessTools.Field(typeof(EffectDealer), "valueProvider").SetValue(ed, dd);
            AccessTools.Field(typeof(EffectDealer), "fxTimingOverrider").SetValue(ed, dd);
            AccessTools.Field(typeof(DamageDealer), "_parriableOwner").SetValue(dd, this);
            AccessTools.Field(typeof(TriggerDetector), "myCollider").SetValue(td, col);
            AccessTools.Field(typeof(AbstractEmitter), "effectDealers").SetValue(td, new[] { ed });
            go.SetActive(true);
            parts.Add(go);
            Plugin.Log.LogInfo($"[HubYi] dealer on {path}: {Shape(col)} dmg={damage}");
        }

        /// <summary>The body's receiver for the player's sword (posture decrease effects).</summary>
        private void AddHurtbox(Transform rig, string path)
        {
            var node = rig.Find(path);
            if (node == null)
            {
                Plugin.Log.LogWarning($"[HubYi] no body collider {path}");
                return;
            }
            var go = new GameObject("YiHurtbox");
            go.SetActive(false);
            go.layer = LayerMask.NameToLayer("EffectReceiver");
            go.transform.SetParent(node, false);
            var col = CopyShape(node.GetComponent<Collider2D>(), go);
            AddBody(go);
            var er = go.AddComponent<EffectReceiver>();
            er.effectType = EffectType.PostureDecreaseEffect;
            er.groupTag = "";
            er.facingRule = FacingDetectionRule.IgnoreFacing;
            er.Owner = this;
            InitEvents(er);
            AccessTools.Field(typeof(EffectReceiver), "myCollider2D").SetValue(er, col);
            er.OnHitEnterEvent.AddListener(OnSwordHit);
            go.SetActive(true);
            parts.Add(go);
            Plugin.Log.LogInfo($"[HubYi] hurtbox on {path}: {Shape(col)}");
        }

        private static Collider2D CopyShape(Collider2D src, GameObject go)
        {
            if (src is PolygonCollider2D poly)
            {
                var c = go.AddComponent<PolygonCollider2D>();
                c.offset = poly.offset;
                c.pathCount = poly.pathCount;
                for (int i = 0; i < poly.pathCount; i++)
                {
                    c.SetPath(i, poly.GetPath(i));
                }
                c.isTrigger = true;
                return c;
            }
            var box = go.AddComponent<BoxCollider2D>();
            if (src is BoxCollider2D b)
            {
                box.size = b.size;
                box.offset = b.offset;
            }
            else
            {
                box.size = new Vector2(30f, 60f);
                box.offset = new Vector2(0f, 30f);
            }
            box.isTrigger = true;
            return box;
        }

        private static void AddBody(GameObject go)
        {
            var rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.useFullKinematicContacts = true;
            rb.simulated = true;
        }

        /// <summary>Components made by AddComponent can have null UnityEvent fields; the game expects them set.</summary>
        private static void InitEvents(Component c)
        {
            for (var t = c.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (typeof(UnityEventBase).IsAssignableFrom(f.FieldType) && !f.IsInitOnly && f.GetValue(c) == null && !f.FieldType.IsAbstract)
                    {
                        f.SetValue(c, Activator.CreateInstance(f.FieldType));
                    }
                }
            }
        }

        private void OnSwordHit(EffectHitData data)
        {
            if (mode == Mode.Dead || data == null || data.dealer == null)
            {
                return;
            }
            float dmg = data.dealer.FinalValue;
            hp = Mathf.Max(0f, hp - dmg);
            if (hpUi != null)
            {
                hpUi.animator.Play("Hurt", 0, 0f);
            }
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} HURT by {data.dealer.name} type={data.dealer.type} value={dmg:F1} hp={hp:F0}/{MaxHp:F0} in {ModeName}");
            if (hp <= 0f)
            {
                Die();
                return;
            }
            Hurt(data.dealer);
        }

        /// <summary>
        /// As Player.OnTakeDamage and PlayerHurtState: any hit interrupts, knocks back (120, or 200 for heavy
        /// attacks) and plays the hurt clip that fits the knock back speed; the speed then slides down with the
        /// player's ground friction, and the hurt ends when its clip is done and the slide has nearly stopped.
        /// </summary>
        private void Hurt(EffectDealer dealer)
        {
            var player = Player.i;
            float knock = (dealer.type & EffectType.HeavyAttack) != 0 ? 200f : 120f;
            float dir = player != null ? Mathf.Sign(transform.position.x - player.transform.position.x) : -puppet.Facing;
            hurtVel = dir * knock;
            queue.Clear();
            ChargeFx(false, false);
            ClearAttack();
            var stat = SingletonBehaviour<GameCore>.Instance.gameStat;
            hurtAnim = knock >= stat.playerKnockBackLarge ? "HurtLargeBackflip" : knock >= stat.playerKnockBackMedium ? "HurtOnGroundKnockBack" : "HurtNotMove";
            SetMode(Mode.Hurt);
            puppet.MoveScale = 1f;
            puppet.Play(hurtAnim);
        }

        /// <summary>Hit boxes and slash effects of an interrupted attack go off, as Player.ClearAttackFxs does.</summary>
        private void ClearAttack()
        {
            var rig = puppet.Animator.transform;
            foreach (var path in new[] { "HitBoxManager/AttackFront", "HitBoxManager/[Warning]AttackFront", "HitBoxManager/Third Attack", "HitBoxManager/ChargedAttackFront" })
            {
                var t = rig.Find(path);
                if (t != null)
                {
                    t.gameObject.SetActive(false);
                }
            }
            var fx = rig.Find("Effect_Attack");
            if (fx != null)
            {
                foreach (var f in fx.GetComponentsInChildren<FxPlayer>(true))
                {
                    f.ReturnAllEffect();
                }
            }
        }

        public void ParriedByPlayer(ParryResultData parryResult)
        {
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} PARRIED accurate={parryResult.isAccurate} countered={parryResult.isCountered} in {ModeName}");
        }

        private void Die()
        {
            SetMode(Mode.Dead);
            queue.Clear();
            ChargeFx(false, false);
            ClearAttack();
            puppet.MoveScale = 1f;
            puppet.Play("Death");
            foreach (var go in parts)
            {
                if (go != null)
                {
                    go.SetActive(false);
                }
            }
            if (hpUi != null)
            {
                hpUi.PlayHideHPAnimation();
                StartCoroutine(ReturnHpBar(hpUi, 1.5f));
                hpUi = null;
            }
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} defeated");
        }

        private void SetMode(Mode m)
        {
            if (m != mode)
            {
                Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} {ModeName} -> {(m == Mode.Attack ? "Attack" : m.ToString())}");
            }
            mode = m;
            modeTime = 0f;
        }

        private void ToIdle(float wait)
        {
            SetMode(Mode.Idle);
            idleFor = wait;
            puppet.MoveScale = 0f;
            puppet.Play("Idle");
        }

        private void Face(float dx)
        {
            if (Mathf.Abs(dx) > 1f)
            {
                puppet.Facing = dx > 0f ? 1 : -1;
            }
        }

        private void Decide(float dx)
        {
            float dist = Mathf.Abs(dx);
            if (dist > ComboRange && dist <= ChargeRange && Random.value < 0.45f)
            {
                StartCharge();
            }
            else if (dist > ComboRange)
            {
                SetMode(Mode.Approach);
                puppet.MoveScale = 0f;
                puppet.Play("Run");
            }
            else if (Random.value < 0.25f)
            {
                StartCharge();
            }
            else
            {
                float r = Random.value;
                int hits = r < 0.2f ? 1 : r < 0.5f ? 2 : 3;
                queue.Clear();
                foreach (var s in new[] { "Attack1", "Attack2", "Attack3" }.Take(hits))
                {
                    queue.Enqueue(s);
                }
                NextAttack();
            }
        }

        private void StartCharge()
        {
            SetMode(Mode.ChargeUp);
            puppet.MoveScale = 0f;
            puppet.Play("Idle");
            chargedShown = false;
            ChargeFx(true, false);
            queue.Clear();
            queue.Enqueue("AttackCharged");
        }

        private void NextAttack()
        {
            if (queue.Count == 0)
            {
                ToIdle(Random.Range(0.6f, 1.1f));
                return;
            }
            playing = queue.Dequeue();
            SetMode(Mode.Attack);
            // As PlayerAttackState scales the clips' root motion: standing attacks 0.55, charged attack 1
            puppet.MoveScale = playing == "AttackCharged" ? 1f : 0.55f;
            // A follow-up hit steps in when the last one pushed the player away (a parry knocks the player back)
            stepFrom = stepTo = transform.position.x;
            var p = Player.i;
            if (p != null && playing != "Attack1" && playing != "AttackCharged")
            {
                float dx = p.transform.position.x - transform.position.x;
                Face(dx);
                float gap = Mathf.Abs(dx) - ComboRange * 0.7f;
                if (gap > 0f)
                {
                    stepTo = stepFrom + Mathf.Sign(dx) * Mathf.Min(gap, 80f);
                }
            }
            foreach (var dd in GetComponentsInChildren<DamageDealer>(true))
            {
                dd.GlobalAttackDir = puppet.Facing;
            }
            puppet.Play(playing);
        }

        private void ChargeFx(bool charging, bool charged)
        {
            if (chargeFx == null)
            {
                return;
            }
            chargeFx.speed = 1f;
            chargeFx.SetBool("Charging", charging);
            chargeFx.SetBool("Charged", charged);
            chargeFx.SetBool("Released", !charging && !charged);
        }

        private void Update()
        {
            var player = Player.i;
            if (player == null || puppet == null || mode == Mode.Dead)
            {
                return;
            }
            modeTime += Time.deltaTime;
            float dx = player.transform.position.x - transform.position.x;
            switch (mode)
            {
                case Mode.Idle:
                    Face(dx);
                    if (modeTime >= idleFor)
                    {
                        Decide(dx);
                    }
                    break;
                case Mode.Approach:
                    Face(dx);
                    if (Mathf.Abs(dx) <= ComboRange || modeTime > 3f)
                    {
                        Decide(dx);
                        break;
                    }
                    transform.position += new Vector3(Mathf.Sign(dx) * RunSpeed * Time.deltaTime, 0f, 0f);
                    break;
                case Mode.ChargeUp:
                    Face(dx);
                    if (!chargedShown && modeTime >= ChargeTime * 0.6f)
                    {
                        chargedShown = true;
                        ChargeFx(false, true);
                    }
                    if (modeTime >= ChargeTime)
                    {
                        ChargeFx(false, false);
                        NextAttack();
                    }
                    break;
                case Mode.Attack:
                    if (stepTo != stepFrom && modeTime <= StepTime)
                    {
                        float x = Mathf.Lerp(stepFrom, stepTo, modeTime / StepTime);
                        transform.position = new Vector3(x + (transform.position.x - Mathf.Lerp(stepFrom, stepTo, Mathf.Max(0f, modeTime - Time.deltaTime) / StepTime)), transform.position.y, transform.position.z);
                    }
                    if (puppet.StateDone(playing) || modeTime > 2f)
                    {
                        NextAttack();
                    }
                    break;
                case Mode.Hurt:
                    {
                        var stat = player.statData;
                        hurtVel = Mathf.MoveTowards(hurtVel, 0f, stat.RunReduce.Value / 10f * stat.GroundAttackSlidingFriction * Time.deltaTime);
                        transform.position += new Vector3(hurtVel * Time.deltaTime, 0f, 0f);
                        if ((puppet.StateDone(hurtAnim) || modeTime > 3f) && Mathf.Abs(hurtVel) < 20f)
                        {
                            ToIdle(0.15f);
                        }
                    }
                    break;
            }
        }

        private void LateUpdate()
        {
            UpdateHpBar();
            // Clips animate the sprites' colours, so the tint goes back on after animation, keeping the alpha
            if (bodyRenderers == null)
            {
                return;
            }
            foreach (var r in bodyRenderers)
            {
                if (r != null)
                {
                    var c = r.color;
                    r.color = new Color(Tint.r, Tint.g, Tint.b, c.a);
                }
            }
        }

        /// <summary>
        /// Shows the game's own boss health bar. UIBossHP reads a monster's posture system, which this boss does
        /// not have, so it is left unbound and its bar widths, name and animations are driven from here.
        /// </summary>
        private void ShowHpBar()
        {
            try
            {
                var mgr = SingletonBehaviour<GameCore>.Instance.monsterHpUI;
                var po = SingletonBehaviour<PoolManager>.Instance.BorrowOrInstantiate(mgr.bossHP_Prefab, default(Vector3), default(Quaternion), mgr.bossHPRoot);
                po.transform.localPosition = Vector3.zero;
                hpUi = po.GetComponent<UIBossHP>();
                AccessTools.Field(typeof(UIBossHP), "CurrentBarWidth").SetValue(hpUi, hpUi.BarWidth);
                var nameText = AccessTools.Field(typeof(UIBossHP), "bossNameText").GetValue(hpUi);
                if (nameText != null)
                {
                    string lang = I2.Loc.LocalizationManager.CurrentLanguage ?? "";
                    AccessTools.Property(nameText.GetType(), "text").SetValue(nameText, lang.Contains("Chinese") ? "羿" : "Yi");
                }
                if (hpUi.LifeCircleList != null)
                {
                    foreach (var a in hpUi.LifeCircleList)
                    {
                        a.gameObject.SetActive(false);
                    }
                }
                shownHp = hp;
                UpdateHpBar();
                hpUi.PlayShowHPAnimation();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[HubYi] boss health bar not shown: {e.Message}");
                hpUi = null;
            }
        }

        private void UpdateHpBar()
        {
            if (hpUi == null)
            {
                return;
            }
            // The lost part shows a moment longer, as the game's bar does
            shownHp = Mathf.MoveTowards(shownHp, hp, MaxHp * 0.6f * Time.deltaTime);
            float w = hpUi.BarWidth;
            hpUi.bossSpriteRenderer.Width = hp / MaxHp * w;
            hpUi.internalInjurySpriteRenderer.Width = hp / MaxHp * w;
            hpUi.decreasingHPSpriteRenderer.Width = shownHp / MaxHp * w;
        }

        private static IEnumerator ReturnHpBar(UIBossHP ui, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (ui != null)
            {
                ui.GetComponent<PoolObject>()?.ReturnToPool();
            }
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
            if (hpUi != null)
            {
                hpUi.GetComponent<PoolObject>()?.ReturnToPool();
                hpUi = null;
            }
        }

        private static string RelPath(Transform t, Transform root)
        {
            var names = new List<string>();
            for (var x = t; x != null; x = x.parent)
            {
                if (x == root)
                {
                    names.Reverse();
                    return string.Join("/", names);
                }
                names.Add(x.name);
            }
            return null;
        }

        private static string Shape(Collider2D c)
        {
            var s = c.transform.lossyScale;
            if (c is BoxCollider2D b)
            {
                return $"box size={b.size} offset={b.offset} lossyScale=({s.x:F2},{s.y:F2})";
            }
            return $"{c.GetType().Name} offset={c.offset} lossyScale=({s.x:F2},{s.y:F2})";
        }

        /// <summary>Spawns the boss with a key in the hub.</summary>
        internal class Spawner : MonoBehaviour
        {
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern short GetAsyncKeyState(int vKey);

            private bool wasDown;

            private void Start()
            {
                Plugin.Log.LogInfo($"[HubYi] spawner ready, key {SpawnKey}");
            }

            private void Update()
            {
                bool unityDown = false;
                try
                {
                    unityDown = Input.GetKeyDown(SpawnKey);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"[HubYi] Unity input: {e.Message}");
                    enabled = false;
                    return;
                }
                // Fallback on the keyboard state itself, in case the game's input setup hides the key from Unity
                bool down = Application.isFocused && (GetAsyncKeyState(VirtualKey(SpawnKey)) & 0x8000) != 0;
                bool pressed = unityDown || (down && !wasDown);
                wasDown = down;
                if (!pressed)
                {
                    return;
                }
                bool core = SingletonBehaviour<GameCore>.IsAvailable();
                string scene = core && SingletonBehaviour<GameCore>.Instance.gameLevel != null ? SingletonBehaviour<GameCore>.Instance.gameLevel.gameObject.scene.name : "-";
                Plugin.Log.LogInfo($"[HubYi] {SpawnKey} pressed (unity={unityDown}) scene={scene} player={(Player.i != null)}");
                if (!InHub())
                {
                    return;
                }
                var player = Player.i;
                Spawn(player.transform.position + new Vector3(200f * (player.Facing == Facings.Left ? -1f : 1f), 0f, 0f));
            }

            /// <summary>Windows virtual key code of a Unity key code (function keys, letters, digits).</summary>
            private static int VirtualKey(KeyCode k)
            {
                if (k >= KeyCode.F1 && k <= KeyCode.F15)
                {
                    return 0x70 + (k - KeyCode.F1);
                }
                if (k >= KeyCode.A && k <= KeyCode.Z)
                {
                    return 0x41 + (k - KeyCode.A);
                }
                if (k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9)
                {
                    return 0x30 + (k - KeyCode.Alpha0);
                }
                return 0x78;
            }
        }

        internal static bool InHub()
        {
            return SingletonBehaviour<GameCore>.IsAvailable()
                && SingletonBehaviour<GameCore>.Instance.gameLevel != null
                && SingletonBehaviour<GameCore>.Instance.gameLevel.gameObject.scene.name == HubScene
                && Player.i != null;
        }

        [HarmonyPatch(typeof(PlayerHealth), nameof(PlayerHealth.ReceiveDamage))]
        private static class ReceiveDamagePatch
        {
            /// <summary>The game applies damage a few frames after the hit; none lands once the boss is down.</summary>
            private static bool Prefix(PlayerHealth __instance, DamageDealer damageDealer, out float __state, ref bool __result)
            {
                __state = __instance.currentValue;
                if (damageDealer != null && Current != null && Current.mode == Mode.Dead && damageDealer.transform.IsChildOf(Current.transform))
                {
                    __result = false;
                    return false;
                }
                return true;
            }

            private static void Postfix(PlayerHealth __instance, DamageDealer damageDealer, bool __result, float __state)
            {
                if (damageDealer == null || Current == null || !damageDealer.transform.IsChildOf(Current.transform))
                {
                    return;
                }
                Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} HIT player dmg={__state - __instance.currentValue:F0} taken={__result} in {Current.ModeName} pstate={Player.i.CurrentStateType}");
            }
        }

        /// <summary>
        /// Auto test: the boss fights an idle player, then a player who parries everything, then a player who
        /// keeps attacking (and parrying), with the log and a few screenshots.
        /// </summary>
        internal static IEnumerator RunTest(UnityEngine.Object invincibleVoter)
        {
            var player = Player.i;
            if (player == null)
            {
                yield break;
            }
            var boss = Spawn(player.transform.position + new Vector3(200f, 0f, 0f));
            if (boss == null)
            {
                yield break;
            }
            var parry = player.FindState(PlayerStateType.Parry) as PlayerParryState;
            bool oldAuto = parry != null && parry.AutoParry;
            player.health.RemoveInvincible(invincibleVoter);
            int shots = 0;
            string lastMode = "";
            foreach (var (phase, seconds) in new[] { ("idle", 10f), ("parry", 10f), ("attack", 12f), ("kill", 6f) })
            {
                Plugin.Log.LogInfo($"[HubYi] ===== test phase {phase}");
                if (phase == "kill")
                {
                    boss.hp = 100f;
                    AttackAnalyzer.Shot("hubyi_bar");
                    boss.StartCoroutine(ShotLater("hubyi_end", 2.5f));
                }
                if (parry != null)
                {
                    parry.AutoParry = phase != "idle";
                }
                float t0 = Time.time;
                float nextSwing = 0f;
                while (Time.time - t0 < seconds && Current == boss && !(phase == "kill" && boss.mode == Mode.Dead && Time.time - t0 > 3f))
                {
                    yield return null;
                    if (player.health.currentValue < player.health.maxHealth.Value * 0.5f)
                    {
                        player.health.GainFull();
                    }
                    float dx = boss.transform.position.x - player.transform.position.x;
                    if (phase != "idle" && player.CurrentStateType == PlayerStateType.Normal)
                    {
                        var want = dx >= 0f ? Facings.Right : Facings.Left;
                        if (player.Facing != want)
                        {
                            player.Facing = want;
                        }
                    }
                    if ((phase == "attack" || phase == "kill") && Time.time >= nextSwing && player.CurrentStateType == PlayerStateType.Normal && Mathf.Abs(dx) < 70f)
                    {
                        nextSwing = Time.time + 0.45f;
                        player.ChangeState(PlayerStateType.Attack, true);
                    }
                    string m = boss.ModeName;
                    if (m != lastMode)
                    {
                        lastMode = m;
                        if (shots < 8 && (m.StartsWith("Attack") || m == "ChargeUp"))
                        {
                            shots++;
                            boss.StartCoroutine(ShotLater($"hubyi_{shots}_{m}", m == "AttackCharged" ? 0.25f : m == "ChargeUp" ? 0.7f : 0.1f));
                        }
                    }
                }
            }
            if (parry != null)
            {
                parry.AutoParry = oldAuto;
            }
            player.health.BecomeInvincible(invincibleVoter);
            Plugin.Log.LogInfo($"[HubYi] ===== test done hp={(Current != null ? Current.hp : -1f):F0}");
            if (Current != null)
            {
                Destroy(Current.gameObject);
            }
        }

        private static IEnumerator ShotLater(string name, float delay)
        {
            yield return new WaitForSeconds(delay);
            AttackAnalyzer.Shot(name);
        }
    }
}
