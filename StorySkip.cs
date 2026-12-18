using System.Collections;
using System.Collections.Generic;
using Dialogue;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Playables;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// In Battle Memories, skip story cutscenes and all dialogues outside boss rooms.
    /// Cutscenes are skipped with the game's own skip (jump the timeline to its end), so they finish
    /// the same way as when a player skips them manually.
    /// Only cutscene objects named "[CutScene]..." are skipped: other timelines such as
    /// "[TimeLine]CrateEnter_R" play on arrival at save points and are part of normal gameplay.
    /// Dialogues of every theme are skipped (Tech = communication, Manga = story and NPC talk; the two
    /// cannot be told apart by theme). DialoguePlayer.TrySkip is the game's own skip, so the result is
    /// the same as a player skipping the dialogue.
    /// </summary>
    internal static class StorySkip
    {
        private const string StoryCutscenePrefix = "[CutScene]";
        private const string BossChallengePointPrefix = "VR_Challenge_";
        private const int MaxWaitFrames = 30;

        private static HashSet<string> _bossScenes;

        private static bool InMemoryMode =>
            PlayerGamePlayData.Instance != null
            && PlayerGamePlayData.Instance.memoryMode != null
            && PlayerGamePlayData.Instance.memoryMode.CurrentValue;

        /// <summary>
        /// Boss rooms are the scenes of the Battle Memories teleport points ("VR_Challenge_*").
        /// Their own scripts already handle memory mode, and in-fight cutscenes must not be skipped.
        /// </summary>
        private static bool InBossScene(string scene)
        {
            if (_bossScenes == null)
            {
                _bossScenes = new HashSet<string>();
                // The VR_Challenge_* points are not in GameCore.allTeleportPoints, so search all flags
                foreach (var flag in SingletonBehaviour<SaveManager>.Instance.allFlags.FlagDict.Values)
                {
                    if (flag is TeleportPointData tp && tp.name.StartsWith(BossChallengePointPrefix))
                    {
                        _bossScenes.Add(tp.sceneName);
                    }
                }
                Plugin.Log.LogInfo($"[Story] Boss scenes excluded from skipping: {string.Join(", ", _bossScenes)}");
            }
            return _bossScenes.Contains(scene);
        }

        private static bool ShouldSkipHere()
        {
            return InMemoryMode
                && SingletonBehaviour<GameCore>.IsAvailable()
                && !InBossScene(SingletonBehaviour<GameCore>.Instance.CurrentSceneName);
        }

        [HarmonyPatch(typeof(ICutScene), nameof(ICutScene.PlayCutscene))]
        private static class CutscenePatch
        {
            private static void Postfix(ICutScene __instance)
            {
                if (!(__instance is SimpleCutsceneManager cutscene) || !__instance.name.StartsWith(StoryCutscenePrefix))
                {
                    return;
                }
                if (!ShouldSkipHere())
                {
                    return;
                }
                Plugin.Instance.StartCoroutine(SkipCutsceneWhenPlaying(cutscene));
            }
        }

        /// <summary>
        /// PlayAnimation may wait a frame before starting the director, so wait until it is playing;
        /// skipping earlier would be overwritten by the director's start.
        /// </summary>
        private static IEnumerator SkipCutsceneWhenPlaying(SimpleCutsceneManager cutscene)
        {
            for (int i = 0; i < MaxWaitFrames; i++)
            {
                if (cutscene == null)
                {
                    yield break;
                }
                if (cutscene.CanSkip && cutscene.playState == PlayState.Playing)
                {
                    Plugin.Log.LogInfo($"[Story] Skipping cutscene '{cutscene.name}'");
                    cutscene.TrySkip();
                    yield break;
                }
                yield return null;
            }
            Plugin.Log.LogWarning($"[Story] Cutscene '{cutscene?.name}' never started playing, not skipped");
        }

        [HarmonyPatch(typeof(DialoguePlayer), nameof(DialoguePlayer.StartDialogue))]
        private static class DialoguePatch
        {
            private static void Postfix(DialoguePlayer __instance, DialogueGraph dialogueGraph)
            {
                if (dialogueGraph == null || !ShouldSkipHere())
                {
                    return;
                }
                Plugin.Instance.StartCoroutine(SkipDialogueNextFrame(__instance, dialogueGraph));
            }
        }

        private static IEnumerator SkipDialogueNextFrame(DialoguePlayer player, DialogueGraph graph)
        {
            yield return null;
            if (player != null && player.OnMission)
            {
                Plugin.Log.LogInfo($"[Story] Skipping dialogue '{graph.name}' theme={graph.theme}");
                player.TrySkip();
            }
        }
    }
}
