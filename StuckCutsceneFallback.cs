using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Playables;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Fallback for cutscenes that can never finish in Battle Memories. With the teleport map a scene can be
    /// entered under story flags it was never meant to see; a cutscene may then start while its PlayableDirector
    /// sits under an inactive object (e.g. A1_S2's elevator arrival lives under the 大劍兵 fight FSM). The game
    /// votes the player input into Cutscene, Play() does nothing, "stopped" never fires and control is never
    /// returned (the game only logs "playableDirector.gameObject.activeInHierarchy == false WTF!?").
    ///
    /// Escalation, each step logged, only in memory mode and only once the scene has loaded:
    ///  1. a cutscene still not playing after a grace time: activate its inactive parents and play it again;
    ///  2. still not playing: end it through the game's own stop handler;
    ///  3. watchdog, for this and any other cause: player input stuck in Cutscene with no timeline playing
    ///     for a while: revoke the cutscene votes and return to the Battle Memories hub.
    /// </summary>
    internal sealed class StuckCutsceneFallback : MonoBehaviour
    {
        private const float GraceSeconds = 1f;
        private const float ReplayGraceSeconds = 2f;
        private const float WatchdogSeconds = 12f;
        private const float WatchdogPollSeconds = 1f;

        /// <summary>
        /// Steps taken since the last reset, for the auto test report (e.g. "1,2").
        /// </summary>
        internal static readonly List<string> StepsTaken = new List<string>();

        private enum Stage
        {
            Waiting,
            Replayed,
        }

        private sealed class Tracked
        {
            public SimpleCutsceneManager Cutscene;
            public Stage Stage;
            public float Since = -1f;
        }

        private static readonly System.Reflection.MethodInfo OnStopMethod =
            AccessTools.Method(typeof(SimpleCutsceneManager), "OnStop");

        private static readonly AccessTools.FieldRef<SimpleCutsceneManager, bool> OnMissionRef =
            AccessTools.FieldRefAccess<SimpleCutsceneManager, bool>("_onMission");

        private static readonly AccessTools.FieldRef<SimpleCutsceneManager, bool> IsPauseRef =
            AccessTools.FieldRefAccess<SimpleCutsceneManager, bool>("isPause");

        private static readonly AccessTools.FieldRef<SimpleCutsceneManager, bool> IsMangaPausingRef =
            AccessTools.FieldRefAccess<SimpleCutsceneManager, bool>("isMangaPauseing");

        private static readonly List<Tracked> TrackedCutscenes = new List<Tracked>();

        /// <summary>
        /// Cutscenes whose End() ran since they last started. _onMission is not usable for this: the level's
        /// EnterLevelReset clears it without revoking the Cutscene vote, so a cutscene started while its scene
        /// loads looks idle while it still holds the player input.
        /// </summary>
        private static readonly HashSet<SimpleCutsceneManager> Ended = new HashSet<SimpleCutsceneManager>();

        private float _cutsceneInputSince = -1f;
        private float _nextWatchdogPoll;
        private bool _returning;
        private bool _returnSawSceneChange;

        [HarmonyPatch(typeof(SimpleCutsceneManager), "PlayAnimation")]
        private static class PlayAnimationPatch
        {
            private static void Postfix(SimpleCutsceneManager __instance)
            {
                // The Yi arena skips the room's cutscenes: nothing to watch
                if (!TeleportTabUnlock.InMemoryMode || YiArena.Active)
                {
                    return;
                }
                Plugin.Log.LogInfo($"[Fallback] Cutscene start: {Describe(__instance)}");
                Ended.Remove(__instance);
                TrackedCutscenes.Add(new Tracked { Cutscene = __instance });
            }
        }

        [HarmonyPatch(typeof(SimpleCutsceneManager), "End")]
        private static class EndPatch
        {
            private static void Postfix(SimpleCutsceneManager __instance) => Ended.Add(__instance);
        }

        private void Update()
        {
            if (!TeleportTabUnlock.InMemoryMode || !SingletonBehaviour<GameCore>.IsAvailable())
            {
                if (TrackedCutscenes.Count > 0)
                {
                    Plugin.Log.LogInfo($"[Fallback] Dropped {TrackedCutscenes.Count} tracked cutscenes: "
                        + $"memory={TeleportTabUnlock.InMemoryMode} gameCore={SingletonBehaviour<GameCore>.IsAvailable()}");
                }
                TrackedCutscenes.Clear();
                Ended.Clear();
                _cutsceneInputSince = -1f;
                return;
            }
            var core = SingletonBehaviour<GameCore>.Instance;
            if (core.currentCoreState != GameCore.GameCoreState.Playing)
            {
                // Judge nothing while a scene loads; cutscenes may start before it is done
                _cutsceneInputSince = -1f;
                _returnSawSceneChange |= _returning;
                return;
            }
            if (_returning)
            {
                if (!_returnSawSceneChange)
                {
                    return;
                }
                _returning = false;
                _returnSawSceneChange = false;
                Plugin.Log.LogInfo($"[Fallback] Arrived at the hub, input={core.player.playerInput.currentStateType}");
            }

            float now = Time.realtimeSinceStartup;
            for (int i = TrackedCutscenes.Count - 1; i >= 0; i--)
            {
                if (!Step(TrackedCutscenes[i], now))
                {
                    TrackedCutscenes.RemoveAt(i);
                }
            }
            Watchdog(core, now);
        }

        /// <summary>
        /// Advance one tracked cutscene; false once it needs no more watching.
        /// </summary>
        private static bool Step(Tracked t, float now)
        {
            var c = t.Cutscene;
            if (c == null || c.playableDirector == null || Ended.Contains(c))
            {
                string reason = c == null ? "destroyed" : c.playableDirector == null ? "no director" : "ended";
                Plugin.Log.LogInfo($"[Fallback] Untracked ({reason}, stage={t.Stage}): "
                    + (c != null ? Describe(c) : "-"));
                return false;
            }
            if (t.Since < 0f)
            {
                t.Since = now;
                return true;
            }
            float elapsed = now - t.Since;
            switch (t.Stage)
            {
                case Stage.Waiting:
                    if (elapsed < GraceSeconds)
                    {
                        return true;
                    }
                    Plugin.Log.LogInfo($"[Fallback] After load: {Describe(c)} {Flags(c)}");
                    if (!IsStuck(c))
                    {
                        return false;
                    }
                    // Step 1: make the director active and try to play it again
                    var activated = ActivateParents(c.playableDirector.transform);
                    Plugin.Log.LogWarning($"[Fallback] Step 1: activated [{activated}], playing again");
                    StepsTaken.Add("1");
                    c.playableDirector.Play();
                    t.Stage = Stage.Replayed;
                    t.Since = now;
                    return true;

                case Stage.Replayed:
                    if (elapsed < ReplayGraceSeconds)
                    {
                        return true;
                    }
                    if (!IsStuck(c))
                    {
                        Plugin.Log.LogInfo($"[Fallback] Step 1 worked: {Describe(c)}");
                        return false;
                    }
                    // Step 2: end it as if it had finished
                    Plugin.Log.LogWarning($"[Fallback] Step 2: ending the cutscene: {Describe(c)} {Flags(c)}");
                    StepsTaken.Add("2");
                    Plugin.Log.LogInfo($"[Fallback] Cutscene voters before step 2: {CutsceneVoters()}");
                    OnStopMethod.Invoke(c, new object[] { c.playableDirector });
                    return false;
            }
            return false;
        }

        /// <summary>
        /// Step 3: input held in Cutscene with no timeline playing; covers causes the steps above do not catch.
        /// </summary>
        private void Watchdog(GameCore core, float now)
        {
            if (core.player == null || core.player.playerInput.currentStateType != PlayerInputStateType.Cutscene)
            {
                _cutsceneInputSince = -1f;
                return;
            }
            if (_cutsceneInputSince < 0f)
            {
                _cutsceneInputSince = now;
                _nextWatchdogPoll = now + WatchdogPollSeconds;
                return;
            }
            if (now < _nextWatchdogPoll)
            {
                return;
            }
            _nextWatchdogPoll = now + WatchdogPollSeconds;
            if (AnyTimelinePlaying())
            {
                _cutsceneInputSince = now;
                return;
            }
            if (now - _cutsceneInputSince < WatchdogSeconds)
            {
                return;
            }
            ReturnToHub(core);
        }

        private void ReturnToHub(GameCore core)
        {
            var hub = ScriptableObjectSingleton<GameConfig>.Instance.memoryChallengeStartPoint;
            if (hub == null)
            {
                Plugin.Log.LogError("[Fallback] Battle Memories hub point not found");
                _cutsceneInputSince = -1f;
                return;
            }
            // Votes are keyed by the voter; remove those of every cutscene so they cannot hold the input
            int revoked = 0;
            foreach (var c in Resources.FindObjectsOfTypeAll<SimpleCutsceneManager>())
            {
                if (c != null && c.gameObject.scene.IsValid())
                {
                    core.player.playerInput.RevokeAllMyVote(c);
                    revoked++;
                }
            }
            Plugin.Log.LogInfo($"[Fallback] Cutscene voters before step 3: {CutsceneVoters()}");
            Plugin.Log.LogWarning($"[Fallback] Step 3: input stuck in Cutscene for {WatchdogSeconds}s, "
                + $"revoked {revoked} cutscene votes, returning to the hub ({hub.name})");
            StepsTaken.Add("3");
            TrackedCutscenes.Clear();
            _cutsceneInputSince = -1f;
            _returning = true;
            _returnSawSceneChange = false;
            core.TeleportToSavePoint(hub);
        }

        /// <summary>
        /// Who holds the player input in Cutscene: voters with their vote, plus cutscenes that have ended.
        /// </summary>
        private static string CutsceneVoters()
        {
            var state = Player.i.playerInput.fsm.FindMappingState(PlayerInputStateType.Cutscene) as PlayerBaseInputState;
            var vote = state?.conditionVoteForTransition;
            if (vote == null)
            {
                return "(no vote)";
            }
            var sb = new StringBuilder();
            foreach (var kv in vote.votes)
            {
                string name = kv.Key == null ? "(destroyed)" : kv.Key is Component comp ? PathOf(comp.transform) : kv.Key.name;
                string ended = kv.Key is SimpleCutsceneManager scm && Ended.Contains(scm) ? " ended" : "";
                sb.Append(sb.Length > 0 ? "; " : "").Append(name).Append('=').Append(kv.Value.Vote).Append(ended)
                    .Append(" <").Append(kv.Key == null ? "?" : kv.Key.GetType().Name).Append('>');
            }
            return $"result={vote.Result} [{sb}]";
        }

        private static bool AnyTimelinePlaying()
        {
            foreach (var d in FindObjectsOfType<PlayableDirector>())
            {
                if (d.state == PlayState.Playing)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Started and not ended, but its director is inactive, or its timeline is stopped outside its own pauses.
        /// </summary>
        private static bool IsStuck(SimpleCutsceneManager c)
        {
            if (c == null || c.playableDirector == null || Ended.Contains(c))
            {
                return false;
            }
            if (!c.playableDirector.gameObject.activeInHierarchy)
            {
                return true;
            }
            return c.playableDirector.state != PlayState.Playing
                && !c.isInQTE && !IsPauseRef(c) && !IsMangaPausingRef(c);
        }

        private static string ActivateParents(Transform t)
        {
            var sb = new StringBuilder();
            for (; t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf)
                {
                    t.gameObject.SetActive(true);
                    sb.Append(sb.Length > 0 ? ", " : "").Append(t.name);
                }
            }
            return sb.ToString();
        }

        private static string Flags(SimpleCutsceneManager c) =>
            $"qte={c.isInQTE} pause={IsPauseRef(c)} manga={IsMangaPausingRef(c)} stuck={IsStuck(c)}";

        /// <summary>
        /// Scene, cutscene path, director state, and the first inactive object above the director.
        /// </summary>
        private static string Describe(SimpleCutsceneManager c)
        {
            var sb = new StringBuilder();
            sb.Append(c.gameObject.scene.name).Append(" / ").Append(PathOf(c.transform));
            if (c.playableDirector == null)
            {
                return sb.Append(" (no director)").ToString();
            }
            sb.Append(" [director active=").Append(c.playableDirector.gameObject.activeInHierarchy)
                .Append(" state=").Append(c.playableDirector.state)
                .Append(" onMission=").Append(OnMissionRef(c)).Append(']');
            for (var t = c.playableDirector.transform; t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf)
                {
                    sb.Append(" (inactive: ").Append(PathOf(t)).Append(')');
                    break;
                }
            }
            return sb.ToString();
        }

        private static string PathOf(Transform t)
        {
            var path = t.name;
            for (var p = t.parent; p != null; p = p.parent)
            {
                path = p.name + "/" + path;
            }
            return path;
        }
    }
}
