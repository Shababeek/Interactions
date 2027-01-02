using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Inspector of a hand: pick a pose, try the fingers, and open the Pose Studio.</summary>
    [CustomEditor(typeof(HandPoseController))]
    public class HandAnimationControllerEditor : Editor
    {
        private HandPoseController _hand;

        private void OnEnable()
        {
            _hand = (HandPoseController)target;
            if (_hand.HandData && !EditorUtility.IsPersistent(_hand)) _hand.Initialize();
            EditorApplication.update += EvaluateInEditMode;
        }

        private void OnDisable() => EditorApplication.update -= EvaluateInEditMode;

        private void EvaluateInEditMode()
        {
            if (Application.isPlaying || !_hand || !_hand.HandData || EditorUtility.IsPersistent(_hand)) return;
            if (_hand.Graph.IsValid()) _hand.UpdateGraphVariables();
            else _hand.Initialize();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("handData"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("hand"));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                if (_hand.HandData && !EditorUtility.IsPersistent(_hand)) _hand.Initialize();
            }

            if (!_hand.HandData)
            {
                EditorGUILayout.HelpBox("Assign a Hand Data asset. It holds the hand's poses.", MessageType.Warning);
                serializedObject.ApplyModifiedProperties();
                return;
            }

            DrawPose();
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            if (GUILayout.Button("Open Pose Studio")) HandPoseStudioWindow.Open(_hand.HandData, _hand.CurrentPoseIndex, _hand.Hand);
            if (!_hand.GetComponentInChildren<HandFingerRig>(true))
                EditorGUILayout.HelpBox("This hand has no Hand Finger Rig, so Fit Fingers cannot work with it. Use Shababeek > Add Finger Rigs To All Hands.", MessageType.Info);
        }

        private void DrawPose()
        {
            EditorGUILayout.Space();
            var pose = serializedObject.FindProperty("currentPoseIndex");
            string[] names = HandPoseAssets.NamesOf(_hand.HandData);
            pose.intValue = EditorGUILayout.Popup("Pose", Mathf.Clamp(pose.intValue, 0, Mathf.Max(0, names.Length - 1)), names);
            if (names.Length == 0 || _hand.HandData.Poses[pose.intValue].Type == PoseData.PoseType.Static) return;

            var fingers = serializedObject.FindProperty("fingers");
            for (int f = 0; f < fingers.arraySize; f++)
                EditorGUILayout.Slider(fingers.GetArrayElementAtIndex(f), 0f, 1f, ((FingerName)f).ToString());
        }
    }
}
