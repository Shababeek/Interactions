# Setup Validator

The Setup Validator checks the project and the open scenes for the setup mistakes that most often stop interactions from working, and lists them with a button to select, and where possible fix, each one.

Open it from **Shababeek > Setup Validator**. It re-checks whenever the window gets focus, or when you press **Check Again**.

<img src="../Images/Core/setup-validator.png" width="620" alt="Setup Validator window listing warnings with Select buttons">

*The validator run on a game scene.*

## What it checks

| Check | Severity | Fix button |
|-------|----------|------------|
| A Config asset exists in the project | Error | |
| Left Hand, Right Hand, Interactable and Player layers are set on the Config and exist in Tags and Layers | Error | |
| Hand layers do not collide with the Player layer or with each other | Warning | Fix collision matrix |
| The Config has Hand Data, with both hand prefabs and at least one pose | Error | |
| Hand prefabs have a Hand Finger Rig (needed for Fit Fingers and procedural grab poses) | Warning | |
| The open scenes have one active Camera Rig | Warning | |
| The Camera Rig has a Config and an XR Camera | Error | Assign Config |
| Every interactable has a Collider on it or its children (fine if it is only selected from code) | Warning | |
| Every socket has a Collider | Warning | |
| Teleport Locomotion has Teleport Layers | Warning | |
| No GameObject has missing scripts | Warning | |

Errors stop a feature from working at all. Warnings are things that usually, but not always, are mistakes.

## Related Documentation

- [Config asset](config.md)
- [Quick Start Guide](../GettingStarted/QuickStart.md)

---

Back to the [documentation index](../README.md).
