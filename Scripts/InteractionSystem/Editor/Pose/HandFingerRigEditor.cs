using Shababeek.Interactions.Animations;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    [CustomEditor(typeof(HandFingerRig))]
    public class HandFingerRigEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var rig = (HandFingerRig)target;

            EditorGUILayout.Space();
            if (!rig.IsValid)
            {
                EditorGUILayout.HelpBox(
                    "Finger references are incomplete. Find Fingers reads them from the humanoid avatar or the finger masks. You can also assign them by hand.",
                    MessageType.Warning);
            }

            if (GUILayout.Button("Find Fingers"))
            {
                AutoPopulate(rig);
            }
        }

        private static void AutoPopulate(HandFingerRig rig)
        {
            Undo.RecordObject(rig, "Auto-Populate Finger Rig");
            if (HandFingerRigSetup.Populate(rig, null, out string message))
            {
                EditorUtility.SetDirty(rig);
                Debug.Log($"[HandFingerRig] {message}", rig);
                return;
            }

            EditorUtility.DisplayDialog("Auto-Populate Failed", message, "OK");
        }
    }
}
