using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MonsterLove.StateMachine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Prototype (debug option): turns the Eigong fight into a fight against Yi. Eigong's MonsterBase stays as the
    /// shell (health, hurtboxes, death) but is hidden and his AI is stopped; a copy of the player's sprite rig
    /// (the puppet) plays Yi's own animation clips, and copies of Eigong's damage areas are pulsed at the hit
    /// frames of those clips (their AttackTest animation events).
    /// </summary>
    internal class YiBoss : MonoBehaviour
    {
        internal static bool Enabled;
        internal const string SceneName = "A11_S0_Boss_YiGung";

        /// <summary>Name of the move and step being played, for FightTrace.</summary>
        internal static string CurrentMove = "";
        internal static MonsterBase Boss;

        private MonsterBase boss;
        private FSMStateMachineRunner runner;
        private Animator bossAnimator;
        private GameObject puppet;
        private Animator puppetAnimator;
        private SpriteRenderer[] puppetRenderers;
        private Color tint = Color.white;
        private readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
        private PlayableGraph graph;
        private AnimationPlayableOutput output;
        private AnimationClipPlayable current;
        private float rightSign = 1f;
        private float puppetScaleX = 1f;
        private Vector3 puppetLocalPos;
        private GameObject hitNormal;
        private GameObject hitDanger;
        private Vector2 frontSize = new Vector2(200f, 120f);
        private Vector2 frontOffset = new Vector2(100f, 60f);
        private float posX;
        private float groundY;
        private int facing = 1;
        private bool dead;
        private int shots;

        private void Update()
        {
            if (!Enabled || boss != null || !TeleportTabUnlock.InMemoryMode)
            {
                return;
            }
            var b = Object.FindObjectsOfType<MonsterBase>()
                .FirstOrDefault(m => m.gameObject.scene.name == SceneName && m.monsterStat != null
                    && m.monsterStat.monsterLevel >= MonsterLevel.Boss && !m.IsDead());
            if (b == null || Player.i == null)
            {
                return;
            }
            // Wait until the fight has started (the intro cutscene hands over to an attack or engaging state)
            var s = b.CurrentState;
            if (s < MonsterBase.States.AttackPrepose && s != MonsterBase.States.Engaging)
            {
                return;
            }
            Convert(b);
        }

        private void Convert(MonsterBase b)
        {
            boss = b;
            CurrentMove = "";
            Boss = b;
            dead = false;
            shots = 0;
            runner = b.GetComponentInChildren<FSMStateMachineRunner>(true) ?? b.GetComponentInParent<FSMStateMachineRunner>();
            bossAnimator = b.animator;
            Plugin.Log.LogInfo($"[YiBoss] converting {b.name} state={b.CurrentState} runner={(runner != null ? runner.name : "-")} animator={(bossAnimator != null ? bossAnimator.name : "-")}");

            // Put Eigong in a neutral state, then stop his AI and his animation
            b.ChangeStateIfValid(MonsterBase.States.Engaging);
            if (runner != null)
            {
                runner.enabled = false;
            }
            if (bossAnimator != null)
            {
                bossAnimator.enabled = false;
                foreach (var r in bossAnimator.GetComponentsInChildren<Renderer>(true))
                {
                    r.forceRenderingOff = true;
                }
            }

            var root = b.transform;
            posX = root.position.x;
            groundY = root.position.y;
            BuildHitAreas(b);
            BuildPuppet(b);
            StartCoroutine(Brain());
        }

        /// <summary>
        /// Copies Eigong's sword damage areas (normal parriable and the unparriable explode), so their damage and
        /// parry settings are the game's own; the originals are switched off.
        /// </summary>
        private void BuildHitAreas(MonsterBase b)
        {
            var areas = b.GetComponentsInChildren<DamageDealer>(true).ToList();
            foreach (var d in areas)
            {
                Plugin.Log.LogInfo($"[YiBoss] dealer {Path(d.transform, b.transform)} dmg={d.DamageAmount:F0} parriable={d.parriable} active={d.gameObject.activeSelf} "
                    + "components: " + string.Join(",", d.GetComponents<Component>().Select(c => c.GetType().Name))
                    + " colliders: " + string.Join(",", d.GetComponentsInChildren<Collider2D>(true).Select(c => c.GetType().Name + (c is BoxCollider2D bc ? $"{bc.size}" : ""))));
            }
            var normal = areas.FirstOrDefault(d => d.name == "DamageArea");
            var danger = areas.FirstOrDefault(d => d.name == "DamageArea Danger");
            hitNormal = CloneArea(normal, "YiHit Normal");
            hitDanger = CloneArea(danger, "YiHit Danger");
            foreach (var d in areas)
            {
                d.gameObject.SetActive(false);
            }
            // The player's own front attack box gives Yi's reach
            var events = Player.i.GetComponentInChildren<PlayerAnimatorEvents>(true);
            var box = events != null && events.attackHitBoxManager != null && events.attackHitBoxManager.attackFront != null
                ? events.attackHitBoxManager.attackFront.hitBoxCollider2D : null;
            if (box != null)
            {
                var bounds = box.bounds;
                frontSize = bounds.size;
                float dir = Player.i.Facing == Facings.Right ? 1f : -1f;
                frontOffset = new Vector2((bounds.center.x - Player.i.transform.position.x) * dir, bounds.center.y - Player.i.transform.position.y);
            }
            Plugin.Log.LogInfo($"[YiBoss] front box size={frontSize} offset={frontOffset}");
        }

        private GameObject CloneArea(DamageDealer source, string name)
        {
            if (source == null)
            {
                Plugin.Log.LogWarning($"[YiBoss] no source for {name}");
                return null;
            }
            var parent = source.transform.parent;
            parent.gameObject.SetActive(true);
            var go = Instantiate(source.gameObject, parent);
            go.name = name;
            go.SetActive(false);
            AutoAttributeManager.AutoReferenceAllChildren(go);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m.GetType().Name == "Collider2DPosAlign"))
            {
                mb.enabled = false;
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.forceRenderingOff = true;
            }
            return go;
        }

        private void BuildPuppet(MonsterBase b)
        {
            var src = Player.i.animator;
            var holder = new GameObject("YiPuppetHolder");
            holder.SetActive(false);
            puppet = Instantiate(src.gameObject, holder.transform);
            puppet.name = "YiPuppet";
            int removed = 0;
            // Strip every script while the copy is inactive, so none of the player's scripts wake up
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (var mb in puppet.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    try
                    {
                        DestroyImmediate(mb);
                        removed++;
                    }
                    catch
                    {
                    }
                }
            }
            foreach (var c in puppet.GetComponentsInChildren<Collider2D>(true))
            {
                c.enabled = false;
            }
            puppetAnimator = puppet.GetComponent<Animator>();
            puppetAnimator.applyRootMotion = false;
            puppetAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            clips.Clear();
            foreach (var c in puppetAnimator.runtimeAnimatorController.animationClips.Where(c => c != null))
            {
                clips[c.name] = c;
            }

            // Which world scale sign makes the sprite face right
            rightSign = Mathf.Sign(src.transform.lossyScale.x) * (Player.i.Facing == Facings.Right ? 1f : -1f);
            puppetScaleX = Mathf.Abs(src.transform.localScale.x);
            puppetLocalPos = src.transform.position - Player.i.transform.position;

            puppet.transform.SetParent(b.transform, false);
            Destroy(holder);
            puppet.SetActive(true);
            for (int i = 0; i < src.parameterCount; i++)
            {
                var p = src.GetParameter(i);
                switch (p.type)
                {
                    case AnimatorControllerParameterType.Bool:
                        puppetAnimator.SetBool(p.nameHash, src.GetBool(p.nameHash));
                        break;
                    case AnimatorControllerParameterType.Float:
                        puppetAnimator.SetFloat(p.nameHash, src.GetFloat(p.nameHash));
                        break;
                    case AnimatorControllerParameterType.Int:
                        puppetAnimator.SetInteger(p.nameHash, src.GetInteger(p.nameHash));
                        break;
                }
            }
            puppetRenderers = puppet.GetComponentsInChildren<SpriteRenderer>(true);
            foreach (var r in puppetRenderers.Take(6))
            {
                var m = r.sharedMaterial;
                Plugin.Log.LogInfo($"[YiBoss] renderer {r.name} color={r.color} shader={(m != null ? m.shader.name : "-")} hasColor={(m != null && m.HasProperty("_Color"))}");
            }
            puppetAnimator.runtimeAnimatorController = null;
            graph = PlayableGraph.Create("YiPuppet");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            output = AnimationPlayableOutput.Create(graph, "Yi", puppetAnimator);
            graph.Play();
            Tint(new Color(0.75f, 0.6f, 0.95f));
            Plugin.Log.LogInfo($"[YiBoss] puppet built: removed {removed} scripts, renderers={puppetRenderers.Length} params="
                + string.Join(",", Enumerable.Range(0, src.parameterCount).Select(i => src.GetParameter(i)).Select(p => $"{p.name}:{p.type}"))
                + $" rightSign={rightSign} scale={puppetScaleX} offset={puppetLocalPos}");
            foreach (var clip in new[] { "Idle", "Run", "Attack", "Attack2", "Attack3", "AttackCharged", "DashRollDodge", "Die", "HurtNotMove" })
            {
                var c = Clip(clip);
                Plugin.Log.LogInfo($"[YiBoss] clip {clip}: length={(c != null ? c.length : -1f):F2} "
                    + $"events={(c != null ? string.Join(",", c.events.Select(e => $"{e.functionName}@{e.time:F2}({e.intParameter}/{e.stringParameter})")) : "-")}");
            }
        }

        private void Tint(Color c)
        {
            tint = c;
        }

        /// <summary>
        /// Clips animate the sprites' colours, so the tint is put back every frame after animation, keeping the
        /// animated alpha.
        /// </summary>
        private void ApplyTint()
        {
            if (puppetRenderers == null)
            {
                return;
            }
            foreach (var r in puppetRenderers)
            {
                if (r != null)
                {
                    r.color = new Color(tint.r, tint.g, tint.b, r.color.a);
                }
            }
        }

        private AnimationClip Clip(string name) => clips.TryGetValue(name, out var c) ? c : null;

        private void LateUpdate()
        {
            if (boss == null || puppet == null)
            {
                return;
            }
            // Eigong's body (and his hurtboxes) follows the puppet
            boss.transform.position = new Vector3(posX, groundY, boss.transform.position.z);
            float parentSign = Mathf.Sign(boss.transform.lossyScale.x);
            puppet.transform.localScale = new Vector3(puppetScaleX * facing * rightSign * parentSign, puppet.transform.localScale.y, puppet.transform.localScale.z);
            puppet.transform.position = new Vector3(posX + puppetLocalPos.x * facing, groundY + puppetLocalPos.y, boss.transform.position.z + puppetLocalPos.z);
            ApplyTint();
            if (!dead && boss.IsDead())
            {
                Die();
            }
        }

        private void Die()
        {
            dead = true;
            StopAllCoroutines();
            CurrentMove = "dead";
            Plugin.Log.LogInfo("[YiBoss] boss died, handing back to the game");
            Play("Die");
            if (runner != null)
            {
                runner.enabled = true;
            }
            if (bossAnimator != null)
            {
                bossAnimator.enabled = true;
            }
        }

        /// <summary>
        /// Plays a clip straight through a playable graph: the player's controller is not used, as its state
        /// names do not all match the clip names.
        /// </summary>
        private void Play(string clip, float speed = 1f)
        {
            var c = Clip(clip);
            if (c == null)
            {
                Plugin.Log.LogWarning($"[YiBoss] no clip {clip}");
                return;
            }
            if (current.IsValid())
            {
                current.Destroy();
            }
            current = AnimationClipPlayable.Create(graph, c);
            current.SetTime(0);
            current.SetSpeed(speed);
            output.SetSourcePlayable(current);
        }

        private void SetSpeed(float speed)
        {
            if (current.IsValid())
            {
                current.SetSpeed(speed);
            }
        }

        private void OnDestroy()
        {
            if (graph.IsValid())
            {
                graph.Destroy();
            }
        }

        private void FacePlayer()
        {
            facing = Player.i.transform.position.x >= posX ? 1 : -1;
            // Turn the shell too: its scale gives the damage areas their attack direction (parry facing check)
            boss.FacePlayer();
        }

        private float DistToPlayer => Mathf.Abs(Player.i.transform.position.x - posX);

        private IEnumerator Brain()
        {
            yield return null;
            var moves = new System.Func<IEnumerator>[] { Combo, DashSlash, RedCharged };
            int last = -1;
            while (!dead)
            {
                CurrentMove = "idle";
                FacePlayer();
                Play("Idle");
                yield return Wait(Random.Range(0.6f, 1.0f));
                // Close in
                CurrentMove = "run";
                Play("Run");
                float t = 0f;
                while (DistToPlayer > 160f && t < 2.5f)
                {
                    FacePlayer();
                    posX += facing * 380f * Time.deltaTime;
                    t += Time.deltaTime;
                    yield return null;
                }
                int pick;
                do
                {
                    pick = Random.Range(0, moves.Length);
                }
                while (pick == last && moves.Length > 1);
                last = pick;
                FacePlayer();
                yield return moves[pick]();
            }
        }

        private IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end)
            {
                yield return null;
            }
        }

        /// <summary>
        /// Freezes the first frame of a clip as the wind-up, then plays it, moving forward and pulsing the damage
        /// area at the clip's AttackTest events (or at 40% of the clip when it has none).
        /// </summary>
        private IEnumerator Step(string move, string clip, float windup, GameObject hit, float moveSpeed, float boxScale = 1f, bool danger = false)
        {
            CurrentMove = $"{move}/{clip}";
            var c = Clip(clip);
            float length = c != null ? c.length : 0.5f;
            var hitTimes = c != null ? c.events.Where(e => e.functionName == "AttackTest").Select(e => e.time).ToList() : new List<float>();
            if (hit != null && hitTimes.Count == 0)
            {
                hitTimes.Add(length * 0.4f);
            }
            Plugin.Log.LogInfo($"[YiBoss] {Time.time:F2} {CurrentMove} windup={windup:F2} length={length:F2} hits@{string.Join(",", hitTimes.Select(h => h.ToString("F2")))} dist={DistToPlayer:F0}");
            if (windup > 0f)
            {
                Play(clip, 0f);
                if (danger)
                {
                    Tint(new Color(1f, 0.25f, 0.25f));
                }
                Shot(move);
                yield return Wait(windup);
            }
            Play(clip);
            float t = 0f;
            int next = 0;
            while (t < length)
            {
                if (DistToPlayer > 90f)
                {
                    posX += facing * moveSpeed * Time.deltaTime;
                }
                if (next < hitTimes.Count && t >= hitTimes[next])
                {
                    next++;
                    if (hit != null)
                    {
                        StartCoroutine(Pulse(hit, boxScale));
                    }
                }
                t += Time.deltaTime;
                yield return null;
            }
            if (danger)
            {
                Tint(new Color(0.75f, 0.6f, 0.95f));
            }
        }

        private IEnumerator Pulse(GameObject hit, float boxScale)
        {
            var size = frontSize * boxScale;
            // The area sits on Yi's body and reaches forward by its collider offset: the parry check takes the
            // direction from the area's position to the player, so the area must not end up behind the player
            hit.transform.position = new Vector3(posX, groundY, hit.transform.position.z);
            hit.transform.rotation = Quaternion.identity;
            var ls = hit.transform.lossyScale;
            var offset = new Vector2(frontOffset.x * facing * boxScale / NonZero(ls.x), frontOffset.y / NonZero(ls.y));
            foreach (var col in hit.GetComponentsInChildren<Collider2D>(true))
            {
                col.offset = col.transform == hit.transform ? offset : Vector2.zero;
                if (col is BoxCollider2D bc)
                {
                    bc.size = new Vector2(size.x / Mathf.Max(0.001f, Mathf.Abs(ls.x)), size.y / Mathf.Max(0.001f, Mathf.Abs(ls.y)));
                }
                else if (col is CircleCollider2D cc)
                {
                    cc.radius = Mathf.Max(size.x, size.y) * 0.5f / Mathf.Max(0.001f, Mathf.Abs(ls.x));
                }
                else if (col is PolygonCollider2D pc)
                {
                    float hx = size.x * 0.5f / Mathf.Max(0.001f, Mathf.Abs(ls.x));
                    float hy = size.y * 0.5f / Mathf.Max(0.001f, Mathf.Abs(ls.y));
                    pc.pathCount = 1;
                    pc.SetPath(0, new[] { new Vector2(-hx, -hy), new Vector2(hx, -hy), new Vector2(hx, hy), new Vector2(-hx, hy) });
                }
                col.enabled = true;
            }
            hit.SetActive(true);
            yield return Wait(0.12f);
            hit.SetActive(false);
        }

        private static float NonZero(float v) => Mathf.Abs(v) < 0.001f ? 0.001f : v;

        private IEnumerator Combo()
        {
            yield return Step("Combo", "Attack", 0.4f, hitNormal, 40f);
            yield return Step("Combo", "Attack2", 0f, hitNormal, 40f);
            yield return Step("Combo", "Attack3", 0f, hitNormal, 60f);
        }

        private IEnumerator DashSlash()
        {
            yield return Step("DashSlash", "DashRollDodge", 0.35f, null, 0f);
            // Dash to just in front of the player
            CurrentMove = "DashSlash/dash";
            Play("DashRollDodge");
            float t = 0f;
            while (t < 0.27f && DistToPlayer > 90f)
            {
                posX += facing * 900f * Time.deltaTime;
                t += Time.deltaTime;
                yield return null;
            }
            yield return Step("DashSlash", "Attack2", 0f, hitNormal, 0f);
        }

        private IEnumerator RedCharged()
        {
            yield return Step("RedCharged", "AttackCharged", 0.7f, hitDanger, 80f, 1.3f, true);
        }

        private void Shot(string move)
        {
            if (shots >= 6 || !FightTrace.Active)
            {
                return;
            }
            string dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "mapshots", "yiboss");
            System.IO.Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, $"{shots++:D2}_{move}.png"));
        }

        private static string Path(Transform t, Transform root)
        {
            var parts = new List<string>();
            for (var c = t; c != null && c != root; c = c.parent)
            {
                parts.Add(c.name);
            }
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>
        /// While Yi stands in for Eigong, Eigong's own state machine only takes death; sensors and hit reactions
        /// would otherwise start his attacks and reactions.
        /// </summary>
        [HarmonyPatch(typeof(MonsterBase), nameof(MonsterBase.ChangeStateIfValid), typeof(MonsterBase.States), typeof(MonsterBase.States))]
        private static class ChangeStatePatch
        {
            private static bool Prefix(MonsterBase __instance, MonsterBase.States targetState, ref MonsterState __result)
            {
                if (Boss == null || __instance != Boss || Boss.CurrentState == MonsterBase.States.Undefined)
                {
                    return true;
                }
                if (targetState == MonsterBase.States.Dead || targetState == MonsterBase.States.LastHit
                    || targetState == MonsterBase.States.Engaging && CurrentMove == "")
                {
                    return true;
                }
                if (!Boss.IsDead() && CurrentMove != "dead")
                {
                    __result = null;
                    return false;
                }
                return true;
            }
        }
    }
}
