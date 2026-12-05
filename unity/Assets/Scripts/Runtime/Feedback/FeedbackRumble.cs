// Controller rumble for feedback cues (unity/docs/feedback.md, "FeedbackRumble.cs"). Training only, not for clinical use.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SurgSim.Feedback
{
    /// <summary>Where rumble pulses go. VR input code may supply its own and assign it to FeedbackRumble.Sink.</summary>
    public interface IRumbleSink
    {
        bool Available { get; }
        void Pulse(bool left, bool right, float amplitude, float durationS);
    }

    /// <summary>
    /// Routes a cue's rumble to the left and/or right controller (RumbleRouting) and sends it to Sink, or to the
    /// built-in XR sink when Sink is null. Never throws.
    /// </summary>
    public static class FeedbackRumble
    {
        /// <summary>null = use the built-in XR sink. VR input code may assign its own.</summary>
        public static IRumbleSink Sink;

        static XrHapticsSink _builtIn;
        static bool _sinkFaultLogged;

        public static bool Available
        {
            get
            {
                try
                {
                    IRumbleSink sink = Current();
                    return sink != null && sink.Available;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        /// <summary>No-op if cue.Rumble is null, the scaled amplitude is 0, no hand is routed or nothing is available.</summary>
        public static void Pulse(CueSpec cue, string toolId, float masterRumble)
        {
            if (cue == null || cue.Rumble == null) return;
            IRumbleSink sink = null;
            try
            {
                RumbleSpec spec = cue.Rumble;
                float amplitude = Clamp((float)spec.Amplitude, 0f, 1f) * Clamp(masterRumble, 0f, 1f);
                if (!(amplitude > 0f)) return;
                float duration = Clamp((float)spec.DurationS, 0.01f, 1f);

                bool left, right;
                RumbleRouting.HandsFor(spec.Hand, toolId, out left, out right);
                if (!left && !right) return;

                sink = Current();
                if (sink == null || !sink.Available) return;
                sink.Pulse(left, right, amplitude, duration);
            }
            catch (Exception e)
            {
                if (sink != null && ReferenceEquals(sink, _builtIn))
                {
                    _builtIn.Disable("a haptic call failed: " + e.Message);
                    return;
                }
                if (!_sinkFaultLogged)
                {
                    _sinkFaultLogged = true;
                    Debug.LogWarning("[Feedback] rumble sink threw (logged once): " + e.Message);
                }
            }
        }

        /// <summary>Binds the built-in sink now (one-time reflection) so the first cue does not pay for it.</summary>
        internal static void Prepare()
        {
            if (Sink != null) return;
            try
            {
                if (_builtIn == null) _builtIn = new XrHapticsSink();
                _builtIn.EnsureBound();
            }
            catch (Exception)
            {
            }
        }

        static IRumbleSink Current()
        {
            if (Sink != null) return Sink;
            if (_builtIn == null) _builtIn = new XrHapticsSink();
            return _builtIn;
        }

        static float Clamp(float v, float lo, float hi)
        {
            if (!(v >= lo)) return lo; // NaN -> lo
            return v > hi ? hi : v;
        }

        // With "Enter Play Mode" domain reload switched off, a sink assigned in the last run could be a destroyed object.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Sink = null;
            _sinkFaultLogged = false;
        }

        /// <summary>
        /// XR controller haptics through UnityEngine.XR.InputDevices, found BY REFLECTION: Packages/manifest.json does
        /// not enable com.unity.modules.xr, so nothing here may reference UnityEngine.XR at compile time.
        /// Names checked against the 6000.3.30f1 UnityEngine.XRModule.dll:
        ///   static void InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics, List&lt;InputDevice&gt;)
        ///   struct InputDevice: bool isValid { get; }, bool SendHapticImpulse(uint channel, float amplitude, float duration)
        ///   enum InputDeviceCharacteristics : uint { Controller = 64, Left = 256, Right = 512, ... }
        /// Bound once into typed delegates, so a pulse allocates nothing (one cached device list).
        /// </summary>
        sealed class XrHapticsSink : IRumbleSink
        {
            const string XrAssembly = "UnityEngine.XRModule";
            const string XrNamespace = "UnityEngine.XR.";

            XrBridge _bridge;
            bool _bound;

            public bool Available
            {
                get
                {
                    EnsureBound();
                    return _bridge != null;
                }
            }

            public void Pulse(bool left, bool right, float amplitude, float durationS)
            {
                EnsureBound();
                if (_bridge == null) return;
                _bridge.Pulse(left, right, amplitude, durationS);
            }

            public void EnsureBound()
            {
                if (!_bound) Bind();
            }

            public void Disable(string reason)
            {
                _bound = true;
                if (_bridge == null) return;
                _bridge = null;
                Debug.Log("[Feedback] controller rumble off: " + reason + ". VR input code can set FeedbackRumble.Sink.");
            }

            void Bind()
            {
                _bound = true;
                string problem;
                try { problem = TryBind(); }
                catch (Exception e) { problem = "binding failed: " + e.Message; _bridge = null; }
                if (problem != null)
                {
                    _bridge = null;
                    Debug.Log("[Feedback] controller rumble off: " + problem + ". VR input code can set FeedbackRumble.Sink.");
                }
            }

            // Returns null on success, else a short reason.
            string TryBind()
            {
                Type devices = FindXrType("InputDevices");
                if (devices == null) return "UnityEngine.XR is not in this build (XR module not enabled)";
                Type device = FindXrType("InputDevice");
                Type chars = FindXrType("InputDeviceCharacteristics");
                if (device == null || !device.IsValueType) return "UnityEngine.XR.InputDevice not found";
                if (chars == null || !chars.IsEnum) return "UnityEngine.XR.InputDeviceCharacteristics not found";

                Type listType = typeof(List<>).MakeGenericType(device);
                MethodInfo getDevices = devices.GetMethod("GetDevicesWithCharacteristics",
                    BindingFlags.Public | BindingFlags.Static, null, new[] { chars, listType }, null);
                if (getDevices == null) return "InputDevices.GetDevicesWithCharacteristics not found";

                PropertyInfo isValid = device.GetProperty("isValid", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo isValidGetter = isValid != null && isValid.PropertyType == typeof(bool) ? isValid.GetGetMethod() : null;
                if (isValidGetter == null) return "InputDevice.isValid not found";

                MethodInfo send = device.GetMethod("SendHapticImpulse", BindingFlags.Public | BindingFlags.Instance, null,
                    new[] { typeof(uint), typeof(float), typeof(float) }, null);
                if (send == null || send.ReturnType != typeof(bool)) return "InputDevice.SendHapticImpulse(uint, float, float) not found";

                object controller = EnumValue(chars, "Controller");
                object leftFlag = EnumValue(chars, "Left");
                object rightFlag = EnumValue(chars, "Right");
                if (controller == null || leftFlag == null || rightFlag == null)
                    return "InputDeviceCharacteristics.Controller/Left/Right not found";
                ulong controllerBits = Convert.ToUInt64(controller);
                object leftChars = Enum.ToObject(chars, controllerBits | Convert.ToUInt64(leftFlag));
                object rightChars = Enum.ToObject(chars, controllerBits | Convert.ToUInt64(rightFlag));

                Type bridgeType = typeof(XrBridge<,>).MakeGenericType(device, chars);
                var bridge = (XrBridge)Activator.CreateInstance(bridgeType);
                bridge.Bind(getDevices, isValidGetter, send, leftChars, rightChars);
                _bridge = bridge;
                return null;
            }

            static Type FindXrType(string name)
            {
                string full = XrNamespace + name;
                Type t = null;
                try { t = Type.GetType(full + ", " + XrAssembly, false); }
                catch (Exception) { t = null; }
                if (t != null) return t;
                try
                {
                    Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < loaded.Length; i++)
                    {
                        Assembly a = loaded[i];
                        if (a == null || a.IsDynamic) continue;
                        if (!string.Equals(a.GetName().Name, XrAssembly, StringComparison.Ordinal)) continue;
                        t = a.GetType(full, false);
                        if (t != null) return t;
                    }
                }
                catch (Exception)
                {
                }
                return null;
            }

            static object EnumValue(Type enumType, string name)
            {
                FieldInfo f = enumType.GetField(name, BindingFlags.Public | BindingFlags.Static);
                return f != null && f.IsLiteral ? f.GetValue(null) : null;
            }
        }

        abstract class XrBridge
        {
            public abstract void Bind(MethodInfo getDevices, MethodInfo isValidGetter, MethodInfo sendImpulse,
                                      object leftChars, object rightChars);
            public abstract void Pulse(bool left, bool right, float amplitude, float durationS);
        }

        // TDevice = UnityEngine.XR.InputDevice, TChars = UnityEngine.XR.InputDeviceCharacteristics, closed at runtime.
        sealed class XrBridge<TDevice, TChars> : XrBridge where TDevice : struct where TChars : struct
        {
            delegate void GetDevicesFn(TChars characteristics, List<TDevice> output);
            delegate bool IsValidFn(ref TDevice device);  // open instance delegate over a struct: "this" is by ref
            delegate bool SendImpulseFn(ref TDevice device, uint channel, float amplitude, float duration);

            readonly List<TDevice> _devices = new List<TDevice>(4);
            GetDevicesFn _getDevices;
            IsValidFn _isValid;
            SendImpulseFn _send;
            TChars _left, _right;

            public override void Bind(MethodInfo getDevices, MethodInfo isValidGetter, MethodInfo sendImpulse,
                                      object leftChars, object rightChars)
            {
                _getDevices = (GetDevicesFn)Delegate.CreateDelegate(typeof(GetDevicesFn), getDevices);
                _isValid = (IsValidFn)Delegate.CreateDelegate(typeof(IsValidFn), isValidGetter);
                _send = (SendImpulseFn)Delegate.CreateDelegate(typeof(SendImpulseFn), sendImpulse);
                _left = (TChars)leftChars;
                _right = (TChars)rightChars;
            }

            public override void Pulse(bool left, bool right, float amplitude, float durationS)
            {
                if (left) PulseSide(_left, amplitude, durationS);
                if (right) PulseSide(_right, amplitude, durationS);
            }

            void PulseSide(TChars characteristics, float amplitude, float durationS)
            {
                _devices.Clear();
                _getDevices(characteristics, _devices);
                for (int i = 0; i < _devices.Count; i++)
                {
                    TDevice d = _devices[i];
                    if (_isValid(ref d)) _send(ref d, 0u, amplitude, durationS);
                }
                _devices.Clear();
            }
        }
    }
}
