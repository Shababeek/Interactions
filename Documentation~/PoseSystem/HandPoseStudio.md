# Hand Pose Studio

A window for making hand poses by moving the fingers, without animating a clip. Every joint is free: fingers can open wider than the relaxed hand for a big object, and spread apart.

**Menu:** Shababeek > Hand Pose Studio. You can also open it from a Hand Data asset, a hand, or the Pose Constrainer.

---

## Make a pose

1. Choose the **Hand** from the list, and the side you want to look at. One pose serves both hands.
2. Click **Start From A Pose** and pick the closest one under **New Pose From**.
3. Under **Whole Hand**, use **Bend** and **Spread** to get close.
4. Drag the dots on the fingers in the large picture, or use each finger's **Bend** and **Spread**.
5. Open a finger to set its joints one by one. Drag beside the dots to turn the hand, and scroll to zoom. Top, front and right are always shown below.
6. Type a name and click **Save As New Pose**.

The pose is added to the Hand Data and can be chosen on any object straight away. Undo works on every slider. Closing the window with unsaved changes asks first.

---

## Try it on other hands

Choose another **Hand** at any time. Your pose stays, without saving, so you can see it on every hand. The save button names the hand it saves into. Save once per hand that should have the pose.

Joint angles are the same on every hand, but the hands have different proportions, so a grip may need small changes.

---

## Shape it around an object

With **Use Selected** on, the interactable you select in the scene is shown with the hand. You can also drop any object or prefab into **Object**, which turns **Use Selected** off.

- The object starts where its [Pose Constrainer](PoseConstrainer.md) holds it, or in front of the palm.
- Drag the white ring to move it. Hold **Shift** while dragging to turn it. This works in all four pictures.
- Type exact values in **Position** and **Rotation**, which are relative to the hand.
- **Put Back In Hand** returns it to where it started.

The object is a copy for reference. Moving it here does not change the object or its grip.

---

## The angles

All values are degrees.

| Value | Meaning |
|---|---|
| **Bend** | 0 is straight, positive closes, negative bends backwards |
| **Spread**, **Side** | Positive moves away from the middle finger. For the middle finger, away from the index |
| **Twist** | Around the length of the bone |

The fingers spread from -5 to 20. The thumb goes further, because it has to reach across the palm.

To hold something big, lower the whole hand's **Bend** until the fingers are straight or slightly backwards, then raise **Spread**. Hands that use the Muscle Based system can move sideways only at the knuckle, and cannot twist.

---

## Kinds of pose

| Kind | What it does | Use for |
|---|---|---|
| **Single pose** | Holds the fingers still | Pointing, a fixed grip |
| **Opens and closes** | Follows the player's fingers between two ends | Grips that should move |

For the second kind, shape the **Open** and the **Closed** end separately. Hands that use the Muscle Based system only support single poses here.

---

## Change or remove a pose

- **Edit** in the start menu loads a pose. Saving under the same name updates it, on every object that uses it.
- To remove a pose, select the Hand Data and click **Remove** on it. Objects remember a pose by its place in the list, so later poses move down by one. The Inspector warns you first.
- The Default pose cannot be changed here. It shows the window which way each joint closes.

Poses made here are saved as clips in a **Poses** folder next to the Hand Data. A pose made elsewhere can be edited too, and every joint is read from its clip.

---

## Related Documentation

- [Pose Constrainer](PoseConstrainer.md)
- [Animations and poses](AnimationsUserManual.md)
- [Agent Tools](../Systems/AgentTools.md#poses-and-grips)

---

**Last Updated:** January 2027
