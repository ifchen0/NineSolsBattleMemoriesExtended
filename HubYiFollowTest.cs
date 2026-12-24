using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Auto test phase "followfx" (explicit only): the moves that show the effect sprites copying the body's
    /// frame (the drink's green glow, the shield's hand sign, the talisman), shot frame by frame. Each shown
    /// copy must carry the game's own frame, not a recoloured one: those are full rectangles and the copies'
    /// materials draw them whole, as boxes around Yi.
    /// </summary>
    internal partial class HubYi
    {
        private static IEnumerator FollowFxTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase followfx");
            bool oldAuto = parry != null && parry.AutoParry;
            if (parry != null)
            {
                parry.AutoParry = false;
            }
            NoShield = false;
            var followers = boss.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(r => r.GetComponents<MonoBehaviour>().Any(m => m != null && m.GetType().Name == "Follow"))
                .ToList();
            Plugin.Log.LogInfo($"[HubYi] followfx: {followers.Count} following renderers");
            var results = new List<string>();
            foreach (var move in new[] { "heal", "shield", "foo" })
            {
                yield return ShieldReset(boss, player, 220f);
                boss.DropShield(false);
                boss.potions = Potions;
                switch (move)
                {
                    case "heal":
                        boss.StartHeal();
                        break;
                    case "shield":
                        boss.StartShield();
                        break;
                    default:
                        boss.chi = 2;
                        boss.StartFoo(false, 1);
                        break;
                }
                int shown = 0;
                int bad = 0;
                int shot = 0;
                var seen = new HashSet<string>();
                float t0 = Time.time;
                while (Time.time - t0 < 1.6f)
                {
                    yield return new WaitForEndOfFrame();
                    foreach (var r in followers)
                    {
                        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r.sprite == null || r.color.a <= 0.01f)
                        {
                            continue;
                        }
                        shown++;
                        bool recolor = r.sprite.name.EndsWith("_recolor");
                        if (recolor)
                        {
                            bad++;
                        }
                        string path = RelPath(r.transform, boss.puppet.Animator.transform) ?? r.name;
                        if (seen.Add(path + "|" + recolor))
                        {
                            Plugin.Log.LogInfo($"[HubYi] followfx {move} {Time.time - t0:F2} {path} sprite={r.sprite.name} packed={r.sprite.packed} mode={boss.ModeName} shader={(r.sharedMaterial != null ? r.sharedMaterial.shader.name : "-")} a={r.color.a:F2}");
                        }
                    }
                    if (Time.time - t0 >= shot * 0.1f)
                    {
                        AttackAnalyzer.Shot($"yifollow_{move}_{shot:D2}");
                        shot++;
                    }
                }
                Plugin.Log.LogInfo($"[HubYi] followfx {move}: shown {shown} frames, recoloured {bad}");
                results.Add($"{move}: {(shown > 0 && bad == 0 ? "PASS" : "FAIL")} shown={shown} recoloured={bad}");
            }
            boss.DropShield(false);
            NoShield = true;
            standStill = false;
            if (parry != null)
            {
                parry.AutoParry = oldAuto;
            }
            foreach (var r in results)
            {
                Plugin.Log.LogInfo($"[HubYi] followfx result {r}");
            }
        }
    }
}
