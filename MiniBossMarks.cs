using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Marks the save point nearest to each mini boss on the teleport map in memory mode: its icon shows the
    /// map's mini boss symbol in the boss colour. The original icon comes back outside memory mode.
    /// </summary>
    internal static class MiniBossMarks
    {
        private const string TeleportPanelName = "TeleportPanel Tab";

        // Buttons added by this mod (SceneEntryButtons, BossButtonMerge) have their own icons
        private static readonly string[] AddedPrefixes = { "SceneEntry_", "SceneVariant_", "MergedBoss_" };

        /// <summary>
        /// Scene and world position of the mini boss (named MonsterLevel.MiniBoss monsters, auto test 2026-12-20;
        /// Tieyan and Yinyue are listed at lower levels and were found by their names, ninesols.wiki.gg Minibosses).
        /// Scenes without a save point have their own entry (SceneEntryButtons.MiniBossScenes).
        /// </summary>
        private static readonly Dictionary<string, Vector2> Bosses = new Dictionary<string, Vector2>
        {
            { "A1_S2_ConnectionToElevator_Final", new Vector2(2405, -4432) },    // Baichang
            { "A1_S3_InnerHumanDisposal_Final", new Vector2(-6000, -608) },      // Shangui
            { "A2_S2_ReactorRight_Final", new Vector2(-4268, -1968) },           // Jiaoduan
            { "A2_S6_LogisticCenter_Final", new Vector2(4544, -6768) },          // Yanren
            { "A3_S2_GreenHouse_Final", new Vector2(-4274, -1216) },             // Shuigui
            { "A4_S2_RouteToControlRoom_Final", new Vector2(-4176, -2976) },     // Tieyan (MonsterLevel.Minion)
            { "A4_S3_ControlRoom_Final", new Vector2(-4404, -5776) },            // Xingtian (mini boss form)
            { "A5_S4_CastleMid_Remake_5wei", new Vector2(4456, -4528) },         // Wuqiang
            { "A6_S1_AbandonMine_Remake_4wei", new Vector2(5592, -7552) },       // Kuiyan
            { "A6_S3_Tutorial_And_SecretBoss_Remake", new Vector2(5991, -6288) }, // Yinyue (MonsterLevel.Elite)
            { "A9_S1_Remake_4wei", new Vector2(-3148, 352) },                    // Tianshou
            { "A10_S4_HistoryTomb_Left", new Vector2(33, -367) },                // Cixing (after the 3 parry rooms)
        };

        private sealed class Original
        {
            internal Sprite Sprite;
            internal readonly List<KeyValuePair<UnityEngine.UI.Image, Color>> Colors = new List<KeyValuePair<UnityEngine.UI.Image, Color>>();
        }

        private static readonly Dictionary<TeleportPointButton, Original> Marked = new Dictionary<TeleportPointButton, Original>();

        [HarmonyPatch(typeof(TeleportUIPanelController), "UpdateView")]
        private static class UpdateViewPatch
        {
            private static void Postfix(TeleportUIPanelController __instance)
            {
                if (__instance.name != TeleportPanelName)
                {
                    return;
                }
                if (TeleportTabUnlock.InMemoryMode)
                {
                    Mark(__instance);
                }
                else
                {
                    Restore();
                }
            }
        }

        private static void Mark(TeleportUIPanelController panel)
        {
            Marked.Keys.Where(b => b == null).ToList().ForEach(b => Marked.Remove(b));
            if (Marked.Count > 0)
            {
                return;
            }
            var buttons = panel.teleportPointButtons
                .Where(b => b != null && b.teleportPoint != null && b.image != null
                    && !AddedPrefixes.Any(b.name.StartsWith))
                .ToList();
            foreach (var boss in Bosses)
            {
                var nearest = buttons.Where(b => b.teleportPoint.sceneName == boss.Key)
                    .OrderBy(b => Vector2.Distance(b.teleportPoint.TeleportPosition, boss.Value))
                    .FirstOrDefault();
                if (nearest == null)
                {
                    Plugin.Log.LogWarning($"[MiniBoss] No save point in {boss.Key}");
                    continue;
                }
                var framed = MapIcons.Framed(nearest.image.sprite, "Map_Icons_2");
                if (framed == null)
                {
                    continue;
                }
                var original = new Original { Sprite = nearest.image.sprite };
                foreach (var image in nearest.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                {
                    if (nearest.catFaceImage == null || !image.transform.IsChildOf(nearest.catFaceImage.transform))
                    {
                        original.Colors.Add(new KeyValuePair<UnityEngine.UI.Image, Color>(image, image.color));
                        image.color = BossButtonMerge.BossTint;
                    }
                }
                nearest.image.sprite = framed;
                Marked[nearest] = original;
                Plugin.Log.LogInfo($"[MiniBoss] {boss.Key}: {nearest.teleportPoint.name} at {nearest.teleportPoint.TeleportPosition}, "
                    + $"{Vector2.Distance(nearest.teleportPoint.TeleportPosition, boss.Value):F0} from the boss");
            }
        }

        private static void Restore()
        {
            foreach (var pair in Marked)
            {
                if (pair.Key == null)
                {
                    continue;
                }
                pair.Key.image.sprite = pair.Value.Sprite;
                foreach (var color in pair.Value.Colors)
                {
                    if (color.Key != null)
                    {
                        color.Key.color = color.Value;
                    }
                }
            }
            Marked.Clear();
        }
    }
}
