using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Lays out every icon of the teleport map in memory mode (the game's own, the merged bosses, the added
    /// entries) so that no two are closer than <see cref="SceneEntryButtons.IconGap"/> icon widths and each icon
    /// with a known area stays inside that area's drawn shape (the opaque pixels of the area's map image), not
    /// just its bounding box: pushing entries apart by fixed steps put many of them in neighbouring rooms.
    ///  - Each icon starts where it was placed and is pulled back towards that spot; overlapping icons push each
    ///    other apart, the game's own icons much less than the added ones, so they move only when needed.
    ///  - Icons that end up outside their area are put on the nearest point inside it (with a margin).
    ///  - The game's own icons go back to their places outside memory mode (<see cref="Restore"/>).
    /// </summary>
    internal static class MapLayout
    {
        private const int Iterations = 300;
        private const float Pull = 0.03f;
        // Area images: transparent outside, a faint fill (alpha about 0.1-0.2) inside, opaque outline
        private const float AlphaInside = 0.03f;

        /// <summary>
        /// Where each icon was placed before the first layout, in map content coordinates.
        /// </summary>
        private static readonly Dictionary<Transform, Vector2> Home = new Dictionary<Transform, Vector2>();
        private static readonly Dictionary<Sprite, Mask> Masks = new Dictionary<Sprite, Mask>();

        /// <summary>
        /// Where the layout starts an icon instead of its own place (map content coordinates), e.g. the game's
        /// icons of a boss's area, aligned with the boss on its tomb. Their own place is still what
        /// <see cref="Restore"/> puts back.
        /// </summary>
        private static readonly Dictionary<Transform, Vector2> HomeOverrides = new Dictionary<Transform, Vector2>();

        internal static void MoveHome(Transform icon, Vector3 world, RectTransform content)
        {
            HomeOverrides[icon] = content.InverseTransformPoint(world);
        }

        private sealed class Mask
        {
            internal Color32[] Pixels;
            internal int Width;
            internal int Height;
        }

        private sealed class Icon
        {
            internal Transform T;
            internal Vector2 Home;
            internal Vector2 At;
            internal float Mobility;
            internal MinimapAreaUIButton Area;
            internal List<Vector2> Inside;
            internal string Group;
        }

        /// <summary>
        /// Icons on a drawing of the map (bosses) and placed groups barely move; the others make room.
        /// </summary>
        private const float PinnedMobility = 0f;

        /// <summary>
        /// Fixed places for a group's entries, in name order, as ratios of their area's image from its bottom left.
        /// </summary>
        internal static readonly Dictionary<string, Vector2[]> GroupSlots = new Dictionary<string, Vector2[]>();

        /// <summary>
        /// Entries of a group (the A7 soulscape sections: no place of their own on the map, one door for all)
        /// go on the group's slots (<see cref="GroupSlots"/>), else together anywhere in their area: a row, else
        /// three or two columns, at the free spot nearest to where they were placed; then kept there.
        /// </summary>
        private static void PlaceGroups(List<Icon> icons, float step, float gap, RectTransform content)
        {
            foreach (var g in icons.Where(i => i.Group != null && i.Inside != null).GroupBy(i => i.Group))
            {
                var members = g.OrderBy(i => i.T.name).ToList();
                if (GroupSlots.TryGetValue(g.Key, out var slots) && slots.Length >= members.Count && members[0].Area != null)
                {
                    for (int k = 0; k < members.Count; k++)
                    {
                        members[k].Home = members[k].At = content.InverseTransformPoint(SceneEntryButtons.AreaPoint(members[0].Area, slots[k]));
                        members[k].Mobility = PinnedMobility;
                    }
                    Plugin.Log.LogInfo($"[Layout] Group {g.Key}: {members.Count} icons on their slots in {members[0].Area.mapData.sceneID}");
                    continue;
                }
                var inside = members[0].Inside;
                float minX = inside.Min(p => p.x), minY = inside.Min(p => p.y);
                (int, int) Key(Vector2 p) => (Mathf.RoundToInt((p.x - minX) / step), Mathf.RoundToInt((p.y - minY) / step));
                var cells = new HashSet<(int, int)>(inside.Select(Key));
                var others = icons.Where(i => i.Group != g.Key).Select(i => i.Home).ToList();
                bool Ok(Vector2 p) => cells.Contains(Key(p)) && others.All(o => (o - p).magnitude >= gap);
                Vector2 centre = members.Aggregate(Vector2.zero, (s, i) => s + i.Home) / members.Count;
                int n = members.Count;
                var patterns = new[] { n, 3, 2 }.Distinct().Where(c => c >= 1 && c <= n)
                    .Select(cols => Enumerable.Range(0, n).Select(k => new Vector2(k % cols * gap, -(k / cols) * gap)).ToArray()).ToList();
                Vector2[] best = null;
                float bestScore = float.MaxValue;
                foreach (var pattern in patterns)
                {
                    Vector2 mid = pattern.Aggregate(Vector2.zero, (s, o) => s + o) / pattern.Length;
                    foreach (var anchor in inside)
                    {
                        float score = (anchor + mid - centre).sqrMagnitude;
                        if (score >= bestScore || !pattern.All(o => Ok(anchor + o)))
                        {
                            continue;
                        }
                        bestScore = score;
                        best = pattern.Select(o => anchor + o).ToArray();
                    }
                    if (best != null)
                    {
                        break;
                    }
                }
                if (best == null)
                {
                    Plugin.Log.LogWarning($"[Layout] Group {g.Key}: no room for {n} icons in {members[0].Area?.mapData.sceneID}");
                    continue;
                }
                for (int k = 0; k < n; k++)
                {
                    members[k].Home = members[k].At = best[k];
                    members[k].Mobility = PinnedMobility;
                }
                Plugin.Log.LogInfo($"[Layout] Group {g.Key}: {n} icons together, {Vector2.Distance(best.Aggregate(Vector2.zero, (s, p) => s + p) / n, centre) / gap:F1} gaps from where they were placed");
            }
        }

        /// <summary>
        /// homeAreas: the area each added entry belongs to (its door's area); other icons go by their teleport
        /// point's map, else by the area drawn under them.
        /// </summary>
        internal static void Arrange(TeleportUIPanelController panel, IDictionary<GameObject, MinimapAreaUIButton> homeAreas,
            ICollection<GameObject> added, ICollection<GameObject> pinned, IDictionary<GameObject, string> groups)
        {
            var content = panel.scrollRect.content;
            var buttons = panel.GetComponentsInChildren<TeleportPointButton>(true).Where(b => b.gameObject.activeSelf).ToList();
            if (buttons.Count == 0)
            {
                return;
            }
            float size = Mathf.Max(((RectTransform)buttons[0].transform).rect.width, 30f);
            float gap = size * SceneEntryButtons.IconGap;
            // The icon's centre inside the area's shape is enough; an icon over the outline is fine
            float margin = 0f;
            var areas = panel.GetComponentsInChildren<MinimapAreaUIButton>(true).Where(a => a.mapData != null && a.MapImage != null).ToList();
            Vector2 Local(Transform t) => content.InverseTransformPoint(t.position);

            foreach (var dead in Home.Keys.Where(k => k == null).ToList())
            {
                Home.Remove(dead);
            }
            var insideCache = new Dictionary<MinimapAreaUIButton, List<Vector2>>();
            List<Vector2> InsideOf(MinimapAreaUIButton a)
            {
                if (!insideCache.TryGetValue(a, out var list))
                {
                    list = InsidePoints(a, content, size / 4f, margin);
                    insideCache[a] = list;
                }
                return list;
            }

            var icons = new List<Icon>();
            foreach (var b in buttons)
            {
                if (!Home.TryGetValue(b.transform, out var home))
                {
                    home = Local(b.transform);
                    Home[b.transform] = home;
                }
                if (HomeOverrides.TryGetValue(b.transform, out var aligned))
                {
                    home = aligned;
                }
                bool isAdded = added.Contains(b.gameObject);
                bool isBoss = b.name.StartsWith("MergedBoss_");
                MinimapAreaUIButton area = null;
                if (!homeAreas.TryGetValue(b.gameObject, out area) && b.teleportPoint != null)
                {
                    area = areas.FirstOrDefault(a => a.mapData == b.teleportPoint.levelMapData);
                }
                if (area == null && (isAdded || isBoss))
                {
                    area = areas.FirstOrDefault(a => InsideOf(a).Any(p => (p - home).sqrMagnitude <= size * size / 16f));
                }
                var inside = area != null ? InsideOf(area) : null;
                // The game's own icons are only kept inside an area they were drawn inside to begin with
                if (inside != null && !isAdded && !isBoss && !inside.Any(p => (p - home).sqrMagnitude <= size * size))
                {
                    inside = null;
                }
                icons.Add(new Icon
                {
                    T = b.transform,
                    Home = home,
                    At = home,
                    Mobility = pinned.Contains(b.gameObject) ? PinnedMobility : isAdded ? 1f : isBoss ? 0.5f : 0.15f,
                    Area = area,
                    // An icon pinned on a drawing stays exactly there
                    Inside = inside != null && inside.Count > 0 && !pinned.Contains(b.gameObject) ? inside : null,
                    Group = groups.TryGetValue(b.gameObject, out var group) ? group : null,
                });
            }
            PlaceGroups(icons, size / 4f, gap, content);

            for (int it = 0; it < Iterations; it++)
            {
                for (int i = 0; i < icons.Count; i++)
                {
                    for (int j = i + 1; j < icons.Count; j++)
                    {
                        var a = icons[i];
                        var b = icons[j];
                        Vector2 d = b.At - a.At;
                        float dist = d.magnitude;
                        if (dist >= gap)
                        {
                            continue;
                        }
                        // Icons on the same spot: a fixed direction per pair, so the result does not change between runs
                        Vector2 dir = dist > 0.01f ? d / dist : (Vector2)(Quaternion.Euler(0f, 0f, (i * 7 + j * 13) % 360) * Vector2.right);
                        float total = a.Mobility + b.Mobility;
                        if (total <= 0f)
                        {
                            continue;
                        }
                        float push = (gap - dist) * 0.5f;
                        a.At -= dir * push * 2f * a.Mobility / total;
                        b.At += dir * push * 2f * b.Mobility / total;
                    }
                }
                foreach (var icon in icons.Where(i => i.Mobility > PinnedMobility))
                {
                    icon.At += (icon.Home - icon.At) * Pull * icon.Mobility;
                    if (icon.Inside != null)
                    {
                        icon.At = Nearest(icon.Inside, icon.At, size / 4f);
                    }
                }
            }

            // Pushing apart can stall where a push points out of a narrow area and the area pulls the icons back
            // (A4_S6's flat room, two icons on the same spot pushed vertically): an icon still too close goes to
            // the nearest point of its area that is far enough from every other icon
            foreach (var icon in icons.Where(i => i.Inside != null && i.Mobility > PinnedMobility).OrderByDescending(i => i.Mobility))
            {
                if (icons.All(o => o == icon || (o.At - icon.At).magnitude >= gap * 0.95f))
                {
                    continue;
                }
                var free = icon.Inside.Where(p => icons.All(o => o == icon || (o.At - p).magnitude >= gap))
                    .OrderBy(p => (p - icon.At).sqrMagnitude).Take(1).ToList();
                if (free.Count > 0)
                {
                    Plugin.Log.LogInfo($"[Layout] {icon.T.name}: settled {(free[0] - icon.At).magnitude / size:F1} icons away from a close icon");
                    icon.At = free[0];
                }
            }

            int moved = 0;
            foreach (var icon in icons)
            {
                float shift = (icon.At - icon.Home).magnitude / size;
                if (shift > 0.2f)
                {
                    moved++;
                    Plugin.Log.LogInfo($"[Layout] {icon.T.name} ({(icon.Area != null ? icon.Area.mapData.sceneID : "no area")}): moved {shift:F1} icons");
                }
                icon.T.position = content.TransformPoint(icon.At);
            }
            int close = 0;
            for (int i = 0; i < icons.Count; i++)
            {
                for (int j = i + 1; j < icons.Count; j++)
                {
                    if ((icons[i].At - icons[j].At).magnitude < gap * 0.9f)
                    {
                        close++;
                        Plugin.Log.LogWarning($"[Layout] Still close: {icons[i].T.name} ({icons[i].Area?.mapData.sceneID}) / "
                            + $"{icons[j].T.name} ({icons[j].Area?.mapData.sceneID}) {(icons[i].At - icons[j].At).magnitude / size:F1} icons");
                    }
                }
            }
            Plugin.Log.LogInfo($"[Layout] {icons.Count} icons, {icons.Count(i => i.Inside != null)} kept in their area, {icons.Count(i => i.Mobility == 0f)} pinned, "
                + $"moved {moved}, {close} pairs still close, icon size {size:F0}");
        }

        /// <summary>
        /// Puts the game's own icons back where they were (outside memory mode).
        /// </summary>
        internal static void Restore(TeleportUIPanelController panel)
        {
            var content = panel.scrollRect.content;
            foreach (var pair in Home)
            {
                if (pair.Key != null)
                {
                    pair.Key.position = content.TransformPoint(pair.Value);
                }
            }
        }

        /// <summary>
        /// The point of the list nearest to p; p itself if it is within a grid step of one.
        /// </summary>
        private static Vector2 Nearest(List<Vector2> points, Vector2 p, float step)
        {
            Vector2 best = p;
            float bestSq = float.MaxValue;
            foreach (var q in points)
            {
                float sq = (q - p).sqrMagnitude;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = q;
                }
            }
            return bestSq <= step * step ? p : best;
        }

        /// <summary>
        /// Grid points (map content coordinates) inside the area's drawn shape, with a margin on all four sides.
        /// The whole image rectangle if its pixels cannot be read.
        /// </summary>
        private static List<Vector2> InsidePoints(MinimapAreaUIButton area, RectTransform content, float step, float margin)
        {
            var corners = new Vector3[4];
            area.MapImage.rectTransform.GetWorldCorners(corners);
            Vector2 c0 = content.InverseTransformPoint(corners[0]);
            Vector2 c2 = content.InverseTransformPoint(corners[2]);
            var mask = MaskOf(area.MapImage.sprite);
            bool Opaque(Vector2 q)
            {
                float u = (q.x - c0.x) / (c2.x - c0.x);
                float v = (q.y - c0.y) / (c2.y - c0.y);
                if (u < 0f || u > 1f || v < 0f || v > 1f)
                {
                    return false;
                }
                if (mask == null)
                {
                    return true;
                }
                int x = Mathf.Clamp((int)(u * mask.Width), 0, mask.Width - 1);
                int y = Mathf.Clamp((int)(v * mask.Height), 0, mask.Height - 1);
                return mask.Pixels[y * mask.Width + x].a >= AlphaInside * 255f;
            }
            var list = new List<Vector2>();
            int total = 0;
            for (float x = Mathf.Min(c0.x, c2.x); x <= Mathf.Max(c0.x, c2.x); x += step)
            {
                for (float y = Mathf.Min(c0.y, c2.y); y <= Mathf.Max(c0.y, c2.y); y += step)
                {
                    total++;
                    var p = new Vector2(x, y);
                    if (Opaque(p) && Opaque(p + new Vector2(margin, 0f)) && Opaque(p - new Vector2(margin, 0f))
                        && Opaque(p + new Vector2(0f, margin)) && Opaque(p - new Vector2(0f, margin)))
                    {
                        list.Add(p);
                    }
                }
            }
            Plugin.Log.LogInfo($"[Layout] Area {area.mapData.sceneID}: {list.Count}/{total} grid points inside"
                + $"{(mask == null ? " (image not readable, whole rectangle)" : "")}, image {area.MapImage.type} preserveAspect={area.MapImage.preserveAspect}");
            return list;
        }

        /// <summary>
        /// The sprite's pixels, read through a render texture (map textures are not CPU readable).
        /// </summary>
        private static Mask MaskOf(Sprite sprite)
        {
            if (sprite == null)
            {
                return null;
            }
            if (Masks.TryGetValue(sprite, out var cached))
            {
                return cached;
            }
            Mask mask = null;
            RenderTexture rt = null;
            var previous = RenderTexture.active;
            try
            {
                var tex = sprite.texture;
                var r = sprite.textureRect;
                rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(r.x, r.y, r.width, r.height), 0, 0);
                copy.Apply();
                mask = new Mask { Pixels = copy.GetPixels32(), Width = copy.width, Height = copy.height };
                UnityEngine.Object.Destroy(copy);
                // Diagnosis: how the alpha of the image is spread (tenths of 0..255)
                var bins = new int[11];
                foreach (var px in mask.Pixels)
                {
                    bins[px.a * 10 / 255]++;
                }
                Plugin.Log.LogInfo($"[Layout] Sprite {sprite.name} {mask.Width}x{mask.Height} (texture {tex.name} {tex.width}x{tex.height}, rect {r}): "
                    + $"alpha tenths {string.Join("/", bins)}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Layout] Cannot read {sprite.name}: {e.Message}");
            }
            finally
            {
                RenderTexture.active = previous;
                if (rt != null)
                {
                    RenderTexture.ReleaseTemporary(rt);
                }
            }
            Masks[sprite] = mask;
            return mask;
        }
    }
}
