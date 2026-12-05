using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.Catalog
{
    /// <summary>
    /// Installs the case catalog and the "Not for clinical use" banner after any scene loads, the same
    /// way InstrumentRack installs itself, so Bootstrap, CaseView and CaseLoader need no change.
    ///
    /// Command-line switches:
    ///   -noBootstrap     nothing is installed (the same switch the rest of the app honours)
    ///   -noCaseCatalog   nothing is installed from this file (no scan, no banner watcher)
    ///   -noCaseBanner    the catalog is scanned, but no watcher is created. Use this only when other
    ///                    code shows the banner itself with ClinicalUseBanner.Ensure().Show(entry).
    /// </summary>
    public static class CatalogBootstrap
    {
        public const string NoCatalogFlag = "-noCaseCatalog";
        public const string NoBannerFlag = "-noCaseBanner";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (RepoPaths.HasFlag("-noBootstrap") || RepoPaths.HasFlag(NoCatalogFlag)) return;

            // Scan now, not on first use, so a bad manifest is in the console at start-up and not
            // only when someone opens the case menu.
            try
            {
                CaseCatalog.Rescan();
            }
            catch (Exception e)
            {
                Debug.LogError("[CatalogBootstrap] case catalog scan failed: " + e);
            }

            if (RepoPaths.HasFlag(NoBannerFlag)) return;
            CaseBannerWatcher.Ensure();
        }
    }

    /// <summary>
    /// Keeps the notice banner in step with what is on screen: while a loaded case is showing, the
    /// banner shows "Not for clinical use", the source and any low-confidence notice for that case
    /// (AGENTS.md top rule, 2.8 and section 4 item 6). It watches for CaseLoader objects instead of
    /// being called by them, so every screen that loads a case gets the banner without knowing about it.
    ///
    /// The banner always says what the loaded case says. The catalog entry is used when it agrees
    /// with the loader. When the catalog has no entry, could not read the manifest, or was scanned
    /// before the manifest changed, the lines are built from the loader's own values with the same
    /// wording, so the banner never shows the wrong source and never goes blank.
    ///
    /// The watcher hides only a banner it showed itself. Other code may show the banner for a screen
    /// that draws anatomy without a CaseLoader, and the watcher leaves that alone: a notice that
    /// stays up too long is harmless, a notice taken down while anatomy is on screen is not.
    /// </summary>
    public class CaseBannerWatcher : MonoBehaviour
    {
        /// <summary>
        /// Seconds between checks. Unscaled time, so the banner still follows the scene while an
        /// overlay command has paused physics (Time.timeScale 0).
        /// </summary>
        public const float Interval = 0.25f;

        public static CaseBannerWatcher Instance { get; private set; }

        /// <summary>The case the banner is showing because of this watcher, or null when it shows none. For tests.</summary>
        public string ShownCaseId { get; private set; }

        CaseLoader _shownLoader;
        readonly List<string> _pushed = new List<string>(); // what this watcher last put on the banner
        bool _pushedLow;
        float _next;
        string _lastFailure;

        /// <summary>
        /// Creates the watcher once, on a GameObject that is hidden in the Hierarchy and survives scene
        /// loads. CatalogBootstrap calls this; call it yourself when running with -noBootstrap.
        /// </summary>
        public static CaseBannerWatcher Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("CaseBannerWatcher");
            go.hideFlags = HideFlags.HideInHierarchy;
            if (Application.isPlaying) DontDestroyOnLoad(go);
            return go.AddComponent<CaseBannerWatcher>(); // Awake sets Instance
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // Two watchers would take turns showing and hiding the one banner.
                enabled = false;
                Destroy(this);
                return;
            }
            Instance = this;
        }

        void OnEnable()
        {
            CaseCatalog.Changed += OnCatalogChanged;
            _next = 0f; // check on the next frame
        }

        void OnDisable()
        {
            // The banner is left as it is: a switched-off watcher must not take a notice down
            // while the case may still be on screen.
            CaseCatalog.Changed -= OnCatalogChanged;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnCatalogChanged(CatalogSnapshot snapshot)
        {
            _next = 0f; // a rescan may have changed the entry for the case on screen
        }

        void Update()
        {
            float now = Time.unscaledTime;
            if (now < _next) return;
            _next = now + Interval;
            RefreshNow();
        }

        /// <summary>Checks now instead of at the next tick. Never throws.</summary>
        public void RefreshNow()
        {
            try
            {
                Refresh();
                _lastFailure = null;
            }
            catch (Exception e)
            {
                // This runs four times a second: log a failure once, not on every tick.
                if (_lastFailure != e.Message)
                {
                    _lastFailure = e.Message;
                    Debug.LogError("[CaseBannerWatcher] could not update the case banner: " + e);
                }
            }
        }

        void Refresh()
        {
            CaseLoader loader = FindShowing();
            if (loader == null)
            {
                if (ShownCaseId != null) HideOwn();
                return;
            }

            // What the loaded case says, in the catalog's wording.
            bool low;
            List<string> lines = LinesFromLoader(loader, out low);

            // The catalog entry, when it says the same thing.
            CaseEntry entry = null;
            if (!string.IsNullOrEmpty(loader.CaseId))
            {
                CatalogSnapshot snapshot = CaseCatalog.Current;
                CaseEntry found = snapshot != null ? snapshot.Find(loader.CaseId) : null;
                if (found != null && found.Modality != null && found.Modality.LowConfidence == low && SameLines(found.BannerLines, lines))
                    entry = found;
            }

            ClinicalUseBanner banner = ClinicalUseBanner.Ensure();
            if (banner == null) return;

            // Push only when something changed, or when the banner was hidden or rebuilt behind our back.
            string caseId = loader.CaseId ?? "";
            if (banner.Visible && ShownCaseId == caseId && _pushedLow == low && SameLines(_pushed, lines))
            {
                _shownLoader = loader;
                return;
            }

            if (entry != null) banner.Show(entry);
            else banner.ShowLines(lines, low);

            _pushed.Clear();
            _pushed.AddRange(lines);
            _pushedLow = low;
            _shownLoader = loader;
            ShownCaseId = caseId;
        }

        void HideOwn()
        {
            ClinicalUseBanner banner = ClinicalUseBanner.Instance;
            if (banner != null) banner.Hide();
            ShownCaseId = null;
            _shownLoader = null;
            _pushed.Clear();
            _pushedLow = false;
        }

        // The loaded case that is on screen now, or null. FindObjectsByType skips inactive objects,
        // so a case whose GameObject was switched off does not count.
        CaseLoader FindShowing()
        {
            CaseLoader[] loaders = UnityEngine.Object.FindObjectsByType<CaseLoader>(FindObjectsSortMode.None);
            CaseLoader best = null;
            for (int i = 0; i < loaders.Length; i++)
            {
                CaseLoader loader = loaders[i];
                if (loader == null || !loader.Loaded || !loader.gameObject.activeInHierarchy) continue;
                if (loader == _shownLoader) return loader; // keep the one already shown: no flicker
                // More than one is not expected (CaseView destroys the old case first). Pick the same one every time.
                if (best == null || string.CompareOrdinal(loader.CaseId, best.CaseId) < 0) best = loader;
            }
            return best;
        }

        // Banner lines from the loader's own values, through CatalogNotices so the wording has one source.
        static List<string> LinesFromLoader(CaseLoader loader, out bool lowConfidence)
        {
            var manifest = new CaseManifest();
            manifest.SchemaVersion = CaseLoader.SchemaVersion;
            manifest.CaseId = loader.CaseId;
            manifest.Source = loader.Source;
            manifest.Modality = loader.Modality;
            for (int i = 0; i < loader.Structures.Count; i++)
            {
                AnatomyStructure st = loader.Structures[i];
                if (st == null) continue;
                var s = new CaseStructure();
                s.Id = st.Id;
                s.Critical = st.Critical;
                s.Tissue = st.Tissue;
                s.Origin = st.Origin;
                manifest.Structures.Add(s);
            }

            ModalityInfo modality = CatalogNotices.Classify(loader.Modality);
            lowConfidence = modality == null || modality.LowConfidence;

            List<string> lines = CatalogNotices.BannerLines(manifest);
            if (lines == null || lines.Count == 0)
            {
                // Cannot happen by contract. The first notice must be on screen whatever else fails.
                lines = new List<string>();
                lines.Add(CatalogNotices.NotForClinicalUse);
                lines.Add(CatalogNotices.TrainingOnly);
            }
            return lines;
        }

        static bool SameLines(IList<string> a, IList<string> b)
        {
            if (a == null || b == null) return false;
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            return true;
        }

        // Without a domain reload between Play sessions the old instance is a destroyed object.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }
    }
}
