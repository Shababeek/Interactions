using System.Collections.Generic;
using Shababeek.Interactions.Shababeek.Interactions;
using UnityEngine;

namespace Shababeek.Interactions
{
    /// <summary>
    /// A multi-socket that arranges objects in a grid pattern.
    /// Perfect for organizing objects in rows and columns like inventory grids, shelves, or display cases.
    /// </summary>
    [AddComponentMenu("Shababeek/Interactions/Interactables/Grid Multi Socket")]
    public class GridMultiSocket : AbstractSocket
    {
        [Header("Grid Settings")]
        [Tooltip("Number of columns (X) and rows (Y) in the grid.")]
        [SerializeField] private Vector2Int gridSize = new Vector2Int(3, 3);
        [Tooltip("Spacing between grid slots in X and Y directions.")]
        [SerializeField] private Vector2 spacing = new Vector2(1f, 1f);
        [Tooltip("The plane orientation for the grid layout.")]
        [SerializeField] private LocalDirection gridPlane = LocalDirection.Forward;

        [Header("Scale")]
        [Tooltip("Uniform scale for the entire grid - similar to scaling the transform.")]
        [SerializeField] private float gridScale = 1f;

        [Header("Positioning")]
        [Tooltip("Local space offset for the grid center.")]
        [SerializeField] private Vector3 localOffset = Vector3.zero;
        [Tooltip("Whether to center the grid at the offset position.")]
        [SerializeField] private bool centerGrid = true;

        [Header("Pivot Settings")]
        [Tooltip("Rotation offset applied to all grid pivots.")]
        [SerializeField] private Vector3 pivotRotationOffset = Vector3.zero;

        private readonly List<Transform> _gridPivots = new();
        private readonly Dictionary<Transform, int> _occupiedSlots = new();

        private void Awake()
        {
            CreateGridPivots();
        }

        /// <summary>Number of slots in the grid.</summary>
        public int SocketsCount()
        {
            return gridSize.x * gridSize.y;
        }

        private void CreateGridPivots()
        {
            _gridPivots.Clear();
            _occupiedSlots.Clear();

            var scaledOffset = localOffset * gridScale;

            for (int row = 0; row < gridSize.y; row++)
            {
                for (int col = 0; col < gridSize.x; col++)
                {
                    var gridIndex = row * gridSize.x + col;
                    var pivot = new GameObject($"GridPivot_{col}_{row}").transform;
                    pivot.SetParent(Pivot);

                    var localPos = CalculateGridPosition(col, row);
                    pivot.localPosition = localPos + scaledOffset;
                    pivot.localRotation = Quaternion.Euler(pivotRotationOffset);

                    _gridPivots.Add(pivot);
                }
            }
        }

        private Vector3 CalculateGridPosition(int col, int row)
        {
            var scaledSpacing = spacing * gridScale;

            var centerOffset = centerGrid
                ? new Vector2((gridSize.x - 1) * scaledSpacing.x * 0.5f, (gridSize.y - 1) * scaledSpacing.y * 0.5f)
                : Vector2.zero;

            var gridPos = new Vector2(col * scaledSpacing.x - centerOffset.x, row * scaledSpacing.y - centerOffset.y);

            return gridPlane switch
            {
                LocalDirection.Forward => new Vector3(gridPos.x, gridPos.y, 0),
                LocalDirection.Back => new Vector3(-gridPos.x, gridPos.y, 0),
                LocalDirection.Right => new Vector3(0, gridPos.y, -gridPos.x),
                LocalDirection.Left => new Vector3(0, gridPos.y, gridPos.x),
                LocalDirection.Up => new Vector3(gridPos.x, 0, -gridPos.y),
                LocalDirection.Down => new Vector3(gridPos.x, 0, gridPos.y),
                _ => new Vector3(gridPos.x, gridPos.y, 0)
            };
        }

        public override (Vector3 position, Quaternion rotation) GetPivotForSocketable(Socketable socketable)
        {
            var closestPivot = FindClosestAvailableSlot(socketable.transform.position);
            if (closestPivot != null)
            {
                return (closestPivot.position, closestPivot.rotation);
            }

            var scaledOffset = localOffset * gridScale;
            return (transform.TransformPoint(scaledOffset), transform.rotation * Quaternion.Euler(pivotRotationOffset));
        }

        internal override Transform Insert(Socketable socketable)
        {
            var closestPivot = FindClosestAvailableSlot(socketable.transform.position);
            if (closestPivot == null) return null;
            var slotIndex = _gridPivots.IndexOf(closestPivot);
            _occupiedSlots[closestPivot] = slotIndex;
            base.Insert(socketable);
            return closestPivot;
        }

        public override void Remove(Socketable socketable)
        {
            var pivotTransform = socketable.SocketTransform;
            if (pivotTransform != null && _occupiedSlots.ContainsKey(pivotTransform))
            {
                _occupiedSlots.Remove(pivotTransform);
            }

            base.Remove(socketable);
        }

        public override bool CanSocket()
        {
            return _occupiedSlots.Count < _gridPivots.Count;
        }

        /// <summary>Nearest free slot to a world position, or null when the grid is full.</summary>
        public Transform FindClosestAvailableSlot(Vector3 worldPosition)
        {
            Transform closestPivot = null;
            float closestDistance = float.MaxValue;

            foreach (var pivot in _gridPivots)
            {
                if (_occupiedSlots.ContainsKey(pivot)) continue;

                var distance = Vector3.Distance(worldPosition, pivot.position);
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestPivot = pivot;
                }
            }

            return closestPivot;
        }

        private Vector3 GetPlaneNormal()
        {
            return gridPlane switch
            {
                LocalDirection.Forward => Vector3.forward,
                LocalDirection.Back => Vector3.back,
                LocalDirection.Right => Vector3.right,
                LocalDirection.Left => Vector3.left,
                LocalDirection.Up => Vector3.up,
                LocalDirection.Down => Vector3.down,
                _ => Vector3.forward
            };
        }

        private void OnValidate()
        {
            gridSize.x = Mathf.Max(1, gridSize.x);
            gridSize.y = Mathf.Max(1, gridSize.y);
            spacing.x = Mathf.Max(0.1f, spacing.x);
            spacing.y = Mathf.Max(0.1f, spacing.y);
            gridScale = Mathf.Max(0.01f, gridScale);

            // Prefab assets also get OnValidate in Play mode; they have no scene and can't be reparented into.
            if (Application.isPlaying && gameObject.scene.IsValid() && _gridPivots.Count != gridSize.x * gridSize.y)
            {
                CreateGridPivots();
            }
        }

        private void OnDrawGizmos()
        {
            DrawGrid(false);
        }

        private void OnDrawGizmosSelected()
        {
            DrawGrid(true);
        }

        private void DrawGrid(bool selected)
        {
            var oldMatrix = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;

            var scaledSpacing = spacing * gridScale;
            var scaledOffset = localOffset * gridScale;
            var sphereRadius = 0.1f * gridScale;

            var planeNormal = GetPlaneNormal();
            var planeSize = new Vector2(
                (gridSize.x - 1) * scaledSpacing.x + gridScale,
                (gridSize.y - 1) * scaledSpacing.y + gridScale
            );

            Gizmos.color = selected ? new Color(0f, 1f, 1f, 0.3f) : new Color(0f, 1f, 1f, 0.1f);

            var planeThickness = gridPlane switch
            {
                LocalDirection.Forward or LocalDirection.Back => new Vector3(planeSize.x, planeSize.y, 0.1f * gridScale),
                LocalDirection.Right or LocalDirection.Left => new Vector3(0.1f * gridScale, planeSize.y, planeSize.x),
                LocalDirection.Up or LocalDirection.Down => new Vector3(planeSize.x, 0.1f * gridScale, planeSize.y),
                _ => new Vector3(planeSize.x, planeSize.y, 0.1f * gridScale)
            };

            Gizmos.DrawCube(scaledOffset, planeThickness);

            Gizmos.color = selected ? Color.cyan : new Color(0f, 1f, 1f, 0.7f);

            for (int row = 0; row < gridSize.y; row++)
            {
                for (int col = 0; col < gridSize.x; col++)
                {
                    var gridPos = CalculateGridPosition(col, row) + scaledOffset;
                    Gizmos.DrawWireSphere(gridPos, sphereRadius);
                }
            }

            Gizmos.matrix = oldMatrix;
        }
    }
}