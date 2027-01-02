using System;
using System.Collections.Generic;
using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Animations.Constraints;
using Shababeek.Interactions.Automation;
using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>A custom pose to show or save. Fields left null keep what the starting pose has.</summary>
    [Serializable]
    public class PoseRequest
    {
        /// <summary>Hand Data asset name. The hand in the Config by default.</summary>
        public string hand_data;
        /// <summary>left or right, for the pictures. The saved pose works for both. Right by default.</summary>
        public string hand;
        /// <summary>Name to save under. Required for saving.</summary>
        public string name;
        /// <summary>Pose to start from. The pose called <see cref="name"/> when it exists, otherwise Default.</summary>
        public string from;
        /// <summary>Starts from the closed end of a pose that opens and closes.</summary>
        public bool from_closed;
        /// <summary>Fingers to change: thumb, index, middle, ring, pinky, or all.</summary>
        public Dictionary<string, FingerChange> fingers;
        /// <summary>For a pose that opens and closes: the fingers when open. <see cref="fingers"/> is then the closed hand.</summary>
        public Dictionary<string, FingerChange> open_fingers;
        /// <summary>Saves the pose into the Hand Data.</summary>
        public bool save;
        /// <summary>Sides to take pictures from. Top, front and right by default.</summary>
        public string[] views;
        /// <summary>Width and height of each picture in pixels.</summary>
        public int? size;
        /// <summary>Folder for the picture. Temp/HandPoses in the project by default.</summary>
        public string folder;
    }

    /// <summary>A change to one finger of a custom pose.</summary>
    [Serializable]
    public class FingerChange
    {
        /// <summary>A quick start: 0 puts the finger in the relaxed hand, 1 in the fist. The fields below then change it further.</summary>
        public float? curl;
        /// <summary>Bend of the knuckle in degrees: 0 straight, positive closes, negative bends backwards.</summary>
        public float? knuckle;
        /// <summary>Bend of the middle joint in degrees.</summary>
        public float? middle;
        /// <summary>Bend of the joint nearest the tip in degrees.</summary>
        public float? tip;
        /// <summary>Sideways angle of the knuckle in degrees, positive away from the middle finger.</summary>
        public float? spread;
        /// <summary>Turn of the knuckle around the finger's length in degrees.</summary>
        public float? twist;
        /// <summary>Every joint in full, when the fields above are not enough: [bend, side, twist] for the knuckle, middle and tip.</summary>
        public float[][] joints;
    }

    /// <summary>A change to how hands hold an object. Fields left null stay as they are.</summary>
    [Serializable]
    public class GripRequest
    {
        /// <summary>Object with the Pose Constrainer, by name or path.</summary>
        public string target;
        /// <summary>left or right.</summary>
        public string hand;
        /// <summary>Grab point by name or index, for objects with several. Created when the name is new.</summary>
        public string point;
        /// <summary>Hand pose by name.</summary>
        public string pose;
        /// <summary>Hand position on the object, x,y,z in metres.</summary>
        public float[] position;
        /// <summary>Hand rotation on the object, x,y,z in degrees.</summary>
        public float[] rotation;
        /// <summary>Moves the hand from where it is, x,y,z in metres along the object's axes.</summary>
        public float[] move;
        /// <summary>Turns the hand from how it is, x,y,z in degrees around the hand's own axes.</summary>
        public float[] turn;
        /// <summary>Fingers to limit: thumb, index, middle, ring, pinky, or all.</summary>
        public Dictionary<string, FingerLimit> fingers;
        /// <summary>Closes each finger until it touches the object.</summary>
        public bool fit;
        /// <summary>Gives the other hand the mirrored grip.</summary>
        public bool mirror;
        /// <summary>Sides to take pictures from. Top, front and right by default. An empty list takes none.</summary>
        public string[] views;
        /// <summary>Width and height of each picture in pixels.</summary>
        public int? size;
        /// <summary>Folder for the picture. Temp/HandPoses in the project by default.</summary>
        public string folder;
    }

    /// <summary>What a finger may do while the object is held. Set value, or min and max, or free.</summary>
    [Serializable]
    public class FingerLimit
    {
        /// <summary>Holds the finger at this curl.</summary>
        public float? value;
        /// <summary>Lowest curl the player can reach.</summary>
        public float? min;
        /// <summary>Highest curl the player can reach.</summary>
        public float? max;
        /// <summary>No limit.</summary>
        public bool free;
    }

    /// <summary>Result of a pose or grip request.</summary>
    public class PoseReport
    {
        /// <summary>Whether it worked. When false, nothing was changed.</summary>
        public bool ok;
        /// <summary>Why it failed.</summary>
        public string error;
        /// <summary>The object or Hand Data asset.</summary>
        public string target;
        /// <summary>Hand shown in the picture.</summary>
        public string hand;
        /// <summary>Pose name.</summary>
        public string pose;
        /// <summary>Hand position on the object.</summary>
        public float[] position;
        /// <summary>Hand rotation on the object.</summary>
        public float[] rotation;
        /// <summary>Each finger's values.</summary>
        public Dictionary<string, object> fingers = new();
        /// <summary>Picture with all views, left to right and top to bottom in the order of <see cref="views"/>.</summary>
        public string image;
        /// <summary>The views in the picture.</summary>
        public string[] views;
        /// <summary>Things worth knowing.</summary>
        public List<string> notes = new();
    }

    /// <summary>
    /// Creates custom hand poses and edits grips from data, and answers with pictures from several sides, so an
    /// agent can look at the result and correct it. Edit mode only.
    /// </summary>
    public static class PoseAuthoring
    {
        private const int DefaultSize = 420;
        private static readonly string[] DefaultViews = { "top", "front", "right" };
        private static readonly string[] FingerNames = { "thumb", "index", "middle", "ring", "pinky" };
        internal static readonly string[] LimitFields = { "thumbFingerLimits", "indexFingerLimits", "middleFingerLimits", "ringFingerLimits", "pinkyFingerLimits" };

        #region Custom poses

        /// <summary>Shows a custom pose, and saves it when asked. Calling it again with the same name edits that pose.</summary>
        public static PoseReport Pose(PoseRequest request)
        {
            return Run(report =>
            {
                var data = HandPoseAssets.FindHandData(request.hand_data);
                if (request.save) HandPoseAssets.CheckName(request.name);
                var side = request.hand == null ? HandIdentifier.Right : ParseHand(request.hand);
                bool dynamic = request.open_fingers != null;
                if (dynamic && data.PoseSystem == HandPoseSystem.MuscleBased)
                    throw new InvalidOperationException("Muscle-based hands only take single poses here. Leave open_fingers out.");

                using var stage = new HandPoseStage(data, side);
                int start = StartingPose(data, request);
                var shape = stage.ReadPose(start, request.from_closed && data.Poses[start].Type == PoseData.PoseType.Dynamic);
                Change(stage, shape, request.fingers);
                stage.ShowShape(shape);

                report.target = data.name;
                report.hand = side.ToString();
                report.pose = request.name ?? data.Poses[start].Name;
                for (int f = 0; f < 5; f++) report.fingers[FingerNames[f]] = Describe(shape.fingers[f]);
                AddPictures(report, stage, request.views, request.size, request.folder, $"{data.name}_{report.pose}");

                if (!request.save)
                {
                    report.notes.Add("Not saved. Send the same request with save to keep it.");
                    return;
                }

                int index = Save(stage, request.name, shape, dynamic ? OpenShape(stage, start, request) : null);
                report.notes.Add($"Saved as pose {index} '{request.name}' of {data.name}, for both hands.");
            });
        }

        /// <summary>Saves a shape as a custom pose of the staged hand. With an open shape, the pose opens and closes. Returns its index.</summary>
        internal static int Save(HandPoseStage stage, string name, HandPoseShape shape, HandPoseShape open)
        {
            HandPoseAssets.CheckName(name);
            AnimationClip closedClip = null;
            AnimationClip openClip;
            if (open == null) openClip = stage.WriteClip(name, shape);
            else
            {
                openClip = stage.WriteClip(name + "_Open", open);
                closedClip = stage.WriteClip(name + "_Closed", shape);
            }

            return HandPoseAssets.Save(stage.Data, name, openClip, closedClip);
        }

        private static HandPoseShape OpenShape(HandPoseStage stage, int start, PoseRequest request)
        {
            var open = stage.ReadPose(start, false);
            Change(stage, open, request.open_fingers);
            return open;
        }

        private static int StartingPose(HandData data, PoseRequest request)
        {
            if (request.from != null) return HandPoseAssets.IndexOf(data, request.from);
            int existing = request.name == null ? -1 : Array.FindIndex(data.Poses, p => string.Equals(p.Name, request.name, StringComparison.OrdinalIgnoreCase));
            return Mathf.Max(0, existing);
        }

        private static void Change(HandPoseStage stage, HandPoseShape shape, Dictionary<string, FingerChange> changes)
        {
            foreach (var (f, change) in Ordered(changes))
            {
                if (change.curl.HasValue) shape.fingers[f] = stage.Model().Curled(f, change.curl.Value);
                var joints = shape.fingers[f].joints;
                joints[0].bend = change.knuckle ?? joints[0].bend;
                joints[1].bend = change.middle ?? joints[1].bend;
                joints[2].bend = change.tip ?? joints[2].bend;
                joints[0].side = change.spread ?? joints[0].side;
                joints[0].twist = change.twist ?? joints[0].twist;
                if (change.joints == null) continue;

                if (change.joints.Length > joints.Length) throw new ArgumentException("A finger has at most three joints.");
                for (int j = 0; j < change.joints.Length; j++)
                {
                    if (change.joints[j] == null || change.joints[j].Length != 3) throw new ArgumentException("Each joint is three numbers: [bend, side, twist].");
                    joints[j].bend = change.joints[j][0];
                    joints[j].side = change.joints[j][1];
                    joints[j].twist = change.joints[j][2];
                }
            }
        }

        private static object Describe(FingerShape finger) => new { joints = Array.ConvertAll(finger.joints, joint => new[] { Degrees(joint.bend), Degrees(joint.side), Degrees(joint.twist) }) };

        private static float Degrees(float angle) => Mathf.Round(angle * 10f) / 10f;

        #endregion

        #region Grips

        /// <summary>Changes how a hand holds an object, and reports where each finger ends up.</summary>
        public static PoseReport Grip(GripRequest request)
        {
            return Run(report =>
            {
                var constrainer = FindConstrainer(request.target);
                var data = HandPoseAssets.FindHandData();
                var side = ParseHand(request.hand);
                var serialized = new SerializedObject(constrainer);
                var grip = GripProperties.Find(serialized, side, request.point, report.notes);

                if (request.pose != null) grip.Limits.FindPropertyRelative("targetPoseIndex").intValue = HandPoseAssets.IndexOf(data, request.pose);
                MoveHand(grip, request);
                foreach (var (f, limit) in Ordered(request.fingers)) SetLimit(grip.Finger(f), limit);
                serialized.ApplyModifiedProperties();

                using var stage = new HandPoseStage(data, side);
                int pose = grip.Limits.FindPropertyRelative("targetPoseIndex").intValue;
                if (pose >= data.Poses.Length) throw new InvalidOperationException($"The grip uses pose {pose}, but '{data.name}' has {data.Poses.Length}. Name a pose.");

                var contacts = Contacts(stage, constrainer, grip.Positioning, pose, out string missing);
                if (request.fit)
                {
                    if (contacts == null) throw new InvalidOperationException(missing);
                    ApplyFit(grip, contacts);
                    serialized.ApplyModifiedProperties();
                }

                if (request.mirror) grip.MirrorTo(GripProperties.Other(serialized, side, request.point));
                serialized.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(constrainer.gameObject.scene);

                report.target = PlaytestTargets.PathOf(constrainer.transform);
                report.hand = side.ToString();
                report.pose = data.Poses[pose].Name;
                report.position = ToArray(grip.Positioning.positionOffset);
                report.rotation = ToArray(grip.Positioning.rotationOffset);
                if (contacts == null) report.notes.Add(missing);
                for (int f = 0; f < 5; f++) report.fingers[FingerNames[f]] = Describe(grip.Finger(f), contacts == null ? (FingerFitResult?)null : contacts[f]);
                if (request.views != null && request.views.Length == 0) return;

                stage.HoldObject(constrainer, grip.Positioning);
                stage.ShowPose(pose, grip.Curls(1f));
                AddPictures(report, stage, request.views, request.size, request.folder, $"{constrainer.name}_{side}");
            });
        }

        /// <summary>Lists the poses of a hand and, for an object, how each hand holds it.</summary>
        public static PoseReport Describe(string target, string handData = null)
        {
            return Run(report =>
            {
                var data = HandPoseAssets.FindHandData(handData);
                report.target = data.name;
                report.notes.Add($"Poses of {data.name}: {string.Join(", ", HandPoseAssets.NamesOf(data))}.");
                if (string.IsNullOrEmpty(target)) return;

                var constrainer = FindConstrainer(target);
                report.target = PlaytestTargets.PathOf(constrainer.transform);
                report.notes.Add($"Hand mode: {constrainer.ConstraintType}.");
                for (int i = 0; i < constrainer.GrabPoints.Count; i++) report.notes.Add($"Grab point {i}: {constrainer.GrabPoints[i].pointName}.");
            });
        }

        /// <summary>Finds where each finger touches the object at a grip. Null with a reason when it cannot be measured.</summary>
        internal static FingerFitResult[] Contacts(HandPoseStage stage, PoseConstrainer constrainer, HandPositioning grip, int pose, out string missing)
        {
            missing = null;
            if (stage.Data.Poses[pose].Type == PoseData.PoseType.Static)
            {
                missing = "This pose holds the fingers still, so there is nothing to fit.";
                return null;
            }

            var arcs = stage.BakeArcs(pose);
            if (arcs == null)
            {
                missing = "The hand prefab has no Hand Finger Rig, so finger contact is unknown. Run Shababeek > Add Finger Rigs To All Hands.";
                return null;
            }

            var contacts = Contacts(arcs, constrainer, grip);
            if (contacts == null) missing = "The object has no solid collider, so finger contact is unknown.";
            return contacts;
        }

        /// <summary>Finds where each finger touches the object along its baked arc. Null when the object has no solid collider.</summary>
        internal static FingerFitResult[] Contacts(FingerArcs arcs, PoseConstrainer constrainer, HandPositioning grip)
        {
            var colliders = new List<Collider>();
            foreach (var collider in constrainer.GetComponentsInChildren<Collider>(true))
                if (!collider.isTrigger && !collider.GetComponentInParent<HandPoseController>(true)) colliders.Add(collider);
            if (colliders.Count == 0) return null;

            Physics.SyncTransforms();
            var frame = constrainer.ConstraintTransform;
            var hand = Matrix4x4.TRS(frame.TransformPoint(grip.positionOffset), frame.rotation * Quaternion.Euler(grip.rotationOffset), Vector3.one);
            return PoseFitSolver.Fit(arcs, hand, colliders);
        }

        /// <summary>Limits each finger that touches the object to its contact. Returns how many do.</summary>
        internal static int ApplyFit(GripProperties grip, FingerFitResult[] contacts)
        {
            int touching = 0;
            for (int f = 0; f < 5; f++)
            {
                if (!contacts[f].hit) continue;
                touching++;
                var finger = grip.Finger(f);
                var min = finger.FindPropertyRelative("min");
                var max = finger.FindPropertyRelative("max");
                switch (FingerConstraintDrawer.ResolveMode(finger))
                {
                    case FingerConstraintMode.Fixed:
                        min.floatValue = contacts[f].curl;
                        break;
                    case FingerConstraintMode.Free:
                        FingerConstraintDrawer.WriteMode(finger, FingerConstraintMode.Range);
                        min.floatValue = 0f;
                        max.floatValue = contacts[f].curl;
                        break;
                    default:
                        max.floatValue = contacts[f].curl;
                        min.floatValue = Mathf.Min(min.floatValue, contacts[f].curl);
                        break;
                }
            }

            return touching;
        }

        private static PoseConstrainer FindConstrainer(string target)
        {
            var found = SceneLookup.Find(target);
            var constrainer = found.GetComponentInParent<PoseConstrainer>(true);
            return constrainer ? constrainer : throw new InvalidOperationException($"'{found.name}' has no Pose Constrainer. Make it grabbable first.");
        }

        private static void MoveHand(GripProperties grip, GripRequest request)
        {
            var positioning = grip.Positioning;
            positioning.positionOffset = ToVector(request.position, positioning.positionOffset) + ToVector(request.move, Vector3.zero);
            positioning.rotationOffset = (Quaternion.Euler(ToVector(request.rotation, positioning.rotationOffset)) * Quaternion.Euler(ToVector(request.turn, Vector3.zero))).eulerAngles;
            grip.Positioning = positioning;
        }

        private static void SetLimit(SerializedProperty finger, FingerLimit limit)
        {
            var min = finger.FindPropertyRelative("min");
            var max = finger.FindPropertyRelative("max");
            if (limit.free) FingerConstraintDrawer.WriteMode(finger, FingerConstraintMode.Free);
            else if (limit.value.HasValue)
            {
                FingerConstraintDrawer.WriteMode(finger, FingerConstraintMode.Fixed);
                min.floatValue = Mathf.Clamp01(limit.value.Value);
            }
            else if (limit.min.HasValue || limit.max.HasValue)
            {
                bool hadRange = FingerConstraintDrawer.ResolveMode(finger) == FingerConstraintMode.Range;
                float low = Mathf.Clamp01(limit.min ?? (hadRange ? min.floatValue : 0f));
                float high = Mathf.Clamp01(limit.max ?? (hadRange ? max.floatValue : 1f));
                if (low > high) throw new ArgumentException($"A finger's min ({low}) is above its max ({high}).");
                FingerConstraintDrawer.WriteMode(finger, FingerConstraintMode.Range);
                min.floatValue = low;
                max.floatValue = high;
            }
        }

        private static object Describe(SerializedProperty finger, FingerFitResult? contact)
        {
            var mode = FingerConstraintDrawer.ResolveMode(finger);
            float min = finger.FindPropertyRelative("min").floatValue;
            float max = finger.FindPropertyRelative("max").floatValue;
            float closed = mode == FingerConstraintMode.Fixed ? min : mode == FingerConstraintMode.Range ? max : 1f;
            return new
            {
                mode = mode.ToString(),
                open = mode == FingerConstraintMode.Free ? 0f : min,
                closed,
                contact = contact == null ? "unknown" : ContactText(contact.Value, closed)
            };
        }

        internal static string ContactText(FingerFitResult contact, float closed)
        {
            if (!contact.hit) return "never reaches the object";
            float difference = closed - contact.curl;
            if (Mathf.Abs(difference) <= 0.03f) return "touches";
            string touching = contact.curl.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            return difference > 0f ? $"goes into the object, it touches at {touching}" : $"stops short, it touches at {touching}";
        }

        #endregion

        #region Shared

        private static PoseReport Run(Action<PoseReport> work)
        {
            var report = new PoseReport();
            if (Application.isPlaying)
            {
                report.error = "Leave play mode first.";
                return report;
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            try
            {
                work(report);
                report.ok = true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                report.error = exception.Message;
                if (!(exception is InvalidOperationException) && !(exception is ArgumentException)) Debug.LogException(exception);
            }

            return report;
        }

        private static void AddPictures(PoseReport report, HandPoseStage stage, string[] views, int? size, string folder, string fileName)
        {
            report.views = views == null || views.Length == 0 ? DefaultViews : Array.ConvertAll(views, view => view.ToLowerInvariant());
            report.image = stage.SavePictures(report.views, Mathf.Clamp(size ?? DefaultSize, 64, 1024), folder, fileName);
        }

        // "all" comes first, so a request can set the whole hand and then single fingers.
        private static List<(int finger, T change)> Ordered<T>(Dictionary<string, T> changes)
        {
            var ordered = new List<(int, T)>();
            if (changes == null) return ordered;

            foreach (var change in changes)
            {
                string name = change.Key.ToLowerInvariant();
                int finger = Array.IndexOf(FingerNames, name);
                if (name == "all")
                    for (int f = 0; f < 5; f++) ordered.Insert(f, (f, change.Value));
                else if (finger >= 0) ordered.Add((finger, change.Value));
                else throw new ArgumentException($"Unknown finger '{change.Key}'. Use thumb, index, middle, ring, pinky or all.");
            }

            return ordered;
        }

        private static HandIdentifier ParseHand(string hand)
        {
            if (string.Equals(hand, "left", StringComparison.OrdinalIgnoreCase)) return HandIdentifier.Left;
            if (string.Equals(hand, "right", StringComparison.OrdinalIgnoreCase)) return HandIdentifier.Right;
            throw new ArgumentException($"hand must be left or right, not '{hand}'.");
        }

        private static Vector3 ToVector(float[] values, Vector3 fallback)
        {
            if (values == null || values.Length == 0) return fallback;
            return values.Length == 3 ? new Vector3(values[0], values[1], values[2]) : throw new ArgumentException("A position or rotation needs three numbers.");
        }

        private static float[] ToArray(Vector3 value) => new[] { Round(value.x), Round(value.y), Round(value.z) };

        private static float Round(float value) => Mathf.Round(value * 10000f) / 10000f;

        #endregion
    }
}
