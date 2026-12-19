using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Teleport map icons made from the game's own art: the octagon frame of the save point icon (Map_icon_0,
    /// whose lotus is cleared) with one of the map's small symbols (e.g. Map_Icons_1, the magnifier) drawn in
    /// it. Atlas textures are not readable, so the pixels are copied through a render texture once per symbol.
    /// </summary>
    internal static class MapIcons
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        /// <summary>
        /// The save point frame around the named map symbol, or null when either sprite cannot be found.
        /// scale: the symbol's size as a share of the frame's width (the lotus fills about 0.6).
        /// alphaBoost: multiplies the symbol's opacity, so thin lines stay visible once scaled down.
        /// </summary>
        internal static Sprite Framed(Sprite frame, string symbolName, float scale = 0.6f, float alphaBoost = 1f)
        {
            if (frame == null)
            {
                return null;
            }
            string key = $"{symbolName}/{scale}/{alphaBoost}";
            if (Cache.TryGetValue(key, out var cached) && cached != null)
            {
                return cached;
            }
            var symbol = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(s => s.name == symbolName);
            if (symbol == null)
            {
                Plugin.Log.LogWarning($"[Icons] No sprite {symbolName}");
                return null;
            }
            var pixels = Read(frame);
            int w = (int)frame.textureRect.width, h = (int)frame.textureRect.height;
            for (int i = 0; i < pixels.Length; i++)
            {
                // The lotus is the only coloured part; the frame and its backing are white and black
                var c = pixels[i];
                if (c.a > 0f && Mathf.Max(c.r, c.g, c.b) - Mathf.Min(c.r, c.g, c.b) > 0.15f)
                {
                    pixels[i] = new Color(0f, 0f, 0f, 0.5f);
                }
            }
            var sym = Read(symbol);
            int sw = (int)symbol.textureRect.width, sh = (int)symbol.textureRect.height;
            int size = Mathf.RoundToInt(w * scale);
            int ox = (w - size) / 2, oy = (h - size) / 2;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var s = Average(sym, sw, sh, x * sw / (float)size, y * sh / (float)size, sw / (float)size, sh / (float)size);
                    s.a = Mathf.Min(1f, s.a * alphaBoost);
                    if (s.a <= 0f)
                    {
                        continue;
                    }
                    int i = (oy + y) * w + ox + x;
                    var d = pixels[i];
                    float a = s.a + d.a * (1f - s.a);
                    pixels[i] = a <= 0f ? d : new Color(
                        (s.r * s.a + d.r * d.a * (1f - s.a)) / a,
                        (s.g * s.a + d.g * d.a * (1f - s.a)) / a,
                        (s.b * s.a + d.b * d.a * (1f - s.a)) / a, a);
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            tex.SetPixels(pixels);
            tex.Apply();
            var pivot = new Vector2(frame.pivot.x / frame.rect.width, frame.pivot.y / frame.rect.height);
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, frame.pixelsPerUnit);
            sprite.name = $"{frame.name}+{symbolName}";
            Cache[key] = sprite;
            return sprite;
        }

        // Box-filtered sample of the source area [x, x + w) x [y, y + h), so thin lines are kept when shrinking
        private static Color Average(Color[] src, int sw, int sh, float x, float y, float w, float h)
        {
            float r = 0f, g = 0f, b = 0f, a = 0f;
            int n = 0;
            for (int yy = (int)y; yy < Mathf.Min(sh, Mathf.CeilToInt(y + h)); yy++)
            {
                for (int xx = (int)x; xx < Mathf.Min(sw, Mathf.CeilToInt(x + w)); xx++)
                {
                    var c = src[yy * sw + xx];
                    r += c.r * c.a;
                    g += c.g * c.a;
                    b += c.b * c.a;
                    a += c.a;
                    n++;
                }
            }
            return n == 0 || a <= 0f ? Color.clear : new Color(r / a, g / a, b / a, a / n);
        }

        private static Color[] Read(Sprite sprite)
        {
            var tex = sprite.texture;
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(tex, rt);
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var r = sprite.textureRect;
            var copy = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(r.x, r.y, r.width, r.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            var pixels = copy.GetPixels();
            Object.Destroy(copy);
            return pixels;
        }
    }
}
