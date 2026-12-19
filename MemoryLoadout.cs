using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Keep Yi's loadout across Battle Memories sessions while the rest still starts from the built-in data
    /// (MemorySaveBlock): equipped jades, the equipped arrow and selected arrow slot, the talisman style and
    /// the talisman kill effect.
    ///  - Saves stay blocked in memory mode; whenever the game would save there, the loadout is written to a
    ///    file of this mod instead (<see cref="FileName"/> in the BepInEx config folder).
    ///  - When Battle Memories loads its built-in data, the loadout is put over it right after the load, as if
    ///    the data had held it: from that file, or, before the first one is written, read-only from the
    ///    memory slot (saveslot4) the original game keeps it in.
    /// </summary>
    internal static class MemoryLoadout
    {
        private const string FileName = "ninesols.memorypractice.loadout.txt";
        private const string MemorySlotFolder = "saveslot4";

        private static string FilePath => Path.Combine(Paths.ConfigPath, FileName);

        internal static bool IsLoadoutField(GameFlagBase flag, string field)
        {
            switch (flag)
            {
                case JadeData _:
                    return field == "equipped";
                case PlayerWeaponData _:
                    return field == "equipped";
                case PlayerWeaponDataCollection _:
                    return field == "index";
                case SkillNodeData skill:
                    return field == "equipped" && IsTalismanChoice(skill.name);
                default:
                    return false;
            }
        }

        /// <summary>
        /// Talisman style ("流派 Foo 1_一氣貫通" ...) and talisman kill effect ("解鎖 ... 咒滅化生" ...): one of each
        /// is equipped. Their upgrades and deprecated nodes ("__...") are left alone.
        /// </summary>
        private static bool IsTalismanChoice(string name) =>
            !name.StartsWith("__")
            && ((name.Contains("流派 Foo") && !name.Contains("流派升級")) || (name.Contains("解鎖") && name.Contains("咒滅")));

        [HarmonyPatch(typeof(GameFlagManager), nameof(GameFlagManager.LoadFlagsFromBinarySave))]
        private static class LoadPatch
        {
            private static void Postfix(GameFlagCollection allFlags)
            {
                // The debug read of a regular slot keeps that slot's own loadout
                if (!StartMenuLogic.LoadingMemory || MemorySaveBlock.AllowSlot >= 0)
                {
                    return;
                }
                try
                {
                    Apply(allFlags.FlagDict);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[Loadout] Could not apply: {e}");
                }
            }
        }

        private static void Apply(Dictionary<string, GameFlagBase> flags)
        {
            string source;
            var values = ReadFile();
            if (values != null)
            {
                source = FileName;
            }
            else
            {
                values = ReadMemorySlot(flags);
                source = MemorySlotFolder;
            }
            if (values == null)
            {
                Plugin.Log.LogInfo("[Loadout] No saved loadout, keeping the built-in one");
                return;
            }
            int changed = 0;
            var notes = new List<string>();
            foreach (var entry in values)
            {
                if (!flags.TryGetValue(entry.Id, out var flag) || !flag.fieldCaches.TryGetValue(entry.Field, out var field)
                    || !IsLoadoutField(flag, entry.Field))
                {
                    continue;
                }
                object current = SaveFileReader.ValueOf(field);
                if (SaveFileReader.SameValue(current, entry.Value))
                {
                    continue;
                }
                SaveFileReader.SetValue(field, entry.Value);
                changed++;
                notes.Add($"{flag.name}.{entry.Field}={entry.Value}");
            }
            Plugin.Log.LogInfo($"[Loadout] From {source}: {changed} changes" + (notes.Count > 0 ? ": " + string.Join(", ", notes) : ""));
        }

        /// <summary>
        /// Write the current loadout to the file (called instead of a save in memory mode).
        /// </summary>
        internal static void Store()
        {
            var flags = SaveFileReader.AllFlags;
            if (flags == null || MemorySaveBlock.AllowSlot >= 0)
            {
                return;
            }
            try
            {
                var lines = new List<string>();
                foreach (var pair in flags.OrderBy(p => p.Key))
                {
                    if (pair.Value == null)
                    {
                        continue;
                    }
                    foreach (var field in pair.Value.fieldCaches)
                    {
                        if (IsLoadoutField(pair.Value, field.Key))
                        {
                            lines.Add($"{pair.Key}\t{field.Key}\t{SaveFileReader.ValueOf(field.Value)}\t{pair.Value.name}");
                        }
                    }
                }
                string text = string.Join("\n", lines);
                if (File.Exists(FilePath) && File.ReadAllText(FilePath) == text)
                {
                    return;
                }
                File.WriteAllText(FilePath, text);
                Plugin.Log.LogInfo($"[Loadout] Stored {lines.Count} loadout values");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[Loadout] Could not store: {e}");
            }
        }

        private struct Entry
        {
            public string Id;
            public string Field;
            public object Value;
        }

        private static List<Entry> ReadFile()
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }
            var entries = new List<Entry>();
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var parts = line.Split('\t');
                if (parts.Length >= 3)
                {
                    entries.Add(new Entry { Id = parts[0], Field = parts[1], Value = parts[2] });
                }
            }
            return entries;
        }

        private static List<Entry> ReadMemorySlot(Dictionary<string, GameFlagBase> flags)
        {
            var saved = SaveFileReader.ReadFlags(MemorySlotFolder);
            if (saved == null)
            {
                return null;
            }
            var entries = new List<Entry>();
            foreach (var pair in flags)
            {
                if (pair.Value == null || !saved.TryGetValue(pair.Key, out var fields))
                {
                    continue;
                }
                foreach (var field in pair.Value.fieldCaches.Keys)
                {
                    if (IsLoadoutField(pair.Value, field) && fields.TryGetValue(field, out var value))
                    {
                        entries.Add(new Entry { Id = pair.Key, Field = field, Value = value });
                    }
                }
            }
            return entries;
        }
    }
}
