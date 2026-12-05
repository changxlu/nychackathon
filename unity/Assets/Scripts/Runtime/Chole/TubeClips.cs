using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// chole_cvs part: clips the clip applier places on tubes, the clip_placed:&lt;structure_id&gt;
    /// event, and the steps clip_duct and clip_artery. As-built notes and sources:
    /// unity/docs/chole-steps.md. This file makes no clinical claim.
    ///
    /// Placement. ClipApplier.Fired gives the tube under the tip, or null. While a chole_cvs session
    /// is running, a fire on a tube of this scene places one clip at the centreline point nearest the
    /// tip (TipPosition), unless another clip on the same tube is closer than MinClipSpacing along the
    /// centreline, or MaxClips clips are already placed in this session. No tube under the tip: nothing.
    /// Every tube of the case takes clips (common_bile_duct and portal_vein_and_splenic_vein too); a
    /// clip there is recorded like any other and completes no step. Clips are accepted while simulated
    /// covering tissue remains (design 2.3): the session records it, this part never blocks it.
    ///
    /// Telemetry. Each placed clip writes exactly one clip_placed:&lt;structure_id&gt; line with tool
    /// clip_applier through TelemetryHub. A fire that places nothing writes nothing. Steps go only
    /// through CholeCvsTask.Complete.
    ///
    /// Steps. clip_duct (clip_artery) completes the first time cystic_duct (cystic_artery) has at least
    /// 2 clips and two neighbours along the centreline are at least MinDivideGap apart (GapEpsilonM
    /// float tolerance). This is a simulation rule for step completion, not a clinical standard: the
    /// clinical review found no published clip count. Clips are never removed during a session, so
    /// the rule can only become true at a placement; Tick re-checks as a backup.
    ///
    /// Positions. S is the TubeModel parameter (0 at the gallbladder end, 1 at the far end, by arc
    /// length). ArcM = S * Length, meters along the centreline from the gallbladder end. Every spacing
    /// and gap rule compares ArcM.
    ///
    /// Visuals. One cube per clip, a child of the root "CholeClips" at world origin, not of the tube
    /// (TubeDivision reads the tube's meshes). Its collider is disabled and destroyed, so a clip is
    /// never a contact and never blocks a sight line. Clip.Visual is public so a later part may
    /// re-parent it (for example to follow a divided piece).
    ///
    /// Differences from design 2.3: clips are not parented to the structure (see Visuals); MaxClips is
    /// 12, not 6 (clinical review: 6 is too low); every tube takes clips, not only the cystic ones;
    /// the visual is widened to the tube diameter plus ClipOutsideM so it shows outside the tube mesh.
    ///
    /// Registered from this file, ON by default; "-noCholeSteps" on the command line turns it off.
    /// </summary>
    public sealed class TubeClips : ICholePart
    {
        /// <summary>One placed clip. Fields are filled once at placement; other parts read them only.</summary>
        public sealed class Clip
        {
            /// <summary>Structure ID of the tube the clip is on.</summary>
            public string StructureId;
            /// <summary>TubeModel parameter at placement, 0..1, 0 at the gallbladder end.</summary>
            public float S;
            /// <summary>S * tube Length: meters along the centreline from the gallbladder end.</summary>
            public float ArcM;
            /// <summary>Task time of the clip_placed line, seconds since task_start.</summary>
            public double T;
            /// <summary>The clip's cube, or null if it could not be made or was destroyed.</summary>
            public GameObject Visual;
        }

        // ---- tuning (simulation parameters, not clinical values) ----
        /// <summary>A fire closer than this along the centreline to a clip on the same tube places nothing, meters.</summary>
        public float MinClipSpacing = 0.002f;
        /// <summary>clip_duct / clip_artery need two neighbouring clips at least this far apart along the centreline, meters.</summary>
        public float MinDivideGap = 0.004f;
        /// <summary>Clips per session, all tubes together. A fire past the cap places nothing (one warning per session).</summary>
        public int MaxClips = 12;
        /// <summary>Clip cube size, meters: x across the tube, y thickness, z along the tube.</summary>
        public Vector3 ClipSize = new Vector3(0.004f, 0.001f, 0.001f);
        /// <summary>Clip colour (grey metal).</summary>
        public Color ClipColor = new Color(0.78f, 0.78f, 0.82f);
        /// <summary>
        /// Visual only. When above 0, the cube's x and y are at least the tube diameter (2 * TubeModel.Radius)
        /// plus this on each side, so the clip shows outside the tube mesh (cystic_duct is 4 mm wide, as wide
        /// as ClipSize.x). 0 or less: exactly ClipSize. Meters. Does not change any rule.
        /// </summary>
        public float ClipOutsideM = 0.0005f;

        /// <summary>Float tolerance on MinDivideGap, meters (0.01 mm), so a gap of exactly MinDivideGap counts.</summary>
        public const float GapEpsilonM = 1e-5f;

        CholeScene _scene;
        CholeCvsTask _task;
        GameObject _root;
        Material _material;
        DissectionPatches _patches;

        readonly List<Clip> _clips = new List<Clip>();
        // Parallel to _clips: the clip was placed over a live simulated triangle patch of its tube.
        readonly List<bool> _covered = new List<bool>();
        readonly HashSet<string> _badIds = new HashSet<string>();
        readonly List<float> _scratch = new List<float>();
        readonly List<float> _hudScratch = new List<float>();
        readonly StringBuilder _sb = new StringBuilder(256);
        bool _capWarned;
        bool _coverWarned;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() { if (RepoPaths.HasFlag("-noCholeSteps")) return; CholeCvsTask.RegisterPart(Create); }

        static ICholePart Create() { return new TubeClips(); }

        // ------------------------------------------------------------------------------------------
        // Read access for other parts (plan approach G)

        /// <summary>Clips placed in this session, in placement order.</summary>
        public IReadOnlyList<Clip> Clips { get { return _clips; } }

        /// <summary>Number of clips on that structure in this session.</summary>
        public int CountOn(string id)
        {
            int n = 0;
            for (int i = 0; i < _clips.Count; i++)
                if (_clips[i] != null && string.Equals(_clips[i].StructureId, id, StringComparison.Ordinal)) n++;
            return n;
        }

        /// <summary>Clears 'into' and fills it with the ArcM of every clip on that structure, ascending.</summary>
        public void ArcsOn(string id, List<float> into)
        {
            if (into == null) return;
            into.Clear();
            for (int i = 0; i < _clips.Count; i++)
                if (_clips[i] != null && string.Equals(_clips[i].StructureId, id, StringComparison.Ordinal)) into.Add(_clips[i].ArcM);
            into.Sort();
        }

        /// <summary>
        /// At least 2 clips on that structure, and some pair of neighbours (ascending ArcM) at least
        /// MinDivideGap apart (less GapEpsilonM). The clip step rule; a simulation rule.
        /// </summary>
        public bool HasDivideGap(string id)
        {
            ArcsOn(id, _scratch);
            if (_scratch.Count < 2) return false;
            for (int i = 1; i < _scratch.Count; i++)
                if (_scratch[i] - _scratch[i - 1] >= MinDivideGap - GapEpsilonM) return true;
            return false;
        }

        // ------------------------------------------------------------------------------------------
        // ICholePart

        public void Build(CholeScene scene, CholeCvsTask task)
        {
            _scene = scene;
            _task = task;
            ClearState();
            _root = new GameObject("CholeClips");
            _root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _root.transform.localScale = Vector3.one;
            ClipApplier.Fired -= OnFired; // never twice
            ClipApplier.Fired += OnFired;
        }

        public void ResetPart()
        {
            DestroyVisuals();
            ClearState();
        }

        public void Tick(float dt)
        {
            if (_scene == null || _task == null) return;
            if (_task.Running) CheckSteps();
        }

        public void Dispose()
        {
            ClipApplier.Fired -= OnFired;
            DestroyVisuals();
            ClearState();
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            if (_material != null) UnityEngine.Object.Destroy(_material);
            _material = null;
            _patches = null;
            _scene = null;
            _task = null;
        }

        /// <summary>Practice mode only: clip counts per tube, the step rule as a simulation rule, clips over covering tissue.</summary>
        public string HudText
        {
            get
            {
                if (_scene == null || _task == null || _task.Mode != Ids.ModePractice) return null;
                _sb.Length = 0;
                _sb.Append("Clips: ");
                AppendTube(CholeConfig.CysticDuct);
                _sb.Append(", ");
                AppendTube(CholeConfig.CysticArtery);
                bool anyOther = false;
                for (int i = 0; i < _clips.Count; i++)
                {
                    string id = _clips[i] != null ? _clips[i].StructureId : null;
                    if (id == null || id == CholeConfig.CysticDuct || id == CholeConfig.CysticArtery) continue;
                    if (FirstIndexOf(id) != i) continue; // each other tube once, in order of its first clip
                    _sb.Append(anyOther ? ", " : "; other tubes: ");
                    anyOther = true;
                    _sb.Append(Pretty(id)).Append(' ').Append(CountOn(id).ToString(Inv));
                }
                _sb.Append('.');
                if (_clips.Count >= MaxClips)
                    _sb.Append(" Cap of ").Append(MaxClips.ToString(Inv)).Append(" clips reached (simulation limit).");
                _sb.Append('\n');
                _sb.Append("Clip step rule: 2 clips at least ").Append((MinDivideGap * 1000f).ToString("0.#", Inv))
                   .Append(" mm apart (simulation rule, not a clinical standard).");
                if (Patches() != null)
                    _sb.Append(" Placed over simulated covering tissue: ").Append(CoveredCount().ToString(Inv)).Append('.');
                return _sb.ToString();
            }
        }

        // ------------------------------------------------------------------------------------------
        // Placement

        void OnFired(ClipApplier inst, AnatomyStructure tube)
        {
            try { Place(inst, tube); }
            catch (Exception e) { Debug.LogError("[TubeClips] clip placement threw; fire ignored: " + e); }
        }

        void Place(ClipApplier inst, AnatomyStructure tube)
        {
            // No tube under the tip, no scene, or no running session: nothing (design 2.3).
            if (inst == null || tube == null || _scene == null || _task == null || !_task.Running) return;
            string id = tube.Id;
            TubeModel m = _scene.Tube(id);
            if (m == null) return;
            if (!Ids.IsValidStructure(id))
            {
                // AGENTS.md 4.9: fail loudly on an unknown ID, never write it.
                if (_badIds.Add(id))
                    Debug.LogError("[TubeClips] tube '" + id + "' is not in contracts/ids.json; no clip placed, no event written. Tell A.");
                return;
            }
            if (_clips.Count >= MaxClips)
            {
                if (!_capWarned)
                {
                    _capWarned = true;
                    Debug.LogWarning("[TubeClips] " + MaxClips.ToString(Inv) + " clips placed this session (MaxClips, a simulation cap); further fires place nothing until restart.");
                }
                return;
            }

            float s = m.ParamOf(inst.TipPosition);
            float arc = s * m.Length;
            for (int i = 0; i < _clips.Count; i++)
            {
                Clip c = _clips[i];
                if (c == null || !string.Equals(c.StructureId, id, StringComparison.Ordinal)) continue;
                if (Mathf.Abs(arc - c.ArcM) < MinClipSpacing) return; // a double: nothing placed
            }

            TelemetryHub hub = TelemetryHub.Instance;
            if (hub == null || !hub.TaskRunning) return;
            string evt = Ids.ClipPlaced(id);
            if (!Ids.IsValidEvent(evt))
            {
                if (_badIds.Add(id))
                    Debug.LogError("[TubeClips] '" + evt + "' is not a valid event; no clip placed, no event written.");
                return;
            }

            // Decided before the line is written, so a fault in another part cannot split event and record.
            Vector3 point = m.PointAt(s);
            bool covered = CoveredAt(id, point);

            hub.LogEvent(evt, Ids.ClipApplier);
            var clip = new Clip { StructureId = id, S = s, ArcM = arc, T = hub.TaskTime };
            _clips.Add(clip);
            _covered.Add(covered);
            int index = _clips.Count - 1;

            try { clip.Visual = MakeVisual(clip, m, index); }
            catch (Exception e) { Debug.LogError("[TubeClips] clip visual not made (the clip is recorded): " + e); }

            Debug.Log("[TubeClips] clip " + index.ToString(Inv) + " on " + id + " at s " + s.ToString("F3", Inv)
                    + " (" + (arc * 1000f).ToString("F1", Inv) + " mm from the gallbladder end), t "
                    + clip.T.ToString("F2", Inv) + " s" + (covered ? ", over simulated covering tissue" : ""));

            CheckSteps();
        }

        void CheckSteps()
        {
            if (_task == null || !_task.Running) return;
            if (!_task.IsComplete(CholeSteps.ClipDuct) && HasDivideGap(CholeConfig.CysticDuct)) _task.Complete(CholeSteps.ClipDuct);
            if (!_task.IsComplete(CholeSteps.ClipArtery) && HasDivideGap(CholeConfig.CysticArtery)) _task.Complete(CholeSteps.ClipArtery);
        }

        // A live Triangle patch of this tube whose centre is within PatchRadius of the clip point.
        // False when DissectionPatches is not built; a fault there is logged once and reads as false.
        bool CoveredAt(string id, Vector3 point)
        {
            DissectionPatches dp = Patches();
            if (dp == null) return false;
            try
            {
                float r = dp.PatchRadius;
                float r2 = r * r;
                int n = dp.PatchCount;
                for (int i = 0; i < n; i++)
                {
                    if (dp.GroupOf(i) != DissectionPatches.Group.Triangle) continue;
                    if (!dp.IsLive(i)) continue;
                    if (!string.Equals(dp.CoveredTubeId(i), id, StringComparison.Ordinal)) continue;
                    if ((dp.PatchCentre(i) - point).sqrMagnitude <= r2) return true;
                }
            }
            catch (Exception e)
            {
                if (!_coverWarned)
                {
                    _coverWarned = true;
                    Debug.LogError("[TubeClips] reading DissectionPatches threw; clips count as not covered: " + e);
                }
            }
            return false;
        }

        GameObject MakeVisual(Clip clip, TubeModel m, int index)
        {
            if (_root == null) return null;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                SetUpVisual(go, clip, m, index);
            }
            catch (Exception)
            {
                UnityEngine.Object.Destroy(go); // never leave a half-made cube behind
                throw;
            }
            return go;
        }

        void SetUpVisual(GameObject go, Clip clip, TubeModel m, int index)
        {
            go.name = "Clip_" + clip.StructureId + "_" + index.ToString(Inv);
            // A clip must never become a contact or block a sight line.
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                UnityEngine.Object.Destroy(col);
            }
            go.transform.SetParent(_root.transform, false);

            // Local Z along the tube, local X across it.
            Vector3 tangent = m.TangentAt(clip.S);
            if (tangent.sqrMagnitude < 1e-12f) tangent = Vector3.forward;
            tangent.Normalize();
            Vector3 up = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.99f ? Vector3.forward : Vector3.up;
            go.transform.SetPositionAndRotation(m.PointAt(clip.S), Quaternion.LookRotation(tangent, up));

            float across = ClipSize.x, thick = ClipSize.y;
            if (ClipOutsideM > 0f)
            {
                float fit = 2f * m.Radius + 2f * ClipOutsideM;
                across = Mathf.Max(across, fit);
                thick = Mathf.Max(thick, fit);
            }
            go.transform.localScale = new Vector3(across, thick, ClipSize.z);

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && rend.sharedMaterial != null)
            {
                if (_material == null)
                {
                    _material = new Material(rend.sharedMaterial);
                    _material.name = "CholeClip";
                }
                _material.color = ClipColor;
                rend.sharedMaterial = _material;
            }
        }

        // ------------------------------------------------------------------------------------------
        // Helpers

        // DissectionPatches if it was built for this scene, else null. Looked up again while null.
        DissectionPatches Patches()
        {
            if (_patches != null) return _patches;
            if (_task == null) return null;
            IReadOnlyList<ICholePart> parts = _task.Parts;
            if (parts == null) return null;
            for (int i = 0; i < parts.Count; i++)
            {
                DissectionPatches dp = parts[i] as DissectionPatches;
                if (dp != null) { _patches = dp; break; }
            }
            return _patches;
        }

        int CoveredCount()
        {
            int n = 0;
            for (int i = 0; i < _covered.Count; i++) if (_covered[i]) n++;
            return n;
        }

        int FirstIndexOf(string id)
        {
            for (int i = 0; i < _clips.Count; i++)
                if (_clips[i] != null && string.Equals(_clips[i].StructureId, id, StringComparison.Ordinal)) return i;
            return -1;
        }

        // "cystic duct 2 (widest neighbour gap 5.1 mm)"
        void AppendTube(string id)
        {
            ArcsOn(id, _hudScratch);
            _sb.Append(Pretty(id)).Append(' ').Append(_hudScratch.Count.ToString(Inv));
            if (_hudScratch.Count < 2) return;
            float widest = 0f;
            for (int i = 1; i < _hudScratch.Count; i++) widest = Mathf.Max(widest, _hudScratch[i] - _hudScratch[i - 1]);
            _sb.Append(" (widest neighbour gap ").Append((widest * 1000f).ToString("F1", Inv)).Append(" mm)");
        }

        static string Pretty(string id)
        {
            return id != null ? id.Replace('_', ' ') : "";
        }

        void DestroyVisuals()
        {
            for (int i = 0; i < _clips.Count; i++)
            {
                Clip c = _clips[i];
                if (c == null) continue;
                if (c.Visual != null) UnityEngine.Object.Destroy(c.Visual);
                c.Visual = null;
            }
        }

        void ClearState()
        {
            _clips.Clear();
            _covered.Clear();
            _badIds.Clear();
            _capWarned = false;
            _coverWarned = false;
        }
    }
}
