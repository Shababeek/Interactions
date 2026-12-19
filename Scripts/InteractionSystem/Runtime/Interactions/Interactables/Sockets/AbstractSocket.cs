using System;
using Shababeek.ReactiveVars.Rx;
using UnityEngine;
using UnityEngine.Events;

namespace Shababeek.Interactions
{
    /// <summary>
    /// Base class for socket components that can receive socketable objects.
    /// Handles socket connection, disconnection, and hover events.
    /// </summary>
    [Serializable]
    public abstract class AbstractSocket : MonoBehaviour
    {
        [Tooltip("Categories this socket will accept. Leave empty (Nothing) to accept any Socketable (legacy behavior).")]
        [SerializeField] private SocketMask acceptedCategories;

        [Tooltip("Event invoked when a socketable object is successfully connected to this socket.")]
        [SerializeField] private UnityEvent<Socketable> onSocketConnected = new();

        [Tooltip("Event invoked when a socketable object is disconnected from this socket.")]
        [SerializeField] private UnityEvent<Socketable> onSocketDisconnected = new();

        [Tooltip("Event invoked when a socketable object starts hovering near this socket.")]
        [SerializeField] private UnityEvent<Socketable> onHoverStart = new();

        [Tooltip("Event invoked when a socketable object stops hovering near this socket.")]
        [SerializeField] private UnityEvent<Socketable> onHoverEnd = new();

        /// <summary>
        /// The pivot transform where socketable objects will be positioned.
        /// </summary>
        public virtual Transform Pivot => transform;

        /// <summary>
        /// Observable that fires when a socketable object is connected to this socket.
        /// </summary>
        public IObservable<Socketable> OnSocketConnected => onSocketConnected.AsObservable();

        /// <summary>
        /// Observable that fires when a socketable object is disconnected from this socket.
        /// </summary>
        public IObservable<Socketable> OnSocketDisconnected => onSocketDisconnected.AsObservable();

        /// <summary>
        /// Observable that fires when a socketable object starts hovering near this socket.
        /// </summary>
        public IObservable<Socketable> OnHoverStart => onHoverStart.AsObservable();

        /// <summary>
        /// Observable that fires when a socketable object stops hovering near this socket.
        /// </summary>
        public IObservable<Socketable> OnHoverEnd => onHoverEnd.AsObservable();

        /// <summary>
        /// Called when a socketable object gets near the socket.
        /// </summary>
        public virtual void StartHovering(Socketable socketable)
        {
            onHoverStart.Invoke(socketable);
        }

        /// <summary>
        /// Gets the pivot position and rotation for a specific socketable.
        /// </summary>
        public virtual (Vector3 position, Quaternion rotation) GetPivotForSocketable(Socketable socketable)
        {
            return (Pivot.position, Pivot.rotation);
        }

        /// <summary>
        /// Called when a socketable object is no longer near the socket.
        /// </summary>
        public virtual void EndHovering(Socketable socketable)
        {
            onHoverEnd.Invoke(socketable);
        }

        /// <summary>
        /// Inserts a socketable into this socket. Called internally by Socketable.
        /// </summary>
        internal virtual Transform Insert(Socketable socketable)
        {
            onSocketConnected.Invoke(socketable);
            return Pivot;
        }

        /// <summary>
        /// Local scale a socketed item should take under its pivot. Returns false to keep the
        /// item's authored scale.
        /// </summary>
        public virtual bool TryGetSocketedScale(Socketable socketable, out Vector3 localScale)
        {
            localScale = Vector3.one;
            return false;
        }

        /// <summary>
        /// Removes a socketable from this socket. Called internally by Socketable.
        /// </summary>
        public virtual void Remove(Socketable socketable)
        {
            onSocketDisconnected.Invoke(socketable);
        }

        /// <summary>
        /// Checks if the socket can accept a new socketable object.
        /// </summary>
        public abstract bool CanSocket();

        /// <summary>
        /// Returns true if this socket accepts the given socketable based on its category bitmask.
        /// An empty acceptedCategories mask (0) accepts anything.
        /// </summary>
        public virtual bool CanSocket(Socketable socketable)
        {
            if (acceptedCategories.IsEmpty) return true;
            if (socketable == null) return false;
            return acceptedCategories.Overlaps(socketable.SocketableMask);
        }
    }
}