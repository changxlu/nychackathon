using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Division of the tubes by the scissors in chole_cvs (design 2.4, section 3 rows 7 and 8, and
    /// the task_end rule of section 3). Simulated training only; the step rule below is a
    /// simulation rule, not a clinical standard. Background and sources: unity/docs/chole-steps.md.
    ///
    /// Trigger: InstrumentBase.CutMade, raised by Scissors right after it wrote cut:&lt;id&gt;. This part
    /// writes no cut line and never refuses a cut (no CutGuards: design 3, B does not block
    /// out-of-order actions). It reacts only to the tool "scissors", only while the task runs, only
    /// to a structure that is a tube of the scene (CholeScene.Tube), and only to the first cut of
    /// each tube. A liver or gallbladder cut is already in the stream and changes nothing here.
    ///
    /// On a tube cut, at the scissors' TipPosition:
    ///  - s = TubeModel.ParamOf(tip), ArcM = s * Length (meters from the gallbladder end, s = 0).
    ///  - ClipsBothSides: TubeClips has a clip on this tube at ArcM &lt;= cut - ClipClearanceM AND one at
    ///    ArcM &gt;= cut + ClipClearanceM. Judged once, at the moment of the cut; clips placed later never
    ///    count. Without TubeClips it is false (one warning).
    ///  - Step: ClipsBothSides on cystic_duct writes divide_duct, on cystic_artery divide_artery,
    ///    through CholeCvsTask.Complete, in the cut's own frame (same t as the cut line). Any other
    ///    tube (for example common_bile_duct) gets the record and the gap, no step.
    ///  - Visual gap: each MeshFilter of the tube gets a copy of its mesh without the triangles
    ///    whose centroid lies within CutGapHalfM of the cut along the centreline. The capsule that
    ///    contains the cut is disabled, so tool contact passes through the gap as well.
    ///  - task_end (EndWhenBothDivided): once cystic_duct and cystic_artery are both cut, whether or
    ///    not their divide steps were written, the next Tick calls CholeCvsTask.EndTask. Never from
    ///    inside the cut handler, so the cut and step lines are always written first.
    ///
    /// What this simplifies (state it, do not hide it):
    ///  - The stumps do not separate or move. Design 2.1 asks for the gallbladder-side piece to
    ///    follow the gallbladder after a cut; here both pieces stay where the tube was.
    ///  - Only the gap triangles are hidden and one capsule (of TubeModel.Capsules, 8 by default)
    ///    is disabled. The mesh is not split into two meshes and no cap is drawn on the cut ends.
    ///    The disabled capsule spans 1/8 of the tube, so the contact gap can be offset from or wider
    ///    than the visual gap by up to one capsule length.
    ///  - The gap is CutGapHalfM (1.5 mm) of centreline on each side of the cut, not design 2.4's
    ///    s +/- 0.03 (the shared team decision measures every gap in meters of centreline).
    ///  - No bleeding, no bile leak, no clip slipping off a stump is modelled.
    ///
    /// Read by other parts and tests: Cuts, IsCut(id), CutOn(id). Nothing else is written: no
    /// telemetry line other than the two steps (Complete) and task_end (EndTask).
    /// </summary>
    public sealed class TubeDivision : ICholePart
    {
        /// <summary>One division of a tube, as judged at the moment of the cut.</summary>
        public sealed class CutRecord
        {
            /// <summary>Structure ID of the tube that was cut.</summary>
            public string StructureId;
            /// <summary>TubeModel parameter of the cut, 0..1, 0 at the gallbladder end.</summary>
            public float S;
            /// <summary>Meters of centreline from the gallbladder end to the cut (S * Length).</summary>
            public float ArcM;
            /// <summary>TelemetryHub.TaskTime when the cut was made, seconds since task_start.</summary>
            public double T;
            /// <summary>At the moment of the cut, at least one clip lay on each side of it (beyond ClipClearanceM).</summary>
            public bool ClipsBothSides;
        }

        // ---- tuning (simulation parameters, not clinical thresholds) ----
        /// <summary>A clip counts as on one side of the cut only when its centreline position is at least this far from the cut, meters.</summary>
        public float ClipClearanceM = 0.001f;
        /// <summary>Half length of the visual gap along the centreline, meters (gap is twice this).</summary>
        public float CutGapHalfM = 0.0015f;
        /// <summary>End the task (task_end) once both cystic_duct and cystic_artery are cut (design section 3).</summary>
        public bool EndWhenBothDivided = true;

        /// <summary>Every tube division in the current session, in cut order.</summary>
        public IReadOnlyList<CutRecord> Cuts { get { return _cuts; } }

        /// <summary>True when this tube was divided by the scissors in the current session.</summary>
        public bool IsCut(string id) { return CutOn(id) != null; }

        /// <summary>The division record of this tube, or null when it is not cut.</summary>
        public CutRecord CutOn(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _cuts.Count; i++)
                if (_cuts[i] != null && _cuts[i].StructureId == id) return _cuts[i];
            return null;
        }

        /// <summary>
        /// Practice HUD (two lines): what was divided and whether clips lay on both sides at that
        /// moment, then the step rule with its limit. Facts only; null in assessed mode.
        /// </summary>
        public string HudText
        {
            get
            {
                if (_task == null || _scene == null || _task.Mode != Ids.ModePractice) return null;
                if (_hud == null) _hud = BuildHud();
                return _hud;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() { if (RepoPaths.HasFlag("-noCholeSteps")) return; CholeCvsTask.RegisterPart(Create); }

        static ICholePart Create() { return new TubeDivision(); }

        // The mesh filters of one tube and the mesh each had at Build.
        sealed class TubeMeshes
        {
            public MeshFilter[] Filters;
            public Mesh[] Originals;
        }

        // A mesh filter whose mesh this part replaced, so it can be put back.
        struct Swap
        {
            public MeshFilter Filter;
            public Mesh Original;
            public Mesh Copy;
        }

        CholeScene _scene;
        CholeCvsTask _task;
        bool _endPending;
        bool _warnedNoClips;
        string _hud;
        readonly List<CutRecord> _cuts = new List<CutRecord>();
        readonly Dictionary<string, TubeMeshes> _meshes = new Dictionary<string, TubeMeshes>();
        readonly List<Swap> _swaps = new List<Swap>();
        readonly List<Collider> _disabled = new List<Collider>();
        readonly List<float> _arcs = new List<float>();
        readonly List<int> _kept = new List<int>();
        readonly StringBuilder _sb = new StringBuilder(256);

        /// <summary>Caches every tube's mesh filters and original meshes, then listens for scissors cuts.</summary>
        public void Build(CholeScene scene, CholeCvsTask task)
        {
            _scene = scene;
            _task = task;
            _cuts.Clear();
            _meshes.Clear();
            _swaps.Clear();
            _disabled.Clear();
            _endPending = false;
            _warnedNoClips = false;
            _hud = null;
            if (scene == null || task == null) return;

            // Now, before any part adds objects. Clips and patches live under their own roots anyway.
            foreach (KeyValuePair<string, TubeModel> kv in scene.Tubes)
            {
                TubeModel m = kv.Value;
                if (m == null || string.IsNullOrEmpty(kv.Key)) continue;
                Component root = m.Structure != null ? (Component)m.Structure : m;
                MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
                var originals = new Mesh[filters.Length];
                for (int i = 0; i < filters.Length; i++) originals[i] = filters[i] != null ? filters[i].sharedMesh : null;
                _meshes[kv.Key] = new TubeMeshes { Filters = filters, Originals = originals };
            }

            InstrumentBase.CutMade -= OnCut; // never twice
            InstrumentBase.CutMade += OnCut;
        }

        /// <summary>Ends the task one Tick after both cystic tubes were cut. dt is unscaled seconds.</summary>
        public void Tick(float dt)
        {
            if (_scene == null || _task == null) return;
            if (!_endPending) return;
            _endPending = false;
            // Ended some other way since the cut (Enter, time limit, restart): task_end is not written twice.
            if (_task.Running) _task.EndTask();
        }

        /// <summary>Puts every mesh and capsule back as Build found them and forgets the cuts.</summary>
        public void ResetPart()
        {
            RestoreAll();
            _cuts.Clear();
            _endPending = false;
            _hud = null;
        }

        /// <summary>Stops listening, restores meshes and capsules that still exist, drops every reference.</summary>
        public void Dispose()
        {
            InstrumentBase.CutMade -= OnCut;
            RestoreAll();
            _cuts.Clear();
            _meshes.Clear();
            _endPending = false;
            _hud = null;
            _scene = null;
            _task = null;
        }

        // ------------------------------------------------------------------------------------------

        // Raised inside Scissors.SetClosed (InstrumentBase.LogCut): an exception here would reach the
        // scissors and the rack's Update, so nothing may escape.
        void OnCut(InstrumentBase inst, AnatomyStructure s)
        {
            try { HandleCut(inst, s); }
            catch (Exception e) { Debug.LogError("[TubeDivision] cut handler threw; this cut is not judged: " + e); }
        }

        void HandleCut(InstrumentBase inst, AnatomyStructure s)
        {
            if (inst == null || s == null) return;
            if (inst.ToolId != Ids.Scissors) return; // only scissors divide
            if (_task == null || _scene == null || !_task.Running) return;
            string id = s.Id;
            TubeModel m = _scene.Tube(id);
            if (m == null) return; // liver, gallbladder: the cut line is the whole record (design 2.4)
            if (IsCut(id)) return;

            float sCut = m.ParamOf(inst.TipPosition);
            float arc = sCut * m.Length;

            // Clips on each side, judged now.
            bool below = false, above = false;
            int clipCount = 0;
            TubeClips clips = FindClips();
            if (clips != null)
            {
                _arcs.Clear();
                clips.ArcsOn(id, _arcs);
                clipCount = _arcs.Count;
                for (int i = 0; i < _arcs.Count; i++)
                {
                    float a = _arcs[i];
                    if (a <= arc - ClipClearanceM) below = true;
                    if (a >= arc + ClipClearanceM) above = true;
                }
            }
            else if (!_warnedNoClips)
            {
                _warnedNoClips = true;
                Debug.LogWarning("[TubeDivision] no TubeClips part in this scene; every cut counts as without clips, so no divide step can be written.");
            }
            // The clips must also be far enough apart to divide between (the clip step's own rule), so a
            // cut between clips too close for clip_duct cannot write divide_duct.
            bool both = below && above && clips != null && clips.HasDivideGap(id);

            TelemetryHub hub = TelemetryHub.Instance;
            var record = new CutRecord
            {
                StructureId = id,
                S = sCut,
                ArcM = arc,
                T = hub != null ? hub.TaskTime : 0.0,
                ClipsBothSides = both,
            };
            _cuts.Add(record);
            _hud = null;

            // Step in the cut's own frame, so its t equals the cut line's t.
            if (both)
            {
                if (id == CholeConfig.CysticDuct) _task.Complete(CholeSteps.DivideDuct);
                else if (id == CholeConfig.CysticArtery) _task.Complete(CholeSteps.DivideArtery);
            }

            // Design 3: task_end once both cystic tubes are cut, with or without their steps. Next Tick.
            if (EndWhenBothDivided && IsCut(CholeConfig.CysticDuct) && IsCut(CholeConfig.CysticArtery)) _endPending = true;

            // Visuals last: a failure here must not cost the record or the step.
            try
            {
                OpenGap(id, m, arc);
                DisableCapsule(m, sCut);
            }
            catch (Exception e)
            {
                Debug.LogError("[TubeDivision] could not open the visual gap on " + id + " (the cut is recorded): " + e);
            }

            Debug.Log("[TubeDivision] " + id + " cut at s " + sCut.ToString("F3", CultureInfo.InvariantCulture) + ", "
                    + (arc * 1000f).ToString("F1", CultureInfo.InvariantCulture) + " mm from the gallbladder end; clips on both sides: "
                    + (both ? "yes" : "no") + " (" + clipCount + " clip(s) on this tube at the cut)");
        }

        // TubeClips, looked up in the task's parts on every cut (cuts are rare; no stale reference).
        TubeClips FindClips()
        {
            if (_task == null) return null;
            IReadOnlyList<ICholePart> parts = _task.Parts;
            if (parts == null) return null;
            for (int i = 0; i < parts.Count; i++)
            {
                TubeClips c = parts[i] as TubeClips;
                if (c != null) return c;
            }
            return null;
        }

        // Replaces each mesh of the tube with a copy that lacks the triangles in the gap.
        void OpenGap(string id, TubeModel m, float arc)
        {
            TubeMeshes tm;
            if (!_meshes.TryGetValue(id, out tm) || tm == null || tm.Filters == null) return;
            float length = m.Length;
            for (int f = 0; f < tm.Filters.Length; f++)
            {
                MeshFilter mf = tm.Filters[f];
                Mesh original = f < tm.Originals.Length ? tm.Originals[f] : null;
                if (mf == null || original == null) continue;
                if (!original.isReadable)
                {
                    Debug.LogWarning("[TubeDivision] mesh '" + original.name + "' of " + id + " is not readable; no visual gap on it.");
                    continue;
                }

                Mesh copy = UnityEngine.Object.Instantiate(original);
                copy.name = original.name + " (divided)";
                Vector3[] verts = copy.vertices;
                Matrix4x4 toWorld = mf.transform.localToWorldMatrix;
                int subCount = copy.subMeshCount;
                for (int sub = 0; sub < subCount; sub++)
                {
                    if (copy.GetTopology(sub) != MeshTopology.Triangles) continue;
                    int[] tris = copy.GetTriangles(sub); // base vertex applied
                    _kept.Clear();
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                        if (a < 0 || b < 0 || c < 0 || a >= verts.Length || b >= verts.Length || c >= verts.Length) continue;
                        Vector3 centroid = toWorld.MultiplyPoint3x4((verts[a] + verts[b] + verts[c]) * (1f / 3f));
                        float triArc = m.ParamOf(centroid) * length;
                        if (Mathf.Abs(triArc - arc) > CutGapHalfM)
                        {
                            _kept.Add(a);
                            _kept.Add(b);
                            _kept.Add(c);
                        }
                    }
                    copy.SetTriangles(_kept, sub);
                }
                _kept.Clear();

                mf.sharedMesh = copy;
                _swaps.Add(new Swap { Filter = mf, Original = original, Copy = copy });
            }
        }

        // The capsule of the chain that contains the cut (capsule i spans s from i/N to (i+1)/N).
        void DisableCapsule(TubeModel m, float sCut)
        {
            IReadOnlyList<CapsuleCollider> caps = m.Capsules;
            int n = caps != null ? caps.Count : 0;
            if (n == 0) return;
            CapsuleCollider cap = caps[Mathf.Clamp(Mathf.FloorToInt(sCut * n), 0, n - 1)];
            if (cap == null || !cap.enabled) return;
            cap.enabled = false;
            _disabled.Add(cap);
        }

        // Back to the meshes and capsules Build found. Null-safe: the case may already be destroyed.
        void RestoreAll()
        {
            for (int i = _swaps.Count - 1; i >= 0; i--)
            {
                Swap w = _swaps[i];
                if (w.Filter != null) w.Filter.sharedMesh = w.Original;
                if (w.Copy != null) UnityEngine.Object.Destroy(w.Copy);
            }
            _swaps.Clear();
            for (int i = 0; i < _disabled.Count; i++)
                if (_disabled[i] != null) _disabled[i].enabled = true;
            _disabled.Clear();
        }

        string BuildHud()
        {
            _sb.Length = 0;
            _sb.Append("Divided: ");
            AppendTube(CholeConfig.CysticDuct, "cystic duct");
            _sb.Append("; ");
            AppendTube(CholeConfig.CysticArtery, "cystic artery");
            bool first = true;
            for (int i = 0; i < _cuts.Count; i++)
            {
                CutRecord r = _cuts[i];
                if (r == null || r.StructureId == CholeConfig.CysticDuct || r.StructureId == CholeConfig.CysticArtery) continue;
                _sb.Append(first ? "; also cut: " : ", ").Append(r.StructureId.Replace('_', ' '));
                first = false;
            }
            _sb.Append(".\n");
            _sb.Append("Divide step rule: scissors cut with at least one clip on each side (simulation rule, not a clinical standard).");
            return _sb.ToString();
        }

        void AppendTube(string id, string label)
        {
            CutRecord r = CutOn(id);
            if (r == null) { _sb.Append(label).Append(": not cut"); return; }
            _sb.Append(label).Append(" at ").Append((r.ArcM * 1000f).ToString("F1", CultureInfo.InvariantCulture))
               .Append(" mm from the gallbladder end, clips on both sides: ").Append(r.ClipsBothSides ? "yes" : "no");
        }
    }
}
