// Unity stand-in, environment part: Time, Debug, LogType, LogOption, Application, RuntimePlatform, Screen, Resources,
// RenderSettings, UnityEngine.Rendering.AmbientMode, AudioBehaviour, AudioListener.
// Test controls (namespace UnityShim): ShimTime, ShimLog, ShimApplication, ShimScreen, ShimResources, ShimRenderSettings.
// Written from Unity's public scripting reference (6000.3). No Unity source was read or copied.
//
// HOW A TEST USES IT
//   ShimTime.unscaledTime = 12f;  ShimTime.Advance(0.5f);        Time.* reads these values (ShimWorld.Tick calls Advance)
//   ShimLog.Errors / Warnings / Logs / Entries / Dump()          everything the scripts sent to Debug.*
//   ShimApplication.dataPath = tempDir + "/unity/Assets";        Application.* reads these values
//   ShimScreen.Set(1280, 720);                                   Screen.width / height
//   ShimResources.Register("Overlay/Outline", shader);           Resources.Load<Shader>("Overlay/Outline") returns it
// Each Shim* class mirrors the Unity member names of the class it feeds (ShimTime.timeScale feeds Time.timeScale),
// and has Reset() marked [BeforeEachTest], so every test starts from the defaults listed at each class.
//
// REAL (script logic depends on the value that comes back)
//   Time: deltaTime = unscaledDeltaTime * timeScale; time grows by deltaTime, unscaledTime by the raw step;
//     frameCount grows by one per frame.
//       rule: timeScale is "the rate at which in-game time passes relative to real time"; the unscaled members are
//       "timeScale-independent"; frameCount is "the total number of frames since the start"                 documented
//   Time.realtimeSinceStartup grows by the raw frame step in Advance (a wall clock in Unity).                assumed
//   Debug.Log / LogWarning / LogError / LogException / LogAssertion / *Format / Assert: captured, never printed
//     unless ShimLog.Echo is true.
//       rule: each method logs one message of its LogType (Log, Warning, Error, Exception, Assert)           documented
//       rule: *Format builds the text as a composite format string (string.Format)                          documented
//       rule: Assert logs a message of LogType.Assert only when the condition is false                      documented
//       rule: a null message is logged as the text "Null"                                                    assumed
//       rule: LogException text is "<exception type name>: <message>" (no stack trace kept)                  assumed
//       rule: Assert without a message logs the text "Assertion failed"                                      assumed
//   Application.streamingAssetsPath defaults to dataPath + "/StreamingAssets" (Editor, Windows, Linux layout). assumed
//   Application.targetFrameRate defaults to -1.                                                              documented
//   Resources.Load: returns the asset registered for the path if its type matches, else null; the path is case
//     insensitive.                                                                                           documented
//   Resources.GetBuiltinResource: returns the asset registered for the path if its type matches; otherwise one new
//     instance per path and type (named after the file, without extension) when the type has a public
//     parameterless constructor, else null. Unity's reference does not describe this method.               assumed
//   LogType, RuntimePlatform, AmbientMode: member names documented; numeric values                           assumed
//
// NO-OP OR DATA ONLY
//   Time.timeScale and fixedDeltaTime store what is set (no range check, no maximumDeltaTime clamp, and no physics step
//     is driven by them). Time.deltaTime does not switch to fixedDeltaTime inside FixedUpdate.
//   Debug.DrawLine, DrawRay, Break do nothing. Debug.Assert is always compiled in (Unity compiles it only when
//     UNITY_ASSERTIONS is defined, which is the case in the Editor and in development builds).
//   Application: every property is a stored value; Quit only counts the call (nothing quits, no message is sent);
//     the quitting event fires only when ShimApplication.RaiseQuitting() is called.
//   Screen: stored numbers. RenderSettings: stored values, nothing is lit. AudioListener: an empty component.
//   Resources: one table for Load and GetBuiltinResource; no Resources folder, no file is read.
using System;
using System.Collections.Generic;
using System.IO;
using UnityShim;

namespace UnityEngine
{
    // ------------------------------------------------------------------------------------------------ Time

    /// <summary>Stand-in for UnityEngine.Time. Every value comes from UnityShim.ShimTime.</summary>
    public class Time
    {
        public static float time { get { return (float)ShimTime.timeAsDouble; } }
        public static double timeAsDouble { get { return ShimTime.timeAsDouble; } }
        public static float deltaTime { get { return ShimTime.deltaTime; } }
        public static float unscaledTime { get { return (float)ShimTime.unscaledTimeAsDouble; } }
        public static double unscaledTimeAsDouble { get { return ShimTime.unscaledTimeAsDouble; } }
        public static float unscaledDeltaTime { get { return ShimTime.unscaledDeltaTime; } }
        public static float timeScale { get { return ShimTime.timeScale; } set { ShimTime.timeScale = value; } }
        public static float fixedDeltaTime { get { return ShimTime.fixedDeltaTime; } set { ShimTime.fixedDeltaTime = value; } }
        public static int frameCount { get { return ShimTime.frameCount; } }
        public static float realtimeSinceStartup { get { return (float)ShimTime.realtimeSinceStartupAsDouble; } }
        public static double realtimeSinceStartupAsDouble { get { return ShimTime.realtimeSinceStartupAsDouble; } }
    }

    // ------------------------------------------------------------------------------------------------ Debug

    public enum LogType
    {
        Error = 0,
        Assert = 1,
        Warning = 2,
        Log = 3,
        Exception = 4
    }

    public enum LogOption
    {
        None = 0,
        NoStacktrace = 1
    }

    /// <summary>Stand-in for UnityEngine.Debug. Every message goes to UnityShim.ShimLog and nowhere else.</summary>
    public class Debug
    {
        public static void Log(object message) { ShimLog.Record(LogType.Log, Text(message), null, null); }
        public static void Log(object message, UnityEngine.Object context) { ShimLog.Record(LogType.Log, Text(message), context, null); }
        public static void LogWarning(object message) { ShimLog.Record(LogType.Warning, Text(message), null, null); }
        public static void LogWarning(object message, UnityEngine.Object context) { ShimLog.Record(LogType.Warning, Text(message), context, null); }
        public static void LogError(object message) { ShimLog.Record(LogType.Error, Text(message), null, null); }
        public static void LogError(object message, UnityEngine.Object context) { ShimLog.Record(LogType.Error, Text(message), context, null); }
        public static void LogAssertion(object message) { ShimLog.Record(LogType.Assert, Text(message), null, null); }
        public static void LogAssertion(object message, UnityEngine.Object context) { ShimLog.Record(LogType.Assert, Text(message), context, null); }

        public static void LogException(Exception exception) { LogException(exception, null); }
        public static void LogException(Exception exception, UnityEngine.Object context)
        {
            string text = exception == null ? "Null" : exception.GetType().Name + ": " + exception.Message;
            ShimLog.Record(LogType.Exception, text, context, exception);
        }

        public static void LogFormat(string format, params object[] args) { ShimLog.Record(LogType.Log, string.Format(format, args), null, null); }
        public static void LogFormat(UnityEngine.Object context, string format, params object[] args) { ShimLog.Record(LogType.Log, string.Format(format, args), context, null); }
        public static void LogFormat(LogType logType, LogOption logOptions, UnityEngine.Object context, string format, params object[] args)
        {
            ShimLog.Record(logType, string.Format(format, args), context, null);
        }
        public static void LogWarningFormat(string format, params object[] args) { ShimLog.Record(LogType.Warning, string.Format(format, args), null, null); }
        public static void LogWarningFormat(UnityEngine.Object context, string format, params object[] args) { ShimLog.Record(LogType.Warning, string.Format(format, args), context, null); }
        public static void LogErrorFormat(string format, params object[] args) { ShimLog.Record(LogType.Error, string.Format(format, args), null, null); }
        public static void LogErrorFormat(UnityEngine.Object context, string format, params object[] args) { ShimLog.Record(LogType.Error, string.Format(format, args), context, null); }
        public static void LogAssertionFormat(string format, params object[] args) { ShimLog.Record(LogType.Assert, string.Format(format, args), null, null); }
        public static void LogAssertionFormat(UnityEngine.Object context, string format, params object[] args) { ShimLog.Record(LogType.Assert, string.Format(format, args), context, null); }

        public static void Assert(bool condition) { if (!condition) ShimLog.Record(LogType.Assert, AssertionFailed, null, null); }
        public static void Assert(bool condition, UnityEngine.Object context) { if (!condition) ShimLog.Record(LogType.Assert, AssertionFailed, context, null); }
        public static void Assert(bool condition, object message) { if (!condition) ShimLog.Record(LogType.Assert, Text(message), null, null); }
        public static void Assert(bool condition, string message) { if (!condition) ShimLog.Record(LogType.Assert, Text(message), null, null); }
        public static void Assert(bool condition, object message, UnityEngine.Object context) { if (!condition) ShimLog.Record(LogType.Assert, Text(message), context, null); }
        public static void Assert(bool condition, string message, UnityEngine.Object context) { if (!condition) ShimLog.Record(LogType.Assert, Text(message), context, null); }
        public static void AssertFormat(bool condition, string format, params object[] args) { if (!condition) ShimLog.Record(LogType.Assert, string.Format(format, args), null, null); }
        public static void AssertFormat(bool condition, UnityEngine.Object context, string format, params object[] args) { if (!condition) ShimLog.Record(LogType.Assert, string.Format(format, args), context, null); }

        public static void DrawLine(Vector3 start, Vector3 end) { }
        public static void DrawLine(Vector3 start, Vector3 end, Color color) { }
        public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration) { }
        public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration, bool depthTest) { }
        public static void DrawRay(Vector3 start, Vector3 dir) { }
        public static void DrawRay(Vector3 start, Vector3 dir, Color color) { }
        public static void DrawRay(Vector3 start, Vector3 dir, Color color, float duration) { }
        public static void DrawRay(Vector3 start, Vector3 dir, Color color, float duration, bool depthTest) { }
        public static void Break() { }

        const string AssertionFailed = "Assertion failed";

        static string Text(object message) { return message == null ? "Null" : message.ToString(); }
    }

    // ------------------------------------------------------------------------------------------------ Application

    public enum RuntimePlatform
    {
        OSXEditor = 0,
        OSXPlayer = 1,
        WindowsPlayer = 2,
        WindowsEditor = 7,
        IPhonePlayer = 8,
        Android = 11,
        LinuxPlayer = 13,
        LinuxEditor = 16,
        WebGLPlayer = 17
    }

    /// <summary>Stand-in for UnityEngine.Application. Every value comes from UnityShim.ShimApplication.</summary>
    public class Application
    {
        public static string dataPath { get { return ShimApplication.dataPath; } }
        public static string persistentDataPath { get { return ShimApplication.persistentDataPath; } }
        public static string streamingAssetsPath { get { return ShimApplication.streamingAssetsPath; } }
        public static string temporaryCachePath { get { return ShimApplication.temporaryCachePath; } }
        public static bool isFocused { get { return ShimApplication.isFocused; } }
        public static bool isPlaying { get { return ShimApplication.isPlaying; } }
        public static bool isEditor { get { return ShimApplication.isEditor; } }
        public static RuntimePlatform platform { get { return ShimApplication.platform; } }
        public static bool runInBackground { get { return ShimApplication.runInBackground; } set { ShimApplication.runInBackground = value; } }
        public static int targetFrameRate { get { return ShimApplication.targetFrameRate; } set { ShimApplication.targetFrameRate = value; } }

        public static event Action quitting;

        public static void Quit() { Quit(0); }
        public static void Quit(int exitCode) { ShimApplication.RecordQuit(exitCode); }

        // Stand-in plumbing for ShimApplication (an event can only be raised or cleared from its own class).
        internal static void ShimRaiseQuitting() { Action handlers = quitting; if (handlers != null) handlers(); }
        internal static void ShimClearEvents() { quitting = null; }
    }

    // ------------------------------------------------------------------------------------------------ Screen

    /// <summary>Stand-in for UnityEngine.Screen. Every value comes from UnityShim.ShimScreen.</summary>
    public sealed class Screen
    {
        public static int width { get { return ShimScreen.width; } }
        public static int height { get { return ShimScreen.height; } }
        public static float dpi { get { return ShimScreen.dpi; } }
    }

    // ------------------------------------------------------------------------------------------------ Resources

    /// <summary>Stand-in for UnityEngine.Resources. Returns what a test registered in UnityShim.ShimResources.</summary>
    public sealed class Resources
    {
        public static T Load<T>(string path) where T : UnityEngine.Object { return ShimResources.Load(path, typeof(T)) as T; }
        public static UnityEngine.Object Load(string path) { return ShimResources.Load(path, typeof(UnityEngine.Object)); }
        public static UnityEngine.Object Load(string path, Type systemTypeInstance) { return ShimResources.Load(path, systemTypeInstance ?? typeof(UnityEngine.Object)); }

        public static T GetBuiltinResource<T>(string path) where T : UnityEngine.Object { return ShimResources.Builtin(path, typeof(T)) as T; }
        public static UnityEngine.Object GetBuiltinResource(Type type, string path) { return ShimResources.Builtin(path, type ?? typeof(UnityEngine.Object)); }
    }

    // ------------------------------------------------------------------------------------------------ RenderSettings

    /// <summary>Stand-in for UnityEngine.RenderSettings. Stored values only (UnityShim.ShimRenderSettings).</summary>
    public sealed class RenderSettings : UnityEngine.Object
    {
        RenderSettings() { }

        public static UnityEngine.Rendering.AmbientMode ambientMode { get { return ShimRenderSettings.ambientMode; } set { ShimRenderSettings.ambientMode = value; } }
        public static Color ambientLight { get { return ShimRenderSettings.ambientLight; } set { ShimRenderSettings.ambientLight = value; } }
        public static float ambientIntensity { get { return ShimRenderSettings.ambientIntensity; } set { ShimRenderSettings.ambientIntensity = value; } }
        public static bool fog { get { return ShimRenderSettings.fog; } set { ShimRenderSettings.fog = value; } }
        public static Color fogColor { get { return ShimRenderSettings.fogColor; } set { ShimRenderSettings.fogColor = value; } }
    }

    // ------------------------------------------------------------------------------------------------ audio

    /// <summary>Stand-in for UnityEngine.AudioBehaviour: a Behaviour with nothing added.</summary>
    public class AudioBehaviour : Behaviour
    {
    }

    /// <summary>Stand-in for UnityEngine.AudioListener: a component that can be added, found, enabled and disabled. Hears nothing.</summary>
    public sealed class AudioListener : AudioBehaviour
    {
    }
}

namespace UnityEngine.Rendering
{
    public enum AmbientMode
    {
        Skybox = 0,
        Trilight = 1,
        Flat = 3,
        Custom = 4
    }
}

namespace UnityShim
{
    using UnityEngine;

    // ------------------------------------------------------------------------------------------------ ShimTime

    /// <summary>
    /// The clock behind UnityEngine.Time. Same member names as Time, all settable.
    /// Defaults after Reset: every time and step 0, frameCount 0, timeScale 1, fixedDeltaTime 0.02.
    /// </summary>
    public static class ShimTime
    {
        public static double timeAsDouble;
        public static double unscaledTimeAsDouble;
        public static double realtimeSinceStartupAsDouble;
        public static float deltaTime;
        public static float unscaledDeltaTime;
        public static float timeScale = 1f;
        public static float fixedDeltaTime = 0.02f;
        public static int frameCount;

        public static float time { get { return (float)timeAsDouble; } set { timeAsDouble = value; } }
        public static float unscaledTime { get { return (float)unscaledTimeAsDouble; } set { unscaledTimeAsDouble = value; } }
        public static float realtimeSinceStartup { get { return (float)realtimeSinceStartupAsDouble; } set { realtimeSinceStartupAsDouble = value; } }

        [SurgSim.UnitTests.BeforeEachTest]
        public static void Reset()
        {
            timeAsDouble = 0.0;
            unscaledTimeAsDouble = 0.0;
            realtimeSinceStartupAsDouble = 0.0;
            deltaTime = 0f;
            unscaledDeltaTime = 0f;
            timeScale = 1f;
            fixedDeltaTime = 0.02f;
            frameCount = 0;
        }

        /// <summary>
        /// One frame passes: unscaledTime += dt; unscaledDeltaTime = dt; deltaTime = dt * timeScale; time += deltaTime;
        /// realtimeSinceStartup += dt; frameCount++. ShimWorld.Tick calls this before any Update.
        /// </summary>
        public static void Advance(float dt)
        {
            unscaledTimeAsDouble += dt;
            realtimeSinceStartupAsDouble += dt;
            unscaledDeltaTime = dt;
            deltaTime = dt * timeScale;
            timeAsDouble += deltaTime;
            frameCount++;
        }
    }

    // ------------------------------------------------------------------------------------------------ ShimLog

    /// <summary>
    /// Everything the scripts sent to UnityEngine.Debug, in order. Nothing is printed unless Echo is true.
    /// Entries, Errors, Warnings, Logs and Of return copies: changing a returned list changes nothing, use Clear().
    /// Safe to log from any thread, as Debug is in Unity.
    /// </summary>
    public static class ShimLog
    {
        public sealed class Entry
        {
            public readonly LogType Type;
            public readonly string Text;
            /// <summary>The context object passed to Debug.Log(message, context), or null.</summary>
            public readonly UnityEngine.Object Context;
            /// <summary>The exception passed to Debug.LogException, or null.</summary>
            public readonly Exception Exception;

            public Entry(LogType type, string text, UnityEngine.Object context, Exception exception)
            {
                Type = type;
                Text = text;
                Context = context;
                Exception = exception;
            }

            public override string ToString() { return Type + ": " + Text; }
        }

        static readonly object Gate = new object();
        static readonly List<Entry> All = new List<Entry>();

        /// <summary>When true every entry is also written to standard output as "[Unity Warning] text".
        /// Reset sets it to false, or to true when the environment variable SURGSIM_UNIT_ECHO_LOG is 1.</summary>
        public static bool Echo = EchoDefault();

        /// <summary>Every entry so far, oldest first.</summary>
        public static List<Entry> Entries
        {
            get { lock (Gate) return new List<Entry>(All); }
        }

        /// <summary>Texts of everything Unity's console shows in red: LogType.Error, Exception and Assert.</summary>
        public static List<string> Errors
        {
            get { return Texts(e => e.Type == LogType.Error || e.Type == LogType.Exception || e.Type == LogType.Assert); }
        }

        /// <summary>Texts of the LogType.Warning entries.</summary>
        public static List<string> Warnings
        {
            get { return Texts(e => e.Type == LogType.Warning); }
        }

        /// <summary>Texts of the plain LogType.Log entries.</summary>
        public static List<string> Logs
        {
            get { return Texts(e => e.Type == LogType.Log); }
        }

        /// <summary>Texts of the entries of exactly this type.</summary>
        public static List<string> Of(LogType type)
        {
            return Texts(e => e.Type == type);
        }

        public static int Count
        {
            get { lock (Gate) return All.Count; }
        }

        /// <summary>All entries as "Type: text" lines, for a failure message.</summary>
        public static string Dump()
        {
            lock (Gate) return string.Join("\n", All.ConvertAll(e => e.ToString()).ToArray());
        }

        public static void Clear()
        {
            lock (Gate) All.Clear();
        }

        [SurgSim.UnitTests.BeforeEachTest]
        public static void Reset()
        {
            Clear();
            Echo = EchoDefault();
        }

        /// <summary>Adds one entry. UnityEngine.Debug calls this; other stand-in files may too.</summary>
        public static void Record(LogType type, string text, UnityEngine.Object context, Exception exception)
        {
            var entry = new Entry(type, text, context, exception);
            lock (Gate) All.Add(entry);
            if (Echo) Console.Out.WriteLine("[Unity " + type + "] " + text);
        }

        static List<string> Texts(Predicate<Entry> match)
        {
            lock (Gate) return All.FindAll(match).ConvertAll(e => e.Text);
        }

        static bool EchoDefault()
        {
            try { return Environment.GetEnvironmentVariable("SURGSIM_UNIT_ECHO_LOG") == "1"; }
            catch (Exception) { return false; }
        }
    }

    // ------------------------------------------------------------------------------------------------ ShimApplication

    /// <summary>
    /// The values behind UnityEngine.Application. Same member names as Application, all settable.
    /// Defaults after Reset: dataPath "/ShimProject/Assets", persistentDataPath "/ShimProject/PersistentData",
    /// temporaryCachePath "/ShimProject/TemporaryCache" (none of them exists, so a script that writes there without
    /// the test choosing a folder fails loudly), streamingAssetsPath dataPath + "/StreamingAssets",
    /// isFocused true, isPlaying true, isEditor false, runInBackground false, targetFrameRate -1, platform OSXPlayer.
    /// </summary>
    public static class ShimApplication
    {
        public static string dataPath;
        public static string persistentDataPath;
        public static string temporaryCachePath;
        public static bool isFocused;
        public static bool isPlaying;
        public static bool isEditor;
        public static bool runInBackground;
        public static int targetFrameRate;
        public static RuntimePlatform platform;

        static string _streamingAssetsPath;

        /// <summary>What a test set, else dataPath + "/StreamingAssets". Set null to go back to that.</summary>
        public static string streamingAssetsPath
        {
            get { return _streamingAssetsPath ?? (dataPath == null ? null : dataPath + "/StreamingAssets"); }
            set { _streamingAssetsPath = value; }
        }

        /// <summary>How many times the scripts called Application.Quit since Reset.</summary>
        public static int QuitCount;
        /// <summary>The exit code of the last Application.Quit call (0 for Quit()).</summary>
        public static int QuitExitCode;
        public static bool QuitRequested { get { return QuitCount > 0; } }

        static ShimApplication() { Reset(); }

        [SurgSim.UnitTests.BeforeEachTest]
        public static void Reset()
        {
            dataPath = "/ShimProject/Assets";
            persistentDataPath = "/ShimProject/PersistentData";
            temporaryCachePath = "/ShimProject/TemporaryCache";
            _streamingAssetsPath = null;
            isFocused = true;
            isPlaying = true;
            isEditor = false;
            runInBackground = false;
            targetFrameRate = -1;
            platform = RuntimePlatform.OSXPlayer;
            QuitCount = 0;
            QuitExitCode = 0;
            Application.ShimClearEvents();
        }

        /// <summary>Calls everything subscribed to Application.quitting. Application.Quit does not do this by itself.</summary>
        public static void RaiseQuitting() { Application.ShimRaiseQuitting(); }

        internal static void RecordQuit(int exitCode)
        {
            QuitCount++;
            QuitExitCode = exitCode;
        }
    }

    // ------------------------------------------------------------------------------------------------ ShimScreen

    /// <summary>The values behind UnityEngine.Screen. Defaults after Reset: 1920 x 1080, 96 dpi.</summary>
    public static class ShimScreen
    {
        public static int width = 1920;
        public static int height = 1080;
        public static float dpi = 96f;

        public static void Set(int newWidth, int newHeight)
        {
            width = newWidth;
            height = newHeight;
        }

        [SurgSim.UnitTests.BeforeEachTest]
        public static void Reset()
        {
            width = 1920;
            height = 1080;
            dpi = 96f;
        }
    }

    // ------------------------------------------------------------------------------------------------ ShimResources

    /// <summary>
    /// The table behind UnityEngine.Resources.Load and GetBuiltinResource: path (case insensitive) to assets.
    /// Empty after Reset.
    /// </summary>
    public static class ShimResources
    {
        static readonly Dictionary<string, List<UnityEngine.Object>> Table =
            new Dictionary<string, List<UnityEngine.Object>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Every path the scripts asked Resources for since Reset, in order (found or not).</summary>
        public static readonly List<string> RequestedPaths = new List<string>();

        /// <summary>When true (the default) GetBuiltinResource creates an asset nobody registered, as long as the
        /// type has a public parameterless constructor. Set false to make it return null instead.</summary>
        public static bool CreateMissingBuiltins = true;

        /// <summary>Makes Resources.Load and GetBuiltinResource return this asset for the path, when the requested
        /// type fits. Several assets of different types may share one path.</summary>
        public static void Register(string path, UnityEngine.Object asset)
        {
            if (path == null) throw new ArgumentNullException("path");
            if (ReferenceEquals(asset, null)) throw new ArgumentNullException("asset");
            List<UnityEngine.Object> list;
            if (!Table.TryGetValue(path, out list)) Table[path] = list = new List<UnityEngine.Object>();
            list.Add(asset);
        }

        /// <summary>Forgets everything registered for the path. True if there was something.</summary>
        public static bool Unregister(string path)
        {
            return path != null && Table.Remove(path);
        }

        [SurgSim.UnitTests.BeforeEachTest]
        public static void Reset()
        {
            Table.Clear();
            RequestedPaths.Clear();
            CreateMissingBuiltins = true;
        }

        internal static UnityEngine.Object Load(string path, Type type)
        {
            RequestedPaths.Add(path);
            return Find(path, type);
        }

        internal static UnityEngine.Object Builtin(string path, Type type)
        {
            RequestedPaths.Add(path);
            UnityEngine.Object found = Find(path, type);
            if (!ReferenceEquals(found, null) || !CreateMissingBuiltins || string.IsNullOrEmpty(path)) return found;
            if (type.IsAbstract || type.IsGenericTypeDefinition || type.GetConstructor(Type.EmptyTypes) == null) return null;

            var made = (UnityEngine.Object)Activator.CreateInstance(type);
            made.name = Path.GetFileNameWithoutExtension(path);
            Register(path, made);
            return made;
        }

        // The first live asset at the path that is of the asked type. A destroyed asset counts as missing.
        static UnityEngine.Object Find(string path, Type type)
        {
            List<UnityEngine.Object> list;
            if (string.IsNullOrEmpty(path) || !Table.TryGetValue(path, out list)) return null;
            for (int i = 0; i < list.Count; i++)
                if (type.IsInstanceOfType(list[i]) && list[i] != null) return list[i];
            return null;
        }
    }

    // ------------------------------------------------------------------------------------------------ ShimRenderSettings

    /// <summary>
    /// The values behind UnityEngine.RenderSettings. Defaults after Reset are the stand-in's own, not a Unity scene's:
    /// ambientMode Skybox, ambientLight and fogColor all zero, ambientIntensity 1, fog off.
    /// </summary>
    public static class ShimRenderSettings
    {
        public static UnityEngine.Rendering.AmbientMode ambientMode;
        public static Color ambientLight;
        public static float ambientIntensity = 1f;
        public static bool fog;
        public static Color fogColor;

        [SurgSim.UnitTests.BeforeEachTest]
        public static void Reset()
        {
            ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
            ambientLight = default(Color);
            ambientIntensity = 1f;
            fog = false;
            fogColor = default(Color);
        }
    }
}
