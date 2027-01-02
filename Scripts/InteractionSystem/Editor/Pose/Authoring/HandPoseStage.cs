using System;
using System.Collections.Generic;
using System.IO;
using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Animations.Constraints;
using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// A hand in a hidden scene of its own, with an optional copy of the object it holds. Poses it and takes
    /// pictures from several sides without touching the open scene.
    /// </summary>
    public sealed class HandPoseStage : IDisposable
    {
        private const int Gap = 4;
        private const float Margin = 1.15f;
        private static readonly Color Background = new(0.24f, 0.25f, 0.27f);

        /// <summary>Sides a picture can be taken from. The camera stands on that side and looks at the hand.</summary>
        public static readonly string[] ViewNames = { "top", "bottom", "front", "back", "left", "right", "corner" };

        private readonly PreviewRenderUtility _preview = new();
        private readonly List<Object> _owned = new();
        private readonly Transform _wrapper;
        private HandPoseModel _model;
        private Bounds? _framing;
        private Transform _frame;
        private Transform _heldPlace;
        private Vector3 _heldCentre;

        /// <summary>The posed hand.</summary>
        public HandPoseController Hand { get; }

        /// <summary>The Hand Data it came from.</summary>
        public HandData Data { get; }

        /// <summary>Puts one hand of a Hand Data asset on the stage.</summary>
        public HandPoseStage(HandData data, HandIdentifier side)
        {
            Data = data;
            var prefab = side == HandIdentifier.Left ? data.LeftHandPrefab : data.RightHandPrefab;
            if (!prefab)
            {
                _preview.Cleanup();
                throw new InvalidOperationException($"'{data.name}' has no {side.ToString().ToLowerInvariant()} hand prefab.");
            }

            _preview.camera.orthographic = true;
            _preview.camera.clearFlags = CameraClearFlags.SolidColor;
            _preview.camera.backgroundColor = Background;
            _preview.camera.nearClipPlane = 0.01f;
            _preview.camera.farClipPlane = 20f;
            _preview.ambientColor = new Color(0.45f, 0.45f, 0.48f);
            _preview.lights[0].intensity = 1.1f;
            _preview.lights[1].intensity = 0.7f;

            _wrapper = Add(new GameObject("Hand")).transform;
            Hand = ((GameObject)PrefabUtility.InstantiatePrefab(prefab.transform.root.gameObject, _wrapper)).GetComponentInChildren<HandPoseController>(true);
            Hand.transform.localPosition = Vector3.zero;
            Hand.transform.localRotation = Quaternion.identity;
            Hand.transform.localScale = Vector3.one;
            Hand.HandData = data;
            foreach (var skin in Hand.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.updateWhenOffscreen = true;
                // Otherwise a mesh keeps the first shape it was drawn with until the next frame.
                skin.forceMatrixRecalculationPerRender = true;
            }

            // The hand only moves when it is told to. Left running, it goes back to its own pose on every scene update.
            var animator = Hand.GetComponentInChildren<Animator>(true);
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.runtimeAnimatorController = null;
            Hand.enabled = false;
            Hand.Initialize();
            if (Hand.Graph.IsValid()) Hand.Graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _frame = _wrapper;
        }

        /// <summary>Poses the hand with one of its saved poses, each finger at its own curl.</summary>
        public void ShowPose(int pose, IReadOnlyList<float> curls)
        {
            Hand.CurrentPoseIndex = pose;
            for (int f = 0; f < 5; f++) Hand[f] = curls[f];
            Hand.EvaluatePoseImmediate();
        }

        /// <summary>Poses the hand by a shape.</summary>
        public void ShowShape(HandPoseShape shape) => Model().Apply(shape);

        /// <summary>Reads one of the hand's poses as a shape to start editing from.</summary>
        public HandPoseShape ReadPose(int pose, bool closed)
        {
            var model = Model();
            HandPoseModel.Evaluate(Hand, pose, closed ? 1f : 0f);
            return model.Read();
        }

        /// <summary>Saves the shape as a clip asset of this hand.</summary>
        internal AnimationClip WriteClip(string fileName, HandPoseShape shape)
        {
            ShowShape(shape);
            return HandPoseAssets.WriteClip(Data, fileName, Hand);
        }

        internal HandPoseModel Model()
        {
            if (_model != null) return _model;
            var joints = HandJoints.Find(Hand, Data, out string error) ?? throw new InvalidOperationException(error);
            return _model = new HandPoseModel(Hand, joints);
        }

        /// <summary>Places the hand at a grip on an object and copies the object's visible parts onto the stage.</summary>
        public void HoldObject(PoseConstrainer held, HandPositioning grip)
        {
            _frame = held.ConstraintTransform;
            _wrapper.SetPositionAndRotation(_frame.TransformPoint(grip.positionOffset), _frame.rotation);
            Hand.transform.localRotation = Quaternion.Euler(grip.rotationOffset);

            ClearObject();
            CopyVisuals(held.gameObject);
        }

        /// <summary>The object shown beside the hand by <see cref="ShowObject"/>.</summary>
        public GameObject HeldObject { get; private set; }

        /// <summary>Shows a copy of an object that can be moved around the hand. Null removes it.</summary>
        public void ShowObject(GameObject item)
        {
            ClearObject();
            HeldObject = item;
            if (!item) return;

            _heldPlace = Add(new GameObject("Held Object")).transform;
            _owned.Add(_heldPlace.gameObject);
            _heldPlace.SetPositionAndRotation(item.transform.position, item.transform.rotation);
            var copies = CopyVisuals(item);
            _heldCentre = Vector3.zero;
            if (copies.Count > 0)
            {
                var bounds = copies[0].bounds;
                foreach (var copy in copies) bounds.Encapsulate(copy.bounds);
                _heldCentre = Quaternion.Inverse(item.transform.rotation) * (bounds.center - item.transform.position);
            }

            foreach (var copy in copies) copy.transform.SetParent(_heldPlace, true);
        }

        /// <summary>Moves the shown object to a place relative to the hand.</summary>
        public void PlaceObject(Vector3 position, Quaternion rotation)
        {
            if (_heldPlace) _heldPlace.SetPositionAndRotation(Hand.transform.position + Hand.transform.rotation * position, Hand.transform.rotation * rotation);
        }

        /// <summary>Middle of the shown object, from its own position and along its own axes.</summary>
        internal Vector3 HeldCentre => _heldCentre;

        /// <summary>Middle of the shown object in the world.</summary>
        internal Vector3 HeldCentreInWorld => _heldPlace ? _heldPlace.TransformPoint(_heldCentre) : Hand.transform.position;

        /// <summary>
        /// Where the shown object belongs relative to the hand: the way its Pose Constrainer holds it, or else with
        /// its middle in front of the palm.
        /// </summary>
        internal (Vector3 position, Quaternion rotation) PlaceInHand(HandIdentifier side)
        {
            var root = HeldObject.transform;
            var constrainer = HeldObject.GetComponentInChildren<PoseConstrainer>(true);
            var grip = constrainer ? GripProperties.InUse(new SerializedObject(constrainer), side) : null;
            if (grip == null) return (PalmCentre() - _heldCentre, Quaternion.identity);

            var frame = constrainer.ConstraintTransform;
            var hand = frame.rotation * Quaternion.Euler(grip.Positioning.rotationOffset);
            var back = Quaternion.Inverse(hand);
            return (back * (root.position - frame.TransformPoint(grip.Positioning.positionOffset)), back * root.rotation);
        }

        // Half closed fingertips surround the place where something is held.
        private Vector3 PalmCentre()
        {
            var model = Model();
            var before = model.Read();
            var curled = new HandPoseShape();
            for (int f = 0; f < 5; f++) curled.fingers[f] = model.Curled(f, 0.6f);
            model.Apply(curled);
            var centre = Vector3.zero;
            for (int f = 0; f < 5; f++) centre += model.EndOf(f, model.JointCount(f) - 1) / 5f;
            model.Apply(before);
            return Hand.transform.InverseTransformPoint(centre);
        }

        private void ClearObject()
        {
            foreach (var item in _owned)
                if (item) Object.DestroyImmediate(item);
            _owned.Clear();
            _heldPlace = null;
            HeldObject = null;
        }

        private List<MeshRenderer> CopyVisuals(GameObject item)
        {
            var copies = new List<MeshRenderer>();
            var farLevels = FarLevels(item);
            foreach (var renderer in item.GetComponentsInChildren<Renderer>())
            {
                // The Inspector's own preview hand may be showing on the object.
                if (!renderer.enabled || farLevels.Contains(renderer) || renderer.GetComponentInParent<HandPoseController>()) continue;
                var mesh = MeshOf(renderer);
                if (!mesh) continue;
                var copy = Add(new GameObject(renderer.name, typeof(MeshFilter), typeof(MeshRenderer)));
                copy.transform.SetPositionAndRotation(renderer.transform.position, renderer.transform.rotation);
                copy.transform.localScale = renderer is SkinnedMeshRenderer ? Vector3.one : renderer.transform.lossyScale;
                copy.GetComponent<MeshFilter>().sharedMesh = mesh;
                var visual = copy.GetComponent<MeshRenderer>();
                visual.sharedMaterials = renderer.sharedMaterials;
                _owned.Add(copy);
                copies.Add(visual);
            }

            return copies;
        }

        // Without their LOD Group all levels of detail would show at once.
        private static HashSet<Renderer> FarLevels(GameObject item)
        {
            var far = new HashSet<Renderer>();
            foreach (var group in item.GetComponentsInChildren<LODGroup>())
            {
                var levels = group.GetLODs();
                for (int i = 1; i < levels.Length; i++) far.UnionWith(levels[i].renderers);
                if (levels.Length > 0) far.ExceptWith(levels[0].renderers);
            }

            return far;
        }

        private Mesh MeshOf(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skin)
            {
                var baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                skin.BakeMesh(baked);
                _owned.Add(baked);
                return baked;
            }

            return renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
        }

        private GameObject Add(GameObject item)
        {
            _preview.AddSingleGO(item);
            return item;
        }

        /// <summary>World-space fingertip arcs of a pose, for fitting. Null when the hand has no finger rig.</summary>
        public FingerArcs BakeArcs(int pose)
        {
            var rig = Hand.GetComponentInChildren<HandFingerRig>(true);
            return rig && rig.IsValid ? FingerArcBaker.Bake(Hand, rig, pose, 24) : null;
        }

        /// <summary>Takes one picture per view and joins them left to right, up to three in a row. The caller destroys the texture.</summary>
        public Texture2D TakePictures(IReadOnlyList<string> views, int size)
        {
            int columns = Mathf.Min(3, views.Count);
            int rows = (views.Count + columns - 1) / columns;
            var sheet = new Texture2D(columns * size + (columns - 1) * Gap, rows * size + (rows - 1) * Gap, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            sheet.SetPixels32(new Color32[sheet.width * sheet.height]);
            for (int i = 0; i < views.Count; i++)
            {
                var picture = TakePicture(views[i], size);
                sheet.SetPixels(i % columns * (size + Gap), (rows - 1 - i / columns) * (size + Gap), size, size, picture.GetPixels());
                Object.DestroyImmediate(picture);
            }

            sheet.Apply();
            return sheet;
        }

        private Texture2D TakePicture(string view, int size)
        {
            Aim(HandView.Side(view));
            var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            var active = RenderTexture.active;
            _preview.BeginPreview(new Rect(0f, 0f, size, size), GUIStyle.none);
            _preview.Render(true, true);
            Graphics.Blit(_preview.EndPreview(), target);

            RenderTexture.active = target;
            var picture = new Texture2D(size, size, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            picture.ReadPixels(new Rect(0f, 0f, size, size), 0, 0);
            picture.Apply();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            return picture;
        }

        /// <summary>Takes a picture for an area of a window into a texture that is kept between repaints.</summary>
        internal void Render(Rect area, HandView view, ref RenderTexture picture)
        {
            Aim(view);
            _preview.BeginPreview(area, GUIStyle.none);
            _preview.Render(true, true);
            var result = (RenderTexture)_preview.EndPreview();
            if (picture && (picture.width != result.width || picture.height != result.height))
            {
                picture.Release();
                Object.DestroyImmediate(picture);
            }

            if (!picture)
            {
                var format = result.descriptor;
                format.msaaSamples = 1;
                format.depthBufferBits = 0;
                picture = new RenderTexture(format) { hideFlags = HideFlags.HideAndDontSave };
            }

            var active = RenderTexture.active;
            Graphics.Blit(result, picture);
            RenderTexture.active = active;
        }

        /// <summary>Keeps the camera where it is from now on, so the picture stays still while fingers move.</summary>
        public void HoldFraming()
        {
            var bounds = HandBounds();
            bounds.Expand(bounds.size * 0.2f);
            _framing = bounds;
        }

        /// <summary>Where a world position is in an area that shows a view.</summary>
        internal Vector2 ToArea(Rect area, HandView view, Vector3 position)
        {
            Aim(view);
            var seen = _preview.camera.transform.InverseTransformPoint(position);
            return area.center + new Vector2(seen.x, -seen.y) * PixelsPerMetre(area);
        }

        /// <summary>
        /// The world position under the mouse that is as far from a joint as its bone is long, on the same side of
        /// the joint, towards or away from the camera, as the bone's end is now.
        /// </summary>
        internal Vector3 FromArea(Rect area, HandView view, Vector2 mouse, Vector3 joint, Vector3 end)
        {
            Aim(view);
            var camera = _preview.camera.transform;
            var from = camera.InverseTransformPoint(joint);
            var now = camera.InverseTransformPoint(end) - from;
            var pixels = (mouse - area.center) / PixelsPerMetre(area);
            var flat = new Vector2(pixels.x - from.x, -pixels.y - from.y);
            float depth = Mathf.Sqrt(Mathf.Max(0f, now.sqrMagnitude - flat.sqrMagnitude));
            return camera.TransformPoint(from + new Vector3(flat.x, flat.y, now.z < 0f ? -depth : depth));
        }

        /// <summary>How far the mouse moved in the plane of a view, along the hand's axes.</summary>
        internal Vector3 Travel(Rect area, HandView view, Vector2 delta)
        {
            Aim(view);
            var world = _preview.camera.transform.TransformDirection(new Vector3(delta.x, -delta.y) / PixelsPerMetre(area));
            return Hand.transform.InverseTransformDirection(world);
        }

        /// <summary>A turn relative to the hand by dragging the mouse, around the axes of a view.</summary>
        internal Quaternion Turn(HandView view, Vector2 delta)
        {
            Aim(view);
            var camera = _preview.camera.transform;
            var up = Hand.transform.InverseTransformDirection(camera.up);
            var right = Hand.transform.InverseTransformDirection(camera.right);
            return Quaternion.AngleAxis(-delta.x * 0.5f, up) * Quaternion.AngleAxis(-delta.y * 0.5f, right);
        }

        private float PixelsPerMetre(Rect area) => area.height * 0.5f / _preview.camera.orthographicSize;

        private void Aim(HandView view)
        {
            var bounds = _framing ?? HandBounds();
            var direction = _frame.rotation * view.From;
            var camera = _preview.camera;
            camera.orthographicSize = Mathf.Max(0.02f, bounds.extents.magnitude * Margin / Mathf.Max(0.1f, view.Zoom));
            camera.transform.SetPositionAndRotation(bounds.center + direction * 5f, Quaternion.LookRotation(-direction, _frame.rotation * view.Up));
            _preview.lights[0].transform.rotation = camera.transform.rotation * Quaternion.Euler(35f, 30f, 0f);
            _preview.lights[1].transform.rotation = camera.transform.rotation * Quaternion.Euler(-20f, -140f, 0f);
        }

        private Bounds HandBounds()
        {
            var bounds = new Bounds(Hand.transform.position, Vector3.one * 0.05f);
            bool any = false;
            foreach (var renderer in Hand.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled) continue;
                if (any) bounds.Encapsulate(renderer.bounds);
                else bounds = renderer.bounds;
                any = true;
            }

            return bounds;
        }

        /// <summary>Saves pictures from several sides as one PNG and returns its full path.</summary>
        public string SavePictures(IReadOnlyList<string> views, int size, string folder, string fileName)
        {
            if (string.IsNullOrEmpty(folder)) folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Temp", "HandPoses");
            Directory.CreateDirectory(folder);
            foreach (char invalid in Path.GetInvalidFileNameChars()) fileName = fileName.Replace(invalid, '_');
            string path = Path.GetFullPath(Path.Combine(folder, fileName + ".png"));
            var sheet = TakePictures(views, size);
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            return path;
        }

        public void Dispose()
        {
            ClearObject();
            if (_wrapper) Object.DestroyImmediate(_wrapper.gameObject);
            _preview.Cleanup();
        }
    }
}
