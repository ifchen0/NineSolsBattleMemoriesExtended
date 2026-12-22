using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Diagnostic for the tests: logs every sound played while On, with whose emitter played it (the player,
    /// the hub Yi or something else), to compare the boss's sounds with the real player's.
    /// </summary>
    [HarmonyPatch]
    internal static class SoundLog
    {
        internal static bool On;

        /// <summary>SoundManager.PlaySound(string, GameObject, callback); the Wwise callback type is not referenced here.</summary>
        private static System.Reflection.MethodBase TargetMethod()
        {
            return System.Linq.Enumerable.First(AccessTools.GetDeclaredMethods(typeof(SoundManager)), m =>
            {
                var ps = m.GetParameters();
                return m.Name == "PlaySound" && ps.Length == 3 && ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(GameObject);
            });
        }

        private static void Postfix(string soundName, GameObject soundEmitter, uint __result)
        {
            if (!On)
            {
                return;
            }
            string who = "other";
            if (soundEmitter != null)
            {
                if (HubYi.Current != null && soundEmitter.transform.IsChildOf(HubYi.Current.transform))
                {
                    who = "Yi";
                }
                else if (Player.i != null && soundEmitter.transform.IsChildOf(Player.i.transform))
                {
                    who = "Player";
                }
            }
            Plugin.Log.LogInfo($"[Sound] {Time.time:F3} {who} {soundName} id={__result} emitter={(soundEmitter != null ? soundEmitter.name : "-")}");
        }
    }
}
