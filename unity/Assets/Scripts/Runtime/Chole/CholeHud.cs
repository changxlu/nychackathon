using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// On-screen text of the chole_cvs scene (IMGUI, top-left, never over the screen centre; the
    /// overlay owns the other areas and InstrumentRack draws at the left edge from mid height).
    ///
    /// Always: the training-only notice, the hand-modeled legend (built from the manifest's
    /// "origin":"hand_modeled" structures), task ID, mode, state, elapsed time from the hub, keys.
    /// Practice mode only: the step list with done marks, the retraction line and each part's
    /// HudText. Assessed mode shows neither (Contract 4: no hints when assessed).
    /// No score, no pass or fail, nothing that reads as certification (AGENTS.md 2.6).
    /// Enabled by CholeCvsTask while its scene is shown.
    /// </summary>
    public class CholeHud : MonoBehaviour
    {
        /// <summary>The task whose state is drawn.</summary>
        public CholeCvsTask Task;

        const string Notice = "Not for clinical use. Training only. De-identified public scan.";
        const string Keys1 = "LMB or Space: tool action (the first action starts the task)   Tab, Q, E: switch hand   Mouse or arrows: move tip   W/S or scroll: away/toward";
        const string Keys2 = "G: grasper   H: hook   X: scissors (active hand)   M: practice/assessed (before start)   Enter: end task   R: restart   F1: peg board   V: anatomy view   Hold T: talk";

        GUIStyle _label;
        readonly StringBuilder _sb = new StringBuilder(256);
        string _legend;
        CholeScene _legendFor;

        void OnGUI()
        {
            if (Task == null || !Task.Active || DesktopInput.LegacyGuiHidden) return; // the Dextra shell draws the task HUD
            CholeScene scene = Task.Scene;
            if (_label == null) { _label = new GUIStyle(GUI.skin.label); _label.wordWrap = true; }
            if (_legendFor != scene) { _legend = BuildLegend(scene); _legendFor = scene; }

            float w = Mathf.Clamp(Screen.width * 0.5f - 230f, 300f, Mathf.Max(300f, Screen.width * 0.5f - 20f));
            GUILayout.BeginArea(new Rect(10f, 8f, w, Mathf.Max(100f, Screen.height * 0.5f - 16f)));

            GUILayout.Label(Notice, _label);
            if (_legend != null) GUILayout.Label(_legend, _label);

            TelemetryHub hub = TelemetryHub.Instance;
            _sb.Length = 0;
            _sb.Append(Ids.CholeCvs).Append(" (simulated) on ").Append(Task.CaseId).Append(" [").Append(Task.Mode).Append("]  ");
            switch (Task.State)
            {
                case CholeCvsTask.TaskState.Idle: _sb.Append("ready: the first tool action starts the task"); break;
                case CholeCvsTask.TaskState.Running: _sb.Append("running"); break;
                default: _sb.Append("ended. R: go again"); break;
            }
            if (hub != null && Task.State != CholeCvsTask.TaskState.Idle)
                _sb.Append("   t=").Append(hub.TaskTime.ToString("F1", CultureInfo.InvariantCulture)).Append(" s");
            if (Task.TimeLimitS > 0f)
                _sb.Append("   time limit ").Append(Task.TimeLimitS.ToString("F0", CultureInfo.InvariantCulture)).Append(" s");
            if (Task.DesktopInput != null && Task.DesktopInput.Active != null) _sb.Append("   active hand: ").Append(Task.DesktopInput.Active.ToolId);
            GUILayout.Label(_sb.ToString(), _label);
            GUILayout.Label(Keys1, _label);
            GUILayout.Label(Keys2, _label);
            GUILayout.Label(ScopeCamera.HelpText, _label);

            // Layout disclosure, not a hint: shown in both modes so an assessed trainee and a reviewer know which
            // context organs were taken out of the view (and out of reach).
            IReadOnlyList<ICholePart> all = Task.Parts;
            for (int i = 0; i < all.Count; i++)
                if (all[i] is ContextOrganClearance) Line(all[i].HudText);

            if (Task.Mode == Ids.ModePractice)
            {
                _sb.Length = 0;
                _sb.Append("Steps").Append(Task.StepsFromTaskFile ? "" : " (names proposed by B, not yet confirmed by C)").Append(':');
                string[] steps = Task.Steps;
                if (steps != null)
                    for (int i = 0; i < steps.Length; i++)
                        _sb.Append(i == 0 ? " " : "  ").Append(Task.IsComplete(steps[i]) ? "[x] " : "[ ] ").Append(steps[i]);
                GUILayout.Label(_sb.ToString(), _label);

                if (Task.Retraction != null) Line(Task.Retraction.HudText);
                IReadOnlyList<ICholePart> parts = Task.Parts;
                for (int i = 0; i < parts.Count; i++)
                {
                    ICholePart p = parts[i];
                    if (p == null || p is ContextOrganClearance) continue; // drawn above, in both modes
                    string text = null;
                    try { text = p.HudText; } catch (System.Exception) { text = null; }
                    Line(text);
                }
            }

            if (Task.State == CholeCvsTask.TaskState.Done && hub != null && hub.SessionPath != null)
                GUILayout.Label("Saved: " + hub.SessionPath, _label);
            GUILayout.EndArea();
        }

        void Line(string text)
        {
            if (!string.IsNullOrEmpty(text)) GUILayout.Label(text, _label);
        }

        // "cystic duct, cystic artery, common bile duct: hand-modeled teaching shapes, not from the scan"
        static string BuildLegend(CholeScene scene)
        {
            if (scene == null || scene.Case == null) return null;
            var names = new List<string>();
            List<AnatomyStructure> all = scene.Case.Structures;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].IsHandModeled) names.Add(all[i].Id.Replace('_', ' '));
            if (names.Count == 0) return null;
            return string.Join(", ", names.ToArray()) + ": hand-modeled teaching shapes, not from the scan";
        }
    }
}
