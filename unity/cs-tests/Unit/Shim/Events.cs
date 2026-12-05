// Unity stand-in, events part: UnityEngine.Events.UnityAction (0 to 4 arguments), UnityEventBase, UnityEvent (0 to 4
// arguments). Test control (namespace UnityShim): ShimEvents.
// Written from Unity's public scripting reference (6000.3). No Unity source was read or copied.
//
// HOW A TEST USES IT
//   button.onClick.Invoke();                                   runs what the script attached with AddListener
//   ShimEvents.ListenerCount(button.onClick)                   how many listeners the script attached
//
// REAL (script logic depends on it)
//   AddListener: adds a runtime listener.                                                                    documented
//     The same listener added twice is called twice.                                                         assumed
//     A null listener is ignored.                                                                            assumed
//   RemoveListener: "removes all occurrences of the specified listener".                                     documented
//     Two delegates are the same listener when they have the same target object and method.                  assumed
//   RemoveAllListeners: removes every runtime listener.                                                      documented
//   Invoke: calls every registered listener with the arguments given.                                        documented
//     Listeners run in the order they were added.                                                            assumed
//     A listener added or removed while Invoke is running takes effect from the next Invoke.                 assumed
//     A listener whose target is a destroyed UnityEngine.Object is skipped.                                  assumed
//     An exception thrown by a listener leaves Invoke; later listeners are not called.                       assumed
//
// NO-OP OR DATA ONLY
//   Persistent listeners (the ones wired in the Inspector and saved with a scene) do not exist here:
//   GetPersistentEventCount returns 0. Nothing is serialized.
using System;
using System.Collections.Generic;

namespace UnityEngine.Events
{
    public delegate void UnityAction();
    public delegate void UnityAction<T0>(T0 arg0);
    public delegate void UnityAction<T0, T1>(T0 arg0, T1 arg1);
    public delegate void UnityAction<T0, T1, T2>(T0 arg0, T1 arg1, T2 arg2);
    public delegate void UnityAction<T0, T1, T2, T3>(T0 arg0, T1 arg1, T2 arg2, T3 arg3);

    /// <summary>Stand-in for UnityEngine.Events.UnityEventBase: holds the runtime listeners of one event.</summary>
    [Serializable]
    public abstract class UnityEventBase
    {
        readonly List<Delegate> _listeners = new List<Delegate>();

        protected UnityEventBase() { }

        public void RemoveAllListeners() { _listeners.Clear(); }

        public int GetPersistentEventCount() { return 0; }

        // Stand-in plumbing for the UnityEvent classes below and for UnityShim.ShimEvents.
        internal int ShimListenerCount { get { return _listeners.Count; } }

        internal void ShimAdd(Delegate listener)
        {
            if (listener != null) _listeners.Add(listener);
        }

        internal void ShimRemove(Delegate listener)
        {
            if (listener != null) _listeners.RemoveAll(l => l.Equals(listener));
        }

        // The listeners to call for one Invoke: a copy, so adding or removing during the calls is safe,
        // without the ones whose target object has been destroyed.
        internal List<Delegate> ShimCalls()
        {
            var calls = new List<Delegate>(_listeners.Count);
            for (int i = 0; i < _listeners.Count; i++)
            {
                var target = _listeners[i].Target as UnityEngine.Object;
                if (!ReferenceEquals(target, null) && target == null) continue; // destroyed
                calls.Add(_listeners[i]);
            }
            return calls;
        }
    }

    [Serializable]
    public class UnityEvent : UnityEventBase
    {
        public UnityEvent() { }

        public void AddListener(UnityAction call) { ShimAdd(call); }
        public void RemoveListener(UnityAction call) { ShimRemove(call); }

        public void Invoke()
        {
            List<Delegate> calls = ShimCalls();
            for (int i = 0; i < calls.Count; i++) ((UnityAction)calls[i])();
        }
    }

    [Serializable]
    public class UnityEvent<T0> : UnityEventBase
    {
        public UnityEvent() { }

        public void AddListener(UnityAction<T0> call) { ShimAdd(call); }
        public void RemoveListener(UnityAction<T0> call) { ShimRemove(call); }

        public void Invoke(T0 arg0)
        {
            List<Delegate> calls = ShimCalls();
            for (int i = 0; i < calls.Count; i++) ((UnityAction<T0>)calls[i])(arg0);
        }
    }

    [Serializable]
    public class UnityEvent<T0, T1> : UnityEventBase
    {
        public UnityEvent() { }

        public void AddListener(UnityAction<T0, T1> call) { ShimAdd(call); }
        public void RemoveListener(UnityAction<T0, T1> call) { ShimRemove(call); }

        public void Invoke(T0 arg0, T1 arg1)
        {
            List<Delegate> calls = ShimCalls();
            for (int i = 0; i < calls.Count; i++) ((UnityAction<T0, T1>)calls[i])(arg0, arg1);
        }
    }

    [Serializable]
    public class UnityEvent<T0, T1, T2> : UnityEventBase
    {
        public UnityEvent() { }

        public void AddListener(UnityAction<T0, T1, T2> call) { ShimAdd(call); }
        public void RemoveListener(UnityAction<T0, T1, T2> call) { ShimRemove(call); }

        public void Invoke(T0 arg0, T1 arg1, T2 arg2)
        {
            List<Delegate> calls = ShimCalls();
            for (int i = 0; i < calls.Count; i++) ((UnityAction<T0, T1, T2>)calls[i])(arg0, arg1, arg2);
        }
    }

    [Serializable]
    public class UnityEvent<T0, T1, T2, T3> : UnityEventBase
    {
        public UnityEvent() { }

        public void AddListener(UnityAction<T0, T1, T2, T3> call) { ShimAdd(call); }
        public void RemoveListener(UnityAction<T0, T1, T2, T3> call) { ShimRemove(call); }

        public void Invoke(T0 arg0, T1 arg1, T2 arg2, T3 arg3)
        {
            List<Delegate> calls = ShimCalls();
            for (int i = 0; i < calls.Count; i++) ((UnityAction<T0, T1, T2, T3>)calls[i])(arg0, arg1, arg2, arg3);
        }
    }
}

namespace UnityShim
{
    /// <summary>Test-side view of a UnityEvent. Holds no state of its own, so it has no Reset.</summary>
    public static class ShimEvents
    {
        /// <summary>How many runtime listeners the event holds now (a listener added twice counts twice).
        /// Unity has no public call for this; a test uses it to see that a script attached or detached a handler.</summary>
        public static int ListenerCount(UnityEngine.Events.UnityEventBase unityEvent)
        {
            if (unityEvent == null) throw new ArgumentNullException("unityEvent");
            return unityEvent.ShimListenerCount;
        }
    }
}
