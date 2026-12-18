using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Free-practice menu for Battle Memories mode: teleport to any save point or scene,
    /// and reload the current room from a chosen spawn point.
    /// Only active while the game's own memory mode is on, so the regular save slots are never touched.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "ninesols.memorypractice";
        public const string PluginName = "Memory Practice";
        public const string PluginVersion = "0.1.0";

        internal static ManualLogSource Log;

        private ConfigEntry<KeyboardShortcut> _toggleKey;
        private ConfigEntry<KeyboardShortcut> _resetRoomKey;
        private ConfigEntry<KeyboardShortcut> _setSpawnKey;

        private bool _showMenu;
        private Rect _windowRect = new Rect(40, 40, 560, 680);
        private Vector2 _scroll;
        private int _tab;
        private string _filter = "";
        private bool _showAllScenes;

        private readonly List<TeleportPointData> _teleportPoints = new List<TeleportPointData>();
        private readonly List<string> _scenes = new List<string>();
        private readonly Dictionary<string, string> _sceneTitles = new Dictionary<string, string>();

        // Room practice state: where the player entered the current scene, and an optional custom spawn
        private string _trackedScene;
        private Vector3 _roomEntryPos;
        private bool _hasCustomSpawn;
        private Vector3 _customSpawnPos;
        private string _status = "";

        private static readonly Regex GameplaySceneRegex = new Regex(@"^A\d+_", RegexOptions.Compiled);

        private void Awake()
        {
            Log = Logger;
            _toggleKey = Config.Bind("Hotkeys", "ToggleMenu", new KeyboardShortcut(KeyCode.F6), "Open/close the practice menu");
            _resetRoomKey = Config.Bind("Hotkeys", "ResetRoom", new KeyboardShortcut(KeyCode.F7), "Reload current room at the practice spawn point");
            _setSpawnKey = Config.Bind("Hotkeys", "SetSpawn", new KeyboardShortcut(KeyCode.F8), "Set practice spawn point to current position");
            Log.LogInfo($"{PluginName} {PluginVersion} loaded");
        }

        private void OnDisable() => Log.LogWarning("Plugin component disabled");

        private void OnDestroy() => Log.LogWarning("Plugin component destroyed");

        private static bool InGame =>
            SingletonBehaviour<GameCore>.IsAvailable()
            && SingletonBehaviour<GameCore>.Instance.gameLevel != null
            && Player.i != null;

        private static bool InMemoryMode =>
            PlayerGamePlayData.Instance != null
            && PlayerGamePlayData.Instance.memoryMode != null
            && PlayerGamePlayData.Instance.memoryMode.CurrentValue;

        private static string CurrentScene => SingletonBehaviour<GameCore>.Instance.gameLevel.gameObject.scene.name;

        private void Update()
        {
            if (_toggleKey.Value.IsDown())
            {
                _showMenu = !_showMenu;
                if (_showMenu)
                {
                    RefreshLists();
                }
            }

            if (!InGame)
            {
                _trackedScene = null;
                return;
            }

            TrackRoomEntry();

            if (!InMemoryMode)
            {
                return;
            }

            if (_resetRoomKey.Value.IsDown())
            {
                ResetRoom();
            }
            if (_setSpawnKey.Value.IsDown())
            {
                SetCustomSpawn();
            }
        }

        /// <summary>
        /// Record the player's position on the first frame of a new scene as the room entry point.
        /// A new scene also clears the custom spawn, since that position belongs to the previous room.
        /// </summary>
        private void TrackRoomEntry()
        {
            string scene = CurrentScene;
            if (scene == _trackedScene)
            {
                return;
            }
            _trackedScene = scene;
            _roomEntryPos = Player.i.transform.position;
            _hasCustomSpawn = false;
            Log.LogInfo($"Entered scene {scene} at {_roomEntryPos}");
        }

        private void SetCustomSpawn()
        {
            _customSpawnPos = Player.i.transform.position;
            _hasCustomSpawn = true;
            _status = $"Spawn set: {_customSpawnPos}";
            Log.LogInfo(_status);
        }

        private void ResetRoom()
        {
            Vector3 spawn = _hasCustomSpawn ? _customSpawnPos : _roomEntryPos;
            string scene = CurrentScene;
            Log.LogInfo($"Reset room {scene} at {spawn}");
            ChangeSceneAndRestore(scene, () => spawn);
            _status = $"Room reset: {scene}";
        }

        /// <summary>
        /// Load a scene (or reload the current one), then respawn monsters and refill the player,
        /// mirroring what GameCore does after a save point teleport.
        /// </summary>
        private static void ChangeSceneAndRestore(string sceneName, SceneConnectionPoint.SpawnPositionDelegate spawn)
        {
            var data = new SceneConnectionPoint.ChangeSceneData
            {
                sceneName = sceneName,
                playerSpawnPosition = spawn,
                changeSceneMode = SceneConnectionPoint.ChangeSceneMode.Teleport,
            };
            data.ChangedDoneEvent = () =>
            {
                SingletonBehaviour<MonsterManager>.Instance.PlayerRestAndRespawnAllMonsterInScene();
                Player.i.AllFull();
            };
            SingletonBehaviour<GameCore>.Instance.ChangeScene(data).Forget();
        }

        /// <summary>
        /// Spawn position for a scene entered without a known entry point.
        /// Order: level start point, first save point, first scene connection, level origin.
        /// </summary>
        private static Vector3 FallbackSpawnPosition()
        {
            var start = FindObjectOfType<PlayerStartSpawnPoint>();
            if (start != null)
            {
                return start.transform.position;
            }
            var savePoint = FindObjectOfType<SavePoint>();
            if (savePoint != null)
            {
                return savePoint.transform.position;
            }
            var connection = FindObjectOfType<SceneConnectionPoint>();
            if (connection != null)
            {
                Log.LogWarning("No start/save point in scene, spawning at a scene connection");
                return connection.transform.position;
            }
            Log.LogWarning("No spawn reference in scene, spawning at level origin");
            return SingletonBehaviour<GameCore>.Instance.gameLevel.transform.position;
        }

        private void RefreshLists()
        {
            _teleportPoints.Clear();
            _scenes.Clear();
            _sceneTitles.Clear();
            if (!InGame)
            {
                return;
            }

            try
            {
                var core = SingletonBehaviour<GameCore>.Instance;
                _teleportPoints.AddRange(core.allTeleportPoints.gameFlagDataList
                    .OfType<TeleportPointData>()
                    .OrderBy(t => t.actNum)
                    .ThenBy(t => t.sceneName));

                foreach (var flag in SingletonBehaviour<SaveManager>.Instance.allFlags.FlagDict.Values)
                {
                    if (flag is GameLevelMapData map && !string.IsNullOrEmpty(map.sceneID))
                    {
                        string title = map.MinimapSceneName;
                        _sceneTitles[map.sceneID] = title;
                    }
                }

                for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
                {
                    _scenes.Add(Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i)));
                }
                _scenes.Sort(StringComparer.Ordinal);

                int matched = _scenes.Count(s => _sceneTitles.ContainsKey(s));
                Log.LogInfo($"Lists refreshed: {_teleportPoints.Count} teleport points, {_scenes.Count} scenes, " +
                            $"{_sceneTitles.Count} map entries ({matched} matched by scene name)");
            }
            catch (Exception e)
            {
                Log.LogError($"RefreshLists failed: {e}");
            }
        }

        private void OnGUI()
        {
            if (!_showMenu)
            {
                return;
            }
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            _windowRect = GUILayout.Window(0x4E5350, _windowRect, DrawWindow, $"{PluginName} {PluginVersion}  [{_toggleKey.Value}]");
        }

        private void DrawWindow(int id)
        {
            if (!InGame)
            {
                GUILayout.Label("Not in game.");
                GUI.DragWindow();
                return;
            }
            if (!InMemoryMode)
            {
                GUILayout.Label("Only available in Battle Memories mode (keeps your regular saves untouched).");
                GUI.DragWindow();
                return;
            }

            GUILayout.Label($"Scene: {CurrentScene}");
            GUILayout.Label($"Spawn: {(_hasCustomSpawn ? "custom " + _customSpawnPos : "room entry " + _roomEntryPos)}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Reset room [{_resetRoomKey.Value}]"))
            {
                ResetRoom();
            }
            if (GUILayout.Button($"Set spawn here [{_setSpawnKey.Value}]"))
            {
                SetCustomSpawn();
            }
            if (GUILayout.Button("Clear spawn"))
            {
                _hasCustomSpawn = false;
            }
            GUILayout.EndHorizontal();
            if (_status.Length > 0)
            {
                GUILayout.Label(_status);
            }

            _tab = GUILayout.Toolbar(_tab, new[] { "Save points", "Scenes" });
            GUILayout.BeginHorizontal();
            GUILayout.Label("Filter", GUILayout.Width(40));
            _filter = GUILayout.TextField(_filter);
            if (GUILayout.Button("Refresh", GUILayout.Width(70)))
            {
                RefreshLists();
            }
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll);
            if (_tab == 0)
            {
                DrawTeleportPoints();
            }
            else
            {
                _showAllScenes = GUILayout.Toggle(_showAllScenes, "Show non-gameplay scenes");
                DrawScenes();
            }
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        private bool MatchesFilter(params string[] texts)
        {
            if (string.IsNullOrEmpty(_filter))
            {
                return true;
            }
            return texts.Any(t => t != null && t.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void DrawTeleportPoints()
        {
            foreach (var point in _teleportPoints)
            {
                string title = SafeTitle(point);
                if (!MatchesFilter(title, point.sceneName))
                {
                    continue;
                }
                if (GUILayout.Button($"[{point.actNum}] {title}  ({point.sceneName})"))
                {
                    Log.LogInfo($"Teleport to {point.name} / {point.sceneName}");
                    _showMenu = false;
                    SingletonBehaviour<GameCore>.Instance.TeleportToSavePoint(point);
                }
            }
        }

        private void DrawScenes()
        {
            foreach (var scene in _scenes)
            {
                if (!_showAllScenes && !GameplaySceneRegex.IsMatch(scene))
                {
                    continue;
                }
                _sceneTitles.TryGetValue(scene, out var title);
                if (!MatchesFilter(scene, title))
                {
                    continue;
                }
                string label = string.IsNullOrEmpty(title) ? scene : $"{scene}  {title}";
                if (GUILayout.Button(label))
                {
                    Log.LogInfo($"Go to scene {scene}");
                    _showMenu = false;
                    ChangeSceneAndRestore(scene, FallbackSpawnPosition);
                }
            }
        }

        private static string SafeTitle(TeleportPointData point)
        {
            try
            {
                return point.Title;
            }
            catch
            {
                return point.name;
            }
        }
    }
}
