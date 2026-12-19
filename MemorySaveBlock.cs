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
    /// Yi's loadout is the exception: it is kept across sessions by <see cref="MemoryLoadout"/>.
    /// </summary>
    internal static class MemorySaveBlock
    {
        /// <summary>
        /// Debug only (auto test reading a regular slot): this slot is loaded into Battle Memories instead of
        /// the built-in data. Saves stay blocked, so the slot itself is never written.
        /// </summary>
        internal static int AllowSlot = -1;

        /// <summary>
        /// Debug only: block every save, in any mode.
        /// </summary>
        internal static bool BlockAllSaves;

        /// <summary>
        /// Debug only: appended to the AllowSlot folder name when it is loaded, e.g. "_BeforeNoReturnPoint"
        /// to read the game's own backup from before the final battle without restoring it into the slot.
        /// </summary>
        internal static string AllowSlotSuffix = "";

        /// <summary>
        /// SaveAllFlagsAndMeta is the single write path (auto save, save command and bug report all end here).
        /// </summary>
        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.SaveAllFlagsAndMeta))]
        private static class SkipSavePatch
        {
            private static bool Prefix(ref UniTask<bool> __result)
            {
                if (!TeleportTabUnlock.InMemoryMode && !BlockAllSaves)
                {
                    return true;
                }
                Plugin.Log.LogInfo("[Save] Skipped save in Battle Memories");
                if (TeleportTabUnlock.InMemoryMode)
                {
                    MemoryLoadout.Store();
                }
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
                if (i == AllowSlot)
                {
                    Plugin.Log.LogInfo($"[Save] Battle Memories loads slot {i} read-only (debug)");
                    return true;
                }
                Plugin.Log.LogInfo($"[Save] Battle Memories starts from built-in data (slot {i} ignored)");
                __result = UniTask.FromResult(false);
                return false;
            }
        }

        /// <summary>
        /// LoadSaveAtSlot reads the slot folder through LoadOrResetFlag("saveslot{n}"); point it at another
        /// folder while the debug slot is loading.
        /// </summary>
        [HarmonyPatch(typeof(SaveManager), "LoadOrResetFlag")]
        private static class SlotFolderPatch
        {
            private static void Prefix(ref string path)
            {
                if (!StartMenuLogic.LoadingMemory || AllowSlot < 0 || string.IsNullOrEmpty(AllowSlotSuffix)
                    || path != "saveslot" + AllowSlot)
                {
                    return;
                }
                path += AllowSlotSuffix;
                Plugin.Log.LogInfo($"[Save] Loading {path} read-only (debug)");
            }
        }
    }
}
