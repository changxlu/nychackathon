using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Step critical_view of chole_cvs: three simulated proxies for the critical view of safety
    /// (design unity/docs/chole-cvs-design.md section 7; as built: unity/docs/chole-steps.md).
    /// Teaching proxies, not a clinical assessment. Not for clinical use.
    ///
    /// The published view has three components and all three are required (GJ19, opened in this
    /// run: Gupta and Jain, World J Gastrointest Surg 2019;11:62-84, PMID 30842813,
    /// DOI 10.4240/wjgs.v11.i2.62, PMC6397793, section "What is the CVS?"). The SAGES Safe
    /// Cholecystectomy page and Strasberg and Brunt 2010 (PMID 20610259) are referenced by the
    /// design, not opened in this run. What the sim measures instead:
    ///   Proxy1  DissectionPatches.TriangleCleared: every B-placed triangle patch removed by the hook.
    ///           Limit: patches are primitives placed by B, not tissue from the scan.
    ///   Proxy2  DissectionPatches.PlateExposed: every neck-side plate patch removed.
    ///           Limit: no cystic plate is modelled and the gallbladder does not separate.
    ///   Proxy3  the gallbladder is retracted (GallbladderRetraction.IsRetracted) and, from the task
    ///           camera, every chosen sight sample on the cystic duct and on the cystic artery has a
    ///           clear line: no live patch and no other structure's solid collider in between.
    ///           Limit: visibility from one front camera only. It does not test identification,
    ///           does not test that only two structures enter, and there is no back view.
    /// AllTrue = all three. Held continuously for task.HoldS while the task runs, the step is
    /// written through task.Complete (or, with RequireConfirm, on Confirm()). Once written it stays
    /// written, whatever happens later (design section 7).
    ///
    /// Sight samples, chosen once in Build at the rest pose: candidates s = 0.05, 0.10 .. 0.95 on
    /// each cystic tube. A candidate is left out when it lies inside another structure's collider
    /// or when, from the camera, a structure other than its own tube and the gallbladder hides it.
    /// The camera is fixed and only the gallbladder moves (retraction), so such a point can never
    /// be seen whatever the learner does; keeping it would make the proxy impossible. Up to
    /// SightSamplesPerTube are taken evenly from the rest. Fewer than MinUsableSamples on either
    /// tube: Available is false, one error is logged and Proxy3 stays false.
    ///
    /// Plain part (ICholePart), on by default; "-noCholeSteps" on the command line leaves it out.
    /// Writes nothing but step_complete:critical_view through task.Complete.
    /// </summary>
    public sealed class CvsProxies : ICholePart
    {
        // ---- tuning (simulation parameters that decide a step event, not clinical thresholds) ----
        /// <summary>Most sight samples kept per cystic tube.</summary>
        public int SightSamplesPerTube = 5;
        /// <summary>Largest frame time counted toward the hold, seconds (a hitch is not a hold).</summary>
        public const float MaxStepS = 0.05f;
        /// <summary>Spacing of candidate parameters s, from 0.05 to 0.95.</summary>
        public float SightScanStep = 0.05f;
        /// <summary>A tube with fewer usable candidates than this makes proxy 3 unavailable.</summary>
        public int MinUsableSamples = 3;
        /// <summary>Radius of the probe that tells whether a candidate lies inside another structure, meters.</summary>
        public float EmbedProbeM = 0.0005f;
        /// <summary>
        /// True: the step is written only by Confirm() once the proxies have held for HoldS (the
        /// deliberate pause of clinical review item 4). False (default): written automatically.
        /// No key calls Confirm yet; the lead binds one.
        /// </summary>
        public bool RequireConfirm = false;

        // ---- state other parts and the HUD may read ----
        /// <summary>Every hepatocystic triangle patch removed (DissectionPatches.TriangleCleared).</summary>
        public bool Proxy1 { get; private set; }
        /// <summary>Every neck-side plate patch removed (DissectionPatches.PlateExposed).</summary>
        public bool Proxy2 { get; private set; }
        /// <summary>Retracted, and every chosen sight sample of both cystic tubes clear from the task camera.</summary>
        public bool Proxy3 { get; private set; }
        /// <summary>Proxy1, Proxy2 and Proxy3 at once.</summary>
        public bool AllTrue { get; private set; }
        /// <summary>Both cystic tubes have at least MinUsableSamples usable sight candidates. False: Proxy3 is always false.</summary>
        public bool Available { get; private set; }
        /// <summary>How long AllTrue has held without a break while the task runs, seconds (unscaled).</summary>
        public float HeldS { get; private set; }

        const float ScanFirstS = 0.05f;
        const float ScanLastS = 0.95f;

        // One tube's sight samples.
        sealed class TubeSight
        {
            public readonly string Id;
            public readonly string Label;
            public TubeModel Tube;
            public readonly List<float> Chosen = new List<float>(8);
            public int Usable;
            public int Clear;

            public TubeSight(string id, string label) { Id = id; Label = label; }

            public bool AllClear { get { return Chosen.Count > 0 && Clear == Chosen.Count; } }
        }

        static readonly List<float> NoSamples = new List<float>(0);

        CholeScene _scene;
        CholeCvsTask _task;
        DissectionPatches _patches;   // found again every Tick; null when that part is missing
        bool _retracted;
        bool _saturationWarned;
        readonly TubeSight _duct = new TubeSight(CholeConfig.CysticDuct, "duct");
        readonly TubeSight _artery = new TubeSight(CholeConfig.CysticArtery, "artery");
        readonly RaycastHit[] _hits = new RaycastHit[64];
        readonly Collider[] _overlap = new Collider[32];

        // HUD text is rebuilt only when something it shows changes.
        readonly StringBuilder _sb = new StringBuilder(384);
        string _hud;
        long _hudSig = long.MinValue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() { if (RepoPaths.HasFlag("-noCholeSteps")) return; CholeCvsTask.RegisterPart(Create); }
        static ICholePart Create() { return new CvsProxies(); }

        // ------------------------------------------------------------------------------------------
        // Read access

        /// <summary>Usable sight candidates on that cystic tube found in Build (before thinning to SightSamplesPerTube), or 0.</summary>
        public int UsableSamples(string tubeId)
        {
            TubeSight t = Find(tubeId);
            return t != null ? t.Usable : 0;
        }

        /// <summary>Chosen sight samples on that cystic tube with a clear line in the last Tick, or 0.</summary>
        public int ClearSamples(string tubeId)
        {
            TubeSight t = Find(tubeId);
            return t != null ? t.Clear : 0;
        }

        /// <summary>Parameters s (0..1, 0 at the gallbladder end) of the chosen sight samples, ascending. Empty for any other ID.</summary>
        public IReadOnlyList<float> SampleParams(string tubeId)
        {
            TubeSight t = Find(tubeId);
            return t != null ? t.Chosen : NoSamples;
        }

        /// <summary>
        /// The learner's deliberate confirm. Only with RequireConfirm, while the task runs and the
        /// proxies have held for HoldS: writes step_complete:critical_view (once; Complete ignores
        /// repeats). Writes nothing else. No key is bound to it yet.
        /// </summary>
        public void Confirm()
        {
            if (_task == null || !RequireConfirm || !_task.Running) return;
            if (HoldMet) _task.Complete(CholeSteps.CriticalView);
        }

        // The proxies hold now and have held for at least task.HoldS.
        bool HoldMet { get { return AllTrue && _task != null && HeldS >= _task.HoldS; } }

        TubeSight Find(string tubeId)
        {
            if (string.Equals(tubeId, _duct.Id, StringComparison.Ordinal)) return _duct;
            if (string.Equals(tubeId, _artery.Id, StringComparison.Ordinal)) return _artery;
            return null;
        }

        // ------------------------------------------------------------------------------------------
        // Lifecycle

        /// <summary>Chooses the sight samples from the task camera at the rest pose.</summary>
        public void Build(CholeScene scene, CholeCvsTask task)
        {
            _scene = scene;
            _task = task;
            _duct.Tube = scene != null ? scene.CysticDuct : null;
            _artery.Tube = scene != null ? scene.CysticArtery : null;
            ClearState();
            Available = false;
            if (scene == null || task == null) return;

            Physics.SyncTransforms();
            Vector3 cam0 = CameraNow();
            var log = new StringBuilder(512);
            log.Append("[CvsProxies] proxy 3 sight samples from the task camera at rest:");
            ChooseSamples(_duct, cam0, log);
            ChooseSamples(_artery, cam0, log);
            Available = _duct.Tube != null && _artery.Tube != null
                     && _duct.Usable >= MinUsableSamples && _artery.Usable >= MinUsableSamples;
            Debug.Log(log.ToString());
            if (!Available)
                Debug.LogError("[CvsProxies] proxy 3 is unavailable: usable sight samples " + _duct.Id + " " + _duct.Usable + ", "
                             + _artery.Id + " " + _artery.Usable + ", at least " + MinUsableSamples + " needed on each. "
                             + "step_complete:critical_view cannot be written in this scene. Reasons are in the line above.");
        }

        /// <summary>Back to right after Build: counts, proxies and hold cleared, chosen samples kept.</summary>
        public void ResetPart()
        {
            ClearState();
        }

        /// <summary>Updates the three proxies and the hold; writes the step when it holds long enough.</summary>
        public void Tick(float dt)
        {
            if (_scene == null || _task == null) return;

            _patches = FindPatches();
            Proxy1 = _patches != null && _patches.TriangleCleared;
            Proxy2 = _patches != null && _patches.PlateExposed;
            _retracted = _task.Retraction != null && _task.Retraction.IsRetracted;

            Physics.SyncTransforms();
            Vector3 cam = CameraNow();
            CountClear(_duct, cam);
            CountClear(_artery, cam);

            Proxy3 = Available && _retracted && _duct.AllClear && _artery.AllClear;
            AllTrue = Proxy1 && Proxy2 && Proxy3;

            // Capped: one slow frame (GC, a load, alt-tab) must not stand in for a hold that was seen once.
            if (_task.Running && AllTrue) HeldS += Mathf.Clamp(dt, 0f, MaxStepS);
            else HeldS = 0f;

            // AllTrue as well, so a HoldS of 0 cannot write the step while the proxies do not hold.
            if (!RequireConfirm && HoldMet) _task.Complete(CholeSteps.CriticalView);
        }

        /// <summary>Drops every reference. This part created no GameObjects and no static hooks.</summary>
        public void Dispose()
        {
            ClearState();
            _scene = null;
            _task = null;
            _patches = null;
            _duct.Tube = null;
            _artery.Tube = null;
            Available = false;
            _hud = null;
        }

        /// <summary>Practice mode only: the three proxies, the sight counts and the hold. Null in assessed mode.</summary>
        public string HudText
        {
            get
            {
                if (_task == null || _scene == null || _task.Mode != Ids.ModePractice) return null;
                long sig = Signature();
                if (_hud == null || sig != _hudSig)
                {
                    _hud = BuildHud();
                    _hudSig = sig;
                }
                return _hud;
            }
        }

        // ------------------------------------------------------------------------------------------
        // Sight samples

        void ChooseSamples(TubeSight t, Vector3 cam0, StringBuilder log)
        {
            t.Chosen.Clear();
            t.Usable = 0;
            log.Append(' ').Append(t.Id).Append(':');
            if (t.Tube == null || t.Tube.Structure == null)
            {
                log.Append(" tube missing;");
                return;
            }

            var usable = new List<float>(24);
            var excluded = new StringBuilder(256);
            float step = SightScanStep > 1e-4f ? SightScanStep : 0.05f;
            int steps = Mathf.Max(0, Mathf.FloorToInt((ScanLastS - ScanFirstS) / step + 1e-3f));
            for (int k = 0; k <= steps; k++)
            {
                float s = ScanFirstS + k * step;
                string reason = Exclusion(t.Tube, t.Tube.PointAt(s), cam0);
                if (reason == null) { usable.Add(s); continue; }
                excluded.Append(excluded.Length > 0 ? ", " : "").Append(F2(s)).Append(' ').Append(reason);
            }
            t.Usable = usable.Count;

            int n = Mathf.Max(1, SightSamplesPerTube);
            int count = usable.Count;
            if (count <= n) t.Chosen.AddRange(usable);
            else if (n == 1) t.Chosen.Add(usable[count / 2]);
            else
                for (int i = 0; i < n; i++)
                {
                    // round(i * (count - 1) / (n - 1)), halves up. count > n, so indices never repeat.
                    int idx = (int)Math.Floor(i * (count - 1) / (double)(n - 1) + 0.5);
                    t.Chosen.Add(usable[Mathf.Clamp(idx, 0, count - 1)]);
                }

            log.Append(" chosen s ");
            for (int i = 0; i < t.Chosen.Count; i++) log.Append(i > 0 ? "," : "").Append(F2(t.Chosen[i]));
            if (t.Chosen.Count == 0) log.Append("none");
            log.Append(" (usable ").Append(count).Append(" of ").Append(steps + 1).Append(')');
            if (excluded.Length > 0) log.Append("; excluded ").Append(excluded.ToString());
            log.Append(';');
        }

        // Null when the candidate is usable, else why not: "inside <id>" (another structure's
        // collider overlaps the EmbedProbeM sphere) or "hidden by <id>" (nearest blocker on the line).
        // Triggers (patches) are ignored here; the gallbladder may hide a point because it moves.
        // A non-convex MeshCollider (liver, other organs) overlaps only where its surface meets the
        // probe, so a point deep inside one is caught by the ray test instead, as "hidden by".
        string Exclusion(TubeModel tube, Vector3 p, Vector3 cam0)
        {
            AnatomyStructure own = tube.Structure;

            int n = Physics.OverlapSphereNonAlloc(p, Mathf.Max(1e-5f, EmbedProbeM), _overlap, ~0, QueryTriggerInteraction.Ignore);
            AnatomyStructure inside = null;
            for (int i = 0; i < n; i++)
            {
                Collider c = _overlap[i];
                if (c == null) continue;
                AnatomyStructure s = c.GetComponentInParent<AnatomyStructure>();
                if (s == null || s == own) continue;
                if (inside == null || string.CompareOrdinal(Name(s), Name(inside)) < 0) inside = s;
            }
            if (inside != null) return "inside " + Name(inside);

            Vector3 d = p - cam0;
            float dist = d.magnitude;
            if (dist < 1e-5f) return "at the camera";
            int h = Physics.RaycastNonAlloc(cam0, d / dist, _hits, dist, ~0, QueryTriggerInteraction.Ignore);
            AnatomyStructure hider = null;
            float nearest = float.MaxValue;
            for (int i = 0; i < h; i++)
            {
                Collider c = _hits[i].collider;
                if (c == null) continue;
                AnatomyStructure s = c.GetComponentInParent<AnatomyStructure>();
                if (s == null || s == own || s == _scene.Gallbladder || ContextOrganClearance.IsSeeThrough(s)) continue;
                if (_hits[i].distance < nearest) { nearest = _hits[i].distance; hider = s; }
            }
            return hider != null ? "hidden by " + Name(hider) : null;
        }

        void CountClear(TubeSight t, Vector3 cam)
        {
            t.Clear = 0;
            if (t.Tube == null || t.Tube.Structure == null) return;
            for (int i = 0; i < t.Chosen.Count; i++)
                if (SightClear(t.Tube.Structure, cam, t.Tube.PointAt(t.Chosen[i]))) t.Clear++;
        }

        // A live patch (trigger) blocks; so does any solid collider of a structure other than the
        // sample's own tube, the gallbladder included. Other triggers and colliders that belong to
        // no structure (tools, anything else) are ignored, and so is an organ drawn see-through
        // (ContextOrganClearance.IsSeeThrough: the duodenum).
        bool SightClear(AnatomyStructure own, Vector3 cam, Vector3 p)
        {
            Vector3 d = p - cam;
            float dist = d.magnitude;
            if (dist < 1e-5f) return true;
            int n = Physics.RaycastNonAlloc(cam, d / dist, _hits, dist, ~0, QueryTriggerInteraction.Collide);
            if (n >= _hits.Length)
            {
                // The buffer may have dropped a blocker: cannot show the line is clear.
                if (!_saturationWarned)
                {
                    _saturationWarned = true;
                    Debug.LogWarning("[CvsProxies] a sight line crossed " + n + " colliders (buffer full); counted as blocked.");
                }
                return false;
            }
            DissectionPatches patches = _patches;
            for (int i = 0; i < n; i++)
            {
                Collider c = _hits[i].collider;
                if (c == null) continue;
                // First: plate patches sit under the gallbladder, so the structure test would misread them.
                if (patches != null && patches.IsLivePatchCollider(c)) return false;
                if (c.isTrigger) continue;
                AnatomyStructure s = c.GetComponentInParent<AnatomyStructure>();
                if (s != null && s != own && !ContextOrganClearance.IsSeeThrough(s)) return false; // see-through: drawn, not opaque
            }
            return true;
        }

        DissectionPatches FindPatches()
        {
            IReadOnlyList<ICholePart> parts = _task.Parts;
            if (parts == null) return null;
            for (int i = 0; i < parts.Count; i++)
            {
                DissectionPatches d = parts[i] as DissectionPatches;
                if (d != null) return d;
            }
            return null;
        }

        Vector3 CameraNow()
        {
            Camera c = _scene.TaskCamera;
            return c != null ? c.transform.position : _scene.CameraPosition;
        }

        void ClearState()
        {
            HeldS = 0f;
            Proxy1 = Proxy2 = Proxy3 = AllTrue = false;
            _retracted = false;
            _duct.Clear = 0;
            _artery.Clear = 0;
            _saturationWarned = false;
            _hudSig = long.MinValue;
        }

        // ------------------------------------------------------------------------------------------
        // HUD

        long Signature()
        {
            long sig = 0;
            int bit = 0;
            sig |= (_patches != null ? 1L : 0L) << bit++;
            sig |= (Proxy1 ? 1L : 0L) << bit++;
            sig |= (Proxy2 ? 1L : 0L) << bit++;
            sig |= (Proxy3 ? 1L : 0L) << bit++;
            sig |= (_retracted ? 1L : 0L) << bit++;
            sig |= (Available ? 1L : 0L) << bit++;
            sig |= (RequireConfirm ? 1L : 0L) << bit++;
            sig |= (HoldMet ? 1L : 0L) << bit;
            sig |= (long)Mathf.Clamp(_duct.Clear, 0, 255) << 8;
            sig |= (long)Mathf.Clamp(_duct.Chosen.Count, 0, 255) << 16;
            sig |= (long)Mathf.Clamp(_artery.Clear, 0, 255) << 24;
            sig |= (long)Mathf.Clamp(_artery.Chosen.Count, 0, 255) << 32;
            sig |= (long)Mathf.Clamp(Tenths(HeldS), 0, 255) << 40;
            sig |= (long)Mathf.Clamp(Tenths(_task.HoldS), 0, 255) << 48;
            return sig;
        }

        // Seconds shown on the HUD, truncated to tenths, so the text and the signature agree.
        static int Tenths(float seconds) { return Mathf.FloorToInt(seconds * 10f + 1e-4f); }

        static string TenthsText(float seconds)
        {
            return (Tenths(seconds) / 10f).ToString("F1", CultureInfo.InvariantCulture);
        }

        // Two lines, facts and simulation limits only (plan approach I).
        string BuildHud()
        {
            StringBuilder b = _sb;
            b.Length = 0;
            b.Append("Simulated CVS proxies, not a clinical assessment: ");
            if (_patches == null)
                b.Append("[ ] 1 and [ ] 2 unknown (dissection patches part not running)");
            else
                b.Append(Box(Proxy1)).Append("1 hepatocystic triangle patches removed  ")
                 .Append(Box(Proxy2)).Append("2 neck-side plate patches removed (no cystic plate modelled)");
            b.Append('\n');

            if (!Available)
            {
                b.Append("[ ] 3 unavailable: too few camera sight points (").Append(_duct.Label).Append(' ').Append(_duct.Usable)
                 .Append(", ").Append(_artery.Label).Append(' ').Append(_artery.Usable).Append("; need ").Append(MinUsableSamples)
                 .Append(" each), so critical_view cannot be written in this scene");
                return b.ToString();
            }

            b.Append(Box(Proxy3)).Append("3 front camera sees ").Append(_duct.Label).Append(' ').Append(_duct.Clear).Append('/').Append(_duct.Chosen.Count)
             .Append(", ").Append(_artery.Label).Append(' ').Append(_artery.Clear).Append('/').Append(_artery.Chosen.Count)
             .Append(" sight points, retracted: ").Append(_retracted ? "yes" : "no")
             .Append(" (visibility only, not identification; no back view). Held ")
             .Append(TenthsText(HeldS)).Append('/')
             .Append(TenthsText(_task.HoldS)).Append(" s");
            if (RequireConfirm && HoldMet) b.Append(", confirm needed");
            return b.ToString();
        }

        static string Box(bool on) { return on ? "[x] " : "[ ] "; }

        static string Name(AnatomyStructure s)
        {
            return s == null ? "?" : !string.IsNullOrEmpty(s.Id) ? s.Id : s.name;
        }

        static string F2(float v) { return v.ToString("F2", CultureInfo.InvariantCulture); }
    }
}
