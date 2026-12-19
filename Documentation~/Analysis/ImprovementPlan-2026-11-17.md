# Interaction System — Improvement Plan (2026-11-17)

A quick review pass over `InteractionSystem/` (about 37.5k lines of C# excluding UniRx: runtime, editor, sequencing actions) with one question in mind: **what would make this a better system**, for the people who use it and for the people who maintain it.

This is a reading review. Nothing here was compiled or run in Unity, and git history was not available in the review environment. Paths are relative to `Scripts/InteractionSystem/Runtime/` unless they start with `Editor/` or another top-level folder. Line numbers are as of this pass.

> **Update, 2026-11-18:** items 2.3 and 2.4 and September's M-int7 (`Constrainter`) are fixed, and the interaction zone visualizer was rebuilt. See the [pass of 2026-11-18](Pass-2026-11-18.md) for details, new findings and tests.

It builds on the two earlier reviews and does not repeat their detail:

- [Code review, 2026-06-11](CodeReview-2026-06-11.md)
- [Pre-publish code review, 2026-09-06](CodeReview-2026-09-06.md)

ReactiveVars was not re-reviewed. Its September items (B2, B3, H2 to H5 and the ReactiveVars mediums) should be treated as unchanged until checked, with one exception noted below.

---

## Summary

The feature set has grown faster than the foundations under it. Since June the system gained two-handed grabbing, distance grab, haptic patterns, interaction recording, procedural finger fitting, doors, elastic tethers, weapons, grid inventories and fasteners. The core state machine, the public API surface and the documentation did not grow with them. The five changes that would pay back most:

1. **Close the September backlog before adding features.** At review time three of the re-checked September findings were fixed and about thirty were open. A first batch was fixed the same day (see section 1).
2. **Harden the interactable lifecycle** (section 2). The layer save/restore, the aborted-select path and the deselect ordering each have an edge case that newer features (hand-to-hand passing, distance grab hand-off, two-handed promotion) now reach routinely.
3. **Collapse the duplicated subsystems** (section 3): two input stacks, three haptic paths, four highlight components, two gun implementations.
4. **Freeze and clean the public API once** (section 4): misspelled public names, missing `AddComponentMenu` entries, and hierarchy menus that only cover the 2025 interactables.
5. **Turn the interaction recorder into a regression harness** (section 6). The riskiest code (interactors, hand-off, promotion) has no tests, and the recorder already produces deterministic input.

---

## 1. Where the September review stands

Re-checked against current source. "Open" means the cited code is unchanged in substance.

### Fixed since September

| Sept ID | Item | Evidence |
|---|---|---|
| B1 | `GetEntityId()` vs declared Unity version | `package.json` now declares `"unity": "6000.3"`. The Readme badge and Quick Start prerequisites were still advertising older versions; corrected in this pass. |
| B4 | `Outline` in the global namespace, QuickOutline not credited | Renamed to `InteractionOutline` in `Shababeek.Interactions.Highlight`; QuickOutline is listed in `ThirdPartyNotices.md`. |
| B5 | ReactiveVars `package.json` dependencies | Now depends on `com.unity.ugui` 2.0.0 only. |
| H7 (partial) | `Socketable` debug key | The key read is now compiled out of release builds and is Input System aware (`Socketable.cs:262-275`). The handler itself still bypasses the normal insert path, so it remains a debug-only shortcut that can leave state inconsistent. |

### Fixed on 2026-11-17 (after this review)

Compiled in the Unity editor with no errors; EditMode 205 of 205 pass; PlayMode 289 of 289 pass (re-run after the last change). `DialInteractableTests` was updated to the Dial reworked on 2026-11-09 (a clamped dial spans steps minus one gaps, a wrapping dial divides the sweep evenly, and `SetStep` before `Start` defers the pose); seven tests were added for those cases. None of the fixes below has been tried in a headset.

| ID | Fix |
|---|---|
| H1 | `Fastener` and `FastenerTool` `verboseLogs` default to off. `ShiftingRackSocket` and `BackpackItemGrabber` gained a `verboseLogs` toggle (off) that gates their logs. `Bullet` only draws its debug trail when `debugLogs` is on. Scenes and prefabs saved with `verboseLogs` ticked keep that value until unticked. |
| H6 | `FastenerTool` stops operating in its deselect handler and in `OnDisable`, and restores the hand it hid (cached at spawn) rather than asking the interactable for its current interactor. |
| H8 | Sockets can now supply the local scale of a socketed item (`AbstractSocket.TryGetSocketedScale`). `InventoryGridSocket` returns its fit scale, so `Socketable` no longer resets it. Destroyed items are pruned from the grid and their cells released. |
| H9 | `GunFiring` passes the gun's and the holding hand's colliders to `Bullet.Launch`, which ignores them before the first physics step. Impact direction now uses the velocity from before the collision. Bullets still in flight when the gun is destroyed destroy themselves instead of returning to an orphaned pool. |
| H10 | `ReturnToOrigin` does not return an object that is socketed or returning to its socket. |
| 2.1, 2.2 | `InteractableBase` captures original layers only while the object is on its own layers, a new selection cancels a pending restore, and the restore is cancelled on destroy. |
| B6 | `HandPivotUpdater` is removed entirely (see below). |
| June H1 | Joystick Y is normalised by the Z range. |
| June H8 | `MultiSocket` tracks the pivot it gave each socketable instead of pooling the socketable's current parent. |
| June H9 | `HandTrackingInputProvider` no longer stops the shared `XRHandSubsystem` when disabled. |
| June H11 | `MaterialHighlighter` keeps the colours it cached. |
| M-ed1 | Removed the `_snapDistance` lookup from `ConstrainedInteractableEditor`. |
| Sept mediums | `BackpackItemGrabber` uses `FindObjectsByType`; `CameraRigLocomotion` only disables actions it owns; `BladeHit` clears its hit table on release; `Target` handles cancellation; `InteractionRecorder` disposes its subscriptions on destroy. |
| 4.1 | `AddComponentMenu` added to Socket, Multi Socket, Grid Multi Socket, Transform Array Multi Socket, Shifting Rack Socket, Socketable, Fastener, Fastener Tool, Inventory Backpack Grabable, Spawning Interactable, Eyelid Effect, SFX Feedback, Interaction Outline, Debug Interactable and Rig Visualizer. The deprecated Animinteractable, Haptic Driver, Material Highlighter and Finger Visualizer are hidden from the menu. |
| Packaging | `package.json` now depends on `com.shababeek.reactivevars` 1.0.0, has a description and a valid author URL, is at version 1.1.0 and requires Input System 1.11.2. A `CHANGELOG.md` was added. |
| M-fb2 | `MaterialFeedback` tints through a `MaterialPropertyBlock` on the first material slot; it no longer creates material instances. |
| M-ed7 | The setup wizard polls the OpenXR install from the editor loop instead of blocking with `Thread.Sleep`, and looks the package up by its real id (`com.unity.xr.openxr`). |
| M-ed9 | The wizard detects the package by its runtime assembly definition instead of an `Assets/Shababeek/` prefix, and the feedback style sheet is found by name. Generated assets still go to `Assets/Shababeek/Interactions/Data` (now one constant). |
| June H10, June H7 | `Socketable` raises `OnUnsocketedAsObservable` and `OnReturnedAsObservable`; `SocketableAction` uses them instead of polling. The return tween no longer stacks completion handlers or leaks `_ReturnTarget` objects. **Behaviour change:** a Returned step now completes when a return finishes, not two frames after the step starts. |
| 3.3 | `PromoteNextFrame` and `OnTrackingOriginUpdated` now pass the destroy token and handle cancellation; all seven `async void` methods do. |
| Dead code | `Position`, `Rotation` and `TrackingState` removed from `IHandInputProvider` and the three providers. Deleted the empty `PhysicsHandManagerMenu.cs`, the stray `New Variable Container.asset` and the unreferenced `HandTrackingInputActions_Fixed.inputactions` (the Config asset uses `HandTrackingInputActions.inputactions`). |

**Reclassified:** June H12 (`MuscleBasedDynamicPose` lerp direction) is not a bug. The source comment explains that the sampled muscle signs are inverted on this rig and the blend direction is deliberate.

**Deliberately not changed:** M-core1 (`TriggerInteractor` interval timer). Resetting the timer would change hover detection from every frame to every 50 ms, which alters feel and should be tried in a headset first.

**`HandPivotUpdater` removed.** It was the only code that applied a provider's pose (the XR Hands wrist pose from `HandTrackingInputProvider`) to the hand pivots, but no prefab or scene carried it and `CameraRig` had stopped adding it. Hand tracking works without it in practice: the pivots' Tracked Pose Drivers bind to `<XRController>{LeftHand|RightHand}/devicePosition` and `deviceRotation`, which resolve for tracked hands when an OpenXR hand interaction profile is enabled. The class, the call in `CameraRig` and the reference in `InteractionRecordingPlayer` are deleted. Consequence: hand tracking requires a hand interaction profile (now stated in the input providers manual; the project's OpenXR settings were not inspected). The provider pose members that only it read were removed as well.

### Hand tracking in builds (2026-11-18)

A device build showed tracked hands with only some fingers moving and no hand position or rotation.

- **Fingers, fixed:** Input Type Both fell through to the controller provider, so joint-based curls were never read. `AutoSwitchHandInputProvider` now forwards to `HandTrackingInputProvider` while the hand is tracked. Compiles; EditMode and PlayMode suites pass; not yet confirmed on a device.
- **Pose, addressed:** `HandTrackingPivotDriver` moves the transform that carries each pivot's Tracked Pose Driver from the tracked hand's grip pose (palm joint as fallback) while hand tracking is the source, and disables that Tracked Pose Driver for the duration. Compiles and the suites pass; not yet confirmed on a device. The palm fallback rotation was worked out on paper and may need the offset fields. Known gap: starting an interaction recording playback while hand tracking is driving re-enables the Tracked Pose Driver.
- The `<XRHand>{…}/…Proximal/flexPosition` bindings in `HandTrackingInputActions` do not appear to match any real control and are probably dead.

### Not a bug

| Sept ID | Item | Note |
|---|---|---|
| B6 | `return;` before `AddComponent<HandPivotUpdater>()` in `Core/CameraRig.cs` | Intentional: the auto-add path was deliberately disabled. The component has since been removed altogether (see above). |

### Still open

| Sept ID | Item | Location |
|---|---|---|
| M-int7 | Public `Constrainter` typo (renamed `Constrainer` on 2026-11-18, old name obsolete); the indexer still ignores its argument | `Interactables/InteractableBase.cs` |
| M-core6 | Unbound finger actions read as 0.5 | `Core/Input/ControllerInputProvider.cs:116-120` |
| Sept medium | Distance grab hand-off overwrites the current interactable | `DistanceGrab/DistanceGrabber.cs:314` |

---

## 2. Correctness: the interactable lifecycle

These are new observations from reading `InteractableBase` and `InteractorBase` end to end. Each is described with the sequence that triggers it so it can be confirmed in a headset or a PlayMode test before changing code.

### 2.1 Original layers are lost on a quick re-grab (fixed 2026-11-17)

`InteractableBase.HandleSelectionState` (lines ~290-310) captures the "original" layers at grab time, and `RestoreLayers` (line 317) writes them back after `delayBeforeChangingLayers` (0.1 s).

Sequence: release with the left hand, grab with the right hand within 0.1 s (a normal hand-to-hand pass).

1. Release: `RestoreLayers` starts waiting.
2. Re-grab: the capture reads the current layer, which is still the left-hand layer, and stores it as the original.
3. The first `RestoreLayers` completes and writes the left-hand layer onto an object the right hand is holding.
4. Final release restores to the left-hand layer. The object now lives on a hand layer permanently.

**Improvement:** capture original layers once in `InitializeInteractable`, never at grab time, and cancel any pending restore when a new selection starts (a version counter is enough).

### 2.2 `RestoreLayers` has no cancellation (fixed 2026-11-17)

It is `async void` and awaits without `destroyCancellationToken`. An object destroyed within the delay after release (a consumed item, a grenade) touches destroyed colliders and logs an unhandled exception. Same fix as 2.1, plus the token.

### 2.3 Aborted selection leaves the object hovering with the hover already ended (fixed 2026-11-18)

In `HandleSelectionState`, `onHoverEnd` and `EndHover()` run before `Select()`. If `Select()` returns `true` (abort), the method returns with `currentState` still `Hovering`, although hover-end has fired. Feedback components see an unmatched hover-end, and the next hover-start is skipped because the state never left `Hovering`. This is June's M-int1; it now matters more because `SpawningInteractable`, `InventoryBackpackGrabable` and distance grab all use the abort path on purpose.

**Improvement:** on abort, either re-raise hover-start or set the state to `None` and let the interactor re-hover.

### 2.4 Deselect ordering differs by path (fixed 2026-11-18)

`HandleNoneState` calls `DeSelected()` and then raises `onDeselected`. `HandleHoverState` raises `onDeselected` and then calls `DeSelected()`. Listeners that read the object's state inside the event (for example a socket reading `IsSelected`, or a writer reading the final value) see different things depending on which path ran. Pick one order and use it in both.

### 2.5 "Any" selection button bypasses the input provider

`InteractorBase.DetectSelectionButton` reads `InputDevices.GetDeviceAtXRNode` directly. With hand tracking, the playback provider or keyboard input there is no valid device, so `_actualSelectionButton` keeps its default and the activation button mapping for `XRButton.Any` is wrong. Ask the `Hand` (which already exposes both button observables) which button fired instead.

### 2.6 Grabable release versus the kinematic contract

`Grabable.DeSelected` sets `isKinematic = !canBeThrown && _wasKinematic` (line ~130). With **Can Be Thrown** on, the body becomes dynamic on release, which matches the agreed contract (released objects are always dynamic; kinematic-at-rest is a level-design tool). With it off, the pre-grab kinematic state is restored. If the contract is meant to be unconditional this is a remaining hole; if the exception is deliberate it should be stated in the tooltip. The Grabable manual described the old "always restore" behaviour and has been corrected to describe what the code does today.

### 2.7 Hierarchy helpers created in `OnValidate`, destroyed in `OnDestroy`

`ValidateAndCreateHierarchy` runs from `OnValidate` and can create GameObjects and re-parent children. `OnValidate` also runs on prefab assets and during import, where creating or re-parenting objects is unreliable. `OnDestroy` then calls `DestroyImmediate` on the scale compensator, so removing the component at runtime deletes everything parented under it, including the visuals of a constrained interactable.

Edit-time creation of the compensator is the right design; the mechanism is the risk. **Improvement:** create from `Reset` and from an editor-side validator (`EditorApplication.delayCall` or the custom editor), and leave the hierarchy alone in `OnDestroy`.

### 2.8 Runtime procedural fit is half present

`HandPoseController.SetProceduralClamps` exists (line 362) and the design doc describes a `ProceduralGrabPose` component that calls it, but no such component exists in this checkout and nothing calls the method. Either the component was lost or it lives on another branch. Restore it or mark Phase 2 as not shipped. The design doc now carries a note to that effect.

---

## 3. Architecture: fewer parallel systems

Each pair below does the same job two ways. Every duplicate doubles the documentation, the editor tooling and the bug surface.

| Area | What exists today | Suggested direction |
|---|---|---|
| **Input** | `InputManagerBase` family (`KeyboardBasedInput`, `NewInputSystemBasedInputManager`) and the newer `IHandInputProvider` family (controller, hand tracking, playback) | Make `IHandInputProvider` the only path. Re-implement keyboard simulation as a provider, then delete `InputManagerBase`. This also removes the legacy `Input.GetKey` calls (`Core/Input/KeyboardbasedInput.cs:43-46`) that throw when only the Input System is enabled. |
| **Haptics** | `HapticPattern` assets; legacy amplitude/duration pairs still serialized on `ShiftingRackSocket`, `VRButton`, `VRToggleButton`, Dial/Slider/ToggleSwitch; the deprecated `HapticDriver` component; direct XR node sends in `VRButton.TrySendHaptic` | Patterns only, everywhere, the way `HapticFeedback` already works: hide the legacy fields, convert them to a runtime pattern when the slot is empty, and send through `InteractorBase.PlayHapticPattern`. Mark `HapticDriver` `[Obsolete]`. |
| **Highlight** | `MaterialFeedback` inside FeedbackSystem, standalone `MaterialHighlighter`, `InteractableOutlineFeedback` (config driven), `DemoOutlineFeedback` (config free, same code with local fields) | One outline component with an optional local override block instead of two classes; fold `MaterialHighlighter` into FeedbackSystem or obsolete it. |
| **Guns** | `PistolInteractable : Grabable` and `GunFiring` (a behaviour beside any interactable) share nearly all of their firing code | Keep `GunFiring` (composition works with two-handed weapons too) and reduce `PistolInteractable` to a thin obsolete wrapper or remove it. |
| **Stepped controls** | Dial, Slider and Toggle Switch each implement step snapping, step haptics and step events; `IStepInteractable` unifies only the read side | Extract a small `StepSnapper` helper (step count, nearest step, confirm events, haptic) that all three own. |
| **Variable writers** | Eight `*VariableWriter` classes with the same subscribe/write/raise shape | A generic base (`InteractableVariableWriter<TInteractable, TValue>`) would reduce each to a few lines. This is the "extract common driver base class" roadmap item. |

### 3.1 Interactor button plumbing

`InteractorBase` holds five `Subject`s, five subscriptions and five dispose methods (selection, activation, thumb, A, B), and `InteractableBase` exposes eight public `XPress`/`XRelease` methods that each take an unused `interactorBase` parameter. Adding a sixth button means touching about ten places. A single table keyed by a button enum, with one `OnButton(button, state)` entry point on the interactable, removes most of that code and makes secondary-hand routing easier to reason about.

### 3.2 One interactor per interactable is an assumption, not a rule

`InteractableBase` stores a single `currentInteractor` for both hover and selection. Two-handed support was added as a separate "secondary channel" in `InteractorBase` and `ConstrainedInteractableBase`, with comments explaining what must never be called to avoid tearing down the primary. That works, but every new feature has to know those rules. Longer term, an explicit list of interactors with roles (hovering, primary, secondary) on the interactable would let hover highlights, two hands and hand-off share one model. Not urgent; worth deciding before networking.

### 3.3 `async void`

Seven methods (`InteractableBase.RestoreLayers`, `ConstrainedInteractableBase.PromoteNextFrame` and `ReturnWhenDisabled`, `VRButton`/`VRToggleButton.TrySendHaptic`, `InteractorBase.PlayHapticPattern`, `CameraRig.OnTrackingOriginUpdated`). Not all pass a cancellation token or catch `OperationCanceledException`. One small helper (`FireAndForget(Awaitable, Object context)`) that swallows cancellation and logs everything else would make them uniform.

### 3.4 UniRx

UniRx is bundled under `Plugins/`. A customer who already has UniRx gets duplicate types. Until the R3 migration lands, ship it behind an assembly definition with a version define, or document the conflict and the fix in the Quick Start.

---

## 4. Designer and developer experience

### 4.1 Discoverability

- **19 runtime components had no `AddComponentMenu`**, so they appeared under *Scripts* instead of *Shababeek/Interactions*. All now have one; the four deprecated components are deliberately hidden from the menu (done 2026-11-17).
- **Hierarchy menus stop at the 2025 set.** *Create* offers Button, Drawer, Joystick, Lever, Switch, Wheel; *Make Into* offers Drawer, Grabbable, Joystick, Lever, Wheel. Dial, Slider, Toggle Switch, Door, Two Handed Grabable, Socket and Socketable have no entry. For a toolkit whose pitch is no-code setup, these menus are the front door.
- Menu paths are inconsistent: outline and recorder components sit directly under `Shababeek/Interactions/`, while most others use a category folder.

### 4.2 Public API clean-up (do it once, before the next store version)

Misspelled or misleading public names: `InteractableBase.Constrainter`, `Hand.OnTriggerTriggerButtonStateChange`, `IPosabale`, `ITransfrormConstrainer`, `PoseConstrains.cs`, `Animinteractable`, `KeyboardbasedInput.cs`, `InteractionRecordingPlayer.Time` (shadows `UnityEngine.Time`). Rename with `[Obsolete]` forwarding members, plus `[MovedFrom]` for renamed types, so customer scenes and scripts keep working for one version.

Namespaces: one file is still in `Kinteractions_VR.Runtime.Animations.Constraints`, one in bare `Shababeek`, and `OutlineFeedbackConfig` is in `Shababeek.Interactions` while its siblings are in `.Highlight`.

Stray files (the empty `PhysicsHandManagerMenu.cs`, `New Variable Container.asset`, `HandTrackingInputActions_Fixed.inputactions`) were deleted on 2026-11-17.

### 4.3 One logging switch

Diagnostics are per-class booleans with different names (`verboseLogs`, `debugLogs`, `debugLog`) and different defaults. `ElasticTetherInteractable` has the best model in the package: a `TetherLogLevel` enum (Problems / Events / Verbose) defaulting to Problems, with problems reported once. Promote that to a shared `InteractionLog` with a per-component level and a global override on `Config`. It resolves September's H1 for good and gives support a single instruction to hand a customer.

### 4.4 Inspector coverage

By a text scan of the runtime folder: about 31 serialized fields without a tooltip (worst: `StepLabelHighlighter` 6, `InteractionZoneVisualizer` 4, `HandTrackingInputProvider` 3) and about 126 public members without an XML summary (worst: `InteractionZoneVisualizer` 24, `OutlineFeedbackConfig` 13, `PoseConstrainer` 10, `InventoryGridSocket` 8, `InteractionRecording` 8). The scan is approximate but the ranking is reliable. This is much better than September; one focused pass would finish it.

---

## 5. Performance

Nothing alarming was found, and none of this was profiled. Candidates worth a Profiler capture on Quest:

- `MaterialHighlighter` (deprecated) still instantiates a material per renderer through `renderer.material`. `FeedbackSystem`'s Material Feedback was moved to a `MaterialPropertyBlock` on 2026-11-17.
- `InteractionOutline` assigns `renderer.materials` (line 232) on each show. The September review noted the instance leak; confirm whether the October rewrite removed it.
- `TriggerInteractor` calls `GetComponentInParent<InteractableBase>()` for every overlapping collider on every check (line 62). A small collider-to-interactable cache, cleared when the overlap set changes, avoids it.
- `PhysicsHandFollower` calls `GetComponentsInChildren<Collider>()` on the hand and the held object when a hold changes (lines 167-169). `Hand` already caches its colliders, and `InteractableBase` caches the object's.
- `ShiftingRackSocket` builds strings with LINQ for log lines that are always emitted (line 363). Goes away with 4.3.

---

## 6. Testing

Current coverage: six EditMode test files (math, solvers, recording data, finger constraint modes, haptic patterns) and sixteen PlayMode files (each constrained interactable, sockets, feedback, drivers, throwing, base state flow). That is a good base for the leaf classes.

Untested, and where the bugs in section 2 live:

- `InteractorBase` (hover, select, secondary hold, promotion, programmatic select)
- `TriggerInteractor` and `RaycastInteractor` target selection
- `DistanceGrabber` state machine and hand-off
- `TwoHandedGrabable` promotion on primary release
- `ShiftingRackSocket`, `InventoryGridSocket`, `Fastener`/`FastenerTool`
- Weapons

**The recorder is the lever.** `InteractionRecordingPlayer` injects recorded poses and button events through the normal provider path. A handful of short recordings (grab and release, hand-to-hand pass, two-handed grab with primary release, distance grab catch, socket insert and remove) replayed in PlayMode tests with assertions on final state would cover the whole pipeline end to end. A hand-to-hand pass recording would have caught 2.1.

Also from September and still relevant: exclude `Tests/` from the store package, or rename the folder to `Tests~`, so the suites do not appear in customers' Test Runner.

---

## 7. Documentation

Done in this pass (see the [documentation index](../README.md)):

- Every relative link in `Documentation~/` and `Readme.md` now resolves. The Readme pointed at `~Documentation/`, which does not exist (the folder is `Documentation~`), so all of its documentation links were dead. Heading anchors written as `{#id}` do not work on GitHub or in most Markdown viewers and were replaced with real heading anchors.
- 28 image references pointed at files that were never added. They are now HTML comments in place, and listed in [ImagesTodo.md](../ImagesTodo.md) with the page and line they belong to, so no page shows a broken image.
- The Readme and README referred to an `npm run docs:check` script that did not exist. A dependency-free checker now lives at `Documentation~/validate-links.mjs` (`node Documentation~/validate-links.mjs`).
- New manual pages for shipped features that had none: two-handed grabbing, distance grab, door / elastic tether / toggle button / spawner / return-to-origin, weapons, haptic patterns, outline highlight, interaction recording, advanced sockets, locomotion and input providers.
- Stale content corrected: grab strategies (removed in April), `TurretInteractable` and the invented Inspector fields in the Interactions manual, haptic feedback settings (now pattern slots), missing Slider / Switch / Toggle Switch writers, Unity version, the documentation status page.

Still to do:

- Screenshots and GIFs (the ImagesTodo list), which matter most for the Inspector-first style.
- The ScriptableSystem pages duplicate ReactiveVars' own documentation and will drift. Replace them with links once ReactiveVars' docs are the published source.
- `Core/InteractionCoreUserManual.md` still describes the legacy input manager as a first-class option; revisit after the input consolidation in section 3.
- The copy of these docs in the Obsidian vault was not reachable from this session and has not been synchronised.

---

## Suggested order

1. **Done on 2026-11-17:** see "Fixed on 2026-11-17" in section 1. The September and June backlog is now down to `Constrainter` (M-int7), unbound finger actions reading 0.5 (M-core6) and the distance-grab hand-off.
2. **Lifecycle hardening:** 2.3 to 2.5, plus PlayMode tests for the 2.1 and 2.2 fixes. Start the recorder-based tests here (section 6) so the fixes stay fixed.
3. **Headset pass on today's fixes** (fastener tool drop, inventory scale-to-fit, bullets, return-to-origin with sockets, hand-to-hand pass), then the distance-grab hand-off.
4. **API freeze:** renames with forwarding, `AddComponentMenu` everywhere, hierarchy menus for the newer interactables (section 4).
5. **Consolidation:** haptics first (smallest), then highlight, then guns, then input (largest, and it unblocks the Core manual rewrite).
6. **Shared logging and the remaining tooltips / XML docs.**
7. **Longer term:** multi-interactor model (3.2), UniRx packaging or R3 (3.4).
