using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// The pictures of the two Celestial Enforcers of the Yi arena's intro (YiEscort). No game art is shipped:
    /// the first time the Battle Memories hub is reached, the scene of the Enforcer Huanxian is loaded beside it,
    /// switched off at once, and a copy of his idle clip and of the white bars he arrives in is drawn frame by
    /// frame into one file in BepInEx/cache. Later runs only read that file.
    /// </summary>
    internal sealed class EscortArt : MonoBehaviour
    {
        internal const float Rate = 24f;
        internal const float PixelsPerUnit = 4f;
        /// <summary>The bars' frames kept: from the first bar to the densest, still all white.</summary>
        private const int BarsFirst = 14, BarsLast = 70;

        private const string HomeScene = "A7_S2_SectionF_MiniBossFight";
        private const string FigureName = "Miniboss_Phoneix";
        private const string DummyName = "StealthMonster_Flying Teleport Wizard_MiniBoss_Dummy";
        /// <summary>First number of the file; another one means the file is made anew.</summary>
        private const int FileVersion = 1;
        private const int Width = 384, Height = 640;
        /// <summary>The picture's centre relative to the figure's own position, in units.</summary>
        private const float CentreUp = -25f;
        /// <summary>Where the copies are drawn: far from any level, so no other camera sees them.</summary>
        private static readonly Vector3 Studio = new Vector3(60000f, 60000f, 0f);
        private const float HubSettle = 1f;

        private static string FilePath => Path.Combine(BepInEx.Paths.CachePath, "BattleMemoriesExtended", "escort.bin");

        /// <summary>The drawn part of one picture; the pivot is the figure's own position.</summary>
        internal struct Picture
        {
            internal Vector2 Pivot;
            internal byte[] Png;
        }

        private float hubSince = -1f;

        private void Update()
        {
            if (Current())
            {
                enabled = false;
                return;
            }
            bool ready = TeleportTabUnlock.InMemoryMode && SingletonBehaviour<GameCore>.IsAvailable() && InHub()
                && SingletonBehaviour<GameCore>.Instance.currentCoreState == GameCore.GameCoreState.Playing;
            if (!ready)
            {
                hubSince = -1f;
                return;
            }
            if (hubSince < 0f)
            {
                hubSince = Time.realtimeSinceStartup;
            }
            else if (Time.realtimeSinceStartup - hubSince >= HubSettle)
            {
                // Once per game run: a failure is not tried again on each frame in the hub
                enabled = false;
                StartCoroutine(Make());
            }
        }

        internal static bool InHub()
        {
            var level = SingletonBehaviour<GameCore>.IsAvailable() ? SingletonBehaviour<GameCore>.Instance.gameLevel : null;
            return level != null && level.gameObject.scene.name == HubYi.HubScene;
        }

        private static bool Current()
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    return false;
                }
                using (var r = new BinaryReader(File.OpenRead(FilePath)))
                {
                    return r.ReadInt32() == FileVersion;
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[Escort] {FilePath}: {e.Message}");
                return false;
            }
        }

        /// <summary>Reads the pictures; false when they are not there (yet).</summary>
        internal static bool Read(out List<Picture> idle, out List<Picture> bars)
        {
            idle = new List<Picture>();
            bars = new List<Picture>();
            if (!Current())
            {
                return false;
            }
            try
            {
                using (var r = new BinaryReader(File.OpenRead(FilePath)))
                {
                    r.ReadInt32();
                    foreach (var list in new[] { idle, bars })
                    {
                        int count = r.ReadInt32();
                        for (int i = 0; i < count; i++)
                        {
                            var pivot = new Vector2(r.ReadSingle(), r.ReadSingle());
                            list.Add(new Picture { Pivot = pivot, Png = r.ReadBytes(r.ReadInt32()) });
                        }
                    }
                }
                return idle.Count > 0 && bars.Count > 0;
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[Escort] {FilePath}: {e.Message}");
                return false;
            }
        }

        private static void Write(List<Picture> idle, List<Picture> bars)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            // Written aside and then moved, so a game closed halfway leaves no broken file
            string part = FilePath + ".part";
            using (var w = new BinaryWriter(File.Create(part)))
            {
                w.Write(FileVersion);
                foreach (var list in new[] { idle, bars })
                {
                    w.Write(list.Count);
                    foreach (var p in list)
                    {
                        w.Write(p.Pivot.x);
                        w.Write(p.Pivot.y);
                        w.Write(p.Png.Length);
                        w.Write(p.Png);
                    }
                }
            }
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }
            File.Move(part, FilePath);
        }

        // ---- Borrowing the scene

        /// <summary>The next level of HomeScene to wake is the borrowed one.</summary>
        private static bool borrowing;
        private static GameLevel borrowed;

        /// <summary>
        /// The borrowed level must not register as the current one when it wakes, nor undo that when it goes:
        /// a level that wakes takes over the game.
        /// </summary>
        [HarmonyPatch(typeof(GameLevel))]
        private static class LevelPatch
        {
            [HarmonyPatch("Awake"), HarmonyPrefix]
            private static bool Awake(GameLevel __instance)
            {
                if (!borrowing || __instance.gameObject.scene.name != HomeScene)
                {
                    return true;
                }
                borrowing = false;
                borrowed = __instance;
                return false;
            }

            [HarmonyPatch("OnDestroy"), HarmonyPrefix]
            private static bool OnDestroy(GameLevel __instance) => !ReferenceEquals(__instance, borrowed);
        }

        private IEnumerator Make()
        {
            float start = Time.realtimeSinceStartup;
            var scene = default(Scene);
            void Loaded(Scene s, LoadSceneMode mode)
            {
                if (s.name == HomeScene && mode == LoadSceneMode.Additive)
                {
                    scene = s;
                    foreach (var go in s.GetRootGameObjects())
                    {
                        go.SetActive(false);
                    }
                }
            }
            SceneManager.sceneLoaded += Loaded;
            borrowing = true;
            var op = SceneManager.LoadSceneAsync(HomeScene, LoadSceneMode.Additive);
            while (op != null && !op.isDone)
            {
                yield return null;
            }
            borrowing = false;
            SceneManager.sceneLoaded -= Loaded;
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Plugin.Log.LogWarning("[Escort] the Enforcer's scene did not load");
                yield break;
            }

            var idle = new List<Picture>();
            var bars = new List<Picture>();
            GameObject idleCopy = null, barsCopy = null;
            AnimationClip idleClip = null, arriveClip = null;
            try
            {
                Find(scene, out var idleBody, out idleClip, out var arriveBody, out arriveClip);
                if (idleClip != null && arriveClip != null)
                {
                    idleCopy = Copy(idleBody, false);
                    barsCopy = Copy(arriveBody, true);
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[Escort] {e}");
            }
            if (idleCopy != null && barsCopy != null)
            {
                yield return Draw(idleCopy, idleClip, 0, Mathf.CeilToInt(idleClip.length * Rate) - 1, idle);
                yield return Draw(barsCopy, arriveClip, BarsFirst, BarsLast, bars);
            }
            else
            {
                Plugin.Log.LogWarning($"[Escort] not found in the Enforcer's scene: idle={idleClip != null} arrival={arriveClip != null}");
            }
            foreach (var copy in new[] { idleCopy, barsCopy })
            {
                if (copy != null)
                {
                    Destroy(copy.transform.parent.gameObject);
                }
            }
            // Gone already when the player went on to another scene meanwhile
            if (scene.isLoaded)
            {
                var un = SceneManager.UnloadSceneAsync(scene);
                while (un != null && !un.isDone)
                {
                    yield return null;
                }
            }
            if (idle.Count == 0 || bars.Count != BarsLast - BarsFirst + 1)
            {
                Plugin.Log.LogInfo($"[Escort] pictures not finished ({idle.Count}+{bars.Count}), made at the next start");
                yield break;
            }
            try
            {
                Write(idle, bars);
                Plugin.Log.LogInfo($"[Escort] {idle.Count}+{bars.Count} pictures made in {Time.realtimeSinceStartup - start:F1}s, {new FileInfo(FilePath).Length / 1024} KB");
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[Escort] {FilePath}: {e.Message}");
            }
        }

        /// <summary>The Enforcer's rig with his idle clip, and the rig of his arrival's stand-in with its clip.</summary>
        private static void Find(Scene scene, out Transform idleBody, out AnimationClip idleClip, out Transform arriveBody, out AnimationClip arriveClip)
        {
            idleBody = arriveBody = null;
            idleClip = arriveClip = null;
            foreach (var figure in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Where(t => t.name == FigureName))
            {
                var animator = figure.parent.GetComponent<Animator>();
                if (animator == null)
                {
                    continue;
                }
                bool dummy = false;
                for (var p = figure; p != null; p = p.parent)
                {
                    dummy |= p.name == DummyName;
                }
                if (!dummy && figure.GetComponentInParent<MonsterBase>(true) != null && animator.runtimeAnimatorController != null)
                {
                    idleBody = figure.parent;
                    idleClip = animator.runtimeAnimatorController.animationClips.FirstOrDefault(c => c != null && c.name.StartsWith("0_Idle(Flying)"));
                }
                var director = dummy ? figure.GetComponentInParent<PlayableDirector>(true) : null;
                if (director != null && director.playableAsset is TimelineAsset timeline)
                {
                    foreach (var track in timeline.GetOutputTracks().OfType<AnimationTrack>())
                    {
                        if (ReferenceEquals(director.GetGenericBinding(track), animator))
                        {
                            arriveBody = figure.parent;
                            arriveClip = track.GetClips().Select(c => c.animationClip).FirstOrDefault(c => c != null);
                        }
                    }
                }
            }
        }

        /// <summary>A copy of a rig that only draws, inactive until it is drawn.</summary>
        private static GameObject Copy(Transform source, bool barsOnly)
        {
            var holder = new GameObject("EscortStudio");
            holder.SetActive(false);
            DontDestroyOnLoad(holder);
            holder.transform.position = Studio;
            var copy = Instantiate(source.gameObject, holder.transform);
            copy.transform.localPosition = Vector3.zero;
            foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                // Kept: the scripts that put the clips' colours into the materials, and the one that copies the body's frame
                string n = mb.GetType().Name;
                if (!n.StartsWith("_2dxFX") && n != "SpriteFollower")
                {
                    DestroyImmediate(mb);
                }
            }
            foreach (var c in copy.GetComponentsInChildren<Collider2D>(true))
            {
                c.enabled = false;
            }
            // Only the figure: glows blend with what is behind them, and the rest of the rig is his attacks
            var figure = copy.transform.Find(FigureName);
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                r.forceRenderingOff = !r.transform.IsChildOf(figure) || r.name == "Glow" || r.name == "Light" || r.name == "Shadow"
                    || barsOnly != r is ParticleSystemRenderer;
            }
            // Posed by hand, frame by frame
            copy.GetComponent<Animator>().enabled = false;
            AutoAttributeManager.AutoReferenceAllChildren(copy);
            copy.SetActive(true);
            return copy;
        }

        /// <summary>
        /// Draws frames first..last of a clip, one per game frame. Each is drawn on black and on white, which gives
        /// its transparency whatever blending its materials use.
        /// </summary>
        private static IEnumerator Draw(GameObject copy, AnimationClip clip, int first, int last, List<Picture> into)
        {
            var camGo = new GameObject("EscortCamera");
            DontDestroyOnLoad(camGo);
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = Height / PixelsPerUnit / 2f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 2000f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            camGo.transform.position = Studio + new Vector3(0f, CentreUp, -1000f);
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);

            clip.SampleAnimation(copy, 0f);
            copy.transform.parent.gameObject.SetActive(true);
            var particles = copy.GetComponentsInChildren<ParticleSystem>(true).Where(p => p.transform.IsChildOf(copy.transform.Find(FigureName))).ToArray();
            for (int i = 0; i <= last; i++)
            {
                clip.SampleAnimation(copy, i / Rate);
                // The colour scripts read the clip's values in their own update
                yield return null;
                // Clip or copy gone with its scene: the player went on
                if (copy == null || clip == null)
                {
                    break;
                }
                foreach (var p in particles)
                {
                    if (p != null && p.gameObject.activeInHierarchy)
                    {
                        p.Simulate(1f / Rate, false, false, true);
                    }
                }
                if (i >= first)
                {
                    into.Add(Cut(Shoot(cam, rt, tex, Color.black), Shoot(cam, rt, tex, Color.white)));
                }
            }
            // Out of the way: the other copy is drawn at the same place
            if (copy != null)
            {
                copy.transform.parent.gameObject.SetActive(false);
            }
            cam.targetTexture = null;
            Destroy(camGo);
            Destroy(rt);
            Destroy(tex);
        }

        private static Color32[] Shoot(Camera cam, RenderTexture rt, Texture2D tex, Color back)
        {
            cam.backgroundColor = back;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            RenderTexture.active = prev;
            return tex.GetPixels32();
        }

        /// <summary>The drawn part, with its colour and transparency worked out from the two backgrounds.</summary>
        private static Picture Cut(Color32[] black, Color32[] white)
        {
            int x0 = Width, x1 = -1, y0 = Height, y1 = -1;
            for (int i = 0; i < black.Length; i++)
            {
                Color32 b = black[i], w = white[i];
                int a = 255 - Mathf.Clamp((w.r - b.r + w.g - b.g + w.b - b.b) / 3, 0, 255);
                if (a <= 2)
                {
                    black[i] = default;
                    continue;
                }
                black[i] = new Color32((byte)Mathf.Min(255, b.r * 255 / a), (byte)Mathf.Min(255, b.g * 255 / a), (byte)Mathf.Min(255, b.b * 255 / a), (byte)a);
                int x = i % Width, y = i / Width;
                x0 = Mathf.Min(x0, x);
                x1 = Mathf.Max(x1, x);
                y0 = Mathf.Min(y0, y);
                y1 = Mathf.Max(y1, y);
            }
            if (x1 < 0)
            {
                x0 = x1 = y0 = y1 = 0;
            }
            int cw = x1 - x0 + 1, ch = y1 - y0 + 1;
            var px = new Color32[cw * ch];
            for (int y = 0; y < ch; y++)
            {
                System.Array.Copy(black, (y + y0) * Width + x0, px, y * cw, cw);
            }
            var tex = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            var png = tex.EncodeToPNG();
            Destroy(tex);
            return new Picture
            {
                Pivot = new Vector2((Width / 2f - x0) / cw, (Height / 2f - CentreUp * PixelsPerUnit - y0) / ch),
                Png = png,
            };
        }
    }
}
