using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Inspector of a hand's data: prefabs, finger masks and the list of poses.</summary>
    [CustomEditor(typeof(HandData))]
    public class HandDataEditor : Editor
    {
        private static readonly string[] MaskFields = { "thumb", "index", "middle", "ring", "pinky" };

        private HandData _data;
        private bool _showMasks;

        private void OnEnable() => _data = (HandData)target;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            bool muscleBased = _data.PoseSystem == HandPoseSystem.MuscleBased;

            EditorGUILayout.PropertyField(serializedObject.FindProperty("description"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("previewSprite"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("poseSystem"));

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Hand Prefabs", EditorStyles.boldLabel);
            DrawPrefab("leftHandPrefab", "Left", muscleBased);
            DrawPrefab("rightHandPrefab", "Right", muscleBased);

            if (!muscleBased) DrawMasks();
            DrawPoses(muscleBased);

            if (serializedObject.ApplyModifiedProperties()) _data.InvalidatePoseCache();
        }

        private void DrawPrefab(string field, string label, bool muscleBased)
        {
            var property = serializedObject.FindProperty(field);
            EditorGUILayout.PropertyField(property, new GUIContent(label, "Prefab with a Hand Pose Controller."));
            var hand = property.objectReferenceValue as HandPoseController;
            if (!hand) return;

            var animator = hand.GetComponentInChildren<Animator>(true);
            if (!animator) EditorGUILayout.HelpBox($"'{hand.name}' has no Animator.", MessageType.Error);
            else if (muscleBased && (!animator.avatar || !animator.avatar.isHuman))
                EditorGUILayout.HelpBox($"'{hand.name}' has no humanoid avatar, which the Muscle Based system needs.", MessageType.Error);

            if (hand.HandData != _data && GUILayout.Button($"Make '{hand.name}' use this Hand Data"))
            {
                Undo.RecordObject(hand, "Assign Hand Data");
                hand.HandData = _data;
                EditorUtility.SetDirty(hand);
            }

            if (hand.GetComponentInChildren<HandFingerRig>(true)) return;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.HelpBox("No Hand Finger Rig. Fit Fingers needs one.", MessageType.Info);
            if (GUILayout.Button("Add", GUILayout.Width(50f), GUILayout.Height(38f)) && !HandFingerRigSetup.AddToPrefab(hand, _data, out string message))
                EditorUtility.DisplayDialog("Add Finger Rig", message, "OK");
            EditorGUILayout.EndHorizontal();
        }

        private void DrawMasks()
        {
            EditorGUILayout.Space();
            _showMasks = EditorGUILayout.Foldout(_showMasks, "Finger Masks", true);
            if (!_showMasks) return;
            EditorGUI.indentLevel++;
            var masks = serializedObject.FindProperty("handAvatarMaskContainer");
            foreach (string finger in MaskFields) EditorGUILayout.PropertyField(masks.FindPropertyRelative(finger));
            EditorGUI.indentLevel--;
        }

        private void DrawPoses(bool muscleBased)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Default Pose", EditorStyles.boldLabel);
            if (muscleBased) EditorGUILayout.LabelField("Leave both empty for a built-in open hand and fist.", EditorStyles.miniLabel);
            var defaultPose = serializedObject.FindProperty("defaultPose");
            EditorGUILayout.PropertyField(defaultPose.FindPropertyRelative("open"), new GUIContent("Open Clip"));
            EditorGUILayout.PropertyField(defaultPose.FindPropertyRelative("closed"), new GUIContent("Closed Clip"));

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Custom Poses", EditorStyles.boldLabel);
            var poses = serializedObject.FindProperty("poses");
            for (int i = 0; i < poses.arraySize; i++)
                if (!DrawCustomPose(poses, i)) return;

            if (GUILayout.Button("New Pose In Pose Studio", GUILayout.Height(24f))) HandPoseStudioWindow.Open(_data, 0, HandIdentifier.Right);
            if (GUILayout.Button("Add Pose From Clips")) AddFromClips(poses);
        }

        private bool DrawCustomPose(SerializedProperty poses, int index)
        {
            var pose = poses.GetArrayElementAtIndex(index);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.PropertyField(pose, GUIContent.none);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            int place = PlaceOf(pose);
            using (new EditorGUI.DisabledScope(place < 0))
                if (GUILayout.Button("Edit In Pose Studio", EditorStyles.miniButton, GUILayout.Width(130f))) HandPoseStudioWindow.Open(_data, place, HandIdentifier.Right);
            bool remove = GUILayout.Button("Remove", EditorStyles.miniButton, GUILayout.Width(60f));
            EditorGUILayout.EndHorizontal();
            if (place < 0) EditorGUILayout.HelpBox("A clip is missing, so this pose is skipped. Poses after it count one lower.", MessageType.Warning);
            EditorGUILayout.EndVertical();

            if (!remove || !EditorUtility.DisplayDialog("Remove Pose",
                    "Objects remember their hand pose by its place in this list. Removing this one moves every later pose down by one, so objects that use those will show the wrong pose.",
                    "Remove", "Cancel")) return true;

            poses.DeleteArrayElementAtIndex(index);
            serializedObject.ApplyModifiedProperties();
            _data.InvalidatePoseCache();
            GUIUtility.ExitGUI();
            return false;
        }

        private int PlaceOf(SerializedProperty pose)
        {
            var clip = pose.FindPropertyRelative("open").objectReferenceValue;
            string name = pose.FindPropertyRelative("name").stringValue;
            return clip ? System.Array.FindIndex(_data.Poses, p => p.OpenAnimationClip == clip && (string.IsNullOrEmpty(name) || p.Name == name)) : -1;
        }

        private static void AddFromClips(SerializedProperty poses)
        {
            int index = poses.arraySize;
            poses.InsertArrayElementAtIndex(index);
            var pose = poses.GetArrayElementAtIndex(index);
            pose.FindPropertyRelative("name").stringValue = $"Pose {index + 1}";
            pose.FindPropertyRelative("open").objectReferenceValue = null;
            pose.FindPropertyRelative("closed").objectReferenceValue = null;
            pose.FindPropertyRelative("type").intValue = (int)PoseData.PoseType.Static;
        }
    }
}
