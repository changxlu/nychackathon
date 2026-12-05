using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Debounce for critical_contact (design section 4): one event per continuous harmful contact
    /// per tool and structure. One latch per tool. The tool calls Touch every frame the harmful
    /// overlap holds (an energised hook on the structure, a jaw that closed on it and is still on
    /// it), Expire once a frame, and Clear when the cause is gone (hook de-energised, jaw opened).
    /// A contact that is not touched for GapS seconds has ended; the next touch is a new contact
    /// and writes a new line. So two lines for the same tool and structure are at least GapS apart.
    ///
    /// Only structures the manifest marks critical are tracked (AnatomyStructure.Critical, read at
    /// load, not hard-coded). Nothing is written while no task is running: such a contact stays
    /// unwritten and is written as soon as a task runs while the overlap still holds. Each session
    /// gets its own line for a contact that spans two sessions.
    /// </summary>
    public sealed class CriticalContactLatch
    {
        /// <summary>A contact ends after this long without overlap, seconds (unscaled time, like telemetry t).</summary>
        public const float GapS = 0.25f;

        struct Entry
        {
            public AnatomyStructure Structure;
            public float LastSeen;
            public string WrittenIn; // session ID the line was written in, or null
        }

        readonly List<Entry> _entries = new List<Entry>(4);

        /// <summary>Contacts that are currently open.</summary>
        public int Count { get { return _entries.Count; } }

        public bool Contains(AnatomyStructure structure)
        {
            return IndexOf(structure) >= 0;
        }

        int IndexOf(AnatomyStructure structure)
        {
            for (int i = 0; i < _entries.Count; i++)
                if (_entries[i].Structure == structure) return i;
            return -1;
        }

        /// <summary>
        /// The harmful overlap with this structure holds now (now = Time.unscaledTime). Writes
        /// critical_contact:&lt;id&gt; with this tool if the contact has no line in the running session yet.
        /// Structures that are null or not critical are ignored.
        /// </summary>
        public void Touch(AnatomyStructure structure, string toolId, float now)
        {
            if (structure == null || !structure.Critical) return;
            int i = IndexOf(structure);
            Entry e;
            if (i < 0)
            {
                e = new Entry { Structure = structure, LastSeen = now, WrittenIn = null };
                _entries.Add(e);
                i = _entries.Count - 1;
            }
            else
            {
                e = _entries[i];
                e.LastSeen = now;
            }

            TelemetryHub hub = TelemetryHub.Instance;
            if (hub != null && hub.TaskRunning && e.WrittenIn != hub.SessionId)
            {
                string evt = Ids.CriticalContact(structure.Id);
                if (Ids.IsValidEvent(evt)) hub.LogEvent(evt, toolId);
                else Debug.LogError("[" + toolId + "] structure ID cannot be used in an event, critical_contact not written: " + structure.Id);
                e.WrittenIn = hub.SessionId; // also after the error, so it is logged once per contact
            }
            _entries[i] = e;
        }

        /// <summary>Ends every contact that was not touched for GapS, and those whose structure was destroyed.</summary>
        public void Expire(float now)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
                if (_entries[i].Structure == null || now - _entries[i].LastSeen > GapS) _entries.RemoveAt(i);
        }

        /// <summary>Ends every contact now.</summary>
        public void Clear()
        {
            _entries.Clear();
        }
    }
}
