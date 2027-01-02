# Agent Tools

Build interactables and play the scene from text. Made for AI agents, and just as usable from editor scripts and tests. Editor only: nothing here ends up in a build.

| Job | Call from code | MCP tool |
|---|---|---|
| Build or update interactables (edit mode) | `InteractableBuilder.Build(spec)` | `shababeek_build` |
| Make hand poses and grips, with pictures (edit mode) | `PoseAuthoring.Pose(request)`, `PoseAuthoring.Grip(request)` | `shababeek_pose` |
| Write what happens as a file and build it (edit mode) | `ScenarioFile.Apply(path)` | `shababeek_scenario` |
| See what is in the scene (edit mode) | `SceneInventory.List(filter, type)` | `shababeek_build`, action `list` |
| See variables, events and sequences (edit mode) | `StoryCatalog.List(filter)` | `shababeek_scenario`, action `list` |
| Check the setup | `SetupValidator.Run()` | `shababeek_build`, action `validate` |
| Play with the hands and check results (play mode) | `Playtest.Run(script)` | `shababeek_play` |
| Read what happened | `Playtest.Journal(sinceId)` | `shababeek_play`, action `journal` |

The MCP tools need the **MCP for Unity** package in the project.

**If the client does not list them**, call them through `batch_execute`, which reaches every tool by name:

```json
{ "commands": [ { "tool": "shababeek_build", "params": { "action": "list", "filter": "Console" } } ] }
```

This happens with the stdio connection, where the server only lists its own tools.

**Name the scene** with `"scene": "Reactor"` on the build, pose and scenario tools when more than one scene is in play. The request is refused, and nothing changes, when another scene or prefab is open.

---

## A good order of work

1. **Look first.** `shababeek_build` `list` shows what can be touched, and `shababeek_scenario` `list` shows the variables, events and sequences that exist. Both take a `filter`.
2. **Build** the controls, each with an `output`, so the story has something to wait for.
3. **Shape the hands.** Make a pose if none fits, then set the grip with `fit` and look at the picture.
4. **Write the story** as a scenario file, `check` it, then `apply` it.
5. **Validate**, save the scene, and enter play mode.
6. **Play it** the way a player would, with `expect` and `until`, and read the journal when something does not happen.

---

## Building

```json
[
  { "type": "lever", "target": "Console", "part": "Arm", "axis": "x", "min": 0, "max": 60, "output": "Throttle" },
  { "type": "dial", "part": "ModeKnob", "axis": "y", "steps": 4, "sweep": 270, "output": "Mode" },
  { "type": "button", "name": "Horn", "label": "HORN", "position": [0.2, 1, 0.4], "output": "HornPressed" }
]
```

**Where it goes**

| `target` | `part` | Result |
|---|---|---|
| Set | Set | The target gets the component and only the part moves |
| Empty | Set | The part is wrapped in a new object, in the same place |
| Set | Empty | Grabbable, item and socket only: the component goes on the target |
| Empty | Empty | A simple shape is created |

- **Names** can be a hierarchy path or an object name. If several objects match, the build is refused and the error lists them.
- **Angles** are degrees from the rest pose, so a range must include 0. **Distances** are metres.
- **output** is the variable the control writes. For a button it is the event it raises. An existing one is reused; otherwise it is created in `<Scene> Variables.asset` next to the scene, or in `container`.
- **Building again** on the same target or part updates it. Fields you leave out keep their values.
- **list** returns each object's path, its settings in the same form `build` takes, and the variables, events and calls it is connected to. Change a setting and send it back to update the object. Narrow it with `filter` (part of a path, variable or event) and `type`; page with `skip` and `max`.
- **validate** groups the same problem on many objects into one entry, with their paths in `where`.
- Each build is one undo step. The scene is marked as changed but never saved.

---

## Poses and grips

Every answer comes with one picture that shows the hand from several sides. Look at it, correct the numbers, and repeat.

```json
{ "action": "pose", "request": { "name": "Pinch", "from": "Default", "fingers": { "all": { "curl": 0.2 }, "index": { "knuckle": 45, "middle": 50 }, "thumb": { "curl": 0.5, "spread": 10 } } } }
{ "action": "pose", "request": { "name": "Big Ball", "from": "Default", "fingers": { "all": { "knuckle": -10, "middle": 15, "tip": 10 }, "index": { "spread": 15 }, "pinky": { "spread": 25 } } } }
{ "action": "grip", "request": { "target": "Mug", "hand": "right", "pose": "Pinch", "position": [0.06, 0, 0], "fit": true, "mirror": true } }
```

- **pose** edits a custom pose. `knuckle`, `middle`, `tip`, `spread` and `twist` are degrees and set the angle itself: 0 is straight, a negative bend opens backwards, a positive spread moves away from the middle finger. `curl` is a quick start from 0 (relaxed) to 1 (fist). `joints` sets `[bend, side, twist]` for all three joints. Nothing is kept until `save` is true.
- **grip** places a hand on an object. `move` and `turn` nudge it from where it is. `fit` closes each finger until it touches, and the answer says which fingers touch, stop short or go in. `mirror` gives the other hand the same grip.
- **Finger limits** are short: `0.6` holds a finger, `[0, 0.6]` gives it a range, `"free"` removes the limit.
- **views** picks the sides: `top`, `bottom`, `front`, `back`, `left`, `right`, `corner`. The default is top, front and right.
- **list** shows the poses of a hand, or how an object is held.

Pictures are saved in `Temp/HandPoses`. Set `inline_image` for an agent that cannot open files. The same steps by hand: [Hand Pose Studio](../PoseSystem/HandPoseStudio.md) and [Pose Constrainer](../PoseSystem/PoseConstrainer.md).

---

## Scenarios

| Action | What it does |
|---|---|
| `help` | Returns the file format |
| `list` | Lists scenario files, sequences, variables and events that exist |
| `write` | Saves a file and checks it |
| `check` | Lists problems and what would change |
| `apply` | Builds or updates the sequence and its scene object |
| `update` | Rewrites the file from the scene |
| `source` | Chooses which side is right, `file` or `scene` |
| `export` | Writes a file from a sequence that already exists |

`apply` refuses when the scene was edited by hand since the last time. Ask the person before setting `overwrite`. The format and its rules are in [Scenario Files](ScenarioFiles.md).

---

## Playing and checking

```
look Console
set right Throttle 0.9 hold
expect var Throttle >= 0.9
until step StartReactor is completed within 3
release right
expect event ReactorStarted raised
```

| Command | What it does |
|---|---|
| `expect <condition>` | Fails the script when the condition is not true right now |
| `until <condition> [within <s>]` | Waits for it, 5 seconds by default |
| `var <name> [value]` | Reads a variable, or writes it |
| `event <name>` | Raises an event |
| `step complete [sequence]` | Finishes the current step |
| `step goto <sequence> <step or index>` | Replays the earlier steps and lands on one |
| `sequence <start or reset> <name>` | Starts or resets a sequence |

| Condition | Example |
|---|---|
| Variable | `var Power >= 0.5`, `var DoorOpen is true` |
| Control value | `Throttle >= 0.9`, `Stick.x < 0` |
| State | `Mug is held`, `Horn is clicked`, `LightSwitch is on` |
| Socket | `Cell in Socket_1` |
| Event | `event DoorOpened raised`, `event Alarm raised 2` |
| Step or sequence | `step OpenDoor is started`, `sequence Intro is completed` |
| Sound | `sound Alarm played` |

Events, clicks and sounds count from the start of the script. Commands that write a variable, raise an event or move a sequence are marked **forced** in the result: they skip what the player would do, so they do not prove that a step is playable.

`Playtest.Help` lists every command, including the hand commands.

### Journal

`Playtest.Journal(0)` returns variable changes, events, steps, grabs, presses and socketing in order. Pass the returned `lastId` next time to get only what is new. Rapid changes of one variable are merged into one entry with the first value, the last value and the number of changes.

Recording starts with the first script or journal call, so earlier activity is not included.

---

## Related Documentation

- [Scenario Files](ScenarioFiles.md)
- [Hand Pose Studio](../PoseSystem/HandPoseStudio.md)
- [Setup Validator](../Core/SetupValidator.md)
- [Sequencing system](SequencingSystem.md)
- [Interaction recording](InteractionRecording.md)

---

**Last Updated:** January 2027
