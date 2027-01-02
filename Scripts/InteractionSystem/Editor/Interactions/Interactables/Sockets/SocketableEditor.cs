using UnityEngine;
using UnityEditor;

namespace Shababeek.Interactions.Editors
{
    [CustomEditor(typeof(Socketable))]
    [CanEditMultipleObjects]
    public class SocketableEditor : Editor
    {
        private SerializedProperty shouldReturnToParentProp;
        private SerializedProperty useSmoothReturnProp;
        private SerializedProperty returnDurationProp;

        private SerializedProperty indicatorProp;

        private SerializedProperty onSocketedProp;
        private SerializedProperty debugKeyProp;
        private SerializedProperty detectionRadiusProp;
        private SerializedProperty detectionOffsetProp;
        private SerializedProperty socketLayerMaskProp;
        private SerializedProperty socketableMaskProp;

        private SerializedProperty socketProp;
        private SerializedProperty isSocketedProp;
        
        private Socketable socketable;

        private void OnEnable()
        {
            socketable = (Socketable)target;

            shouldReturnToParentProp = serializedObject.FindProperty("shouldReturnToLastSocket");
            useSmoothReturnProp = serializedObject.FindProperty("useSmoothReturn");
            returnDurationProp = serializedObject.FindProperty("returnDuration");
            indicatorProp = serializedObject.FindProperty("indicator");

            onSocketedProp = serializedObject.FindProperty("onSocketed");
            debugKeyProp = serializedObject.FindProperty("debugKey");
            detectionRadiusProp = serializedObject.FindProperty("detectionRadius");
            detectionOffsetProp = serializedObject.FindProperty("detectionOffset");
            socketLayerMaskProp = serializedObject.FindProperty("socketLayerMask");
            socketableMaskProp = serializedObject.FindProperty("socketableMask");

            socketProp = serializedObject.FindProperty("socket");
            isSocketedProp = serializedObject.FindProperty("isSocketed");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            
            EditorGUILayout.LabelField("Basic Settings", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(shouldReturnToParentProp,
                new GUIContent("Return To Last Socket",
                    "When let go away from a socket, it goes back to the last one it was in"));
            if (shouldReturnToParentProp.boolValue)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(useSmoothReturnProp,
                    new GUIContent("Use Smooth Return",
                        "If true, the object will smoothly animate back to its original position"));

                if (useSmoothReturnProp.boolValue)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(returnDurationProp,
                        new GUIContent("Return Duration", "Duration of the smooth return animation in seconds"));
                    EditorGUI.indentLevel--;
                }

                EditorGUI.indentLevel--;
            }
            
            EditorGUILayout.LabelField("Socket Settings", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(indicatorProp,
                new GUIContent("Indicator", "Visual indicator to show socket position"));
            EditorGUILayout.Space();
            
            EditorGUILayout.LabelField("Socket Detection", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(detectionRadiusProp,
                new GUIContent("Detection Radius", "Radius of the detection sphere for finding nearby sockets"));
            EditorGUILayout.PropertyField(detectionOffsetProp,
                new GUIContent("Detection Offset", "Local space offset for the detection sphere center"));
            EditorGUILayout.PropertyField(socketLayerMaskProp,
                new GUIContent("Socket Layer Mask", "Physics layers scanned during socket detection. Narrows the OverlapSphere query before category matching."));
            EditorGUILayout.PropertyField(socketableMaskProp,
                new GUIContent("Socketable Mask", "Categories this socketable belongs to. Matched against each socket's accepted mask via bitwise AND."));
            EditorGUILayout.Space();

            EditorGUILayout.LabelField("Events", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(onSocketedProp,
                new GUIContent("On Socketed", "Event triggered when object is socketed"));
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Debug Settings", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(debugKeyProp,
                new GUIContent("Debug Key", "Keyboard key to manually trigger socket/unsocket for debugging"));

            EditorGUILayout.LabelField("Status (Read-only)", EditorStyles.boldLabel);
            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.PropertyField(socketProp, new GUIContent("Current Socket", "Currently detected socket"));
            EditorGUILayout.PropertyField(isSocketedProp,
                new GUIContent("Is Socketed", "Whether the object is currently socketed"));
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.Space();
            DrawDebugSection();
            EditorGUILayout.Space();
            serializedObject.ApplyModifiedProperties();
        }
        

        private void DrawDebugSection()
        {
            if (!Application.isPlaying) return;
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Return", "Puts it back in its last socket at once."))) socketable.ForceReturn();
            if (GUILayout.Button(new GUIContent("Return Smoothly", "Moves it back to its last socket."))) socketable.ForceReturnWithTween();
            EditorGUILayout.EndHorizontal();
            if (socketable.IsReturning) EditorGUILayout.LabelField("Returning", EditorStyles.miniLabel);
        }

        private void OnSceneGUI()
        {
            var center = socketable.transform.TransformPoint(detectionOffsetProp.vector3Value);
            Handles.color = new Color(0.3f, 0.9f, 1f);
            EditorGUI.BeginChangeCheck();
            float radius = Handles.RadiusHandle(Quaternion.identity, center, detectionRadiusProp.floatValue);
            if (!EditorGUI.EndChangeCheck()) return;
            serializedObject.Update();
            detectionRadiusProp.floatValue = Mathf.Max(0.01f, radius);
            serializedObject.ApplyModifiedProperties();
        }
    }
}
