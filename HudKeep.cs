using HarmonyLib;
using RCGFSM.UIs;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Keeps the player HUD in Battle Memories where the story hides it for the rest of a sequence: the
    /// OldBoy fight's Fighting state (escape from the Tiandao Research Institute, A11_S2) votes the HUD hidden
    /// and nothing in that run votes it back. Only that voter is ignored; other cutscenes hide the HUD as usual.
    /// </summary>
    [HarmonyPatch(typeof(UIManager), nameof(UIManager.VotePlayerUIShow))]
    internal static class HudKeep
    {
        private const string OldBoyFsm = "OldBoy FSM Object";

        private static bool Prefix(bool show, UnityEngine.Object m)
        {
            if (show || !TeleportTabUnlock.InMemoryMode || !(m is PlayerUIAction action) || !UnderOldBoy(action))
            {
                return true;
            }
            Plugin.Log.LogInfo($"[Hud] Ignored the hide vote of {action.name} in {OldBoyFsm}");
            return false;
        }

        private static bool UnderOldBoy(PlayerUIAction action)
        {
            for (var t = action.transform; t != null; t = t.parent)
            {
                if (t.name == OldBoyFsm)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
