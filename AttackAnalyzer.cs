using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only: finds out what the player's ground attacks really use. The real player is made to attack
    /// (Attack1, Attack2, Attack3, then a charged attack) and every frame logs what changed: objects switched on or
    /// off anywhere under the player, sprites shown or swapped, child animators' clips, attack dealer colliders,
    /// the player's movement and objects that appear in the scene (pooled effects). Then the same clips are sampled
    /// on a script-less copy of the sprite rig, to tell what the clips drive from what scripts drive.
    /// </summary>
    internal static class AttackAnalyzer
    {
        internal static bool Enabled;

        internal sealed class Snapshot
        {
            internal readonly Dictionary<Transform, bool> Active = new Dictionary<Transform, bool>();
            internal readonly Dictionary<SpriteRenderer, string> Sprite = new Dictionary<SpriteRenderer, string>();
            internal readonly Dictionary<Animator, string> Anim = new Dictionary<Animator, string>();
            internal readonly Dictionary<Collider2D, bool> Collider = new Dictionary<Collider2D, bool>();
            internal readonly Dictionary<ParticleSystem, bool> Particles = new Dictionary<ParticleSystem, bool>();
        }

        internal static IEnumerator Run()
        {
            var player = Player.i;
            if (player == null)
            {
                yield break;
            }
            var root = player.transform;
            var attack = player.GetComponentsInChildren<PlayerAttackState>(true).FirstOrDefault();
            if (attack != null)
            {
                Plugin.Log.LogInfo($"[Atk] PlayerAttackState at {Path(attack.transform, root)}");
                Describe("NormalAttackDealer", attack.NormalAttackDealer, root);
                Describe("ThirdDealer", attack.ThirdDealer, root);
                Describe("TopAttackDealer", attack.TopAttackDealer, root);
                Describe("ChargeAttackDealer", attack.ChargeAttackDealer, root);
                Describe("attackFront", attack.attackFront, root);
                Describe("attackFrontPivot", attack.attackFrontPivot, root);
                Describe("attackJumpFrontPivot", attack.attackJumpFrontPivot, root);
            }
            Plugin.Log.LogInfo($"[Atk] animator {Path(player.animator.transform, root)} applyRootMotion={player.animator.applyRootMotion}");
            var fx = player.animator.transform.Find("Effect_Attack");
            if (fx != null)
            {
                foreach (var t in fx.GetComponentsInChildren<Transform>(true))
                {
                    Plugin.Log.LogInfo($"[Atk] fx {Path(t, root)} active={t.gameObject.activeSelf} components=" + string.Join(",", t.GetComponents<Component>().Skip(1).Select(x => x.GetType().Name)));
                }
            }

            // 1. The real player attacking
            // Attack1-3 chained (the next one right after the previous ends, so the combo counter carries on)
            var states = new[] { ("Attack1", false, 1.5f), ("Attack2", false, 0f), ("Attack3", false, 0f), ("AttackCharged", true, 1.5f) };
            foreach (var (label, charged, pause) in states)
            {
                if (pause > 0f)
                {
                    yield return new WaitForSeconds(pause);
                }
                var sceneBefore = new HashSet<GameObject>(Object.FindObjectsOfType<Transform>().Where(t => t.parent == null).Select(t => t.gameObject));
                var prev = Take(root);
                Vector3 startPos = root.position;
                if (charged && attack != null)
                {
                    attack.SetChargedAttack();
                }
                player.ChangeState(PlayerStateType.Attack, true);
                Plugin.Log.LogInfo($"[Atk] ===== real {label} (state={player.CurrentStateType})");
                float t0 = Time.time;
                bool shot = false;
                while (Time.time - t0 < 1.0f && (charged || label == "Attack3" || player.CurrentStateType == PlayerStateType.Attack || Time.time - t0 < 0.05f))
                {
                    yield return null;
                    if (!shot && Time.time - t0 >= ShotAt(label))
                    {
                        shot = true;
                        Shot($"real_{label}");
                    }
                    var now = Take(root);
                    LogDiff($"real {label} {Time.time - t0:F3} dx={root.position.x - startPos.x:F1}", prev, now, root);
                    prev = now;
                    foreach (var go in Object.FindObjectsOfType<Transform>().Where(t => t.parent == null).Select(t => t.gameObject))
                    {
                        if (!sceneBefore.Contains(go))
                        {
                            sceneBefore.Add(go);
                            Plugin.Log.LogInfo($"[Atk] real {label} {Time.time - t0:F3} NEW scene object {go.name} at {go.transform.position - root.position}");
                        }
                    }
                }
                Plugin.Log.LogInfo($"[Atk] real {label} end state={player.CurrentStateType} moved dx={root.position.x - startPos.x:F1}");
            }

            // 2. The puppet playing the same states next to the player
            yield return new WaitForSeconds(1.5f);
            var puppet = YiPuppet.Create(root.position + new Vector3(150f, 0f, 0f));
            if (puppet != null)
            {
                puppet.Facing = -1;
                yield return new WaitForSeconds(1.0f);
                var proot = puppet.transform;
                foreach (var (label, charged, pause) in states)
                {
                    if (pause > 0f)
                    {
                        yield return new WaitForSeconds(pause);
                    }
                    var sceneBefore = new HashSet<GameObject>(Object.FindObjectsOfType<Transform>().Where(t => t.parent == null).Select(t => t.gameObject));
                    var prev = Take(proot);
                    Vector3 startPos = proot.position;
                    puppet.MoveScale = charged ? 1f : 0.55f;
                    puppet.Play(label);
                    Plugin.Log.LogInfo($"[Atk] ===== puppet {label}");
                    float t0 = Time.time;
                    bool shot = false;
                    while (Time.time - t0 < 1.0f && !(puppet.StateDone(label) && !charged && label != "Attack3"))
                    {
                        yield return null;
                        if (!shot && Time.time - t0 >= ShotAt(label))
                        {
                            shot = true;
                            Shot($"puppet_{label}");
                        }
                        var now = Take(proot);
                        LogDiff($"puppet {label} {Time.time - t0:F3} dx={proot.position.x - startPos.x:F1}", prev, now, proot);
                        prev = now;
                        foreach (var go in Object.FindObjectsOfType<Transform>().Where(t => t.parent == null).Select(t => t.gameObject))
                        {
                            if (!sceneBefore.Contains(go))
                            {
                                sceneBefore.Add(go);
                                Plugin.Log.LogInfo($"[Atk] puppet {label} {Time.time - t0:F3} NEW scene object {go.name} at {go.transform.position - proot.position}");
                            }
                        }
                    }
                    Plugin.Log.LogInfo($"[Atk] puppet {label} end moved dx={proot.position.x - startPos.x:F1}");
                    if (!charged && label != "Attack3")
                    {
                        continue;
                    }
                    puppet.Play("Idle");
                }
                Object.Destroy(puppet.gameObject, 3f);
            }

            // 3. The clips alone on a script-less copy of the sprite rig
            var holder = new GameObject("AtkCopyHolder");
            holder.SetActive(false);
            var copy = Object.Instantiate(player.animator.gameObject, holder.transform);
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    try
                    {
                        Object.DestroyImmediate(mb);
                    }
                    catch
                    {
                    }
                }
            }
            copy.transform.SetParent(null, false);
            copy.transform.position = root.position + new Vector3(0f, 2000f, 0f);
            Object.Destroy(holder);
            copy.SetActive(true);
            var copyAnim = copy.GetComponent<Animator>();
            var clips = copyAnim.runtimeAnimatorController.animationClips.Where(c => c != null).GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
            copyAnim.enabled = false;
            foreach (var name in new[] { "Attack", "Attack2", "Attack3", "AttackCharged" })
            {
                if (!clips.TryGetValue(name, out var clip))
                {
                    continue;
                }
                Plugin.Log.LogInfo($"[Atk] ===== clip {name} length={clip.length:F3} fps={clip.frameRate} events="
                    + string.Join(",", clip.events.Select(e => $"{e.functionName}:{e.time:F3}:{(PlayerAnimationEventTag)e.intParameter}")));
                clip.SampleAnimation(copy, 0f);
                var prev = Take(copy.transform);
                for (float t = 1f / 60f; t <= clip.length + 0.001f; t += 1f / 60f)
                {
                    clip.SampleAnimation(copy, t);
                    var now = Take(copy.transform);
                    LogDiff($"clip {name} {t:F3}", prev, now, copy.transform);
                    prev = now;
                }
            }
            Object.Destroy(copy);
            Plugin.Log.LogInfo("[Atk] done");
        }

        private static float ShotAt(string label) => label == "AttackCharged" ? 0.25f : label == "Attack3" ? 0.12f : 0.1f;

        internal static void Shot(string name)
        {
            string dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "mapshots", "attack");
            System.IO.Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, name + ".png"));
        }

        private static void Describe(string label, Component c, Transform root)
        {
            if (c == null)
            {
                Plugin.Log.LogInfo($"[Atk] {label}: null");
                return;
            }
            Describe(label, c.gameObject, root);
        }

        private static void Describe(string label, GameObject go, Transform root)
        {
            if (go == null)
            {
                Plugin.Log.LogInfo($"[Atk] {label}: null");
                return;
            }
            Plugin.Log.LogInfo($"[Atk] {label}: {Path(go.transform, root)} active={go.activeSelf} components="
                + string.Join(",", go.GetComponents<Component>().Select(x => x.GetType().Name))
                + " children=" + string.Join(",", go.GetComponentsInChildren<Transform>(true).Skip(1).Take(20).Select(t => t.name + ":" + string.Join("/", t.GetComponents<Component>().Skip(1).Select(x => x.GetType().Name)))));
        }

        internal static Snapshot Take(Transform root)
        {
            var s = new Snapshot();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                s.Active[t] = t.gameObject.activeSelf;
            }
            foreach (var r in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                s.Sprite[r] = r.enabled && r.gameObject.activeInHierarchy && r.sprite != null && r.color.a > 0.01f
                    ? $"{r.sprite.name} a={r.color.a:F2}" : "-";
            }
            foreach (var a in root.GetComponentsInChildren<Animator>(true))
            {
                if (a.isActiveAndEnabled && a.runtimeAnimatorController != null)
                {
                    var info = a.GetCurrentAnimatorClipInfo(0);
                    s.Anim[a] = info.Length > 0 ? info[0].clip.name : "?";
                }
                else
                {
                    s.Anim[a] = "-";
                }
            }
            foreach (var c in root.GetComponentsInChildren<Collider2D>(true))
            {
                s.Collider[c] = c.enabled && c.gameObject.activeInHierarchy;
            }
            foreach (var p in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                s.Particles[p] = p.isPlaying && p.gameObject.activeInHierarchy;
            }
            return s;
        }

        internal static void LogDiff(string when, Snapshot a, Snapshot b, Transform root, string tag = "[Atk]", bool sprites = true)
        {
            var lines = new List<string>();
            foreach (var kv in b.Active)
            {
                if (a.Active.TryGetValue(kv.Key, out var was) && was != kv.Value)
                {
                    lines.Add($"obj {Path(kv.Key, root)} {(kv.Value ? "ON" : "off")}");
                }
            }
            foreach (var kv in sprites ? b.Sprite : new Dictionary<SpriteRenderer, string>())
            {
                if (a.Sprite.TryGetValue(kv.Key, out var was) && was != kv.Value)
                {
                    lines.Add($"spr {Path(kv.Key.transform, root)} {kv.Value}");
                }
            }
            foreach (var kv in b.Anim)
            {
                if (a.Anim.TryGetValue(kv.Key, out var was) && was != kv.Value)
                {
                    lines.Add($"anim {Path(kv.Key.transform, root)} {kv.Value}");
                }
            }
            foreach (var kv in b.Collider)
            {
                if (a.Collider.TryGetValue(kv.Key, out var was) && was != kv.Value)
                {
                    lines.Add($"col {Path(kv.Key.transform, root)} {kv.Key.GetType().Name} {(kv.Value ? "ON" : "off")}");
                }
            }
            foreach (var kv in b.Particles)
            {
                if (a.Particles.TryGetValue(kv.Key, out var was) && was != kv.Value)
                {
                    lines.Add($"ps {Path(kv.Key.transform, root)} {(kv.Value ? "play" : "stop")}");
                }
            }
            if (lines.Count > 0)
            {
                Plugin.Log.LogInfo($"{tag} {when}: " + string.Join(" | ", lines));
            }
        }

        internal static string Path(Transform t, Transform root)
        {
            var parts = new List<string>();
            for (var c = t; c != null && c != root; c = c.parent)
            {
                parts.Add(c.name);
            }
            parts.Reverse();
            return parts.Count == 0 ? "(root)" : string.Join("/", parts);
        }
    }
}
