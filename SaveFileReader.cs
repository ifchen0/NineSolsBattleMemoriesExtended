using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Read-only access to a save slot's flag data without loading it into the game: flags.sav is the
    /// game's MessagePack SerializedSaveData (FinalSaveID -> field name -> value), read through the game's
    /// own deserializer. Also reads the current value of a flag field.
    /// </summary>
    internal static class SaveFileReader
    {
        private static MethodInfo _deserialize;

        /// <summary>
        /// Flag data of a save folder (e.g. "saveslot4"), or null when it has no readable flags.sav.
        /// </summary>
        internal static Dictionary<string, Dictionary<string, object>> ReadFlags(string folder)
        {
            string path = Path.Combine(Application.persistentDataPath, folder, "flags.sav");
            if (!File.Exists(path))
            {
                Plugin.Log.LogInfo($"[SaveRead] {folder}: no flags.sav");
                return null;
            }
            byte[] bytes = File.ReadAllBytes(path);
            // SaveManager.ReadSaveFile inflates flags.sav (raw deflate, GzipCompression) before deserializing
            try
            {
                bytes = GzipCompression.Decompress(bytes);
            }
            catch (Exception e)
            {
                Plugin.Log.LogInfo($"[SaveRead] {folder}: not deflated ({e.GetType().Name}), reading as is");
            }
            _deserialize ??= AccessTools.Method(typeof(GameFlagManager), "BinaryDeserialize")
                .MakeGenericMethod(typeof(GameFlagManager.SerializedSaveData));
            Exception last = null;
            foreach (bool lz4 in new[] { false, true })
            {
                try
                {
                    var data = (GameFlagManager.SerializedSaveData)_deserialize.Invoke(null, new object[] { bytes, lz4 });
                    if (data?.flagDict != null && data.flagDict.Count > 0)
                    {
                        Plugin.Log.LogInfo($"[SaveRead] {folder}: {data.flagDict.Count} flags (lz4={lz4})");
                        return data.flagDict;
                    }
                }
                catch (Exception e)
                {
                    last = e.InnerException ?? e;
                }
            }
            Plugin.Log.LogWarning($"[SaveRead] {folder}: unreadable ({last?.GetType().Name}: {last?.Message})");
            return null;
        }

        /// <summary>
        /// Every flag the game saves, by FinalSaveID.
        /// </summary>
        internal static Dictionary<string, GameFlagBase> AllFlags =>
            SingletonBehaviour<SaveManager>.IsAvailable() ? SingletonBehaviour<SaveManager>.Instance.allFlags?.FlagDict : null;

        internal static object ValueOf(FlagFieldBase field)
        {
            switch (field)
            {
                case FlagFieldBool b:
                    return b.CurrentValue;
                case FlagFieldInt i:
                    return i.CurrentValue;
                case FlagFieldString s:
                    return s.CurrentValue;
                case FlagFieldFloat f:
                    return f.CurrentValue;
                case FlagFieldLong l:
                    return l.CurrentValue;
                default:
                    return null;
            }
        }

        /// <summary>
        /// Set a flag field from a saved value, the way the game's loader does.
        /// </summary>
        internal static void SetValue(FlagFieldBase field, object value)
        {
            switch (field)
            {
                case FlagFieldBool b:
                    b.CurrentValue = Convert.ToBoolean(value);
                    break;
                case FlagFieldInt i:
                    i.CurrentValue = Convert.ToInt32(value);
                    break;
                case FlagFieldString s:
                    s.CurrentValue = value as string;
                    break;
                case FlagFieldFloat f:
                    f.CurrentValue = Convert.ToSingle(value);
                    break;
                case FlagFieldLong l:
                    l.CurrentValue = Convert.ToInt64(value);
                    break;
            }
        }

        internal static bool SameValue(object a, object b)
        {
            if (a == null || b == null)
            {
                return a == null && b == null;
            }
            if (a is string || b is string)
            {
                // Values read back from a text file are strings
                return string.Equals(Convert.ToString(a, System.Globalization.CultureInfo.InvariantCulture),
                    Convert.ToString(b, System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
            }
            if (a is bool || b is bool)
            {
                return Convert.ToBoolean(a) == Convert.ToBoolean(b);
            }
            return Math.Abs(Convert.ToDouble(a) - Convert.ToDouble(b)) < 1e-4;
        }
    }
}
