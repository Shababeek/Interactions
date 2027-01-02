# Interaction Sequences — Interaction-Specific Actions

> **Quick Reference**
> **Create Sequence:** See com.shababeek.reactivevars package documentation
> **Actions:** see the table below
> **Use For:** Tutorials and guided workflows using interaction-specific actions

---

## What It Does

This document covers the **interaction-specific sequence actions** available in the Shababeek Interaction System. These actions work with the Sequencing System from the **com.shababeek.reactivevars** package.

For complete documentation on the core Sequencing System (Sequence, Step, SequenceBehaviour, BranchingSequence, Graph View), see the **com.shababeek.reactivevars** package documentation.

**This document covers:**
- Actions that detect and respond to interactions
- Actions for hand presence and gestures
- Actions for timing and controller input
- Practical examples combining interactions with sequences

---

## Actions

An action sits on an object in the scene and finishes its **Step**. The names in the last column are the field names, which [scenario files](ScenarioFiles.md) use. The Inspector shows them with spaces.

| Action | Main field | Waits for | More fields |
|---|---|---|---|
| **GrabHoldAction** | `interactable` | an object being grabbed or let go | `condition`: OnGrab, OnRelease, HoldDuration, GrabWithHand<br>`holdDuration`, `requiredHand` |
| **InteractionAction** | `interactableObject` | any interactable being used | `interactionType`: Selected, Deselected, Used, StartedHover, EndedHover |
| **LeverAction** | `lever` | a lever reaching a position | `condition`: ReachTarget, HoldAtTarget, PassThrough<br>`targetValue` (0 to 1), `tolerance`, `holdDuration` |
| **WheelAction** | `wheel` | a wheel reaching a position or turning | `condition`: ReachTarget, HoldAtTarget, CompleteRotations<br>`targetValue`, `tolerance`, `holdDuration`, `targetRotations`, `clockwise` |
| **DrawerAction** | `drawer` | a drawer opening, closing or reaching a position | `condition`: Opened, Closed, ReachTarget, HoldAtTarget<br>`targetValue` (0 to 1), `tolerance`, `holdDuration` |
| **JoystickAction** | `joystick` | a stick being pushed | `condition`: ReachTarget, HoldAtTarget, EnterDirection, MaxDeflection<br>`targetPosition` (x,y), `direction`, `directionThreshold`, `tolerance`, `holdDuration` |
| **SocketAction** | `socket` | something happening at a socket | `socketEventType`: Connected, Disconnected, HoverStart, HoverEnd<br>`requiredSocketable`, `completeIfAlreadySocketed` |
| **SocketableAction** | `socketable` | one item being socketed | `eventType`: Socketed, SocketedToSpecific, Unsocketed, Returned<br>`targetSocket`, `completeIfAlreadyInState` |
| **InsertionAction** | `interactable` | an object entering this trigger. Prefer a socket |  |
| **GazeAction** | `targetCollider` | the player looking at a collider | `gazeOrigin` (the main camera when empty), `maxDistance`, `requiredGazeDuration` |
| **ControllerButtonAction** | `config` | a controller button | `hand`, `button` |
| **TimerAction** | `time` | a number of seconds | `startOnEnable` also counts before the step starts |

**ConditionAction** and **GameEventAction** wait for a variable or an event and work with any control that has an output. They come with the Reactive Vars package, together with the proximity, trigger, animation and sequence control actions.

There is no action for a dial, slider, toggle switch or button. Give the control an output variable or event, and use one of those two.

---

## Combining Actions in Sequences

A single step can have multiple actions. The step completes when **any** of the conditions are met (OR logic). To require multiple conditions, create separate steps.

### Example: Tutorial Sequence

```
Step 1: "Welcome" (TimerAction - 2 seconds)
Step 2: "Look at the tool" (GazeAction - look at wrench)
Step 3: "Pick up the tool" (GrabHoldAction - grab wrench)
Step 4: "Pull the lever" (LeverAction - reach position 1.0)
Step 5: "Well done!" (TimerAction - 2 seconds)
```

### Example: Multi-Step Assembly

```
Step 1: "Grab Part A" (GrabHoldAction - Part A)
Step 2: "Insert Part A into Slot 1" (SocketableAction - Part A into Slot 1)
Step 3: "Grab Part B" (GrabHoldAction - Part B)
Step 4: "Insert Part B into Slot 2" (SocketableAction - Part B into Slot 2)
Step 5: "Unlock the door" (ControllerButtonAction - Press trigger)
Step 6: "Complete!" (TimerAction - 2 seconds)
```

### Example: Dial Combination Lock

Each dial writes its step to an Int variable.

```
Step 1: "Set dial 1 to 5" (ConditionAction - Dial1 = 5)
Step 2: "Set dial 2 to 3" (ConditionAction - Dial2 = 3)
Step 3: "Set dial 3 to 7" (ConditionAction - Dial3 = 7)
Step 4: "Success!" (TimerAction - 2 seconds, play unlock sound)
```

---

## Best Practices

💡 **Use Normalized Outputs** — LeverAction and WheelAction work better with normalized positions (0-1) for intuitive targets.

💡 **Add Tolerance** — Always include a small tolerance (0.05-0.1) to prevent user frustration with exact positioning.

💡 **Combine with Audio** — Use TimerAction with audio clips to provide narration between interaction steps.

💡 **Fallback Timers** — Add a long TimerAction as a fallback to advance if user gets stuck (good UX).

💡 **Clear Instructions** — Step audio should match action requirements ("Pull the lever down" not just "Interact").

💡 **Socket Validation** — Use SocketableAction for specific objects in puzzles; use SocketAction for optional insertions.

⚠️ **Action Timing** — GazeAction requires a camera reference; auto-detection works if camera is tagged.

⚠️ **Collider Requirements** — GazeAction, SocketAction, and SocketableAction need proper colliders and references.

⚠️ **Button Mapping** — Verify ControllerButtonAction button names match your input configuration.

---

## Common Patterns

### Guided Assembly

1. InteractionAction (Selection) - "Grab the part"
2. GazeAction - "Look at the slot"
3. SocketableAction - "Insert the part"
4. Repeat for each part
5. ControllerButtonAction - "Press trigger to activate"

### Valve Sequence

1. GazeAction - "Look at the valve"
2. InteractionAction (Selection) - "Grab the wheel"
3. WheelAction - "Turn clockwise 90 degrees"
4. ControllerButtonAction - "Release when ready"

### Lock Tutorial

1. TimerAction - "Welcome to the lock tutorial"
2. ConditionAction - "Set dial 1 to position 5"
3. ConditionAction - "Set dial 2 to position 3"
4. ConditionAction - "Set dial 3 to position 7"
5. SocketAction - "Insert the key"
6. TimerAction - "Lock opened! Well done!"

---

## Interaction System Integration

These actions integrate seamlessly with all Interaction System components:

| Component | Compatible Actions |
|-----------|-------------------|
| **Grabable** (incl. throwable rigidbodies) | GrabHoldAction, InteractionAction (Selection/Activation) |
| **Switch** | InteractionAction (Selection/Activation) |
| **VRButton** | InteractionAction (Activation) |
| **Lever** | LeverAction, InteractionAction (Selection) |
| **Wheel** | WheelAction, InteractionAction (Selection) |
| **Dial**, **Slider**, **Toggle Switch** | ConditionAction on the output variable |
| **Drawer** | DrawerAction, InteractionAction (Selection) |
| **Joystick** | JoystickAction, InteractionAction (Selection) |
| **Socket** | SocketAction, SocketableAction |
| **Hand** | GazeAction, ControllerButtonAction |

---

## Troubleshooting

| Problem | Cause | Solution |
|---------|-------|----------|
| Action won't complete | Target condition impossible | Verify target value is achievable |
| GazeAction not working | Camera not found or no collider | Assign camera and verify collider exists |
| SocketAction fires immediately | Object already in socket | Clear socket before starting step |
| ControllerButtonAction unresponsive | Wrong button name or hand | Check Config input bindings |
| Multiple actions compete | No action fires correctly | Simplify to one action per step |

---

## Related Documentation

- **[Interaction System Overview](../UserManual.md)** — System architecture
- **[Constrained Interactables](../Interactables/ConstrainedInteractables.md)** — Lever, Wheel, Dial, Drawer, Joystick
- **[Socket System](../SocketSystem/SocketSystem.md)** — Socket and Socketable components
- **[Interaction Drivers](../ScriptableSystem/Drivers.md)** — Connecting interactions to reactive variables
- **[Feedback System](FeedbackSystem.md)** — Adding haptics and audio to sequences
- **[ReactiveVars Package](https://github.com/Shababeek/ReactiveVars)** — Core Sequencing System, Sequence, Step, SequenceBehaviour, BranchingSequence

---

**Last Updated:** March 2026
**Component Version:** 1.5.0
