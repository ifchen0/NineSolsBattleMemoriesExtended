using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Marks the save point nearest to each mini boss on the teleport map in memory mode: its icon shows the
    /// map's mini boss symbol in the boss colour, and its title the mini boss name (as do the mini boss entries).
    /// The original icon comes back outside memory mode.
    /// </summary>
    internal static class MiniBossMarks
    {
        private const string TeleportPanelName = "TeleportPanel Tab";

        // Buttons added by this mod (SceneEntryButtons, BossButtonMerge) have their own icons
        private static readonly string[] AddedPrefixes = { "SceneEntry_", "SceneVariant_", "MergedBoss_" };

        private sealed class Boss
        {
            internal readonly Vector2 At;
            internal readonly string Zh;
            internal readonly string En;
            internal readonly bool Main;

            internal Boss(float x, float y, string zh, string en, bool main = false)
            {
                At = new Vector2(x, y);
                Zh = zh;
                En = en;
                Main = main;
            }
        }

        /// <summary>
        /// Scene, world position and name of the mini boss (named MonsterLevel.MiniBoss monsters, auto test
        /// 2026-12-20; Tieyan and Yinyue are listed at lower levels and were found by their names,
        /// ninesols.wiki.gg Minibosses).
        /// </summary>
        private static readonly Dictionary<string, Boss> Bosses = new Dictionary<string, Boss>
        {
            { "A1_S2_ConnectionToElevator_Final", new Boss(2405, -4432, "百長", "Baichang") },
            { "A1_S3_InnerHumanDisposal_Final", new Boss(-6000, -608, "山鬼", "Shangui") },
            { "A2_S2_ReactorRight_Final", new Boss(-4268, -1968, "角端", "Jiaoduan") },
            { "A2_S6_LogisticCenter_Final", new Boss(4544, -6768, "炎刃", "Yanren") },
            { "A3_S2_GreenHouse_Final", new Boss(-4274, -1216, "水鬼", "Shuigui") },
            { "A4_S2_RouteToControlRoom_Final", new Boss(-4176, -2976, "鐵焰", "Tieyan") },        // MonsterLevel.Minion
            { "A4_S3_ControlRoom_Final", new Boss(-4404, -5776, "刑天", "Xingtian") },              // mini boss form
            { "A5_S4_CastleMid_Remake_5wei", new Boss(4456, -4528, "武槍", "Wuqiang") },
            { "A6_S1_AbandonMine_Remake_4wei", new Boss(5592, -7552, "魁岩", "Kuiyan") },
            { "A6_S3_Tutorial_And_SecretBoss_Remake", new Boss(5991, -6288, "隱月", "Yinyue") },  // MonsterLevel.Elite
            { "A9_S1_Remake_4wei", new Boss(-3148, 352, "天守", "Tianshou") },
            { "A10_S4_HistoryTomb_Left", new Boss(33, -367, "刺行", "Cixing") },                  // after the 3 parry rooms
            // A main story boss that is not a Battle Memories challenge: marked like the bosses
            { "A5_S2_Jail_Remake_Final", new Boss(8, -5840, "康回", "Kanghui", main: true) },     // MrX Variant(BossFight)
        };

        /// <summary>
        /// Mini bosses of scenes without a save point, which have their own entry (SceneEntryButtons.MiniBossScenes).
        /// </summary>
        private static readonly Dictionary<string, Boss> EntryBosses = new Dictionary<string, Boss>
        {
            { "A0_S9_AltarReturned", new Boss(94, -64, "獵官", "Lieguan") },
            { "A11_SG1_ShinTenRoom", new Boss(-5383, -464, "刑天", "Xingtian") },
            { "A7_S2_SectionF_MiniBossFight", new Boss(7968, 572, "幻仙", "Huanxian") },  // MonsterLevel.Minion
        };

        private static readonly Dictionary<TeleportPointData, Boss> MarkedPoints = new Dictionary<TeleportPointData, Boss>();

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
                    .OrderBy(b => Vector2.Distance(b.teleportPoint.TeleportPosition, boss.Value.At))
                    .FirstOrDefault();
                if (nearest == null)
                {
                    Plugin.Log.LogWarning($"[MiniBoss] No save point in {boss.Key}");
                    continue;
                }
                // Main bosses get the boss faction symbol, drawn as BossButtonMerge does
                var framed = boss.Value.Main
                    ? MapIcons.Framed(nearest.image.sprite, "Map_MapSymbols Big_7", 0.7f, 2f)
                    : MapIcons.Framed(nearest.image.sprite, "Map_Icons_2");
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
                MarkedPoints[nearest.teleportPoint] = boss.Value;
                Plugin.Log.LogInfo($"[MiniBoss] {boss.Key}: {nearest.teleportPoint.name} at {nearest.teleportPoint.TeleportPosition}, "
                    + $"{Vector2.Distance(nearest.teleportPoint.TeleportPosition, boss.Value.At):F0} from the boss");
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
            MarkedPoints.Clear();
        }

        /// <summary>
        /// Adds the mini boss name to the title of a marked save point or a mini boss entry, after the title
        /// SceneEntryButtons gives the entries.
        /// </summary>
        [HarmonyPatch(typeof(TeleportPointData), nameof(TeleportPointData.Title), MethodType.Getter)]
        private static class TitlePatch
        {
            [HarmonyPriority(Priority.Low)]
            private static void Postfix(TeleportPointData __instance, ref string __result)
            {
                if (!TeleportTabUnlock.InMemoryMode || string.IsNullOrEmpty(__result))
                {
                    return;
                }
                if (!MarkedPoints.TryGetValue(__instance, out var boss)
                    && !(__instance.name.StartsWith("SceneEntry_") && EntryBosses.TryGetValue(__instance.sceneName, out boss)))
                {
                    return;
                }
                bool cjk = __result.Any(c => c >= 0x2E80);
                __result += cjk ? "・" + boss.Zh : " - " + boss.En;
            }
        }
    }
}
