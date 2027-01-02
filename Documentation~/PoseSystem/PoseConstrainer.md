# Pose Constrainer

Decides what the player's hand does while it holds an object: where it sits, which pose it takes, and how far each finger may close. **Make Into** menus and the [Interactable Builder](../Systems/AgentTools.md) add it for you.

**Menu:** Component > Shababeek > Interactions > Pose Constrainer

---

## Make a grip

1. Select the object. Under **Hand Mode**, choose **Constrained**.
2. Click **Left Hand** or **Right Hand**. A preview hand appears on the object.
3. Drag the hand into place in the Scene view, or type **Position** and **Rotation**.
4. Choose a **Pose**. **New** makes one in the [Hand Pose Studio](HandPoseStudio.md); **Edit** opens the chosen one there.
5. Click **Fit Fingers**. Each finger closes until it touches the object and is limited there.
6. Click **Mirror To Left** or **Mirror To Right** to give the other hand the same grip.
7. Check the **Top, Front, Right** pictures, then click **Done**.

The preview hand is never saved in the scene or prefab, and it goes away when you select something else.

---

## Hand Mode

| Mode | What the hand does | Use for |
|---|---|---|
| **Constrained** | Snaps to one grip | Most objects |
| **Multi Point** | Snaps to the nearest of several grips | Ladders, long tools, steering wheels |
| **Free Hand** | Keeps following the player's fingers | Soft or odd shapes |
| **Hide Hand** | Disappears | Objects that replace the hand |

---

## Fingers

Each finger has one line with a mode. 0 is open, 1 is closed.

| Mode | What the finger does | Use for |
|---|---|---|
| **Free** | Follows the player's finger | Fingers that touch nothing |
| **Range** | Moves between two values | A trigger finger |
| **Fixed** | Stays at one value | Fingers wrapped around a handle |

In the Scene view, drag the ball on a fingertip to set the same values. Blue is free, yellow is a range, red is fixed.

The word after each finger says what it does when closed:

| Word | Meaning |
|---|---|
| **touches** | The fingertip is on the surface |
| **inside** | It goes into the object |
| **short** | It stops before the surface |
| **misses** | It would never reach the object |

These words and **Fit Fingers** need a solid collider on the object and a Hand Finger Rig on the hand prefab. If the rig is missing, the Inspector shows an **Add** button. **Shababeek > Add Finger Rigs To All Hands** does all hands at once.

**Player Closes** shows the grip as the player opens and closes their own hand. **Play** moves it back and forth.

Some poses hold the fingers still. Those have no finger limits.

---

## Grab points

With **Multi Point**, click **Add Grab Point**. A new point starts with the grip the object already has. Select a point to edit its hands. **Point Position** only decides which point is nearest to the hand.

---

## Smooth Transition

Moves the hand to the grip instead of snapping it there. **Speed** is how fast. At 0 the hand never arrives.

---

## When something looks wrong

| Problem | Try |
|---|---|
| The pose does nothing | Set **Hand Mode** to Constrained or Multi Point |
| **Fit Fingers** is greyed out | Add a solid collider to the object, and a finger rig to the hand |
| The hand is skewed | Use an even scale on the object, and stretch the mesh inside it |
| A warning says the pose does not exist | The pose was removed from the Hand Data. Choose another |
| One hand is fine and the other is not | Use **Mirror From** on the wrong one |

---

## From code

```csharp
var grip = constrainer.GetPoseConstraints(HandIdentifier.Right);
float curl = grip.indexFingerLimits.GetConstrainedValue(playerInput);
var (position, rotation) = constrainer.GetTargetHandTransform(HandIdentifier.Right);
```

To make grips from an editor script or an AI agent, see [Agent Tools](../Systems/AgentTools.md#poses-and-grips).

---

## Related Documentation

- [Hand Pose Studio](HandPoseStudio.md)
- [Animations and poses](AnimationsUserManual.md)
- [Grabable](../Interactables/Grabable.md)
- [Constrained Interactables](../Interactables/ConstrainedInteractables.md)

---

**Last Updated:** January 2027
