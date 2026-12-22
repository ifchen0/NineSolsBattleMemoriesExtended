using HarmonyLib;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Goes straight from game start to the title screen, without the three logo screens. LogoLogic.Start still
    /// runs (resolution, culture, frame rate); only the logo sequence it starts afterwards is replaced by the
    /// method it would call at its end.
    /// </summary>
    internal static class SkipLogos
    {
        internal static bool Enabled;

        [HarmonyPatch(typeof(LogoLogic), nameof(LogoLogic.PaddingForApplicationStartUp))]
        private static class PaddingPatch
        {
            private static bool Prefix(LogoLogic __instance)
            {
                if (!Enabled)
                {
                    return true;
                }
                Plugin.Log.LogInfo("[SkipLogos] Logo screens skipped");
                AccessTools.Method(typeof(LogoLogic), "ChangeToMenu").Invoke(__instance, null);
                return false;
            }
        }
    }
}
