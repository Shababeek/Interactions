# Images To Do

Screenshots and GIFs that the manuals call for but that are not in `Images/` yet. Each one is marked in its page with an HTML comment (`<!-- IMAGE TODO: path | description -->`), so nothing renders as a broken image.

To add one: save the file at the path below, replace the comment in the page with `![description](relative/path)`, and delete the row here. Paths are relative to `Documentation~/`.

| Image file | Used in | Shows |
|---|---|---|
| `Images/Constrained_Interactables/dial-interaction.gif` | [Interactables/ConstrainedInteractables.md](Interactables/ConstrainedInteractables.md) | Dial interaction — stepping and snapping |
| `Images/Constrained_Interactables/drawer-interaction.gif` | [Interactables/ConstrainedInteractables.md](Interactables/ConstrainedInteractables.md) | Drawer interaction — sliding open and closed |
| `Images/Constrained_Interactables/joystick-interaction.gif` | [Interactables/ConstrainedInteractables.md](Interactables/ConstrainedInteractables.md) | Joystick interaction — tilt on two axes |
| `Images/Constrained_Interactables/lever-interaction.gif` | [Interactables/ConstrainedInteractables.md](Interactables/ConstrainedInteractables.md) | Lever interaction — rotating through range |
| `Images/Constrained_Interactables/wheel-interaction.gif` | [Interactables/ConstrainedInteractables.md](Interactables/ConstrainedInteractables.md) | Wheel interaction — continuous rotation |
| `Images/Core/PhysicsLayerMatrix.png` | [Core/config.md](Core/config.md) | Physics Layer Collision Matrix |
| `Images/Feedback_System/feedback-highlight-haptic.gif` | [Systems/FeedbackSystem.md](Systems/FeedbackSystem.md) | FeedbackSystem — hover highlight and grab haptics |
| `Images/General/architecture_config_and_camera_rig.png` | [Analysis/ArchitectureMap.md](Analysis/ArchitectureMap.md) | Suggested screenshot: hierarchy with Camera Rig and Config assignment |
| `Images/Grabable/grabable-flashlight-toggle.gif` | [Interactables/Grabable.md](Interactables/Grabable.md) | Grabable — use action toggling a flashlight |
| `Images/Grabable/grabable-playmode.gif` | [Interactables/Grabable.md](Interactables/Grabable.md) | Grabable — Play Mode pickup |
| `Images/Grabable/grabable-select-throw.gif` | [Interactables/Grabable.md](Interactables/Grabable.md) | Grabable — grab, move, and throw |
| `Images/Grabable/grabable-throw-trail.gif` | [Interactables/Grabable.md](Interactables/Grabable.md) | Grabable — thrown object with velocity |
| `Images/Pose_Constrainer/pose-grab-transition.gif` | [PoseSystem/PoseConstrainer.md](PoseSystem/PoseConstrainer.md) | PoseConstrainer — smooth grab transition |
| `Images/Pose_Constrainer/pose-hammer-grip.gif` | [PoseSystem/PoseConstrainer.md](PoseSystem/PoseConstrainer.md) | PoseConstrainer — hammer power grip |
| `Images/Pose_Constrainer/pose-mode-comparison.gif` | [PoseSystem/PoseConstrainer.md](PoseSystem/PoseConstrainer.md) | PoseConstrainer — constraint modes compared |
| `Images/Pose_Constrainer/pose-wand-pointing.png` | [PoseSystem/PoseConstrainer.md](PoseSystem/PoseConstrainer.md) | PoseConstrainer — wand pointing pose |
| `Images/Scriptable_System/scriptable-variable-health-ui.gif` | [ScriptableSystem/ScriptableVariables.md](ScriptableSystem/ScriptableVariables.md) | Scriptable variable — health driving UI |
| `Images/Scriptable_System/variable-container-create.gif` | [ScriptableSystem/VariableContainer.md](ScriptableSystem/VariableContainer.md) | Variable Container — create asset and add variables |
| `Images/Socket_System/socket-ghost-preview.png` | [SocketSystem/SocketSystem.md](SocketSystem/SocketSystem.md) | Socket — ghost preview at snap position |
| `Images/Socket_System/socket-snap.gif` | [SocketSystem/SocketSystem.md](SocketSystem/SocketSystem.md) | Socket — object snapping into holder |
| `Images/VR_Button/vrbutton-press.gif` | [Interactables/VRButton.md](Interactables/VRButton.md) | VRButton — press and release cycle |

21 images outstanding.

Of these, the GIFs need a headset session (or a recorded interaction played back) and cannot be captured from the editor alone. The remaining stills need content that is authored by hand first: a wired-up Audio Source, a wand and hammer with poses, a socket with a ghost preview, the layer matrix, and a Hand Data asset set to Muscle Based.

Back to the [documentation index](README.md).
