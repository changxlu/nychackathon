#if SURGSIM_XR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace SurgSim.Vr
{
    /// <summary>
    /// Real controllers through the legacy UnityEngine.XR.InputDevices API (module com.unity.modules.xr,
    /// assembly UnityEngine.XRModule). Works with Active Input Handling = Input Manager (Old) or Both.
    /// Devices are re-acquired on any Poll where the cached one is invalid.
    /// </summary>
    public sealed class XrDeviceHandSource : IHandSource
    {
        readonly List<InputDevice> _scratch = new List<InputDevice>();
        readonly InputDevice[] _hand = new InputDevice[2];
        readonly HandState[] _state = new HandState[2];
        InputDevice _head;
        HeadState _headState;

        public XrDeviceHandSource()
        {
            _state[0].Rotation = Quaternion.identity;
            _state[1].Rotation = Quaternion.identity;
            _headState.Rotation = Quaternion.identity;
        }

        public string Name { get { return "XR devices (legacy InputDevices)"; } }
        public bool Available { get { return _hand[0].isValid || _hand[1].isValid; } }
        public bool IsSimulated { get { return false; } }
        public HeadState Head { get { return _headState; } }
        public HandState Get(Hand hand) { return _state[Index(hand)]; }

        public void Poll()
        {
            Acquire(ref _hand[0], XRNode.LeftHand);
            Acquire(ref _hand[1], XRNode.RightHand);
            if (!_head.isValid && !Acquire(ref _head, XRNode.CenterEye)) Acquire(ref _head, XRNode.Head);

            _state[0] = ReadHand(_hand[0]);
            _state[1] = ReadHand(_hand[1]);
            _headState = ReadHead(_head);
        }

        bool Acquire(ref InputDevice cached, XRNode node)
        {
            if (cached.isValid) return true;
            _scratch.Clear();
            InputDevices.GetDevicesAtXRNode(node, _scratch);
            for (int i = 0; i < _scratch.Count; i++)
            {
                if (_scratch[i].isValid) { cached = _scratch[i]; return true; }
            }
            cached = default(InputDevice);
            return false;
        }

        static HandState ReadHand(InputDevice d)
        {
            var s = new HandState { Rotation = Quaternion.identity };
            if (!d.isValid) return s;

            bool tracked;
            if (!d.TryGetFeatureValue(CommonUsages.isTracked, out tracked)) tracked = true;   // some runtimes omit isTracked
            Vector3 p; Quaternion r;
            bool hasPos = d.TryGetFeatureValue(CommonUsages.devicePosition, out p);
            bool hasRot = d.TryGetFeatureValue(CommonUsages.deviceRotation, out r);
            s.Tracked = tracked && hasPos;
            s.Position = hasPos ? p : Vector3.zero;
            s.Rotation = hasRot ? r : Quaternion.identity;

            float f;
            if (d.TryGetFeatureValue(CommonUsages.trigger, out f)) s.Trigger = Mathf.Clamp01(f);
            if (d.TryGetFeatureValue(CommonUsages.grip, out f)) s.Grip = Mathf.Clamp01(f);
            bool b;
            if (d.TryGetFeatureValue(CommonUsages.primaryButton, out b)) s.Primary = b;
            if (d.TryGetFeatureValue(CommonUsages.secondaryButton, out b)) s.Secondary = b;
            Vector2 v;
            if (d.TryGetFeatureValue(CommonUsages.primary2DAxis, out v)) s.Stick = v;
            return s;
        }

        static HeadState ReadHead(InputDevice d)
        {
            var s = new HeadState { Rotation = Quaternion.identity };
            if (!d.isValid) return s;
            Vector3 p; Quaternion r;
            bool hasPos = d.TryGetFeatureValue(CommonUsages.centerEyePosition, out p)
                          || d.TryGetFeatureValue(CommonUsages.devicePosition, out p);
            bool hasRot = d.TryGetFeatureValue(CommonUsages.centerEyeRotation, out r)
                          || d.TryGetFeatureValue(CommonUsages.deviceRotation, out r);
            bool tracked;
            if (!d.TryGetFeatureValue(CommonUsages.isTracked, out tracked)) tracked = true;
            s.Tracked = tracked && hasPos && hasRot;
            s.Position = hasPos ? p : Vector3.zero;
            s.Rotation = hasRot ? r : Quaternion.identity;
            return s;
        }

        public bool SupportsRumble(Hand hand)
        {
            InputDevice d = _hand[Index(hand)];
            if (!d.isValid) return false;
            HapticCapabilities caps;
            return d.TryGetHapticCapabilities(out caps) && caps.supportsImpulse;
        }

        public void Rumble(Hand hand, float amplitude, float seconds)
        {
            try
            {
                if (!SupportsRumble(hand)) return;
                _hand[Index(hand)].SendHapticImpulse(0u, Mathf.Clamp01(amplitude), Mathf.Max(0f, seconds));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("XR rumble failed: " + e.Message);
            }
        }

        static int Index(Hand hand) { return hand == Hand.Left ? 0 : 1; }
    }
}
#endif
