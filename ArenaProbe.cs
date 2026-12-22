using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only (Debug.ArenaProbe, run by the auto test in each scene it reaches): surveys a scene as a place to
    /// fight Hub Yi. Writes BepInEx/arena/&lt;scene&gt;.txt with the terrain the player stands on (solid ground,
    /// one-way platforms and slopes, as world space outlines), the interactive objects (hooks, elevators,
    /// ropes, NPCs, save points...), whether the player can swing and jump there, and how Yi spawned there
    /// moves against the terrain (Yi assumes flat ground).
    /// </summary>
    internal static class ArenaProbe
    {
        internal static bool Enabled;

        // Component types worth a place on the map
        private static readonly string[] Interesting =
        {
            "Hook", "Elevator", "Rope", "Ladder", "Npc", "NPC", "SavePoint", "Teleport", "Interact", "Door", "Bridge",
            "Tree", "Platform", "Moving", "FallingOneWay", "Breakable", "Spike", "Trap", "Water", "Cutscene", "Dialogue",
        };

        internal static IEnumerator Run(string scene)
        {
            var player = Player.i;
            if (player == null)
            {
                yield break;
            }
            var lines = new List<string>();
            Vector3 home = player.transform.position;
            lines.Add($"scene {scene}");
            lines.Add($"player {home.x:F1} {home.y:F1}");
            int solid = player.solid_layer, oneway = player.oneway_layer, slope = player.onewaySlope_layer;
            lines.Add($"layers solid={Names(solid)} oneway={Names(oneway)} slope={Names(slope)}");
            Terrain(lines, scene, solid, oneway, slope);
            Objects(lines, scene);
            Plugin.Log.LogInfo($"[Arena] {scene}: {lines.Count(l => l.StartsWith("T "))} terrain outlines, {lines.Count(l => l.StartsWith("I "))} objects");

            // Can the player fight here: a swing, a jump, a roll and a talisman, pressed as the user would
            foreach (var move in new[] { "Attack1", "JumpAttack", "Roll", "FooTap" })
            {
                player.chiContainer.GainFull();
                yield return new WaitForSeconds(0.6f);
                player.transform.position = home;
                yield return null;
                var states = new List<string>();
                Vector3 p0 = player.transform.position;
                float maxY = 0f;
                var co = Plugin.Instance.StartCoroutine(PlayerMoveMeter.Perform(move));
                float t0 = Time.time;
                string last = "";
                while (Time.time - t0 < 1.2f)
                {
                    string s = player.CurrentStateType.ToString();
                    if (s != last)
                    {
                        states.Add($"{s}@{Time.time - t0:F2}");
                        last = s;
                    }
                    maxY = Mathf.Max(maxY, player.transform.position.y - p0.y);
                    yield return null;
                }
                lines.Add($"fight {move}: {string.Join(" ", states)} maxDy={maxY:F0} dx={player.transform.position.x - p0.x:F0}");
                Plugin.Log.LogInfo($"[Arena] fight {move}: {string.Join(" ", states)} maxDy={maxY:F0}");
            }
            player.transform.position = home;
            yield return new WaitForSeconds(0.8f);

            // Yi spawned here and left to fight a player standing still: where it goes against the ground under it
            var boss = HubYi.Spawn(home + new Vector3(150f, 0f, 0f));
            if (boss != null)
            {
                string dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "arena");
                Directory.CreateDirectory(dir);
                float t0 = Time.time;
                int shot = 0;
                while (Time.time - t0 < 15f && HubYi.Current == boss)
                {
                    yield return new WaitForSeconds(0.25f);
                    if (boss == null)
                    {
                        break;
                    }
                    var b = boss.transform.position;
                    var under = Physics2D.Raycast(new Vector2(b.x, b.y + 60f), Vector2.down, 2000f, solid | oneway | slope);
                    string ground = under.collider != null ? $"{under.point.y:F0} ({under.collider.name})" : "none";
                    lines.Add($"yi {Time.time - t0:F2} pos {b.x:F0} {b.y:F0} ground {ground} dxPlayer {b.x - player.transform.position.x:F0} mode {boss.ModeName}");
                    if (shot < 4 && Time.time - t0 > 1f + shot * 3.5f)
                    {
                        ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{scene}_yi{shot}.png"));
                        shot++;
                    }
                }
                if (HubYi.Current != null)
                {
                    Object.Destroy(HubYi.Current.gameObject);
                }
            }
            player.transform.position = home;
            string file = Path.Combine(BepInEx.Paths.BepInExRootPath, "arena", scene + ".txt");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, lines);
            Plugin.Log.LogInfo($"[Arena] written {file}");
        }

        /// <summary>Logs every music and ambience change, to find a scene's tracks.</summary>
        [HarmonyLib.HarmonyPatch(typeof(AmbienceManager), nameof(AmbienceManager.PlayAmbience), typeof(AmbienceManager.AmbienceType), typeof(string), typeof(AmbienceManager.BGMLayerState), typeof(float), typeof(float))]
        private static class MusicLog
        {
            private static void Prefix(AmbienceManager.AmbienceType type, string ambience, AmbienceManager.BGMLayerState layerState)
            {
                if (Enabled || YiArena.Active)
                {
                    Plugin.Log.LogInfo($"[Arena] {Time.time:F2} music {type} {ambience} {layerState}");
                }
            }
        }

        private static string Names(int mask)
        {
            return string.Join("+", Enumerable.Range(0, 32).Where(i => (mask & (1 << i)) != 0).Select(LayerMask.LayerToName));
        }

        /// <summary>Every collider the player can stand on or run into, as world space outlines.</summary>
        private static void Terrain(List<string> lines, string scene, int solid, int oneway, int slope)
        {
            foreach (var c in Object.FindObjectsOfType<Collider2D>().Where(c => c.gameObject.scene.name == scene && c.enabled))
            {
                int bit = 1 << c.gameObject.layer;
                string kind = (bit & solid) != 0 ? "S" : (bit & oneway) != 0 ? "O" : (bit & slope) != 0 ? "OS" : null;
                if (kind == null || c.isTrigger)
                {
                    continue;
                }
                string name = c.name.Replace(' ', '_');
                foreach (var path in Outlines(c))
                {
                    lines.Add($"T {kind} {name} {c.GetType().Name} " + string.Join(" ", path.Select(p => $"{p.x:F0},{p.y:F0}")));
                }
            }
        }

        private static IEnumerable<Vector2[]> Outlines(Collider2D c)
        {
            var t = c.transform;
            switch (c)
            {
                case BoxCollider2D b:
                    {
                        var h = b.size / 2f;
                        yield return new[] { new Vector2(-h.x, -h.y), new Vector2(h.x, -h.y), new Vector2(h.x, h.y), new Vector2(-h.x, h.y), new Vector2(-h.x, -h.y) }
                            .Select(p => (Vector2)t.TransformPoint(p + b.offset)).ToArray();
                        break;
                    }
                case PolygonCollider2D p:
                    for (int i = 0; i < p.pathCount; i++)
                    {
                        var pts = p.GetPath(i);
                        yield return pts.Concat(new[] { pts[0] }).Select(v => (Vector2)t.TransformPoint(v + p.offset)).ToArray();
                    }
                    break;
                case EdgeCollider2D e:
                    yield return e.points.Select(v => (Vector2)t.TransformPoint(v + e.offset)).ToArray();
                    break;
                case CompositeCollider2D cc:
                    for (int i = 0; i < cc.pathCount; i++)
                    {
                        var pts = new Vector2[cc.GetPathPointCount(i)];
                        cc.GetPath(i, pts);
                        yield return pts.Concat(new[] { pts[0] }).Select(v => (Vector2)t.TransformPoint(v)).ToArray();
                    }
                    break;
                default:
                    {
                        var bd = c.bounds;
                        yield return new[] { new Vector2(bd.min.x, bd.min.y), new Vector2(bd.max.x, bd.min.y), new Vector2(bd.max.x, bd.max.y), new Vector2(bd.min.x, bd.max.y), new Vector2(bd.min.x, bd.min.y) };
                        break;
                    }
            }
        }

        /// <summary>A count of the scene's component types, and where the interesting ones are.</summary>
        private static void Objects(List<string> lines, string scene)
        {
            var all = Object.FindObjectsOfType<MonoBehaviour>(true).Where(m => m != null && m.gameObject.scene.name == scene).ToList();
            foreach (var g in all.GroupBy(m => m.GetType().Name).OrderByDescending(g => g.Count()).Take(120))
            {
                lines.Add($"C {g.Key} {g.Count()}");
            }
            foreach (var m in all.Where(m => Interesting.Any(k => m.GetType().Name.Contains(k))))
            {
                var p = m.transform.position;
                lines.Add($"I {m.GetType().Name} {m.name.Replace(' ', '_')} {p.x:F0} {p.y:F0} active={m.gameObject.activeInHierarchy}");
            }
        }
    }
}
