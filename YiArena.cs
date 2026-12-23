using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Hub Yi's arena: Eigong's boss room entered through its own Battle Memories entry (SceneEntryButtons
    /// variant "Yi"). There the room's cutscenes do not play, Eigong is taken out, Yi spawns across from the
    /// player with Eigong's third phase music, the room's push-away walls bound Yi, and beating Yi returns
    /// to the hub. A death goes through the game's own respawn, which keeps the variant.
    /// </summary>
    internal sealed class YiArena : MonoBehaviour
    {
        internal const string Scene = "A11_S0_Boss_YiGung";
        internal const string VariantName = "Yi";
        internal const string Music = "BGM_Boss_A11_P3";
        private const float SpawnDelay = 0.5f;
        private const float SpawnDistance = 300f;
        private const float ReturnDelay = 3f;

        /// <summary>Arena x bounds: the camera's edge walls, which keep the player on screen (NaN: none).</summary>
        internal static float MinX = float.NaN;
        internal static float MaxX = float.NaN;

        private Object level;
        private float levelSince;
        private bool spawned;
        private float deadSince = -1f;
        private bool returning;
        private CameraBoundWalls camWalls;
        /// <summary>Walls this arena voted on: the boss fight's own vote went with Eigong.</summary>
        private CameraBoundWalls votedWalls;
        private float nextClear;

        private static readonly AccessTools.FieldRef<SimpleCutsceneManager, bool> OnMissionRef =
            AccessTools.FieldRefAccess<SimpleCutsceneManager, bool>("_onMission");
        private static readonly System.Collections.Generic.HashSet<SimpleCutsceneManager> Skipped =
            new System.Collections.Generic.HashSet<SimpleCutsceneManager>();

        internal static bool HasBounds => !float.IsNaN(MinX) && !float.IsNaN(MaxX);

        /// <summary>True in Eigong's room entered through the Yi entry.</summary>
        internal static bool Active
        {
            get
            {
                if (ScenePresets.ActiveKey != Scene + " (" + VariantName + ")" || Player.i == null
                    || !SingletonBehaviour<GameCore>.IsAvailable())
                {
                    return false;
                }
                var gl = SingletonBehaviour<GameCore>.Instance.gameLevel;
                return gl != null && gl.gameObject.scene.name == Scene;
            }
        }

        private void Update()
        {
            if (!Active)
            {
                Unblock();
                if (level != null)
                {
                    level = null;
                    MinX = MaxX = float.NaN;
                }
                return;
            }
            var gl = SingletonBehaviour<GameCore>.Instance.gameLevel;
            if (gl != level)
            {
                // A new load of the room, the first entry or a respawn after a death
                level = gl;
                levelSince = Time.time;
                spawned = false;
                deadSince = -1f;
                returning = false;
                Unblock();
                camWalls = null;
                nextClear = 0f;
                Skipped.Clear();
                Plugin.Log.LogInfo("[YiArena] entered");
            }
            ReadBounds();
            SkipCutscenes();
            if (Time.time >= nextClear)
            {
                // The skipped cutscenes' ends may bring Eigong or his dummy back: keep them out the whole time
                nextClear = Time.time + 0.25f;
                RemoveEigong();
                FollowYi();
                KeepListener();
            }
            if (!spawned)
            {
                if (Time.time - levelSince >= SpawnDelay)
                {
                    Begin();
                }
                return;
            }
            var yi = HubYi.Current;
            if (yi == null || returning)
            {
                return;
            }
            if (!yi.IsDead)
            {
                deadSince = -1f;
                return;
            }
            if (deadSince < 0f)
            {
                Unblock();
                deadSince = Time.time;
                Plugin.Log.LogInfo("[YiArena] Yi defeated");
            }
            else if (Time.time - deadSince >= ReturnDelay)
            {
                returning = true;
                Plugin.Log.LogInfo("[YiArena] returning to the hub");
                SingletonBehaviour<GameCore>.Instance.TeleportToSavePoint(ScriptableObjectSingleton<GameConfig>.Instance.memoryChallengeStartPoint);
            }
        }

        /// <summary>
        /// The skipped intro leaves the sound listener on GameCore at the world's origin, far from the fight, so
        /// sounds that fade with distance go unheard: put it back on the player, as the game does on entering a scene.
        /// </summary>
        private static readonly System.Reflection.FieldInfo ListenerField = AccessTools.Field(typeof(SoundManager), "audioListener");

        private static void KeepListener()
        {
            var core = SingletonBehaviour<GameCore>.Instance;
            // Read as a Component: its own type lives in a Wwise assembly the mod does not reference
            var listener = core.soundManager != null ? ListenerField.GetValue(core.soundManager) as Component : null;
            if (listener == null || Player.i == null || core.currentCoreState == GameCore.GameCoreState.ChangingScene)
            {
                return;
            }
            if (listener.transform.parent != Player.i.transform)
            {
                Plugin.Log.LogInfo($"[YiArena] sound listener back on the player (was on {(listener.transform.parent != null ? listener.transform.parent.name : "-")})");
                core.soundManager.SetListenerTarget(Player.i.transform);
            }
        }

        /// <summary>
        /// A cutscene of the room that starts is ended at once through the game's own skip (the timeline jumps to
        /// its end), so its end still hands the camera and the player's control back.
        /// </summary>
        private static void SkipCutscenes()
        {
            foreach (var c in Object.FindObjectsOfType<SimpleCutsceneManager>())
            {
                if (c.gameObject.scene.name == Scene && OnMissionRef(c) && c.playableDirector != null && Skipped.Add(c))
                {
                    Plugin.Log.LogInfo($"[YiArena] skipped cutscene {c.name}");
                    c.TrySkip();
                }
            }
        }

        /// <summary>
        /// Takes out every boss level monster of the room (Eigong), the cutscenes' Eigong dummies, and any boss
        /// health bar but Yi's (the skipped intro's end shows Eigong's).
        /// </summary>
        private static void RemoveEigong()
        {
            foreach (var bar in Object.FindObjectsOfType<UIBossHP>())
            {
                if (HubYi.Current != null && !HubYi.Current.IsDead && bar != HubYi.Current.HpUi && bar.gameObject.activeSelf)
                {
                    Plugin.Log.LogInfo($"[YiArena] hid boss bar {bar.name}");
                    bar.gameObject.SetActive(false);
                }
            }
            foreach (var a in Object.FindObjectsOfType<Animator>())
            {
                if (a.name == "YiGung_Dummy" && a.gameObject.scene.name == Scene)
                {
                    Plugin.Log.LogInfo($"[YiArena] hid {a.name} at {a.transform.position.x:F0},{a.transform.position.y:F0}");
                    a.gameObject.SetActive(false);
                }
            }
            foreach (var m in Object.FindObjectsOfType<MonsterBase>())
            {
                if (m.monsterStat != null && m.monsterStat.monsterLevel >= MonsterLevel.MiniBoss && m.gameObject.activeSelf)
                {
                    Plugin.Log.LogInfo($"[YiArena] removed {m.name} ({m.monsterStat.monsterLevel}) at {m.transform.position.x:F0},{m.transform.position.y:F0}");
                    m.gameObject.SetActive(false);
                }
            }
        }

        private void Begin()
        {
            spawned = true;
            if (camWalls != null)
            {
                // Keep the player on screen as the boss fight does; Yi is held between the same walls
                camWalls.VoteBlockPlayer(this);
                votedWalls = camWalls;
                ReadBounds();
            }
            Plugin.Log.LogInfo($"[YiArena] bounds {MinX:F0}..{MaxX:F0} walls={(camWalls != null ? camWalls.name + " active=" + camWalls.isActiveAndEnabled + " at " + camWalls.transform.position.x.ToString("F0") : "none")}");
            var player = Player.i;
            float px = player.transform.position.x;
            // Across from the player, on the side with more room
            float dir = 1f;
            if (HasBounds)
            {
                dir = MaxX - px >= px - MinX ? 1f : -1f;
            }
            float x = px + dir * SpawnDistance;
            if (HasBounds)
            {
                x = Mathf.Clamp(x, MinX + 60f, MaxX - 60f);
            }
            var yi = HubYi.Spawn(new Vector3(x, player.transform.position.y, player.transform.position.z));
            Plugin.Log.LogInfo($"[YiArena] Yi spawned={yi != null} at x={x:F0}, player x={px:F0}");
            try
            {
                SingletonBehaviour<ApplicationCore>.Instance.soundManager.ambienceManager.PlayAmbience(
                    AmbienceManager.AmbienceType.BGM, Music, AmbienceManager.BGMLayerState.EventStat, 0f, 1f);
                Plugin.Log.LogInfo($"[YiArena] music {Music}");
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[YiArena] music: {e.Message}");
            }
        }

        /// <summary>
        /// The camera's edge walls (CameraBoundWalls) follow the camera every frame and push the player back on
        /// screen; Yi is held between the same two walls.
        /// </summary>
        private void ReadBounds()
        {
            if (camWalls == null)
            {
                camWalls = Resources.FindObjectsOfTypeAll<CameraBoundWalls>().FirstOrDefault(w => w != null && w.gameObject.scene.name == Scene);
            }
            if (camWalls == null || !camWalls.isActiveAndEnabled || camWalls.leftWall == null || camWalls.rightWall == null
                || camWalls.leftWall.parentSolid == null || camWalls.rightWall.parentSolid == null)
            {
                MinX = MaxX = float.NaN;
                return;
            }
            MinX = camWalls.leftWall.parentSolid.bounds.max.x;
            MaxX = camWalls.rightWall.parentSolid.bounds.min.x;
        }

        private void Unblock()
        {
            if (votedWalls != null)
            {
                votedWalls.RevokeVoteBlockPlayer(this);
            }
            votedWalls = null;
        }

        internal static string TestResult = "";

        /// <summary>
        /// Auto test: the fight goes on for a while with the player standing still, then the player walks far
        /// left and back right, so the camera carries the fight along the room. Yi must stay on screen, within the
        /// camera walls of each moment; then Yi is beaten and the room must hand over to the hub.
        /// </summary>
        internal static IEnumerator Test()
        {
            var player = Player.i;
            var yi = HubYi.Current;
            float t0 = Time.time;
            while (yi == null && Time.time - t0 < 5f)
            {
                yield return null;
                yi = HubYi.Current;
            }
            if (yi == null)
            {
                TestResult = "no Yi";
                yield break;
            }
            string dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "mapshots", "yiarena");
            System.IO.Directory.CreateDirectory(dir);
            int eigong = Object.FindObjectsOfType<MonsterBase>().Count(m => m.monsterStat != null && m.monsterStat.monsterLevel >= MonsterLevel.MiniBoss);
            float minYi = float.MaxValue, maxYi = float.MinValue;
            int frames = 0, outside = 0;
            float worst = 0f;
            int shot = 0;
            SoundLog.On = true;
            for (int s = 0; s < 16 && HubYi.Current == yi; s++)
            {
                // The player walks: left from 4 s to 9 s, right from 10 s to 15 s, and the camera follows
                if (s == 4 || s == 10 || s == 15)
                {
                    PlayerMoveMeter.SetHeld("Left", s == 4);
                    PlayerMoveMeter.SetHeld("Right", s == 10);
                    Plugin.Log.LogInfo($"[YiArena] test: player walks {(s == 4 ? "left" : s == 10 ? "right" : "no more")} from x={player.transform.position.x:F0}");
                }
                for (float t = 0f; t < 1f && HubYi.Current == yi; t += Time.deltaTime)
                {
                    float x = yi.transform.position.x;
                    minYi = Mathf.Min(minYi, x);
                    maxYi = Mathf.Max(maxYi, x);
                    if (HasBounds)
                    {
                        // Past the camera walls of this moment, with some slack for a frame of lag
                        float past = Mathf.Max(MinX - x, x - MaxX);
                        frames++;
                        if (past > 10f)
                        {
                            outside++;
                            worst = Mathf.Max(worst, past);
                        }
                    }
                    yield return null;
                }
                var cam = Resources.FindObjectsOfTypeAll<CameraBoundWalls>().FirstOrDefault(w => w != null && w.gameObject.scene.name == Scene);
                Plugin.Log.LogInfo($"[YiArena] test t={s + 1} cam x={(cam != null ? cam.transform.position.x : 0f):F0} bounds={MinX:F0}..{MaxX:F0} yi={yi.ModeName} x={yi.transform.position.x:F0} y={yi.transform.position.y:F0} player x={player.transform.position.x:F0} input={player.playerInput.currentStateType}");
                if (s == 2 || s == 10)
                {
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, $"fight{shot++}.png"));
                }
            }
            SoundLog.On = false;
            PlayerMoveMeter.SetHeld("Left", false);
            PlayerMoveMeter.SetHeld("Right", false);
            // Written before leaving the room: its bounds are cleared on the way out
            string fight = $"eigong={eigong} yiRange={minYi:F0}..{maxYi:F0} onScreen={(frames > 0 && outside == 0)} outside={outside}/{frames} worst={worst:F0}";
            yi.TestKill();
            string scene = SceneName();
            t0 = Time.time;
            while (Time.time - t0 < ReturnDelay + 10f && (scene = SceneName()) == Scene)
            {
                yield return null;
            }
            // Let the hub settle before the next entry
            yield return new WaitForSecondsRealtime(3f);
            scene = SceneName();
            TestResult = $"{fight} after={scene}";
            Plugin.Log.LogInfo($"[YiArena] test: {TestResult}");
        }

        /// <summary>
        /// The boss fight has the camera follow Eigong too, so it frames both fighters. With Eigong taken out
        /// his target stays where he stood and holds the camera half way: that target follows Yi instead.
        /// </summary>
        private static void FollowYi()
        {
            var yi = HubYi.Current;
            if (yi == null || !SingletonBehaviour<CameraManager>.IsAvailable())
            {
                return;
            }
            var cam = SingletonBehaviour<CameraManager>.Instance.camera2D;
            if (cam == null || cam.CameraTargets == null)
            {
                return;
            }
            var player = Player.i;
            foreach (var target in cam.CameraTargets)
            {
                var t = target?.TargetTransform;
                if (t == null || t == yi.transform || (player != null && t.IsChildOf(player.transform))
                    || t == SingletonBehaviour<CameraManager>.Instance.dummyFollowingTarget || t.gameObject.activeInHierarchy)
                {
                    continue;
                }
                Plugin.Log.LogInfo($"[YiArena] camera target {t.name} at {t.position.x:F0} (influence {target.TargetInfluenceH:F2},{target.TargetInfluenceV:F2}) now follows Yi");
                target.TargetTransform = yi.transform;
            }
        }

        private static string SceneName()
        {
            if (!SingletonBehaviour<GameCore>.IsAvailable() || SingletonBehaviour<GameCore>.Instance.gameLevel == null)
            {
                return "-";
            }
            return SingletonBehaviour<GameCore>.Instance.gameLevel.gameObject.scene.name;
        }

    }
}
