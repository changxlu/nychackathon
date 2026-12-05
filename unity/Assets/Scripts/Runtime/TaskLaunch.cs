using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SurgSim.Core;

using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Contract 4 task_launch (AGENTS.md section 3, contracts/commands.schema.json), behind the "-taskLaunch" switch:
    /// without it this component does nothing and C hears silence, which C treats as "not supported" (4.18).
    ///
    /// Every task_launch gets one reply at once, on the socket only (never in the session file, no t), before any
    /// session header: {"reply":"task_launch","accepted":true|false,["reason":...],task_id,case_id,mode,user_id},
    /// the four values echoed as received (a bad_request echoes whichever were present).
    /// Checks, in this order:
    ///   bad_request : not a JSON object, an extra key, or a missing or malformed value (types, case_id and user_id
    ///                 patterns, mode practice|assessed, task_id a string);
    ///   task_running: a session is open, or a task scene is still loading. Nothing changes;
    ///   unknown_task: B cannot run this task_id (only fls_peg_transfer and chole_cvs);
    ///   unknown_case: fls_peg_transfer needs case_000; chole_cvs needs a case folder whose manifest lists
    ///                 cystic_duct and cystic_artery.
    /// Accepted: user_id goes to the next session header, the mode is set, and the task scene opens on that case.
    /// The task still starts at the trainee's first tool action (task_start), as it does from the keyboard.
    /// Before task_start a new task_launch replaces the loaded one. Other commands are ignored here.
    /// </summary>
    public sealed class TaskLaunch : MonoBehaviour
    {
        public const string Switch = "-taskLaunch";
        public const string Cmd = "task_launch";
        public const string TaskRunning = "task_running", UnknownTask = "unknown_task", UnknownCase = "unknown_case", BadRequest = "bad_request";
        static readonly string[] Keys = { "cmd", "task_id", "case_id", "mode", "user_id" };

        public TelemetryHub Hub;
        public PegTransferTask Peg;
        public CholeCvsTask Chole;
        public CaseView View;

        /// <summary>Last reply sent (tests), or null.</summary>
        public string LastReply { get; private set; }

        void Start()
        {
            if (!RepoPaths.HasFlag(Switch) || Hub == null) { enabled = false; return; }
            Hub.CommandReceived += Handle;
            Debug.Log("[TaskLaunch] on: task_launch is accepted on the socket (" + Switch + ").");
        }

        void OnDestroy()
        {
            if (Hub != null) Hub.CommandReceived -= Handle;
        }

        /// <summary>One raw command from the socket (main thread). Public for tests.</summary>
        public void Handle(string json)
        {
            object parsed;
            string err;
            if (!global::SurgSim.Feedback.MiniJson.TryParse(json, out parsed, out err)) return; // not JSON: the overlay warns about it
            Dictionary<string, object> o = global::SurgSim.Feedback.MiniJson.AsObject(parsed);
            if (o == null || global::SurgSim.Feedback.MiniJson.GetString(o, "cmd") != Cmd) return;

            string task = Str(o, "task_id"), caseId = Str(o, "case_id"), mode = Str(o, "mode"), user = Str(o, "user_id");
            string reason = Check(o, task, caseId, mode, user);
            if (reason != null) { Reply(false, reason, o); return; }
            Reply(true, null, o);
            Launch(task, caseId, mode, user);
        }

        string Check(Dictionary<string, object> o, string task, string caseId, string mode, string user)
        {
            foreach (string k in o.Keys) if (Array.IndexOf(Keys, k) < 0) return BadRequest;
            if (task == null || caseId == null || mode == null || user == null) return BadRequest;
            if (!ValidCaseId(caseId) || !TelemetryHub.ValidUserId(user)) return BadRequest;
            if (mode != Ids.ModePractice && mode != Ids.ModeAssessed) return BadRequest;
            if (Hub.TaskRunning || (Chole != null && Chole.Busy)) return TaskRunning;
            if (task == Ids.FlsPegTransfer) return Peg != null && caseId == PegTransferTask.CaseId ? null : Peg == null ? UnknownTask : UnknownCase;
            if (task == Ids.CholeCvs) return Chole == null ? UnknownTask : CholeCase(caseId) ? null : UnknownCase;
            return UnknownTask;
        }

        void Launch(string task, string caseId, string mode, string user)
        {
            Hub.SetUserId(user);
            if (task == Ids.FlsPegTransfer)
            {
                if (Chole != null && Chole.Active) Chole.Leave();
                if (View != null && View.Showing) { var _ = View.Show(null); }
                if (Peg.Current != PegTransferTask.Phase.Idle) Peg.Restart();
                Peg.SetMode(mode);
                Debug.Log("[TaskLaunch] fls_peg_transfer ready (" + mode + ", " + user + "): the first grasp starts it.");
                return;
            }
            var __ = LaunchChole(caseId, mode, user);
        }

        async System.Threading.Tasks.Task LaunchChole(string caseId, string mode, string user)
        {
            if (Chole.Active && Chole.CaseId != caseId) Chole.Leave();
            if (!Chole.Active)
            {
                if (View != null && View.Showing && !Chole.Active) await View.Show(null);
                if (this == null) return;
                if (!await Chole.Enter(caseId)) { Debug.LogError("[TaskLaunch] chole_cvs could not open on " + caseId + "; see the line above."); return; }
            }
            else if (Chole.State != CholeCvsTask.TaskState.Idle) Chole.Restart();
            if (this == null) return;
            Chole.SetMode(mode);
            Debug.Log("[TaskLaunch] chole_cvs ready on " + caseId + " (" + mode + ", " + user + "): the first tool action starts it.");
        }

        void Reply(bool accepted, string reason, Dictionary<string, object> o)
        {
            var sb = new StringBuilder("{\"reply\":\"task_launch\",\"accepted\":").Append(accepted ? "true" : "false");
            if (!accepted) sb.Append(",\"reason\":\"").Append(reason).Append('"');
            foreach (string k in new[] { "task_id", "case_id", "mode", "user_id" })
                if (o.TryGetValue(k, out object v)) sb.Append(",\"").Append(k).Append("\":").Append(Echo(v));
            sb.Append('}');
            LastReply = sb.ToString();
            Hub.SendSocketOnly(LastReply);
            Debug.Log("[TaskLaunch] " + LastReply);
        }

        // Echo a received value as JSON (strings escaped; numbers, booleans, null as such; anything else as null).
        static string Echo(object v)
        {
            if (v == null) return "null";
            if (v is string s) return Quote(s);
            if (v is bool b) return b ? "true" : "false";
            if (v is double d) return d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            return "null";
        }

        static string Quote(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        static string Str(Dictionary<string, object> o, string k) { return o.TryGetValue(k, out object v) ? v as string : null; }

        static bool ValidCaseId(string id)
        {
            if (id == null || id.Length < 8 || !id.StartsWith("case_", StringComparison.Ordinal)) return false;
            for (int i = 5; i < id.Length; i++) if (id[i] < '0' || id[i] > '9') return false;
            return true;
        }

        // A case folder whose manifest lists both cystic tubes (chole_cvs refuses other cases).
        static bool CholeCase(string caseId)
        {
            try
            {
                string root = CaseLoader.AssetsRoot;
                if (string.IsNullOrEmpty(root)) return false;
                string path = Path.Combine(root, caseId, "manifest.json");
                if (!File.Exists(path)) return false;
                object parsed;
                string err;
                if (!global::SurgSim.Feedback.MiniJson.TryParse(File.ReadAllText(path), out parsed, out err)) return false;
                List<object> structures = global::SurgSim.Feedback.MiniJson.AsArray(global::SurgSim.Feedback.MiniJson.AsObject(parsed)?.GetValueOrDefault("structures"));
                if (structures == null) return false;
                bool duct = false, artery = false;
                foreach (object s in structures)
                {
                    string id = global::SurgSim.Feedback.MiniJson.GetString(global::SurgSim.Feedback.MiniJson.AsObject(s), "id");
                    if (id == CholeConfig.CysticDuct) duct = true;
                    if (id == CholeConfig.CysticArtery) artery = true;
                }
                return duct && artery;
            }
            catch (Exception) { return false; }
        }
    }
}
