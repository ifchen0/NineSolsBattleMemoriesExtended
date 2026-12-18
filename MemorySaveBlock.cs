using Cysharp.Threading.Tasks;
using HarmonyLib;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Keep Battle Memories on the game's built-in start data. The game saves in memory mode as in a
    /// normal run; in the original game that only happens around boss fights, but with the teleport map
    /// story events and pickups change world flags, which would then be written into the memory slot for good.
    /// Battle Memories keeps no records, so:
    ///  - every save in memory mode is skipped, and
    ///  - entering Battle Memories always loads the built-in data ("PlayerAbilityUnlockAll"), ignoring a
    ///    memory slot already written by an earlier version of this mod (Steam Cloud restores a deleted one).
    /// </summary>
    internal static class MemorySaveBlock
    {
        /// <summary>
        /// SaveAllFlagsAndMeta is the single write path (auto save, save command and bug report all end here).
        /// </summary>
        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.SaveAllFlagsAndMeta))]
        private static class SkipSavePatch
        {
            private static bool Prefix(ref UniTask<bool> __result)
            {
                if (!TeleportTabUnlock.InMemoryMode)
                {
                    return true;
                }
                Plugin.Log.LogInfo("[Save] Skipped save in Battle Memories");
                __result = UniTask.FromResult(true);
                return false;
            }
        }

        /// <summary>
        /// StartMenuLogic.CreateOrLoadSaveSlotAndPlay loads the built-in data when the memory slot does not
        /// exist; report it missing while Battle Memories is loading (LoadingMemory is set only around that check).
        /// </summary>
        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.CheckSaveExist))]
        private static class FreshStartPatch
        {
            private static bool Prefix(int i, ref UniTask<bool> __result)
            {
                if (!StartMenuLogic.LoadingMemory)
                {
                    return true;
                }
                Plugin.Log.LogInfo($"[Save] Battle Memories starts from built-in data (slot {i} ignored)");
                __result = UniTask.FromResult(false);
                return false;
            }
        }
    }
}
