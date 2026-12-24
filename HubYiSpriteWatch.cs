using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    internal partial class HubYi
    {
        /// <summary>Debug.YiSpriteWatch: log every sprite of Yi's that leaves his body's frame or place.</summary>
        internal static bool SpriteWatchOn;

        /// <summary>
        /// Watches, at the end of every frame (what was drawn), the sprites of Yi that show his body's frame: the
        /// copies that follow the body (the drink's glow, the backlight, the room's shadow) and any other sprite
        /// cut from the body's sheets. One showing another frame than the body, mirrored, away from it or a
        /// recoloured frame is logged when it starts and when it ends, with Yi's and the player's state; the
        /// first few starts in a game run also take a screenshot (of the frame after, as Unity shoots).
        /// </summary>
        private class SpriteWatch : MonoBehaviour
        {
            private const float MaxOffset = 3f;
            private const int MaxLines = 300;
            private const int MaxShots = 8;
            private static int shots;

            private HubYi boss;
            private Transform rig;
            private SpriteRenderer body;
            private SpriteRenderer[] renderers = new SpriteRenderer[0];
            private float refreshAt;
            private int lines;
            private int frame;
            private readonly Dictionary<SpriteRenderer, Off> offs = new Dictionary<SpriteRenderer, Off>();

            private class Off
            {
                internal string Kind;
                internal int Frame;
                internal float Since;
                internal int Count;
            }

            internal void Init(HubYi owner, Transform r)
            {
                boss = owner;
                rig = r;
                body = r.Find("PlayerSprite")?.GetComponent<SpriteRenderer>();
                Plugin.Log.LogInfo($"[YiWatch] watching Yi's sprites (body found={body != null})");
                StartCoroutine(Watch());
            }

            private IEnumerator Watch()
            {
                var end = new WaitForEndOfFrame();
                while (true)
                {
                    yield return end;
                    frame++;
                    if (body == null || lines >= MaxLines)
                    {
                        continue;
                    }
                    if (Time.time >= refreshAt)
                    {
                        // The room's shadow and effect objects come and go: list them again now and then
                        refreshAt = Time.time + 1f;
                        renderers = boss.GetComponentsInChildren<SpriteRenderer>(true);
                    }
                    try
                    {
                        Check();
                    }
                    catch (System.Exception e)
                    {
                        Plugin.Log.LogWarning($"[YiWatch] {e.GetType().Name}: {e.Message}");
                        lines = MaxLines;
                    }
                }
            }

            private void Check()
            {
                bool bodyShown = body.enabled && body.gameObject.activeInHierarchy && body.sprite != null;
                var bodyFrame = bodyShown ? YiRecolor.Original(body.sprite) : null;
                float bodyMirror = Mirror(body);
                var seen = new HashSet<SpriteRenderer>();
                foreach (var r in renderers)
                {
                    if (r == null || r == body || !r.enabled || !r.gameObject.activeInHierarchy || r.sprite == null || r.color.a <= 0.01f)
                    {
                        continue;
                    }
                    var own = YiRecolor.Original(r.sprite);
                    bool copy = r.GetComponent<SpriteFollower>() != null || r.GetComponents<MonoBehaviour>().Any(m => m != null && m.GetType().Name == "Follow");
                    bool bodySheet = bodyFrame != null && own.texture == bodyFrame.texture;
                    if (!copy && !bodySheet)
                    {
                        continue;
                    }
                    float dx = r.transform.position.x - body.transform.position.x;
                    float dy = r.transform.position.y - body.transform.position.y;
                    var kinds = new List<string>();
                    if (!bodyShown)
                    {
                        kinds.Add("body hidden");
                    }
                    else if (own.name != bodyFrame.name)
                    {
                        kinds.Add("other frame");
                    }
                    if (r.sprite.name.EndsWith("_recolor"))
                    {
                        kinds.Add("recoloured frame");
                    }
                    if (Mirror(r) != bodyMirror)
                    {
                        kinds.Add("mirrored");
                    }
                    if (Mathf.Abs(dx) > MaxOffset)
                    {
                        kinds.Add("dx");
                    }
                    // The floor shadow lies on the floor: away from the body in height by design
                    if (Mathf.Abs(dy) > MaxOffset && !r.name.Contains("floor"))
                    {
                        kinds.Add("dy");
                    }
                    if (kinds.Count == 0)
                    {
                        continue;
                    }
                    seen.Add(r);
                    string kind = string.Join(", ", kinds);
                    if (offs.TryGetValue(r, out var off) && off.Kind == kind)
                    {
                        off.Count++;
                        continue;
                    }
                    if (off != null)
                    {
                        Ended(r, off, "changed");
                    }
                    offs[r] = new Off { Kind = kind, Frame = frame, Since = Time.time, Count = 1 };
                    var player = Player.i;
                    Line($"[YiWatch] {Time.time:F3} f={frame} START {kind}: {RelPath(r.transform, rig) ?? r.name} sprite={r.sprite.name} body={(bodyShown ? body.sprite.name : "-")} d=({dx:F1},{dy:F1}) flip={r.flipX}/{body.flipX} scale={r.transform.lossyScale.x:F2}/{body.transform.lossyScale.x:F2} a={r.color.a:F2} copy={copy} | Yi {boss.ModeName} at {boss.transform.position.x:F0} | player {(player != null ? player.CurrentStateType.ToString() : "-")} at {(player != null ? player.transform.position.x.ToString("F0") : "-")}");
                    if (shots < MaxShots)
                    {
                        shots++;
                        string dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "mapshots", "yiwatch");
                        System.IO.Directory.CreateDirectory(dir);
                        string file = System.IO.Path.Combine(dir, System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                        ScreenCapture.CaptureScreenshot(file);
                        Line($"[YiWatch] screenshot {file}");
                    }
                }
                foreach (var r in offs.Keys.Where(k => !seen.Contains(k)).ToList())
                {
                    Ended(r, offs[r], "back");
                }
            }

            private void Ended(SpriteRenderer r, Off off, string how)
            {
                offs.Remove(r);
                Line($"[YiWatch] {Time.time:F3} f={frame} END ({how}) {off.Kind}: {(r != null ? RelPath(r.transform, rig) ?? r.name : "(gone)")} after {off.Count} frames, {Time.time - off.Since:F3}s");
            }

            private void Line(string s)
            {
                lines++;
                Plugin.Log.LogInfo(lines >= MaxLines ? s + " (log limit reached, watch stops logging)" : s);
            }

            /// <summary>Which way the sprite is drawn on screen: its world scale's sign, flipped by flipX.</summary>
            private static float Mirror(SpriteRenderer r)
            {
                return Mathf.Sign(r.transform.lossyScale.x) * (r.flipX ? -1f : 1f);
            }
        }
    }
}
