using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// What to build. Only <see cref="type"/> is required; anything left null keeps the component's default,
    /// or its current value when the object is already that kind of interactable.
    /// </summary>
    [Serializable]
    public class InteractableSpec
    {
        /// <summary>One of <see cref="InteractableBuilder.Types"/>.</summary>
        public string type;
        /// <summary>Name for a new object.</summary>
        public string name;
        /// <summary>Existing object that gets the component. Leave empty to wrap the part, or to create a simple shape.</summary>
        public string target;
        /// <summary>The part that moves, such as the lever arm and not the whole lever. Ignored for grabbables.</summary>
        public string part;
        /// <summary>Parent for a new object.</summary>
        public string parent;
        /// <summary>Local position of a new object, x,y,z.</summary>
        public float[] position;
        /// <summary>Local rotation of a new object in degrees, x,y,z.</summary>
        public float[] rotation;
        /// <summary>Turning or sliding axis: x, y, z, or -x, -y, -z for sliding the other way.</summary>
        public string axis;
        /// <summary>Hinge position relative to the part, x,y,z in the part's local space. The part's own origin by default.</summary>
        public float[] pivot;
        /// <summary>Lowest angle in degrees from the rest pose. Lever, toggle switch, door, joystick.</summary>
        public float? min;
        /// <summary>Highest angle in degrees from the rest pose. Lever, toggle switch, door, joystick.</summary>
        public float? max;
        /// <summary>Travel in metres from the rest position. Drawer, slider.</summary>
        public float? distance;
        /// <summary>Number of steps. Dial, slider, toggle switch.</summary>
        public int? steps;
        /// <summary>Step it starts on, from 0.</summary>
        public int? start;
        /// <summary>Total sweep in degrees. Dial.</summary>
        public float? sweep;
        /// <summary>Whether the last step leads back to the first. Dial.</summary>
        public bool? wrap;
        /// <summary>Full turns allowed each way. Wheel.</summary>
        public float? turns;
        /// <summary>Goes back to rest when let go.</summary>
        public bool? returns;
        /// <summary>Starts latched shut. Door.</summary>
        public bool? locked;
        /// <summary>left, right or both.</summary>
        public string hands;
        /// <summary>Button that grabs it: grip, trigger or any.</summary>
        public string button;
        /// <summary>Stays put until first grabbed. Grabbable, item.</summary>
        public bool? kinematic;
        /// <summary>Keeps the hand's speed when let go. Grabbable, item, two handed.</summary>
        public bool? throwable;
        /// <summary>Text on a new button.</summary>
        public string label;
        /// <summary>How far the cap of a button moves, in metres.</summary>
        public float? depth;
        /// <summary>Detection radius in metres. Socket.</summary>
        public float? radius;
        /// <summary>Variable that receives the value, or for a button the event it raises. Created when missing.</summary>
        public string output;
        /// <summary>Variable Container for a new variable or event. Next to the scene by default.</summary>
        public string container;
    }

    /// <summary>What a build did.</summary>
    public class BuildResult
    {
        /// <summary>Whether it worked. When false, nothing was changed.</summary>
        public bool ok;
        /// <summary>Why it failed.</summary>
        public string error;
        /// <summary>Hierarchy path of the interactable.</summary>
        public string path;
        /// <summary>Component type.</summary>
        public string type;
        /// <summary>Things worth knowing, such as a collider that was added.</summary>
        public List<string> notes = new();
        /// <summary>The object that was built.</summary>
        [NonSerialized] public GameObject gameObject;
    }
}
