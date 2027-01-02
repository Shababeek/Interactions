using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// Shared Inspector of every interactable. Draws who can grab it and how, then what the derived editor adds,
    /// then events and live state, which stay folded until they are needed.
    /// </summary>
    public abstract class InteractableBaseEditor : Editor
    {
        private static readonly string[] CommonEvents =
        {
            "onSelected", "onDeselected", "onHoverStart", "onHoverEnd", "onUseStarted", "onUseEnded",
            "onThumbPressed", "onThumbReleased", "onAPressed", "onAReleased", "onBPressed", "onBReleased"
        };

        /// <summary>One or two sentences on what this is for.</summary>
        protected virtual string Summary => "An object the player's hands can use.";

        protected virtual void OnEnable()
        {
        }

        /// <summary>Keeps live values moving while the game runs.</summary>
        public override bool RequiresConstantRepaint() => Application.isPlaying && IsOpen("Live State", true);

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawCustomHeader();
            DrawImportantSettings();
            EditorGUILayout.Space();
            DrawCustomProperties();
            EditorGUILayout.Space();
            DrawInteractionSettings();
            EditorGUILayout.Space();
            DrawEvents();
            DrawDebug();
            serializedObject.ApplyModifiedProperties();
        }

        /// <summary>Draws the summary at the top.</summary>
        protected virtual void DrawCustomHeader() => EditorGUILayout.LabelField(Summary, EditorStyles.wordWrappedMiniLabel);

        /// <summary>Draws tools that belong above all settings, such as a Scene view edit button.</summary>
        protected virtual void DrawImportantSettings()
        {
        }

        /// <summary>Draws the settings of the derived interactable.</summary>
        protected virtual void DrawCustomProperties()
        {
        }

        /// <summary>Draws who can grab it and with which button.</summary>
        protected virtual void DrawInteractionSettings()
        {
            EditorGUILayout.LabelField("Grabbing", EditorStyles.boldLabel);
            SafePropertyField(serializedObject.FindProperty("interactionHand"), "Hands", "Which hands can use it.");
            SafePropertyField(serializedObject.FindProperty("selectionButton"), "Button", "The button that grabs it.");
            SafePropertyField(serializedObject.FindProperty("layerBehavior"), "Layers", "Whether the object and its children get the interactable layer.");
        }

        /// <summary>Draws the events, folded, with the number that are connected.</summary>
        protected virtual void DrawEvents()
        {
            int connected = ConnectedEvents();
            if (!Fold("Events", connected == 0 ? "Events" : $"Events ({connected} connected)", false)) return;
            EditorGUI.indentLevel++;
            DrawCustomEvents();
            foreach (string field in CommonEvents) SafePropertyField(serializedObject.FindProperty(field), ObjectNames.NicifyVariableName(field));
            EditorGUI.indentLevel--;
        }

        /// <summary>Draws the events of the derived interactable, above the common ones.</summary>
        protected abstract void DrawCustomEvents();

        private void DrawDebug()
        {
            if (!Fold("Live State", "Live State", Application.isPlaying)) return;
            EditorGUI.indentLevel++;
            DrawCommonDebugInfo();
            DrawCustomDebugInfo();
            EditorGUI.indentLevel--;
        }

        /// <summary>Draws the state every interactable has.</summary>
        protected virtual void DrawCommonDebugInfo()
        {
            using (new EditorGUI.DisabledScope(true))
            {
                SafePropertyField(serializedObject.FindProperty("currentState"), "State");
                SafePropertyField(serializedObject.FindProperty("isSelected"), "Held");
                SafePropertyField(serializedObject.FindProperty("currentInteractor"), "Hand");
            }
        }

        /// <summary>Draws the state of the derived interactable.</summary>
        protected virtual void DrawCustomDebugInfo()
        {
        }

        /// <summary>Draws a haptic toggle with its settings for interactables that click from step to step.</summary>
        protected void DrawStepHaptics()
        {
            EditorGUILayout.Space();
            var enabled = serializedObject.FindProperty("hapticOnStep");
            EditorGUILayout.PropertyField(enabled, new GUIContent("Haptic On Step", "Vibrates the hand on each step."));
            if (!enabled.boolValue) return;
            EditorGUI.indentLevel++;
            var pattern = serializedObject.FindProperty("hapticPattern");
            EditorGUILayout.PropertyField(pattern, new GUIContent("Pattern", "Optional. Without one it plays a single pulse."));
            if (!pattern.objectReferenceValue)
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("hapticAmplitude"), new GUIContent("Strength"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("hapticDuration"), new GUIContent("Seconds"));
            }

            EditorGUI.indentLevel--;
        }

        /// <summary>Draws a property when it exists.</summary>
        protected void SafePropertyField(SerializedProperty property, string label, string tooltip = null)
        {
            SafePropertyField(property, new GUIContent(label, tooltip ?? property?.tooltip));
        }

        /// <summary>Draws a property when it exists.</summary>
        protected void SafePropertyField(SerializedProperty property, GUIContent content)
        {
            if (property != null) EditorGUILayout.PropertyField(property, content);
        }

        private int ConnectedEvents()
        {
            int connected = 0;
            var property = serializedObject.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                var calls = property.FindPropertyRelative("m_PersistentCalls.m_Calls");
                if (calls != null && calls.isArray && calls.arraySize > 0) connected++;
            }

            return connected;
        }

        private bool IsOpen(string key, bool byDefault) => SessionState.GetBool($"{GetType().Name}.{key}", byDefault);

        // Remembered per kind of interactable until Unity closes, so selecting another object keeps it open.
        private bool Fold(string key, string label, bool byDefault)
        {
            bool open = IsOpen(key, byDefault);
            bool now = EditorGUILayout.Foldout(open, label, true);
            if (now != open) SessionState.SetBool($"{GetType().Name}.{key}", now);
            return now;
        }
    }
}
