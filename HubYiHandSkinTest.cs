using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Auto test phase "handskin" (explicit only): Yi's palms, checking at the end of every frame that the hand
    /// talisman is drawn with vertices bent for the frame it shows. Runs first with the frame set late (after
    /// the bending, the order that drew huge white beams), to show the check sees it, then as the mod does it.
    /// </summary>
    internal partial class HubYi
    {
        /// <summary>The old order: the frame set at the default order, after the sprites are bent.</summary>
        private class HandAfterSkin : MonoBehaviour
        {
            internal HubYi Owner;

            private void LateUpdate()
            {
                Owner?.KeepHand();
            }
        }

        private static IEnumerator HandSkinTest(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase handskin");
            var skin = boss.fooHand != null ? boss.fooHand.GetComponents<MonoBehaviour>().FirstOrDefault(m => m.GetType().Name == "SpriteSkin") : null;
            var bentFor = skin != null ? AccessTools.Field(skin.GetType(), "m_CurrentDeformSprite") : null;
            var bentCount = skin != null ? AccessTools.Field(skin.GetType(), "m_SpriteVertexCount") : null;
            var bridge = AccessTools.TypeByName("UnityEngine.U2D.Common.InternalEngineBridge");
            var usesBuffer = bridge != null ? AccessTools.Method(bridge, "IsUsingDeformableBuffer") : null;
            var early = boss.GetComponent<HandBeforeSkin>();
            if (bentFor == null || bentCount == null || usesBuffer == null || early == null)
            {
                Plugin.Log.LogWarning($"[HubYi] handskin result FAIL: cannot check (skin={skin != null} fields={bentFor != null}/{bentCount != null} bridge={usesBuffer != null} early={early != null})");
                yield break;
            }
            var late = boss.gameObject.AddComponent<HandAfterSkin>();
            late.Owner = boss;
            var results = new List<string>();
            foreach (bool old in new[] { true, false })
            {
                early.enabled = !old;
                late.enabled = old;
                int shown = 0, bent = 0, changes = 0, wrong = 0, over = 0;
                Sprite last = null;
                for (int i = 0; i < 6; i++)
                {
                    string what = i % 2 == 0 ? "AirFoo" : "Foo";
                    yield return ShieldReset(boss, player, 80f);
                    boss.chi = 3;
                    boss.Demo(what);
                    boss.idleFor = 999f;
                    float t0 = Time.time;
                    while (Current == boss && (boss.mode != Mode.Idle || boss.FooPending) && Time.time - t0 < 4f)
                    {
                        yield return new WaitForEndOfFrame();
                        var r = boss.handTo;
                        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r.sprite == null)
                        {
                            continue;
                        }
                        shown++;
                        if (r.sprite != last)
                        {
                            changes++;
                            last = r.sprite;
                        }
                        // Without a buffer of bent vertices the sprite draws its own, unbent
                        if ((bool)usesBuffer.Invoke(null, new object[] { r, IntPtr.Zero }))
                        {
                            continue;
                        }
                        bent++;
                        int has = (int)bentCount.GetValue(skin);
                        int needs = r.sprite.vertices.Length;
                        if ((int)bentFor.GetValue(skin) == r.sprite.GetInstanceID())
                        {
                            continue;
                        }
                        wrong++;
                        if (needs > has)
                        {
                            over++;
                        }
                        Plugin.Log.LogInfo($"[HubYi] handskin {(old ? "late" : "early")} {what} {Time.time - t0:F3} WRONG VERTICES: draws {r.sprite.name} ({needs} vertices) with {has} bent for another frame");
                    }
                    yield return new WaitForSeconds(0.3f);
                }
                bool pass = old ? wrong > 0 : wrong == 0 && bent > 0 && changes > 1;
                results.Add($"{(old ? "late (old order, must be caught)" : "early (the mod)")}: {(pass ? "PASS" : "FAIL")} shown={shown} bent={bent} frame changes={changes} wrong vertices={wrong} of them short of vertices={over}");
            }
            Destroy(late);
            early.enabled = true;
            standStill = false;
            foreach (var r in results)
            {
                Plugin.Log.LogInfo($"[HubYi] handskin result {r}");
            }
        }
    }
}
