using UnityEngine;

namespace SurgSim.Vr
{
    /// <summary>
    /// Hand source that needs no XR package. Scripted use: KeysEnabled = false and Set() each frame.
    /// Key use (-vrSim): Poll() moves KeyHand with legacy UnityEngine.Input.
    ///   F7 toggle hand; Comma/Period -X/+X; Semicolon/Slash +Y/-Y; I/K +Z/-Z (tracking space);
    ///   N hold = trigger 1; B hold = Primary (talk); Z hold = Secondary (quiz confirm);
    ///   U / Y hold = stick up / down (quiz select).
    /// Rumble is recorded only (count and last amplitude per hand).
    /// </summary>
    public sealed class SimulatedHandSource : IHandSource
    {
        public static readonly Vector3 LeftRest = new Vector3(-0.15f, 1.0f, 0.30f);
        public static readonly Vector3 RightRest = new Vector3(0.15f, 1.0f, 0.30f);

        public bool KeysEnabled;
        public Hand KeyHand = Hand.Right;
        public float KeySpeed = 0.10f;   // m/s

        readonly HandState[] _hands = new HandState[2];
        readonly int[] _rumbleCount = new int[2];
        readonly float[] _rumbleAmp = new float[2];
        HeadState _head;

        public SimulatedHandSource(bool keysEnabled)
        {
            KeysEnabled = keysEnabled;
            _hands[(int)Hand.Left] = Rest(LeftRest);
            _hands[(int)Hand.Right] = Rest(RightRest);
            _head = new HeadState { Tracked = false, Position = Vector3.zero, Rotation = Quaternion.identity };
        }

        static HandState Rest(Vector3 p)
        {
            return new HandState { Tracked = true, Position = p, Rotation = Quaternion.identity };
        }

        public string Name { get { return KeysEnabled ? "simulated (keys)" : "simulated (scripted)"; } }
        public bool Available { get { return true; } }
        public bool IsSimulated { get { return true; } }
        public HeadState Head { get { return _head; } }

        public HandState Get(Hand hand) { return _hands[Index(hand)]; }
        public void Set(Hand hand, HandState state) { _hands[Index(hand)] = state; }
        public void SetHead(HeadState head) { _head = head; }

        public bool SupportsRumble(Hand hand) { return true; }

        public void Rumble(Hand hand, float amplitude, float seconds)
        {
            int i = Index(hand);
            _rumbleCount[i]++;
            _rumbleAmp[i] = amplitude;
        }

        public int RumbleCount(Hand hand) { return _rumbleCount[Index(hand)]; }
        public float LastRumbleAmplitude(Hand hand) { return _rumbleAmp[Index(hand)]; }

        public void Poll()
        {
            if (!KeysEnabled) return;

            if (Input.GetKeyDown(KeyCode.F7)) KeyHand = KeyHand == Hand.Left ? Hand.Right : Hand.Left;

            int i = Index(KeyHand);
            HandState s = _hands[i];

            Vector3 d = Vector3.zero;
            if (Input.GetKey(KeyCode.Comma)) d.x -= 1f;
            if (Input.GetKey(KeyCode.Period)) d.x += 1f;
            if (Input.GetKey(KeyCode.Semicolon)) d.y += 1f;
            if (Input.GetKey(KeyCode.Slash)) d.y -= 1f;
            if (Input.GetKey(KeyCode.I)) d.z += 1f;
            if (Input.GetKey(KeyCode.K)) d.z -= 1f;
            s.Position += d * (KeySpeed * Time.unscaledDeltaTime);

            s.Trigger = Input.GetKey(KeyCode.N) ? 1f : 0f;
            s.Primary = Input.GetKey(KeyCode.B);
            s.Secondary = Input.GetKey(KeyCode.Z);
            float y = 0f;
            if (Input.GetKey(KeyCode.U)) y += 1f;
            if (Input.GetKey(KeyCode.Y)) y -= 1f;
            s.Stick = new Vector2(0f, y);

            _hands[i] = s;
        }

        static int Index(Hand hand) { return hand == Hand.Left ? 0 : 1; }
    }
}
