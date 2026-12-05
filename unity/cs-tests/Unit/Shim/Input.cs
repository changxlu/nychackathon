// Stand-in for Unity's legacy input: UnityEngine.Input, UnityEngine.KeyCode, and the test control UnityShim.ShimInput.
//
// REAL (script logic depends on what comes back):
//   - Input.GetKey / GetMouseButton: true while held.
//       Unity rule: "Returns true while the user holds down the key" - documented (Input.GetKey, Input.GetMouseButton).
//   - Input.GetKeyDown / GetMouseButtonDown: true only in the frame the press happened.
//       Unity rule: "Returns true during the frame the user starts pressing down the key"; holding a key does not
//       repeat it - documented (Input.GetKeyDown). A frame ends at ShimInput.EndFrame (ShimWorld.Tick calls it last).
//   - Input.GetKeyUp / GetMouseButtonUp: true only in the frame the release happened.
//       Unity rule: "Returns true during the frame the user releases the key" - documented (Input.GetKeyUp).
//   - Mouse buttons are the keys KeyCode.Mouse0 .. Mouse6, so GetKey(KeyCode.Mouse0) == GetMouseButton(0).
//       Unity rule: KeyCode.Mouse0 is "the Left (or primary) mouse button" - documented (KeyCode).
//   - Input.anyKey / anyKeyDown count keys and mouse buttons.
//       Unity rule: "Is any key or mouse button currently held down?" / "true the first frame the user hits any key
//       or mouse button" - documented (Input.anyKey, Input.anyKeyDown).
//   - Input.mousePosition: the last position a test set, z always 0, kept across frames.
//       Unity rule: pixel coordinates, bottom-left of the window is (0, 0), "the z component is always 0" - documented.
//   - Input.mouseScrollDelta: what ShimInput.Scroll added during this frame, zero again after EndFrame.
//       Unity rule: the delta is per frame - assumed (the manual only says "the current mouse scroll delta").
//   - Input.inputString: what ShimInput.TypeText added during this frame, empty again after EndFrame.
//       Unity rule: "Returns the keyboard input entered this frame" - documented (Input.inputString).
//   - A key pressed and released inside one frame reports GetKeyDown and GetKeyUp in that frame and GetKey false.
//       Unity rule: assumed (not stated in the manual).
//   - KeyCode: Unity's member names and numeric values (scripts do arithmetic such as KeyCode.Alpha1 + i) - documented.
//
// NOT UNITY BEHAVIOUR (stand-in simplifications):
//   - Input.GetAxis / GetAxisRaw return the value a test set with ShimInput.SetAxis, the same for both (no smoothing),
//     and 0 for a name no test set. Unity throws ArgumentException for an axis missing from the Input Manager.
//   - ShimInput.Press does not add to Input.inputString; use ShimInput.TypeText for that.
//   - No touch, joystick, accelerometer, gyroscope, IME or string-named key lookups.
//
// NO-OP: nothing. Every member here either stores or reports test-set state.
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    /// <summary>Unity's key codes: names and numeric values as in the Unity scripting reference.</summary>
    public enum KeyCode
    {
        None = 0,
        Backspace = 8,
        Tab = 9,
        Clear = 12,
        Return = 13,
        Pause = 19,
        Escape = 27,
        Space = 32,
        Exclaim = 33,
        DoubleQuote = 34,
        Hash = 35,
        Dollar = 36,
        Percent = 37,
        Ampersand = 38,
        Quote = 39,
        LeftParen = 40,
        RightParen = 41,
        Asterisk = 42,
        Plus = 43,
        Comma = 44,
        Minus = 45,
        Period = 46,
        Slash = 47,
        Alpha0 = 48,
        Alpha1 = 49,
        Alpha2 = 50,
        Alpha3 = 51,
        Alpha4 = 52,
        Alpha5 = 53,
        Alpha6 = 54,
        Alpha7 = 55,
        Alpha8 = 56,
        Alpha9 = 57,
        Colon = 58,
        Semicolon = 59,
        Less = 60,
        Equals = 61,
        Greater = 62,
        Question = 63,
        At = 64,
        LeftBracket = 91,
        Backslash = 92,
        RightBracket = 93,
        Caret = 94,
        Underscore = 95,
        BackQuote = 96,
        A = 97,
        B = 98,
        C = 99,
        D = 100,
        E = 101,
        F = 102,
        G = 103,
        H = 104,
        I = 105,
        J = 106,
        K = 107,
        L = 108,
        M = 109,
        N = 110,
        O = 111,
        P = 112,
        Q = 113,
        R = 114,
        S = 115,
        T = 116,
        U = 117,
        V = 118,
        W = 119,
        X = 120,
        Y = 121,
        Z = 122,
        LeftCurlyBracket = 123,
        Pipe = 124,
        RightCurlyBracket = 125,
        Tilde = 126,
        Delete = 127,
        Keypad0 = 256,
        Keypad1 = 257,
        Keypad2 = 258,
        Keypad3 = 259,
        Keypad4 = 260,
        Keypad5 = 261,
        Keypad6 = 262,
        Keypad7 = 263,
        Keypad8 = 264,
        Keypad9 = 265,
        KeypadPeriod = 266,
        KeypadDivide = 267,
        KeypadMultiply = 268,
        KeypadMinus = 269,
        KeypadPlus = 270,
        KeypadEnter = 271,
        KeypadEquals = 272,
        UpArrow = 273,
        DownArrow = 274,
        RightArrow = 275,
        LeftArrow = 276,
        Insert = 277,
        Home = 278,
        End = 279,
        PageUp = 280,
        PageDown = 281,
        F1 = 282,
        F2 = 283,
        F3 = 284,
        F4 = 285,
        F5 = 286,
        F6 = 287,
        F7 = 288,
        F8 = 289,
        F9 = 290,
        F10 = 291,
        F11 = 292,
        F12 = 293,
        F13 = 294,
        F14 = 295,
        F15 = 296,
        Numlock = 300,
        CapsLock = 301,
        ScrollLock = 302,
        RightShift = 303,
        LeftShift = 304,
        RightControl = 305,
        LeftControl = 306,
        RightAlt = 307,
        LeftAlt = 308,
        RightMeta = 309,
        RightCommand = 309,
        RightApple = 309,
        LeftMeta = 310,
        LeftCommand = 310,
        LeftApple = 310,
        LeftWindows = 311,
        RightWindows = 312,
        AltGr = 313,
        Help = 315,
        Print = 316,
        SysReq = 317,
        Break = 318,
        Menu = 319,
        WheelUp = 321,
        WheelDown = 322,
        Mouse0 = 323,
        Mouse1 = 324,
        Mouse2 = 325,
        Mouse3 = 326,
        Mouse4 = 327,
        Mouse5 = 328,
        Mouse6 = 329,
        JoystickButton0 = 330,
        JoystickButton1 = 331,
        JoystickButton2 = 332,
        JoystickButton3 = 333,
        JoystickButton4 = 334,
        JoystickButton5 = 335,
        JoystickButton6 = 336,
        JoystickButton7 = 337,
        JoystickButton8 = 338,
        JoystickButton9 = 339,
        JoystickButton10 = 340,
        JoystickButton11 = 341,
        JoystickButton12 = 342,
        JoystickButton13 = 343,
        JoystickButton14 = 344,
        JoystickButton15 = 345,
        JoystickButton16 = 346,
        JoystickButton17 = 347,
        JoystickButton18 = 348,
        JoystickButton19 = 349,
        Joystick1Button0 = 350,
        Joystick1Button1 = 351,
        Joystick1Button2 = 352,
        Joystick1Button3 = 353,
        Joystick1Button4 = 354,
        Joystick1Button5 = 355,
        Joystick1Button6 = 356,
        Joystick1Button7 = 357,
        Joystick1Button8 = 358,
        Joystick1Button9 = 359,
        Joystick1Button10 = 360,
        Joystick1Button11 = 361,
        Joystick1Button12 = 362,
        Joystick1Button13 = 363,
        Joystick1Button14 = 364,
        Joystick1Button15 = 365,
        Joystick1Button16 = 366,
        Joystick1Button17 = 367,
        Joystick1Button18 = 368,
        Joystick1Button19 = 369,
        Joystick2Button0 = 370,
        Joystick2Button1 = 371,
        Joystick2Button2 = 372,
        Joystick2Button3 = 373,
        Joystick2Button4 = 374,
        Joystick2Button5 = 375,
        Joystick2Button6 = 376,
        Joystick2Button7 = 377,
        Joystick2Button8 = 378,
        Joystick2Button9 = 379,
        Joystick2Button10 = 380,
        Joystick2Button11 = 381,
        Joystick2Button12 = 382,
        Joystick2Button13 = 383,
        Joystick2Button14 = 384,
        Joystick2Button15 = 385,
        Joystick2Button16 = 386,
        Joystick2Button17 = 387,
        Joystick2Button18 = 388,
        Joystick2Button19 = 389,
        Joystick3Button0 = 390,
        Joystick3Button1 = 391,
        Joystick3Button2 = 392,
        Joystick3Button3 = 393,
        Joystick3Button4 = 394,
        Joystick3Button5 = 395,
        Joystick3Button6 = 396,
        Joystick3Button7 = 397,
        Joystick3Button8 = 398,
        Joystick3Button9 = 399,
        Joystick3Button10 = 400,
        Joystick3Button11 = 401,
        Joystick3Button12 = 402,
        Joystick3Button13 = 403,
        Joystick3Button14 = 404,
        Joystick3Button15 = 405,
        Joystick3Button16 = 406,
        Joystick3Button17 = 407,
        Joystick3Button18 = 408,
        Joystick3Button19 = 409,
        Joystick4Button0 = 410,
        Joystick4Button1 = 411,
        Joystick4Button2 = 412,
        Joystick4Button3 = 413,
        Joystick4Button4 = 414,
        Joystick4Button5 = 415,
        Joystick4Button6 = 416,
        Joystick4Button7 = 417,
        Joystick4Button8 = 418,
        Joystick4Button9 = 419,
        Joystick4Button10 = 420,
        Joystick4Button11 = 421,
        Joystick4Button12 = 422,
        Joystick4Button13 = 423,
        Joystick4Button14 = 424,
        Joystick4Button15 = 425,
        Joystick4Button16 = 426,
        Joystick4Button17 = 427,
        Joystick4Button18 = 428,
        Joystick4Button19 = 429,
        Joystick5Button0 = 430,
        Joystick5Button1 = 431,
        Joystick5Button2 = 432,
        Joystick5Button3 = 433,
        Joystick5Button4 = 434,
        Joystick5Button5 = 435,
        Joystick5Button6 = 436,
        Joystick5Button7 = 437,
        Joystick5Button8 = 438,
        Joystick5Button9 = 439,
        Joystick5Button10 = 440,
        Joystick5Button11 = 441,
        Joystick5Button12 = 442,
        Joystick5Button13 = 443,
        Joystick5Button14 = 444,
        Joystick5Button15 = 445,
        Joystick5Button16 = 446,
        Joystick5Button17 = 447,
        Joystick5Button18 = 448,
        Joystick5Button19 = 449,
        Joystick6Button0 = 450,
        Joystick6Button1 = 451,
        Joystick6Button2 = 452,
        Joystick6Button3 = 453,
        Joystick6Button4 = 454,
        Joystick6Button5 = 455,
        Joystick6Button6 = 456,
        Joystick6Button7 = 457,
        Joystick6Button8 = 458,
        Joystick6Button9 = 459,
        Joystick6Button10 = 460,
        Joystick6Button11 = 461,
        Joystick6Button12 = 462,
        Joystick6Button13 = 463,
        Joystick6Button14 = 464,
        Joystick6Button15 = 465,
        Joystick6Button16 = 466,
        Joystick6Button17 = 467,
        Joystick6Button18 = 468,
        Joystick6Button19 = 469,
        Joystick7Button0 = 470,
        Joystick7Button1 = 471,
        Joystick7Button2 = 472,
        Joystick7Button3 = 473,
        Joystick7Button4 = 474,
        Joystick7Button5 = 475,
        Joystick7Button6 = 476,
        Joystick7Button7 = 477,
        Joystick7Button8 = 478,
        Joystick7Button9 = 479,
        Joystick7Button10 = 480,
        Joystick7Button11 = 481,
        Joystick7Button12 = 482,
        Joystick7Button13 = 483,
        Joystick7Button14 = 484,
        Joystick7Button15 = 485,
        Joystick7Button16 = 486,
        Joystick7Button17 = 487,
        Joystick7Button18 = 488,
        Joystick7Button19 = 489,
        Joystick8Button0 = 490,
        Joystick8Button1 = 491,
        Joystick8Button2 = 492,
        Joystick8Button3 = 493,
        Joystick8Button4 = 494,
        Joystick8Button5 = 495,
        Joystick8Button6 = 496,
        Joystick8Button7 = 497,
        Joystick8Button8 = 498,
        Joystick8Button9 = 499,
        Joystick8Button10 = 500,
        Joystick8Button11 = 501,
        Joystick8Button12 = 502,
        Joystick8Button13 = 503,
        Joystick8Button14 = 504,
        Joystick8Button15 = 505,
        Joystick8Button16 = 506,
        Joystick8Button17 = 507,
        Joystick8Button18 = 508,
        Joystick8Button19 = 509,
        F16 = 670,
        F17 = 671,
        F18 = 672,
        F19 = 673,
        F20 = 674,
        F21 = 675,
        F22 = 676,
        F23 = 677,
        F24 = 678,
    }

    /// <summary>Legacy Input Manager access. Reports only what a test set through UnityShim.ShimInput.</summary>
    public class Input
    {
        public static bool GetKey(KeyCode key) { return UnityShim.ShimInput.IsHeld(key); }
        public static bool GetKeyDown(KeyCode key) { return UnityShim.ShimInput.WentDown(key); }
        public static bool GetKeyUp(KeyCode key) { return UnityShim.ShimInput.WentUp(key); }

        public static bool GetMouseButton(int button)
        {
            return UnityShim.ShimInput.IsMouseButton(button) && UnityShim.ShimInput.IsHeld(KeyCode.Mouse0 + button);
        }

        public static bool GetMouseButtonDown(int button)
        {
            return UnityShim.ShimInput.IsMouseButton(button) && UnityShim.ShimInput.WentDown(KeyCode.Mouse0 + button);
        }

        public static bool GetMouseButtonUp(int button)
        {
            return UnityShim.ShimInput.IsMouseButton(button) && UnityShim.ShimInput.WentUp(KeyCode.Mouse0 + button);
        }

        /// <summary>Pixel coordinates, (0, 0) at the bottom-left of the window, z always 0.</summary>
        public static Vector3 mousePosition { get { return UnityShim.ShimInput.MousePosition; } }

        /// <summary>This frame's scroll; scripts read y.</summary>
        public static Vector2 mouseScrollDelta { get { return UnityShim.ShimInput.ScrollDelta; } }

        public static float GetAxis(string axisName) { return UnityShim.ShimInput.Axis(axisName); }
        public static float GetAxisRaw(string axisName) { return UnityShim.ShimInput.Axis(axisName); }

        public static bool anyKey { get { return UnityShim.ShimInput.HeldCount > 0; } }
        public static bool anyKeyDown { get { return UnityShim.ShimInput.DownCount > 0; } }
        public static string inputString { get { return UnityShim.ShimInput.Typed; } }
    }
}

namespace UnityShim
{
    using UnityEngine;

    /// <summary>
    /// What the keyboard and mouse are doing, as decided by the test.
    /// A frame is everything between two EndFrame calls; ShimWorld.Tick calls EndFrame at its end, so
    /// <c>ShimInput.Press(KeyCode.Space); ShimWorld.Tick();</c> gives the scripts exactly one frame with GetKeyDown(Space).
    /// </summary>
    public static class ShimInput
    {
        const int MouseButtons = 7; // KeyCode.Mouse0 .. Mouse6

        static readonly HashSet<KeyCode> _held = new HashSet<KeyCode>();
        static readonly HashSet<KeyCode> _down = new HashSet<KeyCode>();
        static readonly HashSet<KeyCode> _up = new HashSet<KeyCode>();
        static readonly List<KeyCode> _taps = new List<KeyCode>();
        static readonly Dictionary<string, float> _axes = new Dictionary<string, float>(StringComparer.Ordinal);
        static Vector3 _mouse;
        static Vector2 _scroll;
        static string _typed = "";

        // ---- what the test does ----

        /// <summary>Key goes down and stays down: GetKeyDown this frame, GetKey until Release. Pressing a held key does nothing.</summary>
        public static void Press(KeyCode key)
        {
            if (_held.Add(key)) _down.Add(key);
        }

        /// <summary>Key comes up: GetKeyUp this frame, GetKey false from now. Releasing a key that is not held does nothing.</summary>
        public static void Release(KeyCode key)
        {
            if (_held.Remove(key)) _up.Add(key);
        }

        /// <summary>Key is down for one frame: GetKeyDown and GetKey this frame, GetKeyUp in the next one.</summary>
        public static void Tap(KeyCode key)
        {
            Press(key);
            if (!_taps.Contains(key)) _taps.Add(key);
        }

        /// <summary>Mouse button (0 left, 1 right, 2 middle, up to 6) goes down and stays down.</summary>
        public static void PressMouse(int button = 0) { Press(MouseKey(button)); }

        public static void ReleaseMouse(int button = 0) { Release(MouseKey(button)); }

        /// <summary>One click: the button is down for one frame.</summary>
        public static void TapMouse(int button = 0) { Tap(MouseKey(button)); }

        /// <summary>Pointer position in pixels, (0, 0) at the bottom-left. Stays until set again.</summary>
        public static void SetMouse(Vector2 pixels) { _mouse = new Vector3(pixels.x, pixels.y, 0f); }

        /// <summary>Same; z is dropped because Input.mousePosition.z is always 0.</summary>
        public static void SetMouse(Vector3 pixels) { _mouse = new Vector3(pixels.x, pixels.y, 0f); }

        public static void SetMouse(float x, float y) { _mouse = new Vector3(x, y, 0f); }

        /// <summary>Adds to this frame's Input.mouseScrollDelta.y (positive is away from the user).</summary>
        public static void Scroll(float y) { _scroll = new Vector2(_scroll.x, _scroll.y + y); }

        /// <summary>Value Input.GetAxis and GetAxisRaw return for this axis name until changed.</summary>
        public static void SetAxis(string axisName, float value) { _axes[axisName ?? ""] = value; }

        /// <summary>Adds to this frame's Input.inputString. Does not press any key.</summary>
        public static void TypeText(string text) { _typed += text ?? ""; }

        /// <summary>Ends the frame: the down and up edges, the scroll and the typed text are gone, tapped keys come up.</summary>
        public static void EndFrame()
        {
            _down.Clear();
            _up.Clear();
            _scroll = new Vector2(0f, 0f);
            _typed = "";
            for (int i = 0; i < _taps.Count; i++)
                if (_held.Remove(_taps[i])) _up.Add(_taps[i]);
            _taps.Clear();
        }

        /// <summary>Nothing held, no edges, pointer at (0, 0), no scroll, no axes, no text.</summary>
        [SurgSim.UnitTests.BeforeEachTest]
        public static void Reset()
        {
            _held.Clear();
            _down.Clear();
            _up.Clear();
            _taps.Clear();
            _axes.Clear();
            _mouse = new Vector3(0f, 0f, 0f);
            _scroll = new Vector2(0f, 0f);
            _typed = "";
        }

        // ---- what UnityEngine.Input reads ----

        internal static bool IsHeld(KeyCode key) { return _held.Contains(key); }
        internal static bool WentDown(KeyCode key) { return _down.Contains(key); }
        internal static bool WentUp(KeyCode key) { return _up.Contains(key); }
        internal static int HeldCount { get { return _held.Count; } }
        internal static int DownCount { get { return _down.Count; } }
        internal static Vector3 MousePosition { get { return _mouse; } }
        internal static Vector2 ScrollDelta { get { return _scroll; } }
        internal static string Typed { get { return _typed; } }
        internal static bool IsMouseButton(int button) { return button >= 0 && button < MouseButtons; }

        internal static float Axis(string axisName)
        {
            float v;
            return axisName != null && _axes.TryGetValue(axisName, out v) ? v : 0f;
        }

        static KeyCode MouseKey(int button)
        {
            if (!IsMouseButton(button))
                throw new ArgumentOutOfRangeException("button", button, "ShimInput: mouse buttons are 0 to 6");
            return KeyCode.Mouse0 + button;
        }
    }
}
