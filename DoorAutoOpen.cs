using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// In Battle Memories, opens story locks the player comes close to (config Gameplay.AutoOpenDoors), so any
    /// area can be walked through whatever the story state. Story locks are mostly FSM states rather than door
    /// components (door probe 2026-12-19), so four kinds are handled:
    ///  - shut doors (SwitchAnimationController) are forced open; only doors shut by default that have not been
    ///    seen open during this visit, so fight locks (open by default, or open until the fight starts) and boss
    ///    doors are left alone;
    ///  - FSMs held in "[State] Locked" (lifts, two-point platforms) are sent to their Unlock state, or Idle, or
    ///    Unlocking (only platforms and elevators, the FSMs with an Activable state);
    ///  - exits that an FSM switched off are switched on, unless they belong to a cutscene, another exit is
    ///    already open at the same place (exits that swap with the story), or the object switched off holds
    ///    more than that exit (a whole story phase);
    ///  - switches still red (not used yet): interact panels (HoloPanel FSMs, red while in an Interactable_
    ///    state, sent to their success state), control panel buttons (FooButton) and one-time drone
    ///    scan points of mechanisms are triggered as if the player had
    ///    used them, and the game's own events open the door, let down the rope, etc. Their switch is often on
    ///    one side only, which makes routes one-way; the player could use them anyway, so no route appears that
    ///    the level does not have. Hack panels (with a mini game) are left to the player, as what they drive
    ///    waits for the mini game's completion. Toggles (DroneHackSwitch, repeatable scans) and boss, cutscene,
    ///    save point and teleport objects are left alone. Ropes driven by a switch are also let down directly,
    ///    as a panel's event does not always reach them. Breakable walls (often breakable from one side only)
    ///    are broken the same way.
    /// In the Cortex Center and the Central Hall (<see cref="OpenAllScenePrefixes"/>), door FSMs still shut are
    /// opened as well, those of hack panels and drone tunnels included (user request 2026-12-21): those areas
    /// are only walked through on the way to their fights. A door the game itself had open during the visit
    /// (a fight lock that closes later) is left to the game.
    /// Doors with no switch that are only an animator and a collider (A0_S10's shelter BlastDoor4x6) are left
    /// shut on purpose: opening them let the player walk into A0_S9 from a side the level does not expect,
    /// which killed them.
    /// Culling resets an FSM when it comes back on screen, which can undo an opening; the check runs again
    /// while the player is near, so it is simply opened again. Flags are only changed by the triggered switches
    /// themselves, and Battle Memories puts them back on returning to the hub.
    /// </summary>
    internal sealed class DoorAutoOpen : MonoBehaviour
    {
        internal static bool Enabled = true;
        internal static float Radius = 300f;

        private const float CheckInterval = 0.5f;
        private const float SettleSeconds = 1f;
        private const float SameSpotDistance = 100f;
        private const string LockedState = "[State] Locked";
        private const string HackableStates = "[State] Hackable_";
        private const string InteractableStates = "[State] Interactable_";
        private const string InteractedState = "[State] Interacting";
        private const string UnlockingState = "[State] Unlocking";
        private const string ActivableState = "[State] Activable";
        private const string ClosedState = "[State] Closed";
        private const string OpeningState = "[State] Opening";
        private const string OpenedState = "[State] Opened";
        private static readonly string[] OpenAllScenePrefixes = { "A7_S1_", "AG_S1_" };
        private static readonly string[] UnlockStates = { "[State] Unlock", "[State] Idle", "[State] UnlockedAndButtonActivated", UnlockingState };

        private sealed class LockedFsm
        {
            internal StateMachineOwner Owner;
            internal GeneralState Locked;
            internal GeneralState Unlock;
        }

        /// <summary>
        /// A door FSM (Closed / Opening / Opened) of an area where every door is opened.
        /// </summary>
        private sealed class DoorFsm
        {
            internal StateMachineOwner Owner;
            internal GeneralState Closed;
            internal GeneralState Opening;
            internal GeneralState Opened;
            internal bool Forced;
            internal bool GameOwned;
        }

        /// <summary>
        /// A switch: how to tell it is still red, and how to use it.
        /// </summary>
        private sealed class Switch
        {
            internal Component Comp;
            internal string Kind;
            internal Func<bool> IsRed;
            internal Action Use;
        }

        /// <summary>
        /// Switches below these are not triggered: they start story or fights, or move the player.
        /// </summary>
        private static readonly string[] SwitchSkipNames = { "boss", "cutscene", "演出", "savepoint", "teleport" };

        private static readonly AccessTools.FieldRef<ClimbableLineController, ClimbableLineController.ClimbableLineState> RopeState =
            AccessTools.FieldRefAccess<ClimbableLineController, ClimbableLineController.ClimbableLineState>("_state");
        private static readonly AccessTools.FieldRef<ClimbableLineController, bool> RopeAnimating =
            AccessTools.FieldRefAccess<ClimbableLineController, bool>("animating");

        private static readonly AccessTools.FieldRef<FooButton, FooButton.ButtonState> FooState =
            AccessTools.FieldRefAccess<FooButton, FooButton.ButtonState>("currentButtonState");

        private sealed class OffExit
        {
            internal SceneConnectionPoint Exit;
            internal Transform Owner;
        }

        internal static DoorAutoOpen Instance;

        /// <summary>
        /// For the auto test: what would be opened, with a check whether it is open now.
        /// </summary>
        internal sealed class Target
        {
            internal string Label;
            internal Transform Where;
            internal Func<bool> IsOpen;
        }

        internal List<Target> TestTargets()
        {
            var list = new List<Target>();
            list.AddRange(_doors.Where(d => d != null && !d.IsOn && !_seenOpen.Contains(d))
                .Select(d => new Target { Label = "door " + Path(d.transform), Where = d.transform, IsOpen = () => d != null && d.IsOn }));
            list.AddRange(_fsms.Where(f => f.Owner != null && f.Locked.IsCurrentPlaying)
                .Select(f => new Target { Label = "fsm " + Path(f.Owner.transform), Where = f.Owner.transform, IsOpen = () => f.Owner != null && !f.Locked.IsCurrentPlaying }));
            list.AddRange(_doorFsms.Where(d => d.Owner != null && !d.GameOwned && d.Closed.IsCurrentPlaying)
                .Select(d => new Target { Label = "door fsm " + Path(d.Owner.transform), Where = d.Owner.transform, IsOpen = () => d.Owner != null && !d.Closed.IsCurrentPlaying }));
            list.AddRange(_switches.Where(w => w.Comp != null && w.IsRed())
                .Select(w => new Target
                {
                    Label = $"{w.Kind} {Path(w.Comp.transform)}",
                    Where = w.Comp.transform,
                    // A door's switch counts only once the door's own solid collider is gone as well
                    IsOpen = () => w.Comp != null && !w.IsRed() && !DoorStillShut(w.Comp.transform),
                }));
            list.AddRange(_exits.Where(e => e.Exit != null && OffBetweenOwner(e) != null)
                .Select(e => new Target { Label = $"exit {Path(e.Exit.transform)} -> {TargetOf(e.Exit)}", Where = e.Exit.transform, IsOpen = () => e.Exit != null && OffBetweenOwner(e) == null }));
            return list;
        }

        /// <summary>
        /// Auto test: what the mechanism a switch belongs to does after the switch was used, to see why a door
        /// stays shut (its FSMs' states, its door colliders, its ropes).
        /// </summary>
        private static System.Collections.IEnumerator LogAfterUse(Component c)
        {
            var root = c.transform;
            while (root.parent != null && !root.name.StartsWith("[Mech]") && !root.name.StartsWith("Climbable_"))
            {
                root = root.parent;
            }
            foreach (float wait in new[] { 0.5f, 3f })
            {
                yield return new WaitForSecondsRealtime(wait);
                if (c == null || root == null)
                {
                    yield break;
                }
                var fsms = root.GetComponentsInChildren<StateMachineOwner>(true).Select(o =>
                {
                    var cur = o.FsmContext?.GetAllStates()?.FirstOrDefault(x => x != null && x.IsCurrentPlaying);
                    return $"{o.name}={(cur != null ? cur.name : "-")}{(o.gameObject.activeInHierarchy ? "" : "(off)")}";
                });
                var colliders = root.GetComponentsInChildren<Collider2D>(true).Where(x => x.name == "DoorCollider")
                    .Select(x => $"{x.transform.parent?.name}:{(x.enabled && x.gameObject.activeInHierarchy ? "solid" : "off")}");
                var ropes = root.GetComponentsInChildren<ClimbableLineController>(true).Select(r => $"{r.name}:{RopeState(r)}");
                Plugin.Log.LogInfo($"[AfterUse] +{wait}s {root.name} @({root.position.x:F0},{root.position.y:F0}) fsm[{string.Join(", ", fsms)}] "
                    + $"door[{string.Join(", ", colliders)}] rope[{string.Join(", ", ropes)}]");
            }
        }

        private static System.Collections.IEnumerator AfterDelay(float seconds, Action action)
        {
            yield return new WaitForSecondsRealtime(seconds);
            action();
        }

        /// <summary>
        /// The outermost "[Mech]" or "Climbable_" object above t: the whole mechanism, switch included.
        /// </summary>
        private static Transform MechRoot(Transform t)
        {
            Transform root = null;
            for (var p = t; p != null; p = p.parent)
            {
                if (p.name.StartsWith("[Mech]") || p.name.StartsWith("Climbable_"))
                {
                    root = p;
                }
            }
            return root;
        }

        private static bool DoorStillShut(Transform t)
        {
            var root = t;
            while (root != null && !root.name.StartsWith("[Mech]"))
            {
                root = root.parent;
            }
            return root != null && root.GetComponentsInChildren<Collider2D>(true)
                .Any(c => c.name == "DoorCollider" && !c.isTrigger && c.enabled && c.gameObject.activeInHierarchy);
        }

        private static Transform OffBetweenOwner(OffExit e)
        {
            for (var p = e.Exit.transform; p != null && p != e.Owner; p = p.parent)
            {
                if (!p.gameObject.activeSelf)
                {
                    return p;
                }
            }
            return null;
        }

        internal bool Scanned => _scanned;

        private void Awake() => Instance = this;

        private GameLevel _level;
        private float _levelSince;
        private float _nextCheck;
        private bool _scanned;

        private readonly List<SwitchAnimationController> _doors = new List<SwitchAnimationController>();
        private readonly HashSet<SwitchAnimationController> _seenOpen = new HashSet<SwitchAnimationController>();
        private readonly List<LockedFsm> _fsms = new List<LockedFsm>();
        private readonly List<DoorFsm> _doorFsms = new List<DoorFsm>();
        private static readonly HashSet<string> Surveyed = new HashSet<string>();
        private readonly List<OffExit> _exits = new List<OffExit>();
        private readonly List<Switch> _switches = new List<Switch>();
        private readonly HashSet<Component> _used = new HashSet<Component>();
        private readonly HashSet<UnityEngine.Object> _logged = new HashSet<UnityEngine.Object>();

        private void Update()
        {
            if (!Enabled || !TeleportTabUnlock.InMemoryMode || !SingletonBehaviour<GameCore>.IsAvailable())
            {
                return;
            }
            var core = SingletonBehaviour<GameCore>.Instance;
            if (core.currentCoreState != GameCore.GameCoreState.Playing || core.gameLevel == null || Player.i == null)
            {
                return;
            }
            if (core.gameLevel != _level)
            {
                _level = core.gameLevel;
                _levelSince = Time.realtimeSinceStartup;
                _scanned = false;
                _doors.Clear();
                _seenOpen.Clear();
                _fsms.Clear();
                _doorFsms.Clear();
                _exits.Clear();
                _switches.Clear();
                _used.Clear();
                _logged.Clear();
                _skipLogged.Clear();
            }
            if (Time.realtimeSinceStartup < _nextCheck)
            {
                return;
            }
            _nextCheck = Time.realtimeSinceStartup + CheckInterval;
            try
            {
                if (!_scanned)
                {
                    // After the level's own start-up, which sets doors and FSM states from the flags
                    if (Time.realtimeSinceStartup - _levelSince < SettleSeconds)
                    {
                        return;
                    }
                    _scanned = true;
                    Scan(_level.gameObject.scene.name);
                }
                Check(Player.i.transform.position);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[AutoOpen] {e}");
                Enabled = false;
            }
        }

        private void Scan(string scene)
        {
            var all = Resources.FindObjectsOfTypeAll<MonoBehaviour>().Where(mb => mb != null && mb.gameObject.scene.name == scene).ToList();
            foreach (var sw in all.OfType<SwitchAnimationController>())
            {
                if (sw.defaultOpen || HasBossName(sw.transform))
                {
                    continue;
                }
                _doors.Add(sw);
            }
            foreach (var owner in all.OfType<StateMachineOwner>())
            {
                var states = owner.FsmContext != null ? owner.FsmContext.GetAllStates() : null;
                if (DoorProbe.Enabled && states != null)
                {
                    // Survey: every distinct state set once per session, to find other kinds of one-time locks
                    string sig = string.Join("|", states.Where(x => x != null).Select(x => x.name).OrderBy(n => n));
                    if (Surveyed.Add(sig))
                    {
                        Plugin.Log.LogInfo($"[FsmSurvey] {Path(owner.transform)}: "
                            + string.Join(" ; ", states.Where(x => x != null).Select(x => x.name + (x.IsCurrentPlaying ? " *" : "") + " -> "
                                + string.Join("/", (x.Transitions ?? new AbstractStateTransition[0]).Where(t => t != null && t.target != null)
                                    .Select(t => t.target.name + (t is RCGEventReceiveTransition ? "<event>" : ""))))));
                    }
                }
                var locked = states?.FirstOrDefault(s => s != null && s.name == LockedState);
                if (locked == null)
                {
                    continue;
                }
                // Unlocking also leads out of Locked in report machines and puzzle doors; only platforms and
                // elevators (which have an Activable state) are meant to be unlocked through it
                bool movable = states.Any(s => s != null && s.name == ActivableState);
                var unlock = UnlockStates.Where(n => n != UnlockingState || movable)
                    .Select(n => states.FirstOrDefault(s => s != null && s.name == n)).FirstOrDefault(s => s != null);
                if (unlock != null)
                {
                    _fsms.Add(new LockedFsm { Owner = owner, Locked = locked, Unlock = unlock });
                }
                else
                {
                    // Diagnosis: a lock with no known way out
                    Plugin.Log.LogInfo($"[AutoOpen] Locked FSM without unlock state {Path(owner.transform)}: "
                        + string.Join(" ; ", states.Where(x => x != null).Select(x => x.name + (x.IsCurrentPlaying ? " *" : "") + " -> "
                            + string.Join("/", (x.Transitions ?? new AbstractStateTransition[0]).Where(t => t != null && t.target != null)
                                .Select(t => t.target.name + (t is RCGEventReceiveTransition ? "<event>" : ""))))));
                }
            }
            foreach (var exit in all.OfType<SceneConnectionPoint>())
            {
                var owner = exit.GetComponentInParent<StateMachineOwner>(true);
                if (owner != null && !InCutscene(exit.transform, owner.transform))
                {
                    _exits.Add(new OffExit { Exit = exit, Owner = owner.transform });
                }
            }
            ScanSwitches(all);
            if (OpenAllScenePrefixes.Any(scene.StartsWith))
            {
                foreach (var owner in all.OfType<StateMachineOwner>())
                {
                    var states = owner.FsmContext?.GetAllStates();
                    GeneralState State(string n) => states?.FirstOrDefault(x => x != null && x.name == n);
                    var closed = State(ClosedState);
                    var opening = State(OpeningState);
                    var opened = State(OpenedState);
                    if (closed == null || opening == null || opened == null || HasBossName(owner.transform)
                        || !owner.GetComponentsInChildren<Collider2D>(true).Any(c => c.name == "DoorCollider"))
                    {
                        continue;
                    }
                    _doorFsms.Add(new DoorFsm { Owner = owner, Closed = closed, Opening = opening, Opened = opened });
                }
            }
            // The inventory below is for the auto test's visit (Debug.AutoOpenVisit); it is long
            if (AutoTester.AutoOpenVisit)
            {
                // Diagnosis: every other kind of hack point or switch, to find what a switch that is not handled is
                string At(Component c) => $"({c.transform.position.x:F0},{c.transform.position.y:F0}) {Path(c.transform)}";
                foreach (var sc in all.OfType<Scannable>())
                {
                    Plugin.Log.LogInfo($"[AutoOpen] Scan repeatable={sc.Repeatable} scanned={(sc._isScanned != null ? sc.isScanned.ToString() : "?")} handled={_switches.Any(w => w.Comp == sc)} at {At(sc)}");
                }
                foreach (var d in all.OfType<DroneHackSwitch>())
                {
                    Plugin.Log.LogInfo($"[AutoOpen] Drone toggle at {At(d)}");
                }
                foreach (var i in all.OfType<AbstractInteraction>().Where(i => !i.name.Contains("Absorb")))
                {
                    Plugin.Log.LogInfo($"[AutoOpen] Interaction {i.GetType().Name} at {At(i)}");
                }
                foreach (var o in all.OfType<StateMachineOwner>().Where(o => o.name.IndexOf("platform", StringComparison.OrdinalIgnoreCase) >= 0 || o.name.Contains("Hack")))
                {
                    var cur = o.FsmContext?.GetAllStates()?.FirstOrDefault(x => x != null && x.IsCurrentPlaying);
                    Plugin.Log.LogInfo($"[AutoOpen] FSM {(cur != null ? cur.name : "-")} at {At(o)}");
                }
                // Hack interactions are not handled (most are chests); listed to tell the ones of mechanisms apart
                foreach (var h in all.OfType<HackInteraction>())
                {
                    Plugin.Log.LogInfo($"[AutoOpen] Hack interaction red={h.isControlledable} active={h.gameObject.activeInHierarchy} "
                        + $"at ({h.transform.position.x:F0},{h.transform.position.y:F0}) {Path(h.transform)} :: "
                        + string.Join(",", h.OnInteractionEvent.GetPersistentEventCount() > 0
                            ? Enumerable.Range(0, h.OnInteractionEvent.GetPersistentEventCount()).Select(i => $"{h.OnInteractionEvent.GetPersistentTarget(i)?.GetType().Name}.{h.OnInteractionEvent.GetPersistentMethodName(i)}")
                            : new[] { "-" }));
                }
                foreach (var w in _switches)
                {
                    Plugin.Log.LogInfo($"[AutoOpen] Switch {w.Kind} red={w.IsRed()} active={w.Comp.gameObject.activeInHierarchy} at ({w.Comp.transform.position.x:F0},{w.Comp.transform.position.y:F0}) {Path(w.Comp.transform)}");
                }
            }
            Plugin.Log.LogInfo($"[AutoOpen] {scene}: watching {_doors.Count} doors, {_doorFsms.Count} door FSMs, {_fsms.Count} locked FSMs, {_exits.Count} FSM exits, {_switches.Count} switches");
        }

        private void ScanSwitches(List<MonoBehaviour> all)
        {
            foreach (var b in all.OfType<FooButton>())
            {
                if (b.activeInteraction == null || SkipSwitch(b.transform))
                {
                    continue;
                }
                // Unlock (by hack) and TurnOn would otherwise put the player in cutscene input until the
                // panel's animation ends, also when used from afar
                b.lockControlAfterInteract = false;
                var button = b;
                _switches.Add(new Switch
                {
                    Comp = b,
                    Kind = "panel",
                    IsRed = () => FooState(button) == FooButton.ButtonState.Off && button._isControlable && button.activeInteraction.isControlledable,
                    Use = () => button.activeInteraction.OnInteractionEvent.Invoke(),
                });
            }
            // Interact panels (HoloPanel_FSM_Interact) of doors, ropes and the like: red while in an Interactable_
            // state; their success state sets the flag the door or rope follows. Hack panels (Hackable_ states) are
            // left to the player: what they drive waits for the hack mini game's own completion, which skipping the
            // game never sends (A4_S2's RightFrogPuzzle crates stayed Idle after an auto hack, 2026-12-19)
            foreach (var owner in all.OfType<StateMachineOwner>().Where(o => o.name.StartsWith("HoloPanel")))
            {
                var states = owner.FsmContext != null ? owner.FsmContext.GetAllStates() : null;
                if (states == null || SkipSwitch(owner.transform))
                {
                    continue;
                }
                if (states.Any(x => x != null && x.name.StartsWith(HackableStates)))
                {
                    continue;
                }
                var red = states.Where(x => x != null && x.name.StartsWith(InteractableStates)).ToList();
                var interacted = states.FirstOrDefault(x => x != null && x.name == InteractedState);
                if (red.Count == 0)
                {
                    continue;
                }
                var panel = owner;
                _switches.Add(new Switch
                {
                    Comp = owner,
                    Kind = "panel fsm",
                    IsRed = () => red.Any(x => x.IsCurrentPlaying),
                    Use = () =>
                    {
                        var current = red.First(x => x.IsCurrentPlaying);
                        var success = interacted;
                        if (success == null)
                        {
                            Plugin.Log.LogWarning($"[AutoOpen] No success state for {current.name} in {Path(panel.transform)}");
                            return;
                        }
                        // The success state may hand input to a cutscene state; used from afar it must not take
                        // input away
                        foreach (var act in (success.Actions ?? new AbstractStateAction[0]).OfType<RCGFSM.Input.ChangeInputStateAction>())
                        {
                            if (act.stateType != PlayerInputStateType.Action)
                            {
                                Plugin.Log.LogInfo($"[AutoOpen] {act.name}: input {act.stateType} -> Action");
                                act.stateType = PlayerInputStateType.Action;
                            }
                        }
                        // Send the event the success transition waits for, so whatever else listens to it (the door, the
                        // rope) gets it too; without a sender, enter the success state directly
                        var senders = (current.Transitions ?? new AbstractStateTransition[0]).OfType<RCGEventReceiveTransition>()
                            .Where(t => t.target == success).Select(t => t.GetComponent<RCGEventReceiver>()).Where(r => r != null)
                            .SelectMany(r => r.SenderCandidates).Where(x => x != null).Distinct().ToList();
                        if (senders.Count > 0)
                        {
                            foreach (var sender in senders)
                            {
                                sender.Send();
                            }
                            Plugin.Log.LogInfo($"[AutoOpen] Sent {string.Join(", ", senders.Select(x => Path(x.transform)))}");
                        }
                        if (!success.IsCurrentPlaying)
                        {
                            panel.FsmContext.ChangeState(success);
                        }
                    },
                });
            }
            // Breakable walls (A1_BreakableWall_FSM, BreakableWall_Stone_FSM): many can only be broken from one
            // side, which makes routes one-way. Broken through their own Breaking state, which plays the break and
            // sets their Broken flag. Walls inside another FSM (A5_S2's warden intro barricade) belong to a story
            // sequence and are left alone.
            foreach (var owner in all.OfType<StateMachineOwner>().Where(o => o.name.Contains("BreakableWall")))
            {
                var states = owner.FsmContext != null ? owner.FsmContext.GetAllStates() : null;
                var idle = states?.FirstOrDefault(x => x != null && x.name == "[State] Idle");
                var breaking = states?.FirstOrDefault(x => x != null && x.name == "[State] Breaking");
                if (SkipSwitch(owner.transform) || (owner.transform.parent != null
                    && owner.transform.parent.GetComponentInParent<StateMachineOwner>(true) != null))
                {
                    continue;
                }
                if (idle == null || breaking == null)
                {
                    Plugin.Log.LogInfo($"[AutoOpen] Breakable wall without Idle/Breaking {Path(owner.transform)}");
                    continue;
                }
                var wall = owner;
                _switches.Add(new Switch
                {
                    Comp = owner,
                    Kind = "wall",
                    IsRed = () => idle.IsCurrentPlaying,
                    Use = () => wall.FsmContext.ChangeState(breaking),
                });
            }
            // Drone (Nymph) hack points of mechanisms: the drone buttons' and drone ropes' scans, and any other
            // one-time scan below a "[Mech]" object (e.g. A5_S2's DroneButton_Hack_BlastDoor doors) or a
            // "Climbable_" rope (A5_S2's Climbable_RopeExtend_FSM). Monsters have scans too, hence no wider rule;
            // that applies to drone buttons as well, as air turrets carry deprecated ones.
            var toggles = new HashSet<Scannable>(all.OfType<DroneHackSwitch>().Select(t => t.droneScan).Where(sc => sc != null));
            // Ropes let down by a switch (a hack flag, or a hack / drone rope component): let down directly with the
            // owner's own call, which also rolls the platform. Every rope rolled up in the auto test (40 in 42
            // scenes, 2026-12-19) has both; ropes with neither were all down already.
            var owners = new Dictionary<ClimbableLineController, Action>();
            foreach (var r in all.OfType<RopeDroneHack>().Where(r => r.ropeControl != null))
            {
                owners[r.ropeControl] = r.RopeExtend;
            }
            foreach (var r in all.OfType<RopeExtend>().Where(r => r.ropeControl != null))
            {
                owners[r.ropeControl] = r.Extend;
            }
            foreach (var rope in all.OfType<ClimbableLineController>())
            {
                if ((rope.hackFlagBool == null && !owners.ContainsKey(rope)) || SkipSwitch(rope.transform))
                {
                    continue;
                }
                var line = rope;
                var own = owners.TryGetValue(rope, out var e) ? e : rope.AnimateShow;
                // The flag keeps the rope down when culling resets it (RopeExtend also lets it down on the change)
                Action direct = () =>
                {
                    if (line == null)
                    {
                        return;
                    }
                    if (line.hackFlagBool != null)
                    {
                        line.hackFlagBool.FlagValue = true;
                    }
                    if (RopeState(line) == ClimbableLineController.ClimbableLineState.Hide && !RopeAnimating(line))
                    {
                        own();
                    }
                };
                // Its own switch first, so the game also turns the switch's red mark off; directly if that does not
                // let the rope down
                Action extend = () =>
                {
                    var root = MechRoot(line.transform);
                    var ownSwitches = _switches.Where(o => root != null && o.Kind != "rope" && o.Comp != null && o.Comp.gameObject.activeInHierarchy
                        && MechRoot(o.Comp.transform) == root && o.IsRed()).ToList();
                    if (ownSwitches.Count == 0)
                    {
                        direct();
                        return;
                    }
                    foreach (var o in ownSwitches)
                    {
                        _used.Add(o.Comp);
                        o.Use();
                        LogOnce(o.Comp, $"[AutoOpen] Used {o.Kind} {Path(o.Comp.transform)} for its rope");
                    }
                    StartCoroutine(AfterDelay(1.5f, direct));
                };
                _switches.Add(new Switch
                {
                    Comp = rope,
                    Kind = "rope",
                    IsRed = () => RopeState(line) == ClimbableLineController.ClimbableLineState.Hide && !RopeAnimating(line),
                    Use = extend,
                });
            }
            var scans = all.OfType<DroneHackButton>().Where(b => !b.repeatable).Select(b => b.droneScan)
                .Concat(all.OfType<RopeDroneHack>().Select(r => r.ropeScan))
                .Concat(all.OfType<Scannable>().Where(sc => UnderMech(sc.transform)))
                .Where(sc => sc != null && !sc.Repeatable && !toggles.Contains(sc) && UnderMech(sc.transform) && !SkipSwitch(sc.transform)).Distinct();
            foreach (var sc in scans)
            {
                var scan = sc;
                _switches.Add(new Switch
                {
                    Comp = sc,
                    Kind = "drone scan",
                    IsRed = () => scan._isScanned != null && !scan.isScanned,
                    Use = scan.Scanned,
                });
            }
        }

        /// <summary>
        /// Below a mechanism: a "[Mech]" object or a "Climbable_" rope.
        /// </summary>
        private static bool UnderMech(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                if (p.name.StartsWith("[Mech]") || p.name.StartsWith("Climbable_"))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool SkipSwitch(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                string name = p.name.Replace(" ", "");
                if (SwitchSkipNames.Any(n => name.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return true;
                }
            }
            return false;
        }

        private void Check(Vector3 player)
        {
            bool Near(Transform t) => ((Vector2)(t.position - player)).sqrMagnitude <= Radius * Radius;

            foreach (var sw in _doors)
            {
                if (sw == null)
                {
                    continue;
                }
                if (!sw.gameObject.activeInHierarchy)
                {
                    Skip(sw, Near(sw.transform), "inactive at " + FirstOff(sw.transform)?.name);
                    continue;
                }
                if (sw.IsOn)
                {
                    // Opened by the game: from now on it is the game's (a fight may close it again)
                    _seenOpen.Add(sw);
                    continue;
                }
                if (_seenOpen.Contains(sw) || !Near(sw.transform))
                {
                    Skip(sw, Near(sw.transform), "seen open");
                    continue;
                }
                sw.ForceOn();
                _seenOpen.Add(sw);
                Plugin.Log.LogInfo($"[AutoOpen] Opened door {Path(sw.transform)}");
            }

            foreach (var d in _doorFsms)
            {
                if (d.Owner == null || !d.Owner.gameObject.activeInHierarchy || d.GameOwned)
                {
                    continue;
                }
                if (d.Opened.IsCurrentPlaying || d.Opening.IsCurrentPlaying)
                {
                    // Opened by the game before it was ever forced: from now on it is the game's
                    d.GameOwned = !d.Forced;
                    continue;
                }
                // Forced doors are opened again after culling put them back to Closed
                if (!d.Closed.IsCurrentPlaying || !Near(d.Owner.transform))
                {
                    continue;
                }
                d.Owner.FsmContext.ChangeState(d.Opening);
                d.Forced = true;
                LogOnce(d.Owner, $"[AutoOpen] Opened door FSM {Path(d.Owner.transform)}");
            }

            foreach (var fsm in _fsms)
            {
                if (fsm.Owner == null || !fsm.Owner.gameObject.activeInHierarchy || !fsm.Locked.IsCurrentPlaying || !Near(fsm.Owner.transform))
                {
                    continue;
                }
                fsm.Owner.FsmContext.ChangeState(fsm.Unlock);
                LogOnce(fsm.Owner, $"[AutoOpen] Unlocked {Path(fsm.Owner.transform)} -> {fsm.Unlock.name}");
            }

            foreach (var w in _switches)
            {
                if (w.Comp == null)
                {
                    continue;
                }
                if (w.Comp.gameObject.activeInHierarchy && !w.IsRed() && Near(w.Comp.transform) && !_logged.Contains(w.Comp))
                {
                    Skip(w.Comp, true, "not red");
                }
                if (!w.Comp.gameObject.activeInHierarchy && Near(w.Comp.transform))
                {
                    Skip(w.Comp, true, "inactive at " + FirstOff(w.Comp.transform)?.name);
                }
                if (!w.Comp.gameObject.activeInHierarchy || !w.IsRed())
                {
                    // Used, or culled: it may be red again once a reset brings it back
                    _used.Remove(w.Comp);
                    continue;
                }
                if (_used.Contains(w.Comp) || !Near(w.Comp.transform))
                {
                    continue;
                }
                _used.Add(w.Comp);
                w.Use();
                LogOnce(w.Comp, $"[AutoOpen] Used {w.Kind} {Path(w.Comp.transform)}");
                if (AutoTester.AutoOpenVisit)
                {
                    StartCoroutine(LogAfterUse(w.Comp));
                }
            }

            foreach (var e in _exits)
            {
                if (e.Exit == null || e.Owner == null || e.Exit.gameObject.activeInHierarchy || !Near(e.Exit.transform))
                {
                    continue;
                }
                if (!e.Owner.gameObject.activeInHierarchy)
                {
                    Skip(e.Exit, true, "FSM inactive at " + FirstOff(e.Owner)?.name);
                    continue;
                }
                var off = new List<Transform>();
                for (var p = e.Exit.transform; p != null && p != e.Owner; p = p.parent)
                {
                    if (!p.gameObject.activeSelf)
                    {
                        off.Add(p);
                    }
                }
                if (off.Count == 0 || !off.All(t => HoldsOnlyExit(t)) || OtherExitOpenHere(e.Exit))
                {
                    Skip(e.Exit, true, off.Count == 0 ? "nothing off below the FSM"
                        : !off.All(t => HoldsOnlyExit(t)) ? "off object holds more: " + off.First(t => !HoldsOnlyExit(t)).name
                        : "another exit open here");
                    continue;
                }
                foreach (var t in off)
                {
                    t.gameObject.SetActive(true);
                }
                LogOnce(e.Exit, $"[AutoOpen] Opened exit {Path(e.Exit.transform)} -> {TargetOf(e.Exit)}");
            }
        }

        /// <summary>
        /// A switched-off object may be turned on only if it is just the exit's own wrapper: one exit and no
        /// monsters below it.
        /// </summary>
        private static bool HoldsOnlyExit(Transform t) =>
            t.GetComponentsInChildren<SceneConnectionPoint>(true).Length == 1
            && t.GetComponentsInChildren<MonsterBase>(true).Length == 0;

        private bool OtherExitOpenHere(SceneConnectionPoint exit)
        {
            foreach (var e in _exits)
            {
                if (e.Exit != null && e.Exit != exit && e.Exit.gameObject.activeInHierarchy
                    && ((Vector2)(e.Exit.transform.position - exit.transform.position)).sqrMagnitude <= SameSpotDistance * SameSpotDistance)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Exits that end a cutscene ("[CutScene]..." objects, "演出結束換景" placeholders), between the exit
        /// and its FSM.
        /// </summary>
        private static bool InCutscene(Transform exit, Transform owner)
        {
            for (var p = exit; p != null && p != owner; p = p.parent)
            {
                if (p.name.IndexOf("cutscene", StringComparison.OrdinalIgnoreCase) >= 0 || p.name.Contains("演出"))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasBossName(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                if (p.name.IndexOf("boss", StringComparison.OrdinalIgnoreCase) >= 0 || p.name.Contains("Door6x"))
                {
                    return true;
                }
            }
            return false;
        }

        private static string TargetOf(SceneConnectionPoint exit)
        {
            try
            {
                return exit.scene.SceneName;
            }
            catch (Exception)
            {
                return "?";
            }
        }

        /// <summary>
        /// Why something near was not opened; logged once per object and reason in each visit.
        /// </summary>
        private readonly HashSet<string> _skipLogged = new HashSet<string>();

        private void Skip(Component c, bool near, string reason)
        {
            if (near && _skipLogged.Add(c.GetInstanceID() + reason))
            {
                Plugin.Log.LogInfo($"[AutoOpen] Skipped {Path(c.transform)}: {reason}");
            }
        }

        private static Transform FirstOff(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                if (!p.gameObject.activeSelf)
                {
                    return p;
                }
            }
            return null;
        }

        private void LogOnce(UnityEngine.Object key, string line)
        {
            if (_logged.Add(key))
            {
                Plugin.Log.LogInfo(line);
            }
        }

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
