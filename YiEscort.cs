using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Two Celestial Enforcers hover behind Yi in the arena's intro, facing the player as he does, and leave one
    /// after the other before the fight: they turn white and fly off as bars of light (Huanxian's arrival,
    /// played backwards). Pictures only (EscortArt): nothing to hit, nothing that hits.
    /// </summary>
    internal sealed class YiEscort : MonoBehaviour
    {
        /// <summary>When the first one leaves, in seconds since the room was loaded: the camera is on the floor from about 6 s, the intro ends at 11 s.</summary>
        private const float LeaveAt = 7.8f;
        private const float LeaveGap = 0.3f;
        /// <summary>Seconds to turn white, and for the white figure to fade among its bars.</summary>
        private const float Whiten = 0.25f, WhiteFade = 0.35f;
        private const float BarsSpeed = 1.3f;
        private const float ShadowAlpha = 0.45f;
        /// <summary>Pictures not there by then would have the two appear in plain sight.</summary>
        private const float WaitUntil = 4f;
        private const int LatePerFrame = 3;
        /// <summary>Played for each of the two as he leaves: Huanxian's own, from when he vanishes in his fight.</summary>
        private const string LeaveSound = "EnemySFX_BossPhoenix_TeleportDisappear", LeaveSoundBank = "MiniBoss_TeleportWizard";
        /// <summary>1 is as loud as in a fight.</summary>
        private const float LeaveSoundVolume = 0.5f;
        /// <summary>Seconds: the sound stops with the object that plays it, and it is longer than the bars.</summary>
        private const float LeaveSoundLength = 5f;

        private sealed class Guard
        {
            internal SpriteRenderer Shadow, Body, White, Bars;
            internal float Leave, Phase;
            internal GameObject Emitter;
            internal bool Sounded;
        }

        private readonly List<Guard> guards = new List<Guard>();
        private readonly List<Sprite> idle = new List<Sprite>(), white = new List<Sprite>(), bars = new List<Sprite>();
        private Sprite shadow;
        private float since;

        /// <summary>Sets the two up behind Yi: at once when their pictures are there (the screen is still black).</summary>
        internal static YiEscort Begin(HubYi yi, float since)
        {
            var e = new GameObject("YiEscort").AddComponent<YiEscort>();
            e.transform.position = yi.transform.position;
            e.since = since;
            AkBankManager.LoadBankAsync(LeaveSoundBank, e);
            e.StartCoroutine(e.Load(yi));
            return e;
        }

        private IEnumerator Load(HubYi yi)
        {
            List<EscortArt.Picture> idlePictures, barPictures;
            bool late = false;
            while (!EscortArt.Read(out idlePictures, out barPictures))
            {
                // The very first time they may still be being made: worth waiting for while the camera is up at the dome
                late = true;
                if (Time.time - since > WaitUntil)
                {
                    Plugin.Log.LogInfo("[Escort] no pictures yet, Yi comes alone");
                    Destroy(gameObject);
                    yield break;
                }
                yield return null;
            }
            int made = 0;
            foreach (var p in idlePictures)
            {
                idle.Add(Make(p, false));
                white.Add(Make(p, true));
                if (late && ++made % LatePerFrame == 0)
                {
                    yield return null;
                }
            }
            foreach (var p in barPictures)
            {
                bars.Add(Make(p, false));
                if (late && ++made % LatePerFrame == 0)
                {
                    yield return null;
                }
            }
            if (yi == null || Player.i == null)
            {
                yield break;
            }
            shadow = MakeShadow();
            var body = yi.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(r => r.name == "PlayerSprite");
            // The floor runs back into the picture: further back is higher up, smaller and darker
            float side = Player.i.transform.position.x <= yi.transform.position.x ? 1f : -1f;
            Add(body, side, new Vector2(28f, 60f), 0.82f, new Color(0.62f, 0.6f, 0.74f), 12f, LeaveAt, 0f, -16);
            Add(body, side, new Vector2(88f, 52f), 0.92f, new Color(0.78f, 0.76f, 0.87f), 0f, LeaveAt + LeaveGap, 0.9f, -12);
            Plugin.Log.LogInfo($"[Escort] ready at {Time.time - since:F2}s");
        }

        /// <summary>The intro is over: whoever is still there leaves at once.</summary>
        internal void LeaveNow()
        {
            float now = Time.time - since;
            if (guards.Count == 0)
            {
                Destroy(gameObject);
                return;
            }
            foreach (var g in guards)
            {
                g.Leave = Mathf.Min(g.Leave, now);
            }
        }

        /// <summary>
        /// Made well before it is needed: a new emitter counts as standing at the world's origin until its first
        /// Update, and a sound played from it before that is dropped as out of earshot.
        /// </summary>
        private static GameObject MakeEmitter(Transform guard)
        {
            var emitter = new GameObject("[AudioEmitter]YiEscort");
            emitter.transform.SetParent(guard, false);
            emitter.AddComponent<AkGameObj>();
            return emitter;
        }

        private static void PlayLeaveSound(Guard g)
        {
            g.Sounded = true;
            var sound = SingletonBehaviour<ApplicationCore>.Instance.soundManager;
            AkSoundEngine.SetGameObjectOutputBusVolume(g.Emitter, sound.audioListener.gameObject, LeaveSoundVolume);
            sound.PlaySound(LeaveSound, g.Emitter);
        }

        /// <param name="side">1: Yi's back is to the right.</param>
        /// <param name="at">Behind Yi and above his feet.</param>
        /// <param name="floor">How far up the picture the floor under the figure is: its feet hover 18 to 22 up on the left, 4 to 9 on the right, and the shadow lies below them.</param>
        /// <param name="order">Drawing order relative to Yi's body.</param>
        private void Add(SpriteRenderer body, float side, Vector2 at, float scale, Color light, float floor, float leave, float phase, int order)
        {
            var root = new GameObject("Guard").transform;
            root.SetParent(transform, false);
            root.localPosition = new Vector3(at.x * side, at.y, 0f);
            // The pictures face right
            root.localScale = new Vector3(-side * scale, scale, 1f);
            SpriteRenderer Layer(string layerName, Color color, int up)
            {
                var r = new GameObject(layerName).AddComponent<SpriteRenderer>();
                r.transform.SetParent(root, false);
                r.color = color;
                if (body != null)
                {
                    r.sortingLayerID = body.sortingLayerID;
                    r.sortingOrder = body.sortingOrder + order + up;
                }
                return r;
            }
            var g = new Guard
            {
                Shadow = Layer("Shadow", Color.clear, 0),
                Body = Layer("Body", light, 1),
                White = Layer("White", Color.clear, 2),
                Bars = Layer("Bars", Color.white, 3),
                Leave = leave,
                Phase = phase,
                Emitter = MakeEmitter(root),
            };
            g.Shadow.sprite = shadow;
            g.Shadow.transform.localPosition = new Vector3(0f, (floor - at.y) / scale, 0f);
            guards.Add(g);
        }

        private void Update()
        {
            if (guards.Count == 0)
            {
                return;
            }
            float now = Time.time - since;
            bool any = false;
            foreach (var g in guards)
            {
                float t = now - g.Leave;
                if (t >= 0f && !g.Sounded)
                {
                    PlayLeaveSound(g);
                }
                // He holds still from the moment he starts to turn white
                int frame = (int)((Mathf.Min(now, g.Leave) + g.Phase) * EscortArt.Rate) % idle.Count;
                g.Body.sprite = idle[frame];
                g.White.sprite = white[frame];
                g.Body.enabled = t < Whiten;
                float glow = Mathf.Clamp01(t < Whiten ? t / Whiten : 1f - (t - Whiten) / WhiteFade);
                g.White.color = new Color(1f, 1f, 1f, glow);
                g.Shadow.color = new Color(0f, 0f, 0f, ShadowAlpha * (1f - Mathf.Clamp01(t / (Whiten + WhiteFade))));
                // Backwards: from the densest frame to the first bar
                int bar = bars.Count - 1 - (int)((t - Whiten) * EscortArt.Rate * BarsSpeed);
                g.Bars.enabled = t >= Whiten && bar >= 0;
                if (g.Bars.enabled)
                {
                    g.Bars.sprite = bars[bar];
                }
                any |= t < LeaveSoundLength || bar >= 0;
            }
            if (!any)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            AkBankManager.UnloadBank(LeaveSoundBank, this);
            foreach (var s in idle.Concat(white).Concat(bars).Append(shadow))
            {
                if (s != null)
                {
                    Destroy(s.texture);
                    Destroy(s);
                }
            }
        }

        private static Sprite Make(EscortArt.Picture p, bool whiten)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            tex.LoadImage(p.Png, !whiten);
            if (whiten)
            {
                var px = tex.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    px[i] = new Color32(255, 255, 255, px[i].a);
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
            }
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), p.Pivot, EscortArt.PixelsPerUnit, 0, SpriteMeshType.FullRect);
        }

        /// <summary>A soft flat ellipse, about as wide as the figure's coat.</summary>
        private static Sprite MakeShadow()
        {
            const int w = 64, h = 16;
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++)
            {
                float x = (i % w + 0.5f) / w * 2f - 1f, y = (i / w + 0.5f) / h * 2f - 1f;
                px[i] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(1f - x * x - y * y)));
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 1.2f, 0, SpriteMeshType.FullRect);
        }
    }
}
