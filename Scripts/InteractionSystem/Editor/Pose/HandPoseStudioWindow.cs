using System;
using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// Window for making hand poses: move each finger, see the hand from every side with the object it holds, try the
    /// pose on other hands, and save the result into a Hand Data asset. Leaves the open scene alone.
    /// </summary>
    public class HandPoseStudioWindow : EditorWindow
    {
        private const float ControlsWidth = 330f;
        private const float StripHeight = 150f;
        private const float PickDistance = 12f;
        private static readonly string[] Sides = { "Left", "Right" };
        private static readonly string[] Kinds = { "Single pose", "Opens and closes" };
        private static readonly string[] Ends = { "Open", "Closed" };
        private static readonly string[] JointNames = { "Knuckle", "Middle Joint", "Tip Joint" };
        private static readonly string[] StripViews = { "top", "front", "right" };
        private static readonly Vector2 FingerSides = new(-5f, 20f);

        // The thumb also has to reach across the palm.
        private static readonly Vector2 ThumbSides = new(-30f, 40f);

        [SerializeField] private HandData data;
        [SerializeField] private bool leftHand;
        [SerializeField] private HandPoseDraft draft;
        [SerializeField] private bool editingClosed = true;
        [SerializeField] private bool followSelection = true;
        [SerializeField] private bool[] expanded = new bool[5];
        [SerializeField] private Vector2 orbit = new(150f, 20f);
        [SerializeField] private float zoom = 1f;

        private readonly RenderTexture[] _pictures = new RenderTexture[1 + StripViews.Length];
        private readonly int[] _pictureKeys = new int[1 + StripViews.Length];
        private HandPoseStage _stage;
        private HandData[] _hands;
        private string[] _handNames;
        private string _problem;
        private string _message;
        private Vector2 _scroll;
        private int _heldFinger = -1;
        private int _heldJoint;
        private bool _holdsItem;
        private int _recordedControl;
        private int _itemVersion;
        private int _nextSide;

        private bool IsMuscleBased => data.PoseSystem == HandPoseSystem.MuscleBased;
        private bool OpensAndCloses => draft.opensAndCloses && !IsMuscleBased;
        private HandPoseShape Editing => OpensAndCloses && !editingClosed ? draft.openShape : draft.shape;
        private HandIdentifier Side => leftHand ? HandIdentifier.Left : HandIdentifier.Right;

        [MenuItem("Shababeek/Hand Pose Studio")]
        private static void OpenEmpty() => GetWindow<HandPoseStudioWindow>("Hand Pose Studio").Show();

        /// <summary>Opens the studio on one of a hand's poses. Pose 0 starts a new pose from the default hand.</summary>
        public static void Open(HandData data, int pose, HandIdentifier side)
        {
            var window = GetWindow<HandPoseStudioWindow>("Hand Pose Studio");
            if (!window.MayDiscard()) return;
            window.data = data;
            window.leftHand = side == HandIdentifier.Left;
            window.Restage();
            window.StartFrom(pose, pose > 0);
            window.Show();
            window.Focus();
        }

        private void OnEnable()
        {
            minSize = new Vector2(680f, 460f);
            saveChangesMessage = "This pose has changes that are not saved into the Hand Data.";
            Undo.undoRedoPerformed += Repaint;
            if (!draft)
            {
                draft = CreateInstance<HandPoseDraft>();
                draft.hideFlags = HideFlags.HideAndDontSave;
            }

            if (!data)
            {
                var config = HandPoseAssets.FindConfig();
                if (config) data = config.HandData;
            }

            OnSelectionChange();

            // A window that was open before a script reload keeps its pose. A new one starts from the relaxed hand.
            if (!data || draft.started) return;
            Restage();
            StartFrom(0, false);
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Repaint;
            _stage?.Dispose();
            _stage = null;
            for (int i = 0; i < _pictures.Length; i++)
                if (_pictures[i]) DestroyImmediate(_pictures[i]);
        }

        private void OnDestroy()
        {
            if (!draft) return;
            Undo.ClearUndo(draft);
            DestroyImmediate(draft);
        }

        private void OnProjectChange() => _hands = null;

        // The object may have been changed while another window was in use.
        private void OnFocus() => _stage?.ShowObject(null);

        private void OnSelectionChange()
        {
            if (!followSelection || !draft || !Selection.activeGameObject) return;
            var interactable = Selection.activeGameObject.GetComponentInParent<InteractableBase>(true);
            if (!interactable || interactable.gameObject == draft.item) return;
            SetItem(interactable.gameObject);
            Repaint();
        }

        /// <summary>Saves from the prompt Unity shows when the window closes with changes.</summary>
        public override void SaveChanges()
        {
            if (Save()) base.SaveChanges();
        }

        private void OnGUI()
        {
            if (_stage == null && _problem == null && data) Restage();
            EditorGUIUtility.wideMode = true;
            EditorGUIUtility.labelWidth = 100f;

            EditorGUILayout.BeginHorizontal();
            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.Width(ControlsWidth));
            DrawSource();
            if (_stage != null)
            {
                ShowItem();
                DrawFingers();
                DrawItem();
                DrawSaving();
            }

            EditorGUILayout.EndScrollView();
            DrawPictures(GUILayoutUtility.GetRect(100f, 4000f, 100f, 4000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)));
            EditorGUILayout.EndHorizontal();
            if (GUIUtility.hotControl == 0) _recordedControl = 0;
        }

        #region Controls

        private void DrawSource()
        {
            FindHands();
            EditorGUILayout.Space();
            EditorGUI.BeginChangeCheck();
            int hand = EditorGUILayout.Popup(new GUIContent("Hand", "The pose stays when you choose another hand, so you can try it on all of them. It is saved into the hand shown here."), Array.IndexOf(_hands, data), _handNames);
            int side = GUILayout.Toolbar(leftHand ? 0 : 1, Sides);
            if (EditorGUI.EndChangeCheck()) ChangeHand(hand < 0 ? data : _hands[hand], side == 0);

            if (!data) EditorGUILayout.HelpBox("Choose a hand to make a pose for.", MessageType.Info);
            else if (_problem != null) EditorGUILayout.HelpBox(_problem, MessageType.Error);
            if (_stage == null) return;

            if (EditorGUILayout.DropdownButton(new GUIContent("Start From A Pose", "Loads one of the hand's poses to edit it, or to make a new one from it."), FocusType.Keyboard)) ShowStartMenu();
        }

        private void FindHands()
        {
            if (_hands != null) return;
            _hands = HandPoseAssets.AllHands();
            _handNames = Array.ConvertAll(_hands, hand => ObjectNames.NicifyVariableName(hand.name));
        }

        private void ChangeHand(HandData hand, bool left)
        {
            if (left != leftHand && draft.itemMoved) draft.MirrorItem();
            data = hand;
            leftHand = left;
            _message = null;
            Restage();
            if (_stage != null && draft.untouched) draft.shape = _stage.ReadPose(0, false);
        }

        private void ShowStartMenu()
        {
            var menu = new GenericMenu();
            string[] names = HandPoseAssets.NamesOf(data);
            for (int i = 0; i < names.Length; i++)
            {
                int pose = i;
                if (i > 0) menu.AddItem(new GUIContent("Edit/" + names[i]), false, () => { if (MayDiscard()) StartFrom(pose, true); });
                menu.AddItem(new GUIContent("New Pose From/" + names[i]), false, () => { if (MayDiscard()) StartFrom(pose, false); });
            }

            menu.ShowAsContext();
        }

        private void DrawFingers()
        {
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(IsMuscleBased))
            {
                EditorGUI.BeginChangeCheck();
                int kind = EditorGUILayout.Popup(new GUIContent("Kind", "A single pose holds the fingers still. The other kind follows the player's fingers between two ends."), OpensAndCloses ? 1 : 0, Kinds);
                if (EditorGUI.EndChangeCheck())
                {
                    RecordPose("Pose kind");
                    draft.opensAndCloses = kind == 1;
                    editingClosed = true;
                }
            }

            if (draft.opensAndCloses && IsMuscleBased) EditorGUILayout.HelpBox("This hand only supports single poses, so it shows and saves the closed end.", MessageType.Info);
            if (OpensAndCloses) editingClosed = GUILayout.Toolbar(editingClosed ? 1 : 0, Ends) == 1;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Whole Hand", EditorStyles.boldLabel);
            Slide("Bend", "Bends every joint further, or opens the hand wider than relaxed, and keeps the differences between fingers.", Editing.Bend, new Vector2(-30f, 90f), value => Editing.Bend = value);
            Slide("Spread", "Moves the fingers apart or together.", Editing.Spread, FingerSides, value => Editing.Spread = value);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Fingers", EditorStyles.boldLabel);
            for (int f = 0; f < 5; f++) DrawFinger(f);
        }

        private void DrawFinger(int index)
        {
            var finger = Editing.fingers[index];
            expanded[index] = EditorGUILayout.Foldout(expanded[index], ((FingerName)index).ToString(), true);
            EditorGUI.indentLevel++;
            Slide("Bend", "Bends all joints of this finger.", finger.Bend, new Vector2(-40f, 110f), value => finger.Bend = value);
            Slide("Spread", "Sideways at the knuckle. Positive moves away from the middle finger.", finger.Knuckle.side, SidesOf(index), value => finger.Knuckle.side = value);
            if (expanded[index])
                for (int j = 0; j < _stage.Model().JointCount(index); j++) DrawJoint(finger.joints[j], index, j);
            EditorGUI.indentLevel--;
            EditorGUILayout.Space(4f);
        }

        private void DrawJoint(JointShape joint, int finger, int index)
        {
            EditorGUILayout.LabelField(JointNames[index], EditorStyles.miniBoldLabel);
            Slide("Bend", "0 is straight. Negative bends the joint backwards.", joint.bend, new Vector2(-60f, 130f), value => joint.bend = value);
            // The muscles of a humanoid hand can only move sideways at the knuckle, and cannot twist.
            if (index > 0 && !IsMuscleBased) Slide("Side", "Sideways, away from the middle finger when positive.", joint.side, SidesOf(finger), value => joint.side = value);
            if (!IsMuscleBased) Slide("Twist", "Around the bone's own length.", joint.twist, new Vector2(-90f, 90f), value => joint.twist = value);
        }

        private static Vector2 SidesOf(int finger) => finger == 0 ? ThumbSides : FingerSides;

        private void Slide(string label, string tooltip, float value, Vector2 range, Action<float> set)
        {
            EditorGUI.BeginChangeCheck();
            float changed = EditorGUILayout.Slider(new GUIContent(label, tooltip), Mathf.Round(value * 10f) / 10f, Mathf.Min(range.x, value), Mathf.Max(range.y, value));
            if (!EditorGUI.EndChangeCheck()) return;
            RecordPose(label);
            set(changed);
        }

        private void DrawItem()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Object In Hand", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var item = (GameObject)EditorGUILayout.ObjectField(new GUIContent("Object", "Shown beside the hand to shape the fingers around. Moving it here does not change it."), draft.item, typeof(GameObject), true);
            if (EditorGUI.EndChangeCheck())
            {
                followSelection = false;
                SetItem(item);
            }

            EditorGUI.BeginChangeCheck();
            followSelection = EditorGUILayout.Toggle(new GUIContent("Use Selected", "Shows the interactable that is selected in the scene."), followSelection);
            if (EditorGUI.EndChangeCheck()) OnSelectionChange();
            if (!draft.item) return;

            EditorGUI.BeginChangeCheck();
            var position = EditorGUILayout.Vector3Field("Position", draft.itemPosition);
            var angles = EditorGUILayout.Vector3Field("Rotation", draft.itemAngles);
            if (EditorGUI.EndChangeCheck()) MoveItem(position, angles);
            if (GUILayout.Button(new GUIContent("Put Back In Hand", "Places the object as its Pose Constrainer holds it, or in front of the palm.")))
            {
                Record("Place object");
                PlaceItemInHand();
            }
        }

        private void DrawSaving()
        {
            EditorGUILayout.Space();
            draft.poseName = EditorGUILayout.TextField("Pose Name", draft.poseName);
            bool replaces = Array.FindIndex(data.Poses, p => string.Equals(p.Name, draft.poseName, StringComparison.OrdinalIgnoreCase)) > 0;
            if (GUILayout.Button((replaces ? "Save Pose In " : "Save As New Pose In ") + ObjectNames.NicifyVariableName(data.name), GUILayout.Height(28f))) Save();
            if (_message != null) EditorGUILayout.HelpBox(_message, MessageType.Info);
        }

        private bool Save()
        {
            try
            {
                int index = PoseAuthoring.Save(_stage, draft.poseName, draft.shape, OpensAndCloses ? draft.openShape : null);
                _message = $"Saved in {data.name} as pose {index}. Both hands can use it.";
                hasUnsavedChanges = false;
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                EditorUtility.DisplayDialog("Save Pose", exception.Message, "OK");
                return false;
            }
        }

        #endregion

        #region The object

        private void SetItem(GameObject item)
        {
            draft.item = item;
            draft.itemMoved = false;
        }

        private void ShowItem()
        {
            var item = draft.item ? draft.item : null;
            if (ReferenceEquals(_stage.HeldObject, item)) return;
            _stage.ShowObject(item);
            _itemVersion++;
            if (item && !draft.itemMoved) PlaceItemInHand();
        }

        private void PlaceItemInHand()
        {
            var (position, rotation) = _stage.PlaceInHand(Side);
            SetPlace(position, rotation.eulerAngles);
            draft.itemMoved = false;
        }

        private void MoveItem(Vector3 position, Vector3 angles)
        {
            Record("Move object");
            SetPlace(position, angles);
            draft.itemMoved = true;
        }

        // Rounded to what can be seen, so the fields stay readable.
        private void SetPlace(Vector3 position, Vector3 angles)
        {
            for (int i = 0; i < 3; i++)
            {
                draft.itemPosition[i] = Mathf.Round(position[i] * 10000f) / 10000f;
                draft.itemAngles[i] = Mathf.Round(Mathf.DeltaAngle(0f, angles[i]) * 100f) / 100f;
            }
        }

        private void TurnItem(Quaternion turn)
        {
            var rotation = Quaternion.Euler(draft.itemAngles);
            var centre = draft.itemPosition + rotation * _stage.HeldCentre;
            rotation = turn * rotation;
            MoveItem(centre - rotation * _stage.HeldCentre, rotation.eulerAngles);
        }

        #endregion

        #region Pictures

        private void DrawPictures(Rect area)
        {
            if (_stage == null || Event.current.type == EventType.Layout) return;
            var main = new Rect(area.x, area.y, area.width, area.height - StripHeight - 2f);
            float width = (area.width - 2f * (StripViews.Length - 1)) / StripViews.Length;
            Rect Strip(int i) => new(area.x + i * (width + 2f), main.yMax + 2f, width, StripHeight);

            ShowDraft();
            HandleItem(main, HandView.Orbit(orbit, zoom));
            for (int i = 0; i < StripViews.Length; i++) HandleItem(Strip(i), HandView.Side(StripViews[i], zoom));
            HandleJoints(main);
            HandleOrbit(main);
            HandleZoom(area);
            if (Event.current.type != EventType.Repaint) return;

            ShowDraft();
            int content = ContentKey();
            var view = HandView.Orbit(orbit, zoom);
            DrawPicture(0, main, view, HashCode.Combine(content, orbit), true);
            DrawJointDots(main, view);
            DrawItemDot(main, view);
            GUI.Label(new Rect(main.x + 6f, main.y + 4f, main.width, 18f), "Drag a dot to move a finger, or beside it to turn the hand. Scroll to zoom", EditorStyles.whiteMiniLabel);
            if (draft.item) GUI.Label(new Rect(main.x + 6f, main.y + 18f, main.width, 18f), "Drag the white ring to move the object, with Shift to turn it. It works in every picture", EditorStyles.whiteMiniLabel);

            // While something is dragged only one side picture is renewed per repaint, so the large one stays quick.
            bool dragging = GUIUtility.hotControl != 0;
            bool behind = false;
            for (int i = 0; i < StripViews.Length; i++)
            {
                var side = HandView.Side(StripViews[i], zoom);
                behind |= !DrawPicture(i + 1, Strip(i), side, content, !dragging || i == _nextSide);
                DrawItemDot(Strip(i), side);
                GUI.Label(new Rect(Strip(i).x + 6f, Strip(i).y + 4f, 80f, 18f), ObjectNames.NicifyVariableName(StripViews[i]), EditorStyles.whiteMiniLabel);
            }

            _nextSide = (_nextSide + 1) % StripViews.Length;
            if (behind) Repaint();
        }

        private void ShowDraft()
        {
            _stage.ShowShape(Editing);
            _stage.PlaceObject(draft.itemPosition, Quaternion.Euler(draft.itemAngles));
        }

        // Returns false when the picture is out of date.
        private bool DrawPicture(int index, Rect area, HandView view, int content, bool mayRender)
        {
            if (area.width < 2f || area.height < 2f) return true;
            int key = HashCode.Combine(content, area.width, area.height, EditorGUIUtility.pixelsPerPoint);
            bool current = _pictures[index] && _pictureKeys[index] == key;
            if (!current && (mayRender || !_pictures[index]))
            {
                _stage.Render(area, view, ref _pictures[index]);
                _pictureKeys[index] = key;
                current = true;
            }

            GUI.DrawTexture(area, _pictures[index], ScaleMode.StretchToFill, false);
            return current;
        }

        private int ContentKey()
        {
            var key = new HashCode();
            foreach (var finger in Editing.fingers)
                foreach (var joint in finger.joints)
                {
                    key.Add(joint.bend);
                    key.Add(joint.side);
                    key.Add(joint.twist);
                }

            key.Add(draft.itemPosition);
            key.Add(draft.itemAngles);
            key.Add(_itemVersion);
            key.Add(data);
            key.Add(leftHand);
            key.Add(zoom);
            return key.ToHashCode();
        }

        private void HandleItem(Rect area, HandView view)
        {
            var current = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (!draft.item) return;
            switch (current.GetTypeForControl(id))
            {
                case EventType.MouseDown when current.button == 0 && area.Contains(current.mousePosition) && Vector2.Distance(ItemDot(area, view), current.mousePosition) < PickDistance:
                    GUIUtility.hotControl = id;
                    _holdsItem = true;
                    current.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (current.shift) TurnItem(_stage.Turn(view, current.delta));
                    else MoveItem(draft.itemPosition + _stage.Travel(area, view, current.delta), draft.itemAngles);
                    current.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    _holdsItem = false;
                    current.Use();
                    break;
            }
        }

        private Vector2 ItemDot(Rect area, HandView view) => _stage.ToArea(area, view, _stage.HeldCentreInWorld);

        private void DrawItemDot(Rect area, HandView view)
        {
            if (!draft.item) return;
            var dot = ItemDot(area, view);
            if (!area.Contains(dot)) return;
            DrawRing(dot, 11f, 5f, new Color(0f, 0f, 0f, 0.6f));
            DrawRing(dot, 10f, 3f, _holdsItem ? Color.yellow : Color.white);
        }

        private static void DrawRing(Vector2 centre, float radius, float width, Color color)
        {
            var area = new Rect(centre.x - radius, centre.y - radius, radius * 2f, radius * 2f);
            GUI.DrawTexture(area, EditorGUIUtility.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, width, radius);
        }

        private void HandleJoints(Rect area)
        {
            var current = Event.current;
            var view = HandView.Orbit(orbit, zoom);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (current.GetTypeForControl(id))
            {
                case EventType.MouseDown when current.button == 0 && area.Contains(current.mousePosition) && PickJoint(area, view, current.mousePosition):
                    GUIUtility.hotControl = id;
                    current.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    RecordPose("Move finger");
                    DragJoint(area, view, current.mousePosition);
                    current.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    _heldFinger = -1;
                    current.Use();
                    break;
            }
        }

        private void DragJoint(Rect area, HandView view, Vector2 mouse)
        {
            var model = _stage.Model();
            var joint = Editing.fingers[_heldFinger].joints[_heldJoint];
            float before = joint.side;
            model.PointAt(Editing, _heldFinger, _heldJoint, _stage.FromArea(area, view, mouse, model.StartOf(_heldFinger, _heldJoint), model.EndOf(_heldFinger, _heldJoint)));
            var range = SidesOf(_heldFinger);
            joint.side = Mathf.Clamp(joint.side, Mathf.Min(range.x, before), Mathf.Max(range.y, before));
        }

        private bool PickJoint(Rect area, HandView view, Vector2 mouse)
        {
            float nearest = PickDistance;
            _heldFinger = -1;
            ForEachDot(area, view, (finger, joint, dot) =>
            {
                float distance = Vector2.Distance(dot, mouse);
                if (distance >= nearest) return;
                nearest = distance;
                _heldFinger = finger;
                _heldJoint = joint;
            });
            return _heldFinger >= 0;
        }

        private void DrawJointDots(Rect area, HandView view)
        {
            ForEachDot(area, view, (finger, joint, dot) =>
            {
                if (!area.Contains(dot)) return;
                bool held = finger == _heldFinger && joint == _heldJoint;
                float size = held ? 11f : 8f;
                EditorGUI.DrawRect(new Rect(dot.x - size / 2f - 1f, dot.y - size / 2f - 1f, size + 2f, size + 2f), new Color(0f, 0f, 0f, 0.6f));
                EditorGUI.DrawRect(new Rect(dot.x - size / 2f, dot.y - size / 2f, size, size), held ? Color.yellow : Color.HSVToRGB(finger / 5f, 0.55f, 1f));
            });
        }

        // The dot at the end of a bone turns the joint at its start.
        private void ForEachDot(Rect area, HandView view, Action<int, int, Vector2> visit)
        {
            var model = _stage.Model();
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < model.JointCount(f); j++) visit(f, j, _stage.ToArea(area, view, model.EndOf(f, j)));
        }

        private void HandleOrbit(Rect area)
        {
            var current = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (current.GetTypeForControl(id))
            {
                case EventType.MouseDown when area.Contains(current.mousePosition):
                    GUIUtility.hotControl = id;
                    current.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    orbit.x += current.delta.x;
                    orbit.y = Mathf.Clamp(orbit.y + current.delta.y, -89f, 89f);
                    current.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    current.Use();
                    break;
            }
        }

        private void HandleZoom(Rect area)
        {
            var current = Event.current;
            if (current.type != EventType.ScrollWheel || !area.Contains(current.mousePosition)) return;
            zoom = Mathf.Clamp(zoom * (1f - current.delta.y * 0.03f), 0.2f, 6f);
            current.Use();
        }

        #endregion

        #region State

        private void Restage()
        {
            _stage?.Dispose();
            _stage = null;
            _problem = null;
            if (!data) return;
            try
            {
                _stage = new HandPoseStage(data, Side);
                _stage.Model();
                _stage.HoldFraming();
            }
            catch (InvalidOperationException exception)
            {
                _problem = exception.Message;
                _stage?.Dispose();
                _stage = null;
            }
        }

        private void StartFrom(int pose, bool edit)
        {
            if (_stage == null) return;
            Undo.RegisterCompleteObjectUndo(draft, "Start from pose");
            var source = data.Poses[pose];
            draft.opensAndCloses = edit && source.Type == PoseData.PoseType.Dynamic;
            editingClosed = true;
            draft.shape = _stage.ReadPose(pose, draft.opensAndCloses);
            if (draft.opensAndCloses) draft.openShape = _stage.ReadPose(pose, false);
            draft.poseName = edit ? source.Name : "New Pose";
            draft.started = true;
            draft.untouched = pose == 0;
            _message = null;
            hasUnsavedChanges = false;
            Repaint();
        }

        private bool MayDiscard()
        {
            return !hasUnsavedChanges || EditorUtility.DisplayDialog("Hand Pose Studio", "Discard the changes to this pose?", "Discard", "Keep Editing");
        }

        private void RecordPose(string action)
        {
            Record(action);
            draft.untouched = false;
            if (!hasUnsavedChanges) hasUnsavedChanges = true;
            _message = null;
        }

        // One undo step per drag, taken when it starts.
        private void Record(string action)
        {
            if (GUIUtility.hotControl != 0 && GUIUtility.hotControl == _recordedControl) return;
            _recordedControl = GUIUtility.hotControl;
            Undo.RegisterCompleteObjectUndo(draft, action);
        }

        #endregion
    }
}
