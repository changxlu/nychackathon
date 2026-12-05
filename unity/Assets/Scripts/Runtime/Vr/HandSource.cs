using UnityEngine;

namespace SurgSim.Vr
{
    public enum Hand { Left = 0, Right = 1 }

    /// <summary>One controller as the tool code sees it. Pose is the grip pose in tracking space,
    /// meters, Unity convention (+Y up, +Z forward from the user).</summary>
    public struct HandState
    {
        public bool Tracked;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Trigger;     // 0..1
        public float Grip;        // 0..1
        public bool Primary;      // X on the left controller, A on the right
        public bool Secondary;    // Y on the left controller, B on the right
        public Vector2 Stick;     // thumbstick, -1..1
    }

    /// <summary>Head pose in tracking space, meters.</summary>
    public struct HeadState
    {
        public bool Tracked;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    /// <summary>
    /// Anything that supplies a head and two hands: real XR devices or the simulated source.
    /// Callers Poll() exactly once per frame (VrToolInput, execution order -100) and then read.
    /// </summary>
    public interface IHandSource
    {
        string Name { get; }
        bool Available { get; }       // false: nothing usable this frame
        bool IsSimulated { get; }
        void Poll();
        HeadState Head { get; }
        HandState Get(Hand hand);
        bool SupportsRumble(Hand hand);
        void Rumble(Hand hand, float amplitude, float seconds);   // no-op when unsupported, never throws
    }
}
