using System;
using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Animations.Constraints;
using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// Inspector and Scene view tools for how hands hold an object: pick a hand, place it, choose its pose, and
    /// limit the fingers by hand or by fitting them to the surface.
    /// </summary>
    [CustomEditor(typeof(PoseConstrainer))]
    public class PoseConstrainerEditor : Editor
    {
        private const int ArcSamples = 24;
        private const float PreviewSpeed = 0.6f;
        private const double PictureDelay = 0.15;
        private const int PictureSize = 200;
        private static readonly string[] HandLabels = { "Left Hand", "Right Hand" };
        private static readonly string[] PictureViews = { "top", "front", "right" };
        private static readonly string[] FingerNames = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

        private PoseConstrainer _constrainer;
        private SerializedProperty _mode;
        private SerializedProperty _grabPoints;
        private SerializedProperty _smoothTransitions;
        private SerializedProperty _transitionSpeed;

        private HandData _data;
        private HandIdentifier _hand = HandIdentifier.None;
        private int _point = -1;

        private HandPoseController _preview;
        private Transform _previewWrapper;
        private FingerArcs _arcs;
        private int _arcsPose = -1;
        private bool _hasRig;
        private FingerFitResult[] _contacts;
        private float _closing = 1f;
        private bool _playing;
        private double _lastTick;

        private HandPoseStage _stage;
        private Texture2D _pictures;
        private double _picturesDue = -1;

        private static bool ShowPictures
        {
            get => EditorPrefs.GetBool("Shababeek.PoseConstrainer.Pictures", true);
            set => EditorPrefs.SetBool("Shababeek.PoseConstrainer.Pictures", value);
        }

        private bool UsesPoints => _mode.intValue == (int)HandConstrainType.MultiPoint;
        private bool HasPoint => _point >= 0 && _point < _grabPoints.arraySize;
        private bool IsEditing => _preview && _hand != HandIdentifier.None;

        #region Lifecycle

        private void OnEnable()
        {
            _constrainer = (PoseConstrainer)target;
            _mode = serializedObject.FindProperty("constraintType");
            _grabPoints = serializedObject.FindProperty("grabPoints");
            _smoothTransitions = serializedObject.FindProperty("useSmoothTransitions");
            _transitionSpeed = serializedObject.FindProperty("transitionSpeed");

            var config = HandPoseAssets.FindConfig();
            _data = config ? config.HandData : null;

            EditorApplication.update += Tick;
            Undo.undoRedoPerformed += OnUndo;
            // OnDisable comes too late for these: the preview hand would already be saved into the scene or prefab.
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            PrefabStage.prefabStageClosing += OnPrefabStageClosing;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            Undo.undoRedoPerformed -= OnUndo;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            PrefabStage.prefabStageClosing -= OnPrefabStageClosing;
            StopEditing();
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) StopEditing();
        }

        private void OnPrefabStageClosing(PrefabStage stage) => StopEditing();

        private void OnUndo()
        {
            if (!IsEditing) return;
            serializedObject.Update();
            if (UsesPoints && !HasPoint) StopEditing();
            else OnGripChanged();
            Repaint();
        }

        private void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            float passed = (float)(now - _lastTick);
            _lastTick = now;
            if (!IsEditing) return;

            if (_playing)
            {
                _closing = Mathf.PingPong((float)now * PreviewSpeed, 1f);
                ShowFingers();
                Repaint();
            }

            if (_picturesDue < 0 || now < _picturesDue || passed < 0f) return;
            _picturesDue = -1;
            TakePictures();
            Repaint();
        }

        #endregion

        #region Inspector

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawMode();

            bool usesPose = _mode.intValue == (int)HandConstrainType.Constrained || UsesPoints;
            if (!usesPose) StopEditing();
            else if (!_data) EditorGUILayout.HelpBox("The Config has no Hand Data, so there is no hand to show. Assign one on the Config.", MessageType.Warning);
            else
            {
                if (UsesPoints) DrawPoints();
                if (!UsesPoints || HasPoint) DrawHand();
            }

            DrawTransition();
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawMode()
        {
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(_mode, new GUIContent("Hand Mode", "What the hand does while it holds this object."));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                StopEditing();
                _point = UsesPoints && _grabPoints.arraySize > 0 ? 0 : -1;
            }

            EditorGUILayout.LabelField(Explain((HandConstrainType)_mode.intValue), EditorStyles.wordWrappedMiniLabel);
        }

        private static string Explain(HandConstrainType mode)
        {
            switch (mode)
            {
                case HandConstrainType.HideHand: return "The hand disappears while it holds the object.";
                case HandConstrainType.FreeHand: return "The hand keeps following the player's fingers.";
                case HandConstrainType.MultiPoint: return "The object has several grips. The one nearest the hand is used.";
                default: return "The hand snaps to one grip.";
            }
        }

        private void DrawPoints()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Grab Points", EditorStyles.boldLabel);
            if (_grabPoints.arraySize == 0) EditorGUILayout.HelpBox("Add a grab point. It starts with the grip this object already has.", MessageType.Info);

            for (int i = 0; i < _grabPoints.arraySize; i++)
            {
                EditorGUILayout.BeginHorizontal();
                bool selected = GUILayout.Toggle(_point == i, GUIContent.none, EditorStyles.radioButton, GUILayout.Width(18f));
                if (selected && _point != i) SelectPoint(i);
                EditorGUILayout.PropertyField(_grabPoints.GetArrayElementAtIndex(i).FindPropertyRelative("pointName"), GUIContent.none);
                bool remove = GUILayout.Button(new GUIContent("-", "Remove this grab point"), EditorStyles.miniButton, GUILayout.Width(24f));
                EditorGUILayout.EndHorizontal();
                if (!remove) continue;
                StopEditing();
                _grabPoints.DeleteArrayElementAtIndex(i);
                _point = Mathf.Min(_point, _grabPoints.arraySize - 1);
                break;
            }

            if (GUILayout.Button("Add Grab Point"))
            {
                int added = GripProperties.AddPoint(serializedObject, null);
                serializedObject.ApplyModifiedProperties();
                SelectPoint(added);
            }

            if (!HasPoint) return;
            var point = _grabPoints.GetArrayElementAtIndex(_point);
            EditorGUILayout.PropertyField(point.FindPropertyRelative("localPosition"), new GUIContent("Point Position", "Where the point is on the object. Only used to find the nearest one."));
            EditorGUILayout.PropertyField(point.FindPropertyRelative("localRotation"), new GUIContent("Point Rotation"));
        }

        private void DrawHand()
        {
            EditorGUILayout.Space();
            int current = _hand == HandIdentifier.Left ? 0 : _hand == HandIdentifier.Right ? 1 : -1;
            int chosen = GUILayout.Toolbar(current, HandLabels, GUILayout.Height(24f));
            if (chosen != current) Edit(chosen == 0 ? HandIdentifier.Left : HandIdentifier.Right);
            if (!IsEditing)
            {
                EditorGUILayout.LabelField("Choose a hand to place it on the object.", EditorStyles.centeredGreyMiniLabel);
                return;
            }

            var grip = Grip();
            EditorGUI.BeginChangeCheck();
            DrawPose(grip);
            DrawPlace(grip);
            bool changed = EditorGUI.EndChangeCheck();
            changed |= DrawActions(grip);

            EditorGUI.BeginChangeCheck();
            DrawFingers(grip);
            changed |= EditorGUI.EndChangeCheck();
            if (changed)
            {
                serializedObject.ApplyModifiedProperties();
                OnGripChanged();
            }

            DrawPreviewControls();
            DrawPictures();
            if (GUILayout.Button("Done")) StopEditing();
        }

        private void DrawPose(GripProperties grip)
        {
            var index = grip.Limits.FindPropertyRelative("targetPoseIndex");
            string[] names = HandPoseAssets.NamesOf(_data);
            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            int pose = EditorGUILayout.Popup("Pose", index.intValue < names.Length ? index.intValue : -1, names);
            if (EditorGUI.EndChangeCheck()) index.intValue = pose;
            if (GUILayout.Button(new GUIContent("Edit", "Opens this pose in the Pose Studio. Other objects may use it too."), EditorStyles.miniButton, GUILayout.Width(38f)))
                HandPoseStudioWindow.Open(_data, Mathf.Max(0, pose), _hand);
            if (GUILayout.Button(new GUIContent("New", "Makes a new pose in the Pose Studio."), EditorStyles.miniButton, GUILayout.Width(38f)))
                HandPoseStudioWindow.Open(_data, 0, _hand);
            EditorGUILayout.EndHorizontal();
            if (pose < 0) EditorGUILayout.HelpBox($"Pose {index.intValue} does not exist in '{_data.name}'. Choose another.", MessageType.Warning);
        }

        private static void DrawPlace(GripProperties grip)
        {
            var place = grip.Positioning;
            EditorGUI.BeginChangeCheck();
            place.positionOffset = EditorGUILayout.Vector3Field("Position", place.positionOffset);
            place.rotationOffset = EditorGUILayout.Vector3Field("Rotation", place.rotationOffset);
            if (EditorGUI.EndChangeCheck()) grip.Positioning = place;
        }

        private bool DrawActions(GripProperties grip)
        {
            bool changed = false;
            string other = _hand == HandIdentifier.Left ? "Right" : "Left";
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(_contacts == null))
            {
                if (GUILayout.Button(new GUIContent("Fit Fingers", "Closes each finger until it touches the object, and limits it there. Fingers that miss the object stay as they are.")))
                {
                    PoseAuthoring.ApplyFit(grip, _contacts);
                    changed = true;
                }
            }

            if (GUILayout.Button(new GUIContent($"Mirror From {other}", $"Replaces this grip with the {other.ToLowerInvariant()} hand's, mirrored.")))
            {
                OtherGrip().MirrorTo(grip);
                changed = true;
            }

            if (GUILayout.Button(new GUIContent($"Mirror To {other}", $"Gives the {other.ToLowerInvariant()} hand this grip, mirrored.")))
            {
                grip.MirrorTo(OtherGrip());
                changed = true;
            }

            EditorGUILayout.EndHorizontal();
            if (!_hasRig) DrawMissingRig();
            return changed;
        }

        private void DrawMissingRig()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.HelpBox("This hand has no Hand Finger Rig, so fingers cannot be fitted or dragged in the Scene view.", MessageType.Info);
            if (GUILayout.Button("Add", GUILayout.Width(50f), GUILayout.Height(38f)))
            {
                var prefab = _hand == HandIdentifier.Left ? _data.LeftHandPrefab : _data.RightHandPrefab;
                if (HandFingerRigSetup.AddToPrefab(prefab, _data, out string message)) Edit(_hand);
                else EditorUtility.DisplayDialog("Add Finger Rig", message, "OK");
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawFingers(GripProperties grip)
        {
            EditorGUILayout.Space();
            if (PoseIsStill(grip))
            {
                EditorGUILayout.LabelField("This pose holds the fingers still, so there is nothing to limit.", EditorStyles.wordWrappedMiniLabel);
                return;
            }

            float width = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 58f;
            for (int f = 0; f < 5; f++)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(grip.Finger(f), new GUIContent(FingerNames[f]));
                DrawContact(grip, f);
                EditorGUILayout.EndHorizontal();
            }

            EditorGUIUtility.labelWidth = width;
        }

        private void DrawContact(GripProperties grip, int finger)
        {
            if (_contacts == null) return;
            string text = PoseAuthoring.ContactText(_contacts[finger], grip.Curls(1f)[finger]);
            string mark = text.StartsWith("touches") ? "touches" : text.StartsWith("goes") ? "inside" : text.StartsWith("stops") ? "short" : "misses";
            var color = GUI.contentColor;
            if (mark == "touches") GUI.contentColor = new Color(0.5f, 0.9f, 0.5f);
            else if (mark == "inside") GUI.contentColor = new Color(1f, 0.6f, 0.5f);
            GUILayout.Label(new GUIContent(mark, $"When closed, the finger {text}."), EditorStyles.miniLabel, GUILayout.Width(44f));
            GUI.contentColor = color;
        }

        private void DrawPreviewControls()
        {
            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            float closing = EditorGUILayout.Slider(new GUIContent("Player Closes", "Shows the grip as the player opens and closes their own hand. Only a preview."), _closing, 0f, 1f);
            if (EditorGUI.EndChangeCheck())
            {
                _playing = false;
                _closing = closing;
                ShowFingers();
            }

            _playing = GUILayout.Toggle(_playing, "Play", EditorStyles.miniButton, GUILayout.Width(40f));
            EditorGUILayout.EndHorizontal();
        }

        private void DrawPictures()
        {
            EditorGUI.BeginChangeCheck();
            bool show = EditorGUILayout.Foldout(ShowPictures, "Top, Front, Right", true);
            if (EditorGUI.EndChangeCheck())
            {
                ShowPictures = show;
                if (show) _picturesDue = 0;
            }

            if (!show || !_pictures) return;
            var area = GUILayoutUtility.GetAspectRect((float)_pictures.width / _pictures.height);
            GUI.DrawTexture(area, _pictures, ScaleMode.ScaleToFit);
        }

        private void DrawTransition()
        {
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(_smoothTransitions, new GUIContent("Smooth Transition", "Moves the hand to the grip instead of snapping it there."));
            if (!_smoothTransitions.boolValue) return;
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(_transitionSpeed, new GUIContent("Speed"));
            if (_transitionSpeed.floatValue <= 0f) EditorGUILayout.HelpBox("The hand never arrives at a speed of 0.", MessageType.Warning);
            EditorGUI.indentLevel--;
        }

        #endregion

        #region Editing a grip

        private GripProperties Grip() => UsesPoints ? GripProperties.OfPoint(serializedObject, _point, _hand) : GripProperties.OfObject(serializedObject, _hand);

        private GripProperties OtherGrip()
        {
            var other = _hand == HandIdentifier.Left ? HandIdentifier.Right : HandIdentifier.Left;
            return UsesPoints ? GripProperties.OfPoint(serializedObject, _point, other) : GripProperties.OfObject(serializedObject, other);
        }

        private int PoseOf(GripProperties grip) => Mathf.Clamp(grip.Limits.FindPropertyRelative("targetPoseIndex").intValue, 0, _data.Poses.Length - 1);

        private bool PoseIsStill(GripProperties grip) => _data.Poses[PoseOf(grip)].Type == PoseData.PoseType.Static;

        private void SelectPoint(int index)
        {
            var hand = _hand;
            StopEditing();
            _point = index;
            if (hand != HandIdentifier.None) Edit(hand);
            SceneView.RepaintAll();
        }

        private void Edit(HandIdentifier hand)
        {
            StopEditing();
            var prefab = hand == HandIdentifier.Left ? _data.LeftHandPrefab : _data.RightHandPrefab;
            if (!prefab)
            {
                EditorUtility.DisplayDialog("Edit Hand", $"'{_data.name}' has no {hand.ToString().ToLowerInvariant()} hand prefab.", "OK");
                return;
            }

            if (_constrainer.TryGetComponent(out InteractableBase interactable)) interactable.ValidateAndCreateHierarchy();
            _hand = hand;
            CreatePreview(prefab);
            OnGripChanged();
        }

        private void StopEditing()
        {
            if (_previewWrapper) DestroyImmediate(_previewWrapper.gameObject);
            if (_pictures) DestroyImmediate(_pictures);
            _stage?.Dispose();
            _stage = null;
            _preview = null;
            _previewWrapper = null;
            _hand = HandIdentifier.None;
            _contacts = null;
            _playing = false;
            _closing = 1f;
            _picturesDue = -1;
            ForgetArcs();
            Tools.hidden = false;
        }

        private void CreatePreview(HandPoseController prefab)
        {
            // The position goes on a wrapper that undoes the object's scale, and the rotation on the hand inside
            // it, so an unevenly scaled object does not skew the hand.
            var frame = _constrainer.ConstraintTransform;
            var scale = frame.lossyScale;
            _previewWrapper = new GameObject("HandPreview").transform;
            _previewWrapper.SetParent(frame, false);
            _previewWrapper.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);

            _preview = Instantiate(prefab, _previewWrapper);
            _preview.transform.localPosition = Vector3.zero;
            _preview.transform.localScale = Vector3.one;
            _preview.HandData = _data;
            _preview.Initialize();
            _hasRig = _preview.GetComponentInChildren<HandFingerRig>(true) is { IsValid: true };
            foreach (var part in _previewWrapper.GetComponentsInChildren<Transform>(true))
                part.gameObject.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable;
        }

        private void OnGripChanged()
        {
            var grip = Grip();
            PlacePreview(grip);
            BakeArcs(grip);
            _contacts = _arcs == null ? null : PoseAuthoring.Contacts(_arcs, _constrainer, grip.Positioning);
            ShowFingers();
            _picturesDue = EditorApplication.timeSinceStartup + PictureDelay;
        }

        private void PlacePreview(GripProperties grip)
        {
            _previewWrapper.localPosition = grip.Positioning.positionOffset;
            _preview.transform.localRotation = Quaternion.Euler(grip.Positioning.rotationOffset);
        }

        private void ShowFingers()
        {
            var grip = Grip();
            float[] curls = grip.Curls(_closing);
            _preview.CurrentPoseIndex = PoseOf(grip);
            for (int f = 0; f < 5; f++) _preview[f] = curls[f];
            _preview.EvaluatePoseImmediate();
            SceneView.RepaintAll();
        }

        private void TakePictures()
        {
            if (!ShowPictures) return;
            _stage ??= new HandPoseStage(_data, _hand);
            var grip = Grip();
            _stage.HoldObject(_constrainer, grip.Positioning);
            _stage.ShowPose(PoseOf(grip), grip.Curls(1f));
            if (_pictures) DestroyImmediate(_pictures);
            _pictures = _stage.TakePictures(PictureViews, PictureSize);
        }

        private void BakeArcs(GripProperties grip)
        {
            int pose = PoseOf(grip);
            if (pose == _arcsPose) return;
            ForgetArcs();
            _arcsPose = pose;
            if (!_hasRig || PoseIsStill(grip)) return;
            _arcs = FingerArcBaker.Bake(_preview, _preview.GetComponentInChildren<HandFingerRig>(true), pose, ArcSamples);
        }

        private void ForgetArcs()
        {
            _arcs = null;
            _arcsPose = -1;
        }

        #endregion

        #region Scene view

        private void OnSceneGUI()
        {
            if (UsesPoints) DrawPointHandles();
            Tools.hidden = IsEditing;
            if (!IsEditing) return;

            serializedObject.Update();
            DrawHandHandle();
            if (_arcs != null) DrawFingerHandles();
            DrawContactMarks();
        }

        private void DrawHandHandle()
        {
            var position = _preview.transform.position;
            var rotation = _preview.transform.rotation;
            EditorGUI.BeginChangeCheck();
            Handles.TransformHandle(ref position, ref rotation);
            if (!EditorGUI.EndChangeCheck()) return;

            _previewWrapper.position = position;
            _preview.transform.rotation = rotation;
            Grip().Positioning = new HandPositioning(_previewWrapper.localPosition, _preview.transform.localEulerAngles);
            serializedObject.ApplyModifiedProperties();
            OnGripChanged();
            Repaint();
        }

        private void DrawPointHandles()
        {
            serializedObject.Update();
            var frame = _constrainer.ConstraintTransform;
            for (int i = 0; i < _grabPoints.arraySize; i++)
            {
                var point = _grabPoints.GetArrayElementAtIndex(i);
                var localPosition = point.FindPropertyRelative("localPosition");
                var localRotation = point.FindPropertyRelative("localRotation");
                var position = frame.TransformPoint(localPosition.vector3Value);
                bool selected = i == _point;

                float size = HandleUtility.GetHandleSize(position) * (selected ? 0.12f : 0.09f);
                Handles.color = selected ? Color.yellow : new Color(0f, 0.8f, 1f, 0.8f);
                if (Handles.Button(position, Quaternion.identity, size, size * 1.5f, Handles.SphereHandleCap))
                {
                    SelectPoint(i);
                    Repaint();
                }

                Handles.Label(position + Vector3.up * size, point.FindPropertyRelative("pointName").stringValue, EditorStyles.whiteBoldLabel);
                if (!selected || IsEditing) continue;

                var rotation = frame.rotation * Quaternion.Euler(localRotation.vector3Value);
                EditorGUI.BeginChangeCheck();
                Handles.TransformHandle(ref position, ref rotation);
                if (!EditorGUI.EndChangeCheck()) continue;
                localPosition.vector3Value = frame.InverseTransformPoint(position);
                localRotation.vector3Value = (Quaternion.Inverse(frame.rotation) * rotation).eulerAngles;
                serializedObject.ApplyModifiedProperties();
            }
        }

        private void DrawFingerHandles()
        {
            var grip = Grip();
            var hand = _preview.transform.localToWorldMatrix;
            for (int f = 0; f < 5; f++)
            {
                var finger = grip.Finger(f);
                var mode = FingerConstraintDrawer.ResolveMode(finger);
                DrawArc(f, hand);
                if (mode == FingerConstraintMode.Range) DragFinger(finger, "min", f, hand, new Color(1f, 0.8f, 0.2f, 0.6f), "open");
                DragFinger(finger, mode == FingerConstraintMode.Fixed ? "min" : "max", f, hand, ColorOf(mode), FingerNames[f]);
            }
        }

        private void DragFinger(SerializedProperty finger, string field, int index, Matrix4x4 hand, Color color, string label)
        {
            var mode = FingerConstraintDrawer.ResolveMode(finger);
            var value = finger.FindPropertyRelative(field);
            float curl = mode == FingerConstraintMode.Free ? 1f : value.floatValue;
            var position = PointOnArc(index, curl, hand);

            Handles.color = color;
            EditorGUI.BeginChangeCheck();
            var dragged = Handles.FreeMoveHandle(position, HandleUtility.GetHandleSize(position) * 0.05f, Vector3.zero, Handles.SphereHandleCap);
            bool moved = EditorGUI.EndChangeCheck();
            Handles.Label(position + Vector3.up * 0.012f, $"{label} {curl:0.00}", EditorStyles.whiteMiniLabel);
            if (!moved) return;

            curl = NearestCurl(index, dragged, hand);
            var min = finger.FindPropertyRelative("min");
            var max = finger.FindPropertyRelative("max");
            if (mode == FingerConstraintMode.Free)
            {
                // A finger that was free gets its first limit from the drag.
                FingerConstraintDrawer.WriteMode(finger, FingerConstraintMode.Range);
                min.floatValue = 0f;
            }

            value.floatValue = curl;
            if (mode != FingerConstraintMode.Fixed && field == "max") min.floatValue = Mathf.Min(min.floatValue, curl);
            if (mode != FingerConstraintMode.Fixed && field == "min") max.floatValue = Mathf.Max(max.floatValue, curl);
            serializedObject.ApplyModifiedProperties();
            OnGripChanged();
            Repaint();
        }

        private void DrawContactMarks()
        {
            if (_contacts == null || Event.current.type != EventType.Repaint) return;
            var depth = Handles.zTest;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            Handles.color = Color.green;
            foreach (var contact in _contacts)
            {
                if (!contact.hit) continue;
                var raised = contact.point + contact.normal * 0.004f;
                Handles.SphereHandleCap(0, raised, Quaternion.identity, 0.005f, EventType.Repaint);
                Handles.DrawLine(raised, raised + contact.normal * 0.014f);
            }

            Handles.zTest = depth;
        }

        private void DrawArc(int finger, Matrix4x4 hand)
        {
            if (Event.current.type != EventType.Repaint) return;
            var points = new Vector3[_arcs.SampleCount];
            for (int k = 0; k < points.Length; k++) points[k] = hand.MultiplyPoint3x4(_arcs.GetSample(finger, k).tip);
            Handles.color = new Color(1f, 1f, 1f, 0.3f);
            Handles.DrawPolyLine(points);
        }

        private Vector3 PointOnArc(int finger, float curl, Matrix4x4 hand)
        {
            float sample = Mathf.Clamp01(curl) * (_arcs.SampleCount - 1);
            int k = Mathf.Min((int)sample, _arcs.SampleCount - 2);
            return hand.MultiplyPoint3x4(Vector3.Lerp(_arcs.GetSample(finger, k).tip, _arcs.GetSample(finger, k + 1).tip, sample - k));
        }

        private float NearestCurl(int finger, Vector3 point, Matrix4x4 hand)
        {
            float nearest = float.MaxValue;
            float curl = 0f;
            for (int k = 0; k < _arcs.SampleCount - 1; k++)
            {
                var from = hand.MultiplyPoint3x4(_arcs.GetSample(finger, k).tip);
                var step = hand.MultiplyPoint3x4(_arcs.GetSample(finger, k + 1).tip) - from;
                float length = step.sqrMagnitude;
                float along = length < 1e-12f ? 0f : Mathf.Clamp01(Vector3.Dot(point - from, step) / length);
                float distance = (point - from - step * along).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                curl = (k + along) / (_arcs.SampleCount - 1);
            }

            return curl;
        }

        private static Color ColorOf(FingerConstraintMode mode)
        {
            switch (mode)
            {
                case FingerConstraintMode.Fixed: return new Color(1f, 0.45f, 0.35f);
                case FingerConstraintMode.Range: return new Color(1f, 0.8f, 0.2f);
                default: return new Color(0.4f, 0.85f, 1f);
            }
        }

        #endregion
    }
}
