using System.Collections.Generic;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Recolours only the jade green of a sprite renderer's frames (Yi's chest ring): each source texture is
    /// copied once with its green pixels turned to another hue, and every frame the animator shows is swapped
    /// for the same frame cut from the copy. The body is one drawn sprite per frame, so the ring cannot be
    /// reached as a separate object.
    /// </summary>
    internal class YiRecolor : MonoBehaviour
    {
        /// <summary>Hue (0-1) the green turns into.</summary>
        internal static float TargetHue = 0.78f;

        // Yellow-green to cyan-blue: Yi uses no other green, so the range is wide enough to catch edge and compression noise
        private const float HueMin = 0.20f;
        private const float HueMax = 0.62f;
        private const float SatMin = 0.12f;
        private const float ValMin = 0.10f;

        private static readonly Dictionary<Texture2D, Texture2D> textures = new Dictionary<Texture2D, Texture2D>();
        private static readonly Dictionary<Sprite, Sprite> sprites = new Dictionary<Sprite, Sprite>();
        private static readonly HashSet<Sprite> made = new HashSet<Sprite>();
        private static float cachedHue = -1f;

        private SpriteRenderer target;
        internal static string DumpPath;

        /// <summary>On a pooled effect the player may borrow later: undo and remove itself when put back.</summary>
        internal bool Temporary;
        private Sprite originalSprite;
        private Color? originalColor;

        /// <summary>
        /// Recolours every sprite and particle system under a root. Temporary for pooled effects, which go back
        /// to their own colours when they return to the pool.
        /// </summary>
        internal static void Apply(GameObject root, bool temporary)
        {
            foreach (var r in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (r.GetComponent<YiRecolor>() == null)
                {
                    r.gameObject.AddComponent<YiRecolor>().Temporary = temporary;
                }
            }
            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.GetComponent<ParticleRecolor>() == null)
                {
                    ps.gameObject.AddComponent<ParticleRecolor>().Init(ps, temporary);
                }
            }
        }

        internal static bool IsGreen(Color c, out float h, out float sat, out float v)
        {
            Color.RGBToHSV(c, out h, out sat, out v);
            return h >= HueMin && h <= HueMax && sat >= SatMin && v >= ValMin;
        }

        internal static Color Shift(Color c)
        {
            if (!IsGreen(c, out _, out float sat, out float v))
            {
                return c;
            }
            var n = Color.HSVToRGB(TargetHue, sat, v);
            n.a = c.a;
            return n;
        }

        private void Awake()
        {
            target = GetComponent<SpriteRenderer>();
            if (cachedHue != TargetHue)
            {
                textures.Clear();
                sprites.Clear();
                made.Clear();
                cachedHue = TargetHue;
            }
        }

        private void OnDisable()
        {
            if (!Temporary)
            {
                return;
            }
            if (target != null)
            {
                if (originalSprite != null && made.Contains(target.sprite))
                {
                    target.sprite = originalSprite;
                }
                if (originalColor.HasValue)
                {
                    target.color = originalColor.Value;
                }
            }
            Destroy(this);
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }
            // Effects are often a white sprite coloured by the renderer
            var col = target.color;
            if (IsGreen(col, out _, out _, out _))
            {
                if (!originalColor.HasValue)
                {
                    originalColor = col;
                }
                target.color = Shift(col);
            }
            var s = target.sprite;
            if (s == null || made.Contains(s))
            {
                return;
            }
            if (!sprites.TryGetValue(s, out var r))
            {
                r = Make(s);
                sprites[s] = r;
                if (r != null)
                {
                    made.Add(r);
                }
            }
            if (r != null)
            {
                if (originalSprite == null)
                {
                    originalSprite = s;
                }
                target.sprite = r;
            }
        }

        private static Sprite Make(Sprite s)
        {
            try
            {
                var tex = Recoloured(s.texture);
                Rect rect = s.packed ? s.textureRect : s.rect;
                Vector2 pivotPx = s.packed ? s.pivot - s.textureRectOffset : s.pivot;
                var r = Sprite.Create(tex, rect, new Vector2(pivotPx.x / rect.width, pivotPx.y / rect.height), s.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                r.name = s.name + "_recolor";
                return r;
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[YiRecolor] {s.name}: {e.Message}");
                return null;
            }
        }

        private static Texture2D Recoloured(Texture2D src)
        {
            if (textures.TryGetValue(src, out var done))
            {
                return done;
            }
            float t0 = Time.realtimeSinceStartup;
            // The game's textures are not readable: draw them into a render texture and read that back
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels32();
            int changed = 0;
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                if (c.a == 0)
                {
                    continue;
                }
                if (IsGreen(c, out _, out float sat, out float v))
                {
                    var n = (Color32)Color.HSVToRGB(TargetHue, sat, v);
                    n.a = c.a;
                    px[i] = n;
                    changed++;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.filterMode = src.filterMode;
            tex.wrapMode = src.wrapMode;
            tex.name = src.name + "_recolor";
            textures[src] = tex;
            Plugin.Log.LogInfo($"[YiRecolor] {src.name} {src.width}x{src.height}: {changed} green pixels recoloured in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms");
            if (DumpPath != null)
            {
                try
                {
                    string file = string.Join("_", src.name.Split(System.IO.Path.GetInvalidFileNameChars()));
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(DumpPath, file + "_recolor.png"), tex.EncodeToPNG());
                }
                catch (System.Exception e)
                {
                    Plugin.Log.LogWarning($"[YiRecolor] dump {src.name}: {e.Message}");
                }
            }
            return tex;
        }
    }

    /// <summary>Turns a particle system's green start and lifetime colours to the target hue.</summary>
    internal class ParticleRecolor : MonoBehaviour
    {
        private ParticleSystem ps;
        private bool temporary;
        private ParticleSystem.MinMaxGradient startColor;
        private ParticleSystem.MinMaxGradient lifeColor;
        private bool shifted;

        internal void Init(ParticleSystem system, bool temp)
        {
            ps = system;
            temporary = temp;
            var main = ps.main;
            startColor = main.startColor;
            var life = ps.colorOverLifetime;
            lifeColor = life.color;
            bool changed = false;
            main.startColor = Shift(startColor, ref changed);
            life.color = Shift(lifeColor, ref changed);
            shifted = changed;
            if (changed && ps.isPlaying)
            {
                // Particles already out keep their colour: start again with the new one
                ps.Clear(false);
                ps.Play(false);
            }
        }

        private static ParticleSystem.MinMaxGradient Shift(ParticleSystem.MinMaxGradient g, ref bool changed)
        {
            switch (g.mode)
            {
                case ParticleSystemGradientMode.Color:
                    {
                        var c = YiRecolor.Shift(g.color);
                        changed |= c != g.color;
                        return new ParticleSystem.MinMaxGradient(c);
                    }
                case ParticleSystemGradientMode.TwoColors:
                    {
                        var a = YiRecolor.Shift(g.colorMin);
                        var b = YiRecolor.Shift(g.colorMax);
                        changed |= a != g.colorMin || b != g.colorMax;
                        return new ParticleSystem.MinMaxGradient(a, b);
                    }
                case ParticleSystemGradientMode.Gradient:
                    return new ParticleSystem.MinMaxGradient(Shift(g.gradient, ref changed));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(Shift(g.gradientMin, ref changed), Shift(g.gradientMax, ref changed));
                default:
                    return g;
            }
        }

        private static Gradient Shift(Gradient g, ref bool changed)
        {
            if (g == null)
            {
                return null;
            }
            var keys = g.colorKeys;
            for (int i = 0; i < keys.Length; i++)
            {
                var c = YiRecolor.Shift(keys[i].color);
                changed |= c != keys[i].color;
                keys[i].color = c;
            }
            var n = new Gradient { mode = g.mode };
            n.SetKeys(keys, g.alphaKeys);
            return n;
        }

        private void OnDisable()
        {
            if (!temporary || ps == null)
            {
                return;
            }
            if (shifted)
            {
                var main = ps.main;
                main.startColor = startColor;
                var life = ps.colorOverLifetime;
                life.color = lifeColor;
            }
            Destroy(this);
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(FxPlayer), nameof(FxPlayer.PlayCustomAt), new[] { typeof(Vector3), typeof(Vector3), typeof(Transform) })]
    internal static class YiFxRecolorPatch
    {
        /// <summary>Effects emitted by the hub Yi's own effect players come out red.</summary>
        private static void Postfix(FxPlayer __instance, GameObject __result)
        {
            var yi = HubYi.Current;
            if (__result != null && yi != null && __instance.transform.IsChildOf(yi.transform))
            {
                YiRecolor.Apply(__result, true);
            }
        }
    }
}
