using System.Collections.Generic;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Recolours only the yellow robe of a sprite renderer's frames: each source texture is copied once with its
    /// yellow pixels turned to another colour, and every frame the animator shows is swapped for the same frame
    /// cut from the copy. The body is one drawn sprite per frame, so the robe cannot be reached as a separate
    /// object. The jade green is left alone: some effects are drawn onto the body frames in it.
    /// </summary>
    internal class YiRecolor : MonoBehaviour
    {
        /// <summary>The robe's new colour: hue (0-1), and its saturation and brightness as multiples of the
        /// yellow's own, so the shading stays. The pale gold of the game's high-rank soldiers: close to the
        /// yellow, so the heal glow showing the original colour does not stand out.</summary>
        internal static float TargetHue = 0.13f;
        internal static float SatScale = 0.35f;
        internal static float ValScale = 0.95f;

        // Orange to yellow, saturated enough to leave the cream fur and white highlights alone
        private const float HueMin = 0.05f;
        private const float HueMax = 0.19f;
        private const float SatMin = 0.30f;
        private const float ValMin = 0.10f;

        private static readonly Dictionary<Texture2D, Texture2D> textures = new Dictionary<Texture2D, Texture2D>();
        private static readonly Dictionary<Sprite, Sprite> sprites = new Dictionary<Sprite, Sprite>();
        private static readonly HashSet<Sprite> made = new HashSet<Sprite>();

        private SpriteRenderer target;

        private void Awake()
        {
            target = GetComponent<SpriteRenderer>();
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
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
                Color.RGBToHSV(c, out float h, out float sat, out float v);
                if (h >= HueMin && h <= HueMax && sat >= SatMin && v >= ValMin)
                {
                    var n = (Color32)Color.HSVToRGB(TargetHue, Mathf.Clamp01(sat * SatScale), v * ValScale);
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
            Plugin.Log.LogInfo($"[YiRecolor] {src.name} {src.width}x{src.height}: {changed} yellow pixels recoloured in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms");
            return tex;
        }
    }
}
