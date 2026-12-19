using System;
using UnityEngine;
using Shababeek.ReactiveVars;
using Shababeek.ReactiveVars.Rx;

namespace Shababeek.Interactions
{
    /// <summary>How the hand position is turned into a stick angle.</summary>
    public enum JoystickProjectionMethod
    {
        DirectionProjection,
        PlaneIntersection
    }
    
    /// <summary>
    /// Joystick-style interactable that allows constrained rotation around X (pitch) and Z (yaw) axes.
    /// Uses plane projection for natural, intuitive joystick control with configurable angle limits.
    /// </summary>
    [AddComponentMenu("Shababeek/Interactions/Interactables/Joystick")]
    public class JoystickInteractable : ConstrainedInteractableBase
    {
        [Tooltip("Height at which the hand will hold the joystick during interaction.")]
        [SerializeField] private float projectionPlaneHeight = 0.3f;

        [Tooltip("Method used to project hand position onto rotation plane.")]
        [SerializeField] private JoystickProjectionMethod projectionMethod = JoystickProjectionMethod.DirectionProjection;

        [Tooltip("X-axis (pitch) rotation range in degrees. x=minimum, y=maximum.")]
        [SerializeField] private Vector2 xRotationRange = new Vector2(-45f, 45f);

        [Tooltip("Z-axis (yaw) rotation range in degrees. x=minimum, y=maximum.")]
        [SerializeField] private Vector2 zRotationRange = new Vector2(-45f, 45f);

        [Tooltip("Event invoked whenever the joystick rotation changes, passing the normalized rotation vector.")]
        [SerializeField] private Vector2UnityEvent onRotationChanged = new();

        [Header("Lock")]
        [Tooltip("When locked, the joystick ignores hand input and stays centered. Used e.g. to disable crane movement while a server is carried.")]
        [SerializeField] private bool isLocked = false;

        [Tooltip("Hand push angle (degrees) past which a 'blocked' buzz fires while locked.")]
        [SerializeField] private float lockedPushDeadzone = 5f;

        [Tooltip("Haptic amplitude (0-1) pulsed when the player pushes the locked joystick.")]
        [SerializeField] private float lockedVibrationAmplitude = 0.5f;

        [Tooltip("Haptic pulse duration in seconds.")]
        [SerializeField] private float lockedVibrationDuration = 0.08f;

        [Tooltip("Seconds between haptic pulses while the player keeps pushing the locked joystick.")]
        [SerializeField] private float lockedVibrationInterval = 0.15f;

        private float _lockedHapticTimer;

        [ReadOnly, SerializeField] private Vector2 currentRotation = Vector2.zero;
        [ReadOnly, SerializeField] private Vector2 normalizedRotation = Vector2.zero;

        private Quaternion _originalRotation;
        private float _returnTimer;
        
        private const float MaxAngleLimit = 85f;


        /// <summary>
        /// Observable that fires when the joystick's rotation changes.
        /// </summary>
        public IObservable<Vector2> OnRotationChanged => onRotationChanged.AsObservable();
        
        /// <summary>Current tilt in degrees (x is pitch, y is yaw).</summary>
        public Vector2 CurrentRotation => currentRotation;

        /// <summary>Current tilt mapped to 0-1 across each axis range.</summary>
        public Vector2 NormalizedRotation => normalizedRotation;

        /// <summary>
        /// When true, the joystick ignores hand input and snaps back to its centered (original) rotation.
        /// Use to stop horizontal crane movement while a server is held — vertical movement stays on the drawer/lever.
        /// </summary>
        public bool IsLocked
        {
            get => isLocked;
            set
            {
                if (isLocked == value) return;
                isLocked = value;
                if (isLocked) ResetToOriginal();
            }
        }
        
        /// <summary>
        /// X-axis rotation range (pitch). x=min, y=max. Clamped to ±85°.
        /// </summary>
        public Vector2 XRotationRange
        {
            get => xRotationRange;
            set
            {
                xRotationRange = new Vector2(
                    Mathf.Clamp(value.x, -MaxAngleLimit, value.y - 1f),
                    Mathf.Clamp(value.y, value.x + 1f, MaxAngleLimit)
                );
            }
        }
        
        /// <summary>
        /// Z-axis rotation range (yaw). x=min, y=max. Clamped to ±85°.
        /// </summary>
        public Vector2 ZRotationRange
        {
            get => zRotationRange;
            set
            {
                zRotationRange = new Vector2(
                    Mathf.Clamp(value.x, -MaxAngleLimit, value.y - 1f),
                    Mathf.Clamp(value.y, value.x + 1f, MaxAngleLimit)
                );
            }
        }
        
        /// <summary>Height of the plane the hand is projected onto, above the stick base.</summary>
        public float ProjectionPlaneHeight
        {
            get => projectionPlaneHeight;
            set => projectionPlaneHeight = Mathf.Max(0.01f, value);
        }
        
        /// <summary>How the hand position is turned into a stick angle.</summary>
        public JoystickProjectionMethod ProjectionMethod
        {
            get => projectionMethod;
            set => projectionMethod = value;
        }
        
        private void Start()
        {
            _originalRotation = interactableObject.transform.localRotation;
            UpdateCurrentRotationFromTransform();
        }
        
        protected override void HandleObjectMovement(Vector3 target)
        {
            if (!IsSelected || IsReturning) return;

            if (isLocked)
            {
                HandleLockedFeedback(target);
                return;
            }

            CalculateAndApplyRotation(target);
            UpdateDebugValues();
            InvokeEvents();
        }

        /// <summary>
        /// While locked the stick stays centered, but the hand still moves — buzz the controller
        /// (throttled) whenever the player pushes past the deadzone, so a blocked move is felt.
        /// </summary>
        private void HandleLockedFeedback(Vector3 handWorldPosition)
        {
            if (CurrentInteractor == null) return;

            var push = CalculateAngle(handWorldPosition, interactableObject.transform).magnitude;
            if (push < lockedPushDeadzone)
            {
                _lockedHapticTimer = 0f;
                return;
            }

            _lockedHapticTimer -= Time.deltaTime;
            if (_lockedHapticTimer > 0f) return;

            CurrentInteractor.SendHapticImpulse(lockedVibrationAmplitude, lockedVibrationDuration);
            _lockedHapticTimer = lockedVibrationInterval;
        }

        protected override void HandleObjectDeselection()
        {
            _returnTimer = 0f;
            //TODO: Snap to nearest step if stepped movement is implemented
        }

        private void CalculateAndApplyRotation(Vector3 handWorldPosition)
        {
            if (CurrentInteractor == null) return;
            var pivot = interactableObject.transform;

            var angle = CalculateAngle(handWorldPosition, pivot);
            angle = ClampAngles(angle);
            currentRotation = angle;
            ApplyRotationToTransform();
        }

        private Vector2 ClampAngles(Vector2 angle)
        {
            angle.x = Mathf.Clamp(angle.x, xRotationRange.x, xRotationRange.y);
            angle.y = Mathf.Clamp(angle.y, zRotationRange.x, zRotationRange.y);
            return angle;
        }

        private Vector2 CalculateAngle(Vector3 handWorldPosition, Transform pivot)
        {
            Vector3 localOffset;
            if (projectionMethod == JoystickProjectionMethod.DirectionProjection)
            {
                localOffset = CalculateAngleDirectionProjection(handWorldPosition, pivot);
            }
            else
            {
                localOffset = CalculateAnglePlaneIntersection(handWorldPosition, pivot);
            }

            Vector2 angle;
            angle.x = CalculateAngleFromOffset(localOffset.z, projectionPlaneHeight);
            angle.y = CalculateAngleFromOffset(-localOffset.x, projectionPlaneHeight);
            return angle;
        }

        private Vector3 CalculateAngleDirectionProjection(Vector3 handWorldPosition, Transform pivot)
        {
            var direction = handWorldPosition - pivot.position;
            direction = transform.InverseTransformDirection(direction);
            return  Vector3.ProjectOnPlane(direction, Vector3.up);
        }

        private Vector3 CalculateAnglePlaneIntersection(Vector3 handWorldPosition, Transform pivot)
        {
            Vector3 handLocal = transform.InverseTransformPoint(handWorldPosition);
            float scale = projectionPlaneHeight / Mathf.Max(0.01f, handLocal.y);

            return new Vector3(
                handLocal.x * scale,
                0,
                handLocal.z * scale
            );
        }
        

        private float CalculateAngleFromOffset(float offset, float height)
        {
            return Mathf.Atan2(offset, height) * Mathf.Rad2Deg;
        }

        private void ApplyRotationToTransform()
        { 
            var xRot = Quaternion.AngleAxis(currentRotation.x, Vector3.right);
            var zRot = Quaternion.AngleAxis(currentRotation.y, Vector3.forward);
            interactableObject.transform.localRotation = _originalRotation * xRot * zRot;
        }

        private void UpdateCurrentRotationFromTransform()
        {
            Vector3 eulerAngles = interactableObject.transform.localRotation.eulerAngles;
            
            float x = NormalizeAngle(eulerAngles.x);
            float z = NormalizeAngle(eulerAngles.z);
            
            currentRotation = new Vector2(x, z);
        }

        private void UpdateDebugValues()
        {
            // Calculate normalized values (0-1)
            normalizedRotation = new Vector2(
                Mathf.InverseLerp(xRotationRange.x, xRotationRange.y, currentRotation.x),
                Mathf.InverseLerp(zRotationRange.x, zRotationRange.y, currentRotation.y)
            );
        }
        
        protected override void HandleReturnToOriginalPosition()
        {
            _returnTimer += Time.deltaTime * returnSpeed;
            var localRotation = interactableObject.transform.localRotation;
            localRotation = Quaternion.Lerp(localRotation, _originalRotation, _returnTimer);
            interactableObject.transform.localRotation = localRotation;
            
            UpdateCurrentRotationFromTransform();
            UpdateDebugValues();
            InvokeEvents();
            
            if (Quaternion.Angle(interactableObject.transform.localRotation, _originalRotation) < 1f)
            {
                IsReturning = false;
                interactableObject.transform.localRotation = _originalRotation;
                UpdateCurrentRotationFromTransform();
            }
        }

        private float NormalizeAngle(float angle)
        {
            while (angle > 180f) angle -= 360f;
            while (angle < -180f) angle += 360f;
            return angle;
        }
        
        private void InvokeEvents()
        {
            var normalizedAngle = currentRotation;
            normalizedAngle.x /= Mathf.Abs(xRotationRange.x - xRotationRange.y);
            normalizedAngle.y /= Mathf.Abs(zRotationRange.x - zRotationRange.y);
            onRotationChanged?.Invoke(normalizedAngle);
        }


        private void SetRotation(float xAngle, float zAngle)
        {
            Vector2 clampedAngles = new Vector2(
                Mathf.Clamp(xAngle, xRotationRange.x, xRotationRange.y),
                Mathf.Clamp(zAngle, zRotationRange.x, zRotationRange.y)
            );
            
            currentRotation = clampedAngles;
            ApplyRotationToTransform();
            UpdateDebugValues();
            InvokeEvents();
        }


        /// <summary>Tilts the stick to a 0-1 position on each axis.</summary>
        public void SetNormalizedRotation(float normalizedX, float normalizedZ)
        {
            float xAngle = Mathf.Lerp(xRotationRange.x, xRotationRange.y, normalizedX);
            float zAngle = Mathf.Lerp(zRotationRange.x, zRotationRange.y, normalizedZ);
            
            SetRotation(xAngle, zAngle);
        }
        /// <summary>Returns the stick to its rest rotation.</summary>
        public void ResetToOriginal()
        {
            interactableObject.transform.localRotation = _originalRotation;
            UpdateCurrentRotationFromTransform();
            IsReturning = false;
            UpdateDebugValues();
            InvokeEvents();
        }

        private void OnValidate()
        {
            // Ensure min < max
            if (xRotationRange.x >= xRotationRange.y)
            {
                xRotationRange.y = xRotationRange.x + 1f;
            }
            
            if (zRotationRange.x >= zRotationRange.y)
            {
                zRotationRange.y = zRotationRange.x + 1f;
            }
            
            // Clamp to ±85°
            xRotationRange.x = Mathf.Clamp(xRotationRange.x, -MaxAngleLimit, MaxAngleLimit);
            xRotationRange.y = Mathf.Clamp(xRotationRange.y, -MaxAngleLimit, MaxAngleLimit);
            zRotationRange.x = Mathf.Clamp(zRotationRange.x, -MaxAngleLimit, MaxAngleLimit);
            zRotationRange.y = Mathf.Clamp(zRotationRange.y, -MaxAngleLimit, MaxAngleLimit);
            
            returnSpeed = Mathf.Clamp(returnSpeed, 1f, 20f);
            projectionPlaneHeight = Mathf.Max(0.01f, projectionPlaneHeight);
        }

 
        private void OnDrawGizmos()
        {
            if (interactableObject == null) return;
            
            DrawJoystickVisualization();
        }
        
        private void OnDrawGizmosSelected()
        {
            if (interactableObject == null) return;
            
            DrawJoystickVisualization(true);
            DrawProjectionPlane();
            DrawRotationLimits();
        }
        

        private void DrawJoystickVisualization(bool selected = false)
        {
            var position = interactableObject.transform.position;
            
            Gizmos.color = selected ? Color.yellow : new Color(1f, 1f, 0f, 0.5f);
            Gizmos.DrawWireSphere(position, 0.02f);
            
            if (Application.isPlaying)
            {
                var forward = interactableObject.transform.forward;
                Gizmos.color = selected ? Color.green : new Color(0f, 1f, 0f, 0.7f);
                Gizmos.DrawRay(position, forward * 0.3f);
            }
        }
        
        private void DrawProjectionPlane()
        {
            Transform pivot = interactableObject.transform;
            Vector3 planeCenter = pivot.position + pivot.up * projectionPlaneHeight;
            float planeSize = 0.3f;
            
            // Draw projection plane
            Gizmos.color = new Color(0f, 1f, 1f, 0.2f);
            DrawPlane(planeCenter, pivot.up, pivot.forward, pivot.right, planeSize);
            
            // Draw support line
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(pivot.position, planeCenter);
        }
        
        private void DrawPlane(Vector3 center, Vector3 normal, Vector3 forward, Vector3 right, float size)
        {
            Vector3 topLeft = center + forward * size - right * size;
            Vector3 topRight = center + forward * size + right * size;
            Vector3 bottomLeft = center - forward * size - right * size;
            Vector3 bottomRight = center - forward * size + right * size;
            
            Gizmos.DrawLine(topLeft, topRight);
            Gizmos.DrawLine(topRight, bottomRight);
            Gizmos.DrawLine(bottomRight, bottomLeft);
            Gizmos.DrawLine(bottomLeft, topLeft);
            Gizmos.DrawLine(topLeft, bottomRight);
            Gizmos.DrawLine(topRight, bottomLeft);
        }
        
        private void DrawRotationLimits()
        {
            var position = interactableObject.transform.position;
            float radius = 0.5f;
            
            // Draw X rotation limits (pitch) - Red
            Gizmos.color = Color.red;
            var minRotX = Quaternion.AngleAxis(xRotationRange.x, transform.right);
            var maxRotX = Quaternion.AngleAxis(xRotationRange.y, transform.right);
            var minDirX = minRotX * transform.forward;
            var maxDirX = maxRotX * transform.forward;
            Gizmos.DrawRay(position, minDirX * radius);
            Gizmos.DrawRay(position, maxDirX * radius);
            
            // Draw Z rotation limits (yaw) - Blue
            Gizmos.color = Color.blue;
            var minRotZ = Quaternion.AngleAxis(zRotationRange.x, transform.forward);
            var maxRotZ = Quaternion.AngleAxis(zRotationRange.y, transform.forward);
            var minDirZ = minRotZ * transform.up;
            var maxDirZ = maxRotZ * transform.up;
            Gizmos.DrawRay(position, minDirZ * radius);
            Gizmos.DrawRay(position, maxDirZ * radius);
        }
    }
}