# Scenario Files

A scenario file describes what happens in an experience as short text: variables, events, and a sequence with what each step waits for and does. Applying it builds the sequence asset and its object in the scene. Editor only, and no scripts are generated.

**Create:** Assets > Create > Shababeek > Sequencing > Scenario File

---

## Example

```
branching Boiler
source file
autostart

float Pressure = 0
event BoilerDone

step OpenValve
  audio OpenTheValve
  on start show ValveArrow
  wait Lever lever=Valve targetValue=1
  wait Pressure > 0.8
  on finish hide ValveArrow
  go Burst if Pressure > 0.8
  go Done

step Burst
  audio TooLate
  wait audio
  go OpenValve

step Done
  on start raise BoilerDone
  wait 2 seconds
```

Select the file and click **Check** to see problems and what would change. Click **Apply To Scene** to build it. The scene is marked as changed but never saved.

---

## First lines

| Line | Meaning |
|---|---|
| `sequence <Name>` | Steps run one after another |
| `branching <Name>` | Steps lead to others by condition |
| `source file` or `source scene` | Which side is right. See below |
| `autostart` | Starts by itself |
| `delay <seconds>` | Waits before it starts |
| `volume <0..1>`, `pitch <0.1..2>` | For the step audio |
| `watch` | Branching: leaves a step as soon as a `go` with a condition becomes true |
| `entry <Step>` | Branching: first step, when it is not the first in the file |
| `container <path.asset>` | Where new variables and events go. Next to the file by default |
| `float <Name> = <value>` | Declares a variable. Also `bool`, `int`, `text`, `vector2`, `vector3`, `color` |
| `event <Name>` | Declares an event |

A variable or event that already exists in the project is used, not copied. If it lives in another container, its value there is left alone.

## Steps

| Line | Meaning |
|---|---|
| `step <Name>` | Starts a step. Lines below belong to it |
| `step <Name> was <Old>` | Renames a step and keeps what points to it |
| `audio <clip> after <seconds>` | Plays a clip. `after` is optional |
| `early` | The step may be finished before it starts |
| `wait ...` | What finishes the step. With several, the first to happen does |
| `on start ...`, `on finish ...` | What the step does |
| `go <Step>` or `go end` | Branching: where it leads. The first `go` that holds is taken |

| Wait | Finishes the step |
|---|---|
| `wait audio` | When the clip ends |
| `wait 3 seconds` | After a time |
| `wait event <Name>` | When the event is raised |
| `wait <Variable> > 0.5` | When the check is true. Also `=`, `!=`, `<`, `>=`, `<=` |
| `wait <Action> <field>=<value>` | Any [sequence action](SequencingSystem.md), your own included |

| Effect | Does |
|---|---|
| `set <Variable> = <value>` | Writes a bool, int, float or text variable |
| `raise <Event>` | Raises an event |
| `show <Object>`, `hide <Object>` | Turns an object on or off |
| `call <Object> <Component>.<Method> <value>` | Calls a public method or sets a public property. The value is optional |

A `go` line can end with `if <check>`, `raise <Event>` and `as <label>`, in that order.

Quote names with spaces. `#` starts a comment. Objects are found by name; if several share it, use the hierarchy path.

Saved games that skip ahead do not repeat the effects of skipped steps.

---

## Source of truth

The `source` line says which side is right, so neither overwrites the other by accident.

| Source | You edit | You click |
|---|---|---|
| **This File** | The text | **Apply To Scene** |
| **The Scene** | The sequence and its objects | **Update File From Scene** |

- Applying again updates in place. Steps and components keep their identity, so your own references to them survive.
- If the scene was changed by hand since the last time, applying stops and lists what would be lost. You can then overwrite it or cancel.
- Turning to **This File** first updates the file from the scene, so nothing is lost. Comments in the file are removed.
- Everything under the scenario's own object belongs to the file. Put your own objects beside it, not under it. Actions and listeners elsewhere are left alone.

---

## From a sequence you already have

Select the sequence asset, open its context menu and choose **Write Scenario File**. Open the scene it belongs to first. The new file has the scene as its source. What a file cannot describe is listed at its end as comments.

---

## Limits

- One sequence per file. Use `wait SequenceControl targetSequence=<Name>` to run another.
- Lists and Unity events on an action cannot be written in a file. They are left as they are.
- A file belongs to the scene or prefab it was applied in, and asks for it to be open.
- There is no action for a dial. Give the dial an output variable and wait for that.
- Undo restores the scene and the settings of the sequence. Steps that were removed from the asset do not come back; use version control for those.

---

## From code and agents

```csharp
var report = ScenarioFile.Check("Assets/Story/Boiler.scenario");
if (report.ok) ScenarioFile.Apply("Assets/Story/Boiler.scenario");
```

The MCP tool is `shababeek_scenario`. See [Agent Tools](AgentTools.md#scenarios).

---

## Related Documentation

- [Interaction Sequences](SequencingSystem.md)
- [Sequencing core](SequencingCoreUserManual.md)
- [Agent Tools](AgentTools.md)

---

**Last Updated:** January 2027
