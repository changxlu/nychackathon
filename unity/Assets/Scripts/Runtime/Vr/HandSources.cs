using UnityEngine;

namespace SurgSim.Vr
{
    /// <summary>Factory for hand sources. The real-device route exists only when SURGSIM_XR is defined.</summary>
    public static class HandSources
    {
#if !SURGSIM_XR
        static bool _warned;
#endif

        public static bool XrCompiled
        {
            get
            {
#if SURGSIM_XR
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>simulated: key-driven SimulatedHandSource. Real: XrDeviceHandSource, or null
        /// (with one warning) when SURGSIM_XR is not defined.</summary>
        public static IHandSource Create(bool simulated)
        {
            if (simulated) return new SimulatedHandSource(true);
#if SURGSIM_XR
            return new XrDeviceHandSource();
#else
            if (!_warned)
            {
                _warned = true;
                Debug.LogWarning("-vr needs the SURGSIM_XR scripting define; see unity/docs/vr-setup-checklist.md");
            }
            return null;
#endif
        }
    }
}
