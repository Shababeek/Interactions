#if UNITY_EDITOR
using System;
using Shababeek.Interactions.Core;
using UnityEngine;

namespace Shababeek.Interactions.Automation
{
    /// <summary>Buttons a script can press on a <see cref="ScriptedHandInputProvider"/>.</summary>
    public enum ScriptedButton
    {
        Trigger,
        Grip,
        A,
        B
    }

    /// <summary>
    /// Hand input provider driven entirely from code. Used by <see cref="PlaytestDriver"/> so
    /// scripted presses flow through the normal interaction pipeline.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class ScriptedHandInputProvider : MonoBehaviour, IHandInputProvider
    {
        private readonly ButtonObservable _trigger = new();
        private readonly ButtonObservable _grip = new();
        private readonly ButtonObservable _aButton = new();
        private readonly ButtonObservable _bButton = new();
        private readonly float[] _fingers = new float[5];

        /// <summary>Observable for trigger button state changes.</summary>
        public IObservable<VRButtonState> TriggerObservable => _trigger.OnStateChanged;

        /// <summary>Observable for grip button state changes.</summary>
        public IObservable<VRButtonState> GripObservable => _grip.OnStateChanged;

        /// <summary>Observable for A button state changes.</summary>
        public IObservable<VRButtonState> AButtonObservable => _aButton.OnStateChanged;

        /// <summary>Observable for B button state changes.</summary>
        public IObservable<VRButtonState> BButtonObservable => _bButton.OnStateChanged;

        /// <summary>Thumbstick axis reported to consumers. Set from script.</summary>
        public Vector2 Thumbstick { get; set; }

        /// <summary>Finger curl by index (0=Thumb .. 4=Pinky).</summary>
        public float this[int fingerIndex] => fingerIndex is >= 0 and < 5 ? _fingers[fingerIndex] : 0f;

        /// <summary>Finger curl by name.</summary>
        public float this[FingerName finger] => this[(int)finger];

        /// <summary>Scripted input outranks live and playback providers.</summary>
        public int Priority => 2000;

        /// <summary>Presses or releases a button, curling the matching fingers.</summary>
        public void SetButton(ScriptedButton button, bool down)
        {
            float curl = down ? 1f : 0f;
            switch (button)
            {
                case ScriptedButton.Trigger:
                    _fingers[(int)FingerName.Index] = curl;
                    _trigger.ButtonState = down;
                    break;
                case ScriptedButton.Grip:
                    _fingers[(int)FingerName.Middle] = curl;
                    _fingers[(int)FingerName.Ring] = curl;
                    _fingers[(int)FingerName.Pinky] = curl;
                    _grip.ButtonState = down;
                    break;
                case ScriptedButton.A:
                    _fingers[(int)FingerName.Thumb] = curl;
                    _aButton.ButtonState = down;
                    break;
                case ScriptedButton.B:
                    _fingers[(int)FingerName.Thumb] = curl;
                    _bButton.ButtonState = down;
                    break;
            }
        }

        /// <summary>Whether a button is currently held down.</summary>
        public bool IsDown(ScriptedButton button)
        {
            return button switch
            {
                ScriptedButton.Trigger => _trigger.IsDown,
                ScriptedButton.Grip => _grip.IsDown,
                ScriptedButton.A => _aButton.IsDown,
                ScriptedButton.B => _bButton.IsDown,
                _ => false
            };
        }

        /// <summary>Sets one finger curl without touching any button.</summary>
        public void SetFinger(FingerName finger, float curl)
        {
            _fingers[(int)finger] = Mathf.Clamp01(curl);
        }

        /// <summary>Releases every button and centres the thumbstick.</summary>
        public void ReleaseAll()
        {
            SetButton(ScriptedButton.Trigger, false);
            SetButton(ScriptedButton.Grip, false);
            SetButton(ScriptedButton.A, false);
            SetButton(ScriptedButton.B, false);
            Thumbstick = Vector2.zero;
        }
    }
}
#endif
