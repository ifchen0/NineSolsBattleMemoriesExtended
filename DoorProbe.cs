using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Diagnostics (config Debug.DoorProbe, run by the auto test once per scene): lists the doors of a scene
    /// that are shut on arrival, with the flag that keeps each one shut and the objects that refer to the door
    /// or to that flag, to sort doors by what opens them: the player (buttons, panels), a fight (monster
    /// death), or only the story (FSM actions, flags set elsewhere).
    /// Lines are "[DoorProbe]"; <see cref="LogSummary"/> counts, over every door logged, the component types
    /// that refer to doors, to pick the opener types worth sorting by.
    /// Story locks are mostly FSM states rather than door components, so the FSMs holding a shut door are
    /// logged as well ("[DoorFsm]", see <see cref="ProbeFsms"/>).
    /// </summary>
    internal static class DoorProbe
    {
        internal static bool Enabled;

        private const int MaxDepth = 5;
        private const int MaxItemsPerCollection = 200;
        private const int MaxRefsShown = 8;
        private const long IndexBudgetMs = 20000;

        private static readonly HashSet<string> Probed = new HashSet<string>();
        private static readonly Dictionary<string, int> DoorsByRefType = new Dictionary<string, int>();
        private static readonly Dictionary<string, int> DoorsByKind = new Dictionary<string, int>();
        private static readonly Dictionary<Type, FieldInfo[]> FieldsByType = new Dictionary<Type, FieldInfo[]>();

        /// <summary>
        /// Who refers to an object: the components holding a reference to it (or to a component on its
        /// GameObject), in fields, nested serialized classes, lists and UnityEvent targets.
        /// </summary>
        private sealed class RefIndex
        {
            internal readonly Dictionary<Object, List<MonoBehaviour>> Owners = new Dictionary<Object, List<MonoBehaviour>>();
            internal bool Truncated;

            internal IEnumerable<MonoBehaviour> Of(Object target) =>
                target != null && Owners.TryGetValue(target, out var list) ? list : Enumerable.Empty<MonoBehaviour>();
        }

        private sealed class Door
        {
            internal string Kind;
            internal Component Comp;
            internal Transform Root;
            internal string State;
            internal GameFlagBase Flag;
        }

        internal static void Probe(string scene, bool again = false)
        {
            if (!Enabled || scene == null || (!Probed.Add(scene) && !again))
            {
                return;
            }
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var doors = FindDoors(scene);
                var index = BuildIndex(scene);
                Plugin.Log.LogInfo($"[DoorProbe] ===== {scene}: {doors.Count} doors, index {index.Owners.Count} objects in {watch.ElapsedMilliseconds} ms"
                    + (index.Truncated ? " (index cut short)" : "") + " =====");
                foreach (var door in doors.OrderBy(d => d.Kind).ThenBy(d => Path(d.Comp.transform)))
                {
                    LogDoor(scene, door, index);
                }
                ProbeFsms(scene, index);
                LogDoorNamed(scene);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[DoorProbe] {scene} failed: {e}");
            }
        }

        internal static void LogSummary()
        {
            if (!Enabled)
            {
                return;
            }
            Plugin.Log.LogInfo($"[DoorProbe] ===== Summary: {Probed.Count} scenes =====");
            foreach (var pair in DoorsByKind.OrderByDescending(p => p.Value))
            {
                Plugin.Log.LogInfo($"[DoorProbe] kind {pair.Key}: {pair.Value} doors");
            }
            foreach (var pair in DoorsByRefType.OrderByDescending(p => p.Value))
            {
                Plugin.Log.LogInfo($"[DoorProbe] referrer {pair.Key}: {pair.Value} doors");
            }
            Plugin.Log.LogInfo($"[DoorFsm] {_doorFsms} FSMs with a shut door, {_doorFsmsWithFlags} of them with flag conditions");
            foreach (var pair in FsmConditionTypes.OrderByDescending(p => p.Value))
            {
                Plugin.Log.LogInfo($"[DoorFsm] condition {pair.Key}: {pair.Value}");
            }
        }

        /// <summary>
        /// Doors of the scene that are shut now (inactive ones included, as story doors may be switched on
        /// later), and the door-like objects whose state is not a plain on / off, with their state.
        /// </summary>
        private static List<Door> FindDoors(string scene)
        {
            var doors = new List<Door>();
            foreach (var mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
            {
                if (mb == null || mb.gameObject.scene.name != scene)
                {
                    continue;
                }
                Door door = null;
                switch (mb)
                {
                    case SwitchAnimationController sw when !sw.IsOn:
                        var locked = sw.GetComponentInParent<LockedDoor>(true);
                        door = new Door
                        {
                            Kind = locked != null ? "LockedDoor" : "Switch",
                            Root = locked != null ? locked.transform : sw.transform,
                            State = $"off default={sw.defaultOpen}",
                            Flag = FlagOf(sw.GetComponent<AbstractVariable>()),
                        };
                        break;
                    case A5_BlastDoor blast:
                        door = new Door { State = $"opened={FlagValue(blast.openedFlag)} light={FlagValue(blast.lightOnFlag)}", Flag = FlagOf(blast.openedFlag) };
                        break;
                    case ChangeSceneGate gate when gate.isOpened == null || !gate.isOpened.CurrentValue:
                        door = new Door { State = $"type={gate.gateType} button={(gate.unlockButton != null ? gate.unlockButton.name : "-")}", Flag = gate.isOpened };
                        break;
                    case LockFooPanel panel when !panel.isUnlocked:
                        door = new Door { State = $"locked hack={(panel.unlockHack != null)}" };
                        break;
                    case A4_ContainerDoor container when container.initLock:
                        door = new Door { State = $"initLock unlock=\"{container.unlockDoor}\"" };
                        break;
                    case WoodDoor _:
                    case A1_MonsterDoor _:
                    case A2_S1_DoorFightLogic _:
                        door = new Door { State = "-" };
                        break;
                    case VineLockCore vine when vine.gameObject.activeInHierarchy:
                        door = new Door { State = "locked" };
                        break;
                }
                if (door == null)
                {
                    continue;
                }
                door.Comp = mb;
                door.Kind = door.Kind ?? mb.GetType().Name;
                door.Root = door.Root ?? mb.transform;
                doors.Add(door);
            }
            return doors;
        }

        private static void LogDoor(string scene, Door door, RefIndex index)
        {
            var root = door.Root;
            bool Outside(MonoBehaviour mb) => mb != null && !mb.transform.IsChildOf(root);

            // The door's own GameObjects and components, as referred to from outside its hierarchy
            var targets = new List<Object>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                targets.Add(t.gameObject);
                targets.AddRange(t.GetComponents<Component>().Where(c => c != null));
            }
            var refs = targets.SelectMany(index.Of).Where(Outside).Distinct().ToList();

            // Others that use the door's flag, and who refers to those (FSM actions and conditions hold the
            // variable component, not the flag)
            var flagRefs = new List<string>();
            if (door.Flag != null)
            {
                foreach (var user in index.Of(door.Flag).Where(Outside).Distinct())
                {
                    var via = index.Of(user).Concat(index.Of(user.gameObject)).Where(m => m != user && Outside(m)).Distinct().ToList();
                    flagRefs.Add($"{Describe(user)}" + (via.Count > 0 ? " <- " + string.Join(", ", via.Take(MaxRefsShown).Select(Describe)) : ""));
                    refs.AddRange(via);
                }
            }
            refs = refs.Distinct().ToList();

            string flag = door.Flag == null ? "-" : $"{door.Flag.name}={FlagScannerValue(door.Flag)} id={door.Flag.FinalSaveID}";
            Plugin.Log.LogInfo($"[DoorProbe] {scene} {door.Kind} {Path(door.Comp.transform)} active={door.Comp.gameObject.activeInHierarchy} "
                + $"{door.State} at ({door.Comp.transform.position.x:F0},{door.Comp.transform.position.y:F0}) flag={flag}");
            Plugin.Log.LogInfo($"[DoorProbe]   refs={refs.Count}: " + string.Join(" | ", refs.Take(MaxRefsShown).Select(Describe))
                + (refs.Count > MaxRefsShown ? " | ..." : ""));
            if (flagRefs.Count > 0)
            {
                Plugin.Log.LogInfo($"[DoorProbe]   flag users={flagRefs.Count}: " + string.Join(" | ", flagRefs.Take(MaxRefsShown))
                    + (flagRefs.Count > MaxRefsShown ? " | ..." : ""));
            }

            Count(DoorsByKind, door.Kind);
            foreach (string type in refs.Select(r => r.GetType().Name).Distinct())
            {
                Count(DoorsByRefType, type);
            }
        }

        private static readonly FieldInfo ConditionsField =
            typeof(AbstractStateTransition).GetField("conditions", BindingFlags.Instance | BindingFlags.NonPublic);

        private const int MaxStatesShown = 20;
        private const int MaxTransitionsShown = 8;

        private static readonly Dictionary<string, int> FsmConditionTypes = new Dictionary<string, int>();
        private static int _doorFsms;
        private static int _doorFsmsWithFlags;

        private static bool IsDoorTarget(MonoBehaviour mb) =>
            mb is SceneConnectionPoint || mb is SwitchAnimationController || mb is LockedDoor || mb is DoorChangeScene
            || mb is ChangeSceneGate || mb is A5_BlastDoor || mb is LockFooPanel || mb is A4_ContainerDoor;

        /// <summary>
        /// First GameObject switched off on the way from a door up to its FSM (the FSM's own object and those
        /// above it not counted, so culling of the whole FSM does not count as shut), or null.
        /// </summary>
        private static Transform OffBetween(Transform t, Transform owner)
        {
            for (var p = t; p != null && p != owner; p = p.parent)
            {
                if (!p.gameObject.activeSelf)
                {
                    return p;
                }
            }
            return null;
        }

        /// <summary>
        /// Story locks are mostly FSM objects ("General FSM Object_ZDoor", "Connection Switcher FSM", elevator
        /// FSMs) whose state switches the exits and doors under their LogicRoot on or off. For each FSM nearest
        /// to a door that is shut now, logs its states with their transitions and conditions, the flags those
        /// conditions read, and who else in the scene uses those flags (to see whether a flag is shared with a
        /// boss or another story sequence).
        /// </summary>
        private static void ProbeFsms(string scene, RefIndex index)
        {
            var groups = Resources.FindObjectsOfTypeAll<MonoBehaviour>()
                .Where(mb => mb != null && mb.gameObject.scene.name == scene && IsDoorTarget(mb))
                .Select(mb => new { Door = mb, Owner = mb.GetComponentInParent<StateMachineOwner>(true) })
                .Where(x => x.Owner != null)
                .GroupBy(x => x.Owner, x => x.Door);
            // FSMs named like doors, whatever they hold (blast doors are animated views with colliders)
            var named = Resources.FindObjectsOfTypeAll<StateMachineOwner>()
                .Where(o => o != null && o.gameObject.scene.name == scene && DoorWords.Any(w => o.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))
                .ToList();
            foreach (var owner in named)
            {
                try
                {
                    Plugin.Log.LogInfo($"[DoorFsm] (named) active={owner.gameObject.activeInHierarchy} solid={string.Join(",", owner.GetComponentsInChildren<Collider2D>(true).Where(c => !c.isTrigger).Select(c => $"{c.name}:{(c.enabled && c.gameObject.activeInHierarchy ? "on" : "off")}"))}");
                    LogFsm(scene, owner, new List<MonoBehaviour>(), index);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[DoorFsm] {scene} {Path(owner.transform)} failed: {e}");
                }
            }
            foreach (var g in groups.OrderBy(g => Path(g.Key.transform)))
            {
                var owner = g.Key;
                if (named.Contains(owner))
                {
                    continue;
                }
                var doors = g.ToList();
                bool anyShut = doors.Any(d => OffBetween(d.transform, owner.transform) != null
                    || (d is SwitchAnimationController sw && !sw.IsOn));
                if (!anyShut)
                {
                    continue;
                }
                try
                {
                    LogFsm(scene, owner, doors, index);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[DoorFsm] {scene} {Path(owner.transform)} failed: {e}");
                }
            }
        }

        private static void LogFsm(string scene, StateMachineOwner owner, List<MonoBehaviour> doors, RefIndex index)
        {
            var ctx = owner.FsmContext;
            var states = ctx != null ? ctx.GetAllStates() ?? new GeneralState[0] : new GeneralState[0];
            var current = states.FirstOrDefault(s => s != null && s.IsCurrentPlaying);
            _doorFsms++;
            Plugin.Log.LogInfo($"[DoorFsm] {scene} {Path(owner.transform)} current={(current != null ? current.name : "-")} states={states.Length} "
                + $"at ({owner.transform.position.x:F0},{owner.transform.position.y:F0})");

            var doorObjects = new HashSet<Transform>();
            foreach (var door in doors)
            {
                var off = OffBetween(door.transform, owner.transform);
                string state = off != null ? $"off at {off.name}" : "on";
                if (door is SwitchAnimationController sw)
                {
                    state += sw.IsOn ? " open" : " shut";
                }
                else if (door is SceneConnectionPoint exit)
                {
                    string target;
                    try
                    {
                        target = exit.scene.SceneName;
                    }
                    catch (Exception)
                    {
                        target = "?";
                    }
                    state += $" -> {target}";
                }
                Plugin.Log.LogInfo($"[DoorFsm]   door {door.GetType().Name} {RelPath(door.transform, owner.transform)} {state}");
                for (var p = door.transform; p != null && p != owner.transform; p = p.parent)
                {
                    doorObjects.Add(p);
                }
            }

            var flags = new HashSet<GameFlagBase>();
            foreach (var st in states.Where(s => s != null).Take(MaxStatesShown))
            {
                var transitions = (st.Transitions ?? new AbstractStateTransition[0]).Where(t => t != null).ToList();
                string parts = string.Join(" ; ", transitions.Take(MaxTransitionsShown).Select(t =>
                    $"{(t.target != null ? t.target.name : "?")}{(t.GetType() != typeof(AbstractStateTransition) ? "<" + t.GetType().Name + ">" : "")} [{ConditionText(t, flags)}]"))
                    + (transitions.Count > MaxTransitionsShown ? " ; ..." : "");
                // Doors switched on / off on entering this state
                var acts = new List<string>();
                foreach (var act in (st.Actions ?? new AbstractStateAction[0]).OfType<RCGFSM.GameObjects.GameObjectActivateAction>())
                {
                    acts.AddRange((act.enableObj ?? new List<GameObject>()).Where(o => o != null && doorObjects.Contains(o.transform)).Select(o => "+" + o.name));
                    acts.AddRange((act.disableObj ?? new List<GameObject>()).Where(o => o != null && doorObjects.Contains(o.transform)).Select(o => "-" + o.name));
                }
                Plugin.Log.LogInfo($"[DoorFsm]   state {st.name}{(st == current ? " *" : "")}: -> {(parts.Length > 0 ? parts : "none")}"
                    + (acts.Count > 0 ? $" | doors {string.Join(", ", acts)}" : ""));
            }
            if (states.Length > MaxStatesShown)
            {
                Plugin.Log.LogInfo($"[DoorFsm]   ... {states.Length - MaxStatesShown} more states");
            }

            if (flags.Count > 0)
            {
                _doorFsmsWithFlags++;
            }
            foreach (var flag in flags.OrderBy(f => f.name))
            {
                // Flags are held through variable components; their users are what refers to those variables
                var users = index.Of(flag)
                    .SelectMany(v => index.Of(v).Concat(index.Of(v.gameObject)).Where(u => u != v).DefaultIfEmpty(v))
                    .Where(u => u != null && !u.transform.IsChildOf(owner.transform))
                    .Distinct().ToList();
                string types = string.Join(", ", users.GroupBy(u => u.GetType().Name).OrderByDescending(x => x.Count()).Select(x => $"{x.Key} x{x.Count()}"));
                Plugin.Log.LogInfo($"[DoorFsm]   flag {flag.name}={FlagScannerValue(flag)} id={flag.FinalSaveID} outside users={users.Count}"
                    + (users.Count > 0 ? $" ({types}): " + string.Join(" | ", users.Take(5).Select(Describe)) : ""));
            }
        }

        internal static string ConditionText(AbstractStateTransition t, HashSet<GameFlagBase> flags)
        {
            var conditions = ConditionsField?.GetValue(t) as AbstractConditionComp[];
            if (conditions == null || conditions.Length == 0)
            {
                return "always";
            }
            return string.Join(" & ", conditions.Where(c => c != null).Select(c =>
            {
                Count(FsmConditionTypes, c.GetType().Name);
                var condFlags = FlagsIn(c);
                flags.UnionWith(condFlags);
                string result;
                try
                {
                    result = c.FinalResult.ToString();
                }
                catch (Exception e)
                {
                    result = "err:" + e.GetType().Name;
                }
                // A flag field condition reads one field of one flag (e.g. an item's "acquired")
                if (c is RCGMaker.Core.GameFlagPropertyCondition prop && prop.FieldBool != null)
                {
                    var entry = prop.FieldBool;
                    string fieldValue;
                    try
                    {
                        fieldValue = entry.field != null ? entry.Value.ToString() : "no field";
                    }
                    catch (Exception e)
                    {
                        fieldValue = "err:" + e.GetType().Name;
                    }
                    if (entry.flagBase != null)
                    {
                        flags.Add(entry.flagBase);
                    }
                    return $"{(c.FinalResultInverted ? "!" : "")}FlagField({(entry.IsResultInverted ? "not " : "")}"
                        + $"{(entry.flagBase != null ? entry.flagBase.name : "null")}.{entry.fieldName}={fieldValue})={result}";
                }
                return $"{(c.FinalResultInverted ? "!" : "")}{c.GetType().Name}"
                    + (condFlags.Count > 0 ? "(" + string.Join(",", condFlags.Select(f => $"{f.name}={FlagScannerValue(f)}")) + ")" : "")
                    + $"={result}";
            }));
        }

        /// <summary>
        /// Flags a condition reads: flag assets and variable components in its fields and lists.
        /// </summary>
        private static List<GameFlagBase> FlagsIn(Component c)
        {
            var result = new List<GameFlagBase>();
            void Take(object v)
            {
                switch (v)
                {
                    case GameFlagBase flag when flag != null:
                        result.Add(flag);
                        break;
                    case AbstractVariable variable when variable != null:
                        var data = FlagOf(variable);
                        if (data != null)
                        {
                            result.Add(data);
                        }
                        break;
                }
            }
            foreach (var f in FieldsOf(c.GetType()))
            {
                object v;
                try
                {
                    v = f.GetValue(c);
                }
                catch
                {
                    continue;
                }
                if (v is System.Collections.ICollection list && !(v is Object))
                {
                    foreach (var item in list)
                    {
                        Take(item);
                    }
                }
                else
                {
                    Take(v);
                }
            }
            return result.Distinct().ToList();
        }

        private static string RelPath(Transform t, Transform root)
        {
            string path = t.name;
            for (var p = t.parent; p != null && p != root; p = p.parent)
            {
                path = p.name + "/" + path;
            }
            return path;
        }

        /// <summary>
        /// Reference equality for the visited set: some game types (Wwise) throw in their own GetHashCode.
        /// </summary>
        private sealed class RefEq : IEqualityComparer<object>
        {
            internal static readonly RefEq Instance = new RefEq();

            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);

            int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }

        private static readonly string[] DoorWords = { "door", "gate", "門", "閘" };

        /// <summary>
        /// Every object whose name looks like a door, whatever its components, with the topmost one of a
        /// group only: to find doors built in ways the other checks do not know.
        /// </summary>
        private static void LogDoorNamed(string scene)
        {
            bool Named(Transform t) => t != null && DoorWords.Any(w => t.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (t == null || t.gameObject.scene.name != scene || !Named(t) || Named(t.parent))
                {
                    continue;
                }
                var off = (Transform)null;
                for (var p = t; p != null; p = p.parent)
                {
                    if (!p.gameObject.activeSelf)
                    {
                        off = p;
                        break;
                    }
                }
                string comps = string.Join(",", t.GetComponentsInChildren<Component>(true)
                    .Where(c => c != null && !(c is Transform) && !(c is SpriteRenderer))
                    .Select(c => c.GetType().Name + (c is Collider2D col && !col.isTrigger ? "(solid)" : ""))
                    .GroupBy(n => n).Select(g => g.Count() > 1 ? $"{g.Key}x{g.Count()}" : g.Key).Take(15));
                Plugin.Log.LogInfo($"[DoorName] {scene} {Path(t)} at ({t.position.x:F0},{t.position.y:F0}) "
                    + (off != null ? $"off at {off.name}" : "on") + $" :: {comps}");
                if (off != null)
                {
                    continue;
                }
                // Animated doors: their clips, what plays now, and the FSM actions that play them
                foreach (var anim in t.GetComponentsInChildren<Animator>(true).Where(a => a.runtimeAnimatorController != null))
                {
                    string now = anim.isActiveAndEnabled ? string.Join("+", anim.GetCurrentAnimatorClipInfo(0).Select(c => c.clip.name)) : "-";
                    string clips = string.Join(",", anim.runtimeAnimatorController.animationClips.Select(c => c.name).Distinct());
                    var players = Resources.FindObjectsOfTypeAll<RCGFSM.Animation.AnimatorPlayAction>()
                        .Where(a => a != null && a.animator == anim)
                        .Select(a => $"{a.stateName}@{Path(a.transform)}").ToList();
                    Plugin.Log.LogInfo($"[DoorAnim] {Path(anim.transform)} now={now} clips={clips}");
                    foreach (string p in players)
                    {
                        Plugin.Log.LogInfo($"[DoorAnim]   played by {p}");
                    }
                }
                foreach (var col in t.GetComponentsInChildren<Collider2D>(true).Where(c => !c.isTrigger))
                {
                    Plugin.Log.LogInfo($"[DoorAnim] solid {Path(col.transform)} enabled={col.enabled && col.gameObject.activeInHierarchy} bounds=({col.bounds.center.x:F0},{col.bounds.center.y:F0}) size ({col.bounds.size.x:F0},{col.bounds.size.y:F0})");
                }
            }
        }

        private static RefIndex BuildIndex(string scene)
        {
            var index = new RefIndex();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var found = new HashSet<Object>();
            foreach (var mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
            {
                if (mb == null || mb.gameObject.scene.name != scene)
                {
                    continue;
                }
                if (watch.ElapsedMilliseconds > IndexBudgetMs)
                {
                    index.Truncated = true;
                    Plugin.Log.LogWarning($"[DoorProbe] {scene}: reference index stopped after {IndexBudgetMs} ms");
                    break;
                }
                found.Clear();
                if (mb is AbstractVariable variable)
                {
                    var data = FlagOf(variable);
                    if (data != null)
                    {
                        found.Add(data);
                    }
                }
                Collect(mb, 0, found, new HashSet<object>(RefEq.Instance));
                found.Remove(mb);
                foreach (var obj in found)
                {
                    if (!index.Owners.TryGetValue(obj, out var list))
                    {
                        list = new List<MonoBehaviour>();
                        index.Owners[obj] = list;
                    }
                    list.Add(mb);
                }
            }
            return index;
        }

        /// <summary>
        /// Every Unity object an object refers to, through its fields, nested plain classes and collections,
        /// down to <see cref="MaxDepth"/> (a UnityEvent's targets are at depth 4).
        /// </summary>
        private static void Collect(object obj, int depth, HashSet<Object> found, HashSet<object> seen)
        {
            if (depth > MaxDepth || (!(obj is Object) && !seen.Add(obj)))
            {
                return;
            }
            foreach (var f in FieldsOf(obj.GetType()))
            {
                object v;
                try
                {
                    v = f.GetValue(obj);
                }
                catch
                {
                    continue;
                }
                Visit(v, depth, found, seen);
            }
        }

        private static void Visit(object v, int depth, HashSet<Object> found, HashSet<object> seen)
        {
            switch (v)
            {
                case null:
                case string _:
                    return;
                case Object unityObj:
                    // Destroyed objects compare equal to null
                    if (unityObj != null)
                    {
                        found.Add(unityObj);
                    }
                    return;
                case System.Collections.ICollection list:
                    int n = 0;
                    foreach (var item in list)
                    {
                        if (++n > MaxItemsPerCollection)
                        {
                            break;
                        }
                        Visit(item, depth + 1, found, seen);
                    }
                    return;
                case System.Collections.IEnumerable _:
                    return;
            }
            if (!v.GetType().IsValueType)
            {
                Collect(v, depth + 1, found, seen);
            }
        }

        /// <summary>
        /// Reference-type fields (and collections) of a type, base classes included, stopping at Unity's own.
        /// </summary>
        private static FieldInfo[] FieldsOf(Type type)
        {
            if (FieldsByType.TryGetValue(type, out var fields))
            {
                return fields;
            }
            var list = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(Behaviour) && t != typeof(Component)
                && t != typeof(Object) && t != typeof(object); t = t.BaseType)
            {
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var ft = f.FieldType;
                    if (ft.IsValueType || ft == typeof(string) || (ft.IsArray && ft.GetElementType().IsValueType))
                    {
                        continue;
                    }
                    list.Add(f);
                }
            }
            fields = list.ToArray();
            FieldsByType[type] = fields;
            return fields;
        }

        private static GameFlagBase FlagOf(AbstractVariable variable)
        {
            if (variable == null)
            {
                return null;
            }
            try
            {
                return variable.FinalData;
            }
            catch
            {
                // Unbound variables throw; they hold no flag
                return null;
            }
        }

        private static string FlagValue(VariableBool variable)
        {
            if (variable == null)
            {
                return "-";
            }
            try
            {
                return variable.FlagValue.ToString();
            }
            catch (Exception e)
            {
                return "err:" + e.GetType().Name;
            }
        }

        private static string FlagScannerValue(GameFlagBase flag) =>
            flag is ScriptableDataBool b ? b.CurrentValue.ToString() : flag is GameFlagInt i ? i.CurrentValue.ToString() : "?";

        private static void Count(Dictionary<string, int> counts, string key) =>
            counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;

        private static string Describe(MonoBehaviour mb) => $"{mb.GetType().Name}@{Path(mb.transform)}";

        private static string Path(Transform t)
        {
            string path = t.name;
            for (var p = t.parent; p != null; p = p.parent)
            {
                path = p.name + "/" + path;
            }
            return path;
        }
    }
}
