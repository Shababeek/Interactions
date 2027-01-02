# Changelog

All notable changes to the Shababeek Interaction System are recorded here.

## [Unreleased]

### Changed
- **Pose Constrainer Inspector rebuilt.** One line per finger with its contact, pictures from the top, front and right, mirroring both ways, and a slider for the player's hand in place of constant movement. The preview hand is never saved.
- Hand Data, hand and finger limit Inspectors are shorter, and link to the Hand Pose Studio.
- Interactable Inspectors start with their own settings. Events and live state are folded, and the events line says how many are connected.
- Edit buttons for limits and rails have text and not only an icon.
- **Interaction Zone Visualizer rebuilt.** Room Scale and Seated each keep their own values, so switching mode no longer overwrites anything. Zones are drawn as filled floor bands in rig space (they turn with the rig), with optional height volumes, a height gauge and labels. What is shown is now a per-user editor preference, set from the component or from an **Interaction Zones** panel in the Scene view, instead of tick boxes saved on the component. Existing rigs convert on load. See the new Interaction Zones manual.
- `VRInteractionZoneVisualizer` scripting API: the flat properties and `Set…` methods are replaced by `RoomScale` and `Seated` settings objects; `ApplyVRModePreset()` by `ResetToDefaults(mode)`; `GetPlayerHeight()` by `EyeHeight`; `GetHeightFromPercent()` by `PercentToMetres()`. The script file is renamed to match the class (same GUID).
- `InteractableBase.Constrainter` is renamed `Constrainer`. The old name still compiles and is marked obsolete.
- A selection that an interactable aborts now leaves it in the None state with no interactor. It used to stay Hovering after hover end had already been raised, so the next hover start was skipped.
- `DeSelected()` always runs before the deselected event, whichever state the interactable moves to. Previously the order depended on the path.
- Rig Visualizer draws the whole bone hierarchy from one component and no longer adds a component to every bone while drawing.
- Releasing an object no longer raises a hover start and hover end on it before it is hovered again.
- Selection Button **Any** works with hand tracking, playback and custom input providers; it no longer reads the XR device directly.
- Two Handed Grabable becomes dynamic on release, like Grabable, and stays frozen while it is handed from one hand to the other.
- `Hand.OnTriggerTriggerButtonStateChange` is renamed `OnTriggerButtonStateChange` and `InteractionRecordingPlayer.Time` is renamed `PlaybackTime`. The old names still compile and are marked obsolete.
- `InputManagerBase`, `KeyboardBasedInput` and `ITransfrormConstrainer` are marked obsolete. Nothing in the package uses them.
- The Config Inspector heading "Input Manager Settings" is now "Input Settings".

### Removed
- **The UniRx dependency.** The Interaction System and Reactive Vars no longer use UniRx. Events are still plain `IObservable<T>`; the helpers (`Subject<T>`, lambda `Subscribe`, `Do`, `Where`, `Select`, `AsUnitObservable`, `Take`, `Merge`, `DistinctUntilChanged`, `ThrottleFirst`, `CompositeDisposable`, `AddTo`, `UnityEvent.AsObservable`, `Unit`) now live in `Shababeek.ReactiveVars.Rx` inside Reactive Vars (see its changelog). **Migration:** in scripts that subscribe to package events, replace `using UniRx;` with `using Shababeek.ReactiveVars.Rx;`. Scripts that keep UniRx and name the `Unit` type must add `using Unit = Shababeek.ReactiveVars.Rx.Unit;`.
- A subscriber that throws is now logged and skipped; other subscribers still receive the value and the failing one stays subscribed. With UniRx an exception inside a `Do`, `Where` or `Select` chain silently ended that subscription.
- A subscriber whose object was destroyed without disposing its subscription is removed with a warning.

### Fixed
- Levers and toggle switches made by the Interactable Builder or the **Make Into** menus set **Projection Distance** from their own length. A short lever used to need far more hand travel than its handle moves.
- **Undoing or failing an Interactable Builder build could delete the part it had wrapped.** The part now goes back to where it was.
- Building an interactable again on a part that is already wrapped updates it. It used to wrap the wrapper.
- **Timer Action never started with its step.** It only ran with Start On Enable. It now starts with the step, and stops when the step is finished another way.
- Selecting several levers, toggle switches or joysticks gave them all the angle range of the first.
- **Add Finger Rigs To All Hands** and the finger rig Inspector work with hands that are not humanoid. They only understood humanoid ones.
- The Joystick limits were drawn flat on the ground when the joystick was tilted.
- Previewing a sound in the SFX Feedback Inspector changed the clip and volume of the object's Audio Source.
- Previewing a VR Button moved its cap to the normal position afterwards, even if it was somewhere else before.
- Layer names in the Config Inspector were wrong when a layer slot was empty, and new layers were missing until the next script reload.
- The Config Inspector did not show the hand data variable and the input provider overrides.
- The manual listed a Dial Action that does not exist, and wrong fields for most sequence actions.
- Pose Constrainer: copying from the other hand now mirrors the sideways position too. It only mirrored the rotation, so the copied hand landed on the wrong side.
- Doubled section headings in the Dial, Door, Joystick, Slider, Toggle Switch and Wheel Inspectors.
- The Joystick **Is Locked** field was missing from its Inspector.
- Feedback System: the delete button, status dot and type tag of each entry were pushed off the edge of the Inspector at normal widths.
- Distance grab left a hovered object stuck in the hover state when a caught object arrived, and could throw at startup depending on component order.
- Doubled "Hand Prefabs" heading in the Hand Data Inspector.
- The Core manual described a legacy input manager, debug keys and button states that no longer exist.

### Added
- **Hand Pose Studio** (**Shababeek > Hand Pose Studio**): make hand poses by dragging the fingers or setting joint angles, seen from every side, and save them into the Hand Data. Every joint is free, so a hand can open wider than relaxed and spread its fingers. Try a pose on any hand without saving, and shape it around the selected interactable. Works with every hand, mirrored ones too.
- **Scenario files** (`.scenario`): a sequence or branching sequence as text, with its variables, events, waits and effects. Check, apply and update in place. A source line says whether the file or the scene is right, and changes made by hand are not overwritten without asking.
- MCP tools `shababeek_pose`, which answers with pictures from several sides, and `shababeek_scenario`.
- Lever, Toggle Switch and Door share one preview in the Inspector and one draggable needle in the Scene view. Only the Lever had it.
- A Scene view handle for the detection radius of a Socketable.
- Your own feedback types appear in the Feedback System add menu, with their fields.
- **Interactable Builder.** `InteractableBuilder.Build(spec)` creates or updates any interactable, socket or button from a description, with its collider and variable output. One undo step per build, and a failed build leaves the scene as it was.
- **Make Into** menus for Dial, Slider, Toggle Switch, Door, Two Handed Grabbable, Socket Item and Socket. They use the builder.
- **Checks in playtest scripts.** `expect` and `until` test variables, controls, events, steps and sounds. `var`, `event`, `step` and `sequence` read or drive the story.
- `Playtest.Journal()` lists what happened: variable changes, events, steps, grabs, presses and socketing. Editor only.
- **Scene inventory.** `SceneInventory.List` and the MCP action `list` show every interactable with its settings, ready to change and build again, and what it is connected to. `StoryCatalog.List` does the same for variables, events and sequences.
- MCP tools `shababeek_play` and `shababeek_build`. They compile only when the MCP for Unity package is installed.
- **Shababeek > Add Finger Rigs To All Hands**, and a fix button for it in the Setup Validator.
- **Teleport Locomotion.** Push the stick forward to aim a curved line from the hand, release to jump. Landing is limited by layer and by slope, and the Camera Rig eyelids can blink during the jump.
- **Body Anchor** and **Shababeek > Create > Body Holster.** Keeps sockets at the hip, chest, shoulder or back. Height scales with the player; facing follows the head only past a turn threshold.
- **Setup Validator** window (**Shababeek > Setup Validator**). Lists missing layers, colliders, references and collision-matrix problems, with select and fix buttons.
- Manual page for the Interaction Zone Visualizer, with Scene view and Inspector screenshots.
- Tests for aborted selections, deselect ordering, the hand-layer hand-off, interactor hover/select/release flow, the Grabable release contract, the Slider and the zone visualizer data migration.

## [1.1.0] - 2026-11-17

### Added
- `HandTrackingPivotDriver`: moves the hand pivots from the tracked hand while hand tracking is the input source, and switches the pivot's Tracked Pose Driver off for that time. Added to the Camera Rig automatically when Input Type is Hand Tracking or Both.
- `com.shababeek.reactivevars` declared as a package dependency.
- `Socketable.OnUnsocketedAsObservable` and `Socketable.OnReturnedAsObservable`.
- `AbstractSocket.TryGetSocketedScale`, so a socket can set the scale of the items it holds.
- `Bullet.Launch` overload that takes colliders to ignore from the first physics step.
- Add Component menu entries for all sockets, Socketable, Fastener, Fastener Tool, Inventory Backpack Grabable, Spawning Interactable, Eyelid Effect, SFX Feedback, Interaction Outline, Debug Interactable and Rig Visualizer.
- `verboseLogs` toggle on Shifting Rack Socket and Backpack Item Grabber.
- Manuals for two-handed grabbing, distance grab, weapons, haptic patterns, outline highlight, interaction recording, advanced sockets, and input providers and locomotion.

### Changed
- Input Type **Both** now switches automatically: `AutoSwitchHandInputProvider` uses hand tracking while a hand is tracked and the controller otherwise. Previously Both behaved exactly like Controller Tracking, so tracked hands only got the finger values a controller binding could supply.
- Minimum Input System version is 1.11.2.
- Verbose logging on Fastener and Fastener Tool is off by default.
- Material Feedback tints through a MaterialPropertyBlock instead of creating material instances.
- `SocketableAction` completes its Unsocketed and Returned steps on the actual transition instead of polling. Returned now completes when a return finishes.
- The setup wizard installs OpenXR without blocking the editor, detects the package wherever it is installed, and finds its style sheet by name.
- Deprecated components (Animinteractable, Haptic Driver, Material Highlighter, Finger Visualizer) are hidden from the Add Component menu.

### Fixed
- Hand tracking: index and middle fingers did not curl, and ring and little fingers snapped shut past 90 degrees. Finger curl is now measured from the bend between bones (knuckle and middle joint) instead of one Euler component of the knuckle rotation.
- Objects passed quickly from hand to hand could end up on a hand layer permanently.
- Joystick Y output was normalised by the X range.
- Inventory grid scale-to-fit was reset when the item was parented into the grid; destroyed items kept their cells.
- Bullets could hit the gun or the hand that fired them, and reported the wrong impact direction after a bounce.
- Fastener Tool left the real hand hidden when dropped while operating.
- Return To Origin pulled socketed objects out of their sockets.
- Multi Socket could pool the hand's attachment point as one of its pivots.
- Disabling one hand's hand-tracking provider stopped hand tracking for both hands.
- Repeated socket returns stacked completion handlers and leaked helper objects.
- Camera Rig Locomotion disabled shared input actions for other components.

### Removed
- `HandPivotUpdater`, replaced by `HandTrackingPivotDriver`.
- `Position`, `Rotation` and `TrackingState` from `IHandInputProvider` and the built-in providers. Nothing read them.
- Unused `HandTrackingInputActions_Fixed.inputactions`.
