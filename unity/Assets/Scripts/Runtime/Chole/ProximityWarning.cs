using System.Collections.Generic;
using SurgSim.Core;
using SurgSim.Overlay;
using SurgSim.Shell;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim
{
    /// <summary>
    /// Near-structure warning in chole_cvs (simulated training, not for clinical use). When an instrument tip comes
    /// within WarnGapM of a structure that is never touched in this operation (the right hepatic artery), that
    /// structure glows red (outline and colour pulse, through an OverlayHighlighter of its own) and a card at the bottom
    /// right reads "Moving close to the right hepatic artery". The card stays while the tip is close and for at least
    /// MinShowS, then fades once the tip is back past ClearGapM, so a quick touch-and-go is still read.
    ///
    /// A visual safety cue, not a hint (AGENTS.md 2.6, Contract 4): it states where the tip is relative to a structure
    /// that must not be touched, in the same way contact with a critical structure is shown, and gives no instruction,
    /// no step advice and no answer. It is therefore not counted as an assist. The card reads as a warning, never as
    /// advice, and is tagged "Safety warning", not as the attending or supervisor.
    ///
    /// Practice mode only: assessed runs show nothing. Computed each frame from the tip spheres and the vessel's own
    /// capsule colliders (the shapes contact uses). Writes no telemetry and changes no score; a real touch is still
    /// reported by the tools as critical_contact.
    /// </summary>
    [DefaultExecutionOrder(60)] // after the tools and the rack (50) have moved this frame
    public sealed class ProximityWarning : MonoBehaviour
    {
        /// <summary>Gap between the tip sphere and the vessel wall that raises the warning.</summary>
        public const float WarnGapM = 0.003f;
        /// <summary>Gap past which a raised warning starts to clear (hysteresis, so it does not flicker at the edge).</summary>
        public const float ClearGapM = 0.0045f;
        const float MinShowS = 1.5f;
        const string Owner = "proximity_warning";
        /// <summary>The card's tag: a warning label, not a voice that advises.</summary>
        public const string Tag = "Safety warning";

        /// <summary>Structures that are never approached in chole_cvs, with the words the card uses.</summary>
        static readonly string[] Watched = { Ids.RightHepaticArtery };
        static readonly string[] Names = { "right hepatic artery" };

        public static readonly Color Red = new Color32(0xFF, 0x5A, 0x5F, 0xFF);

        public static ProximityWarning Instance { get; private set; }
        /// <summary>The card is up (fading out counts as down).</summary>
        public bool Showing { get; private set; }
        /// <summary>Structure the card names, or null.</summary>
        public string StructureId { get; private set; }
        /// <summary>Smallest tip-to-wall gap over the watched structures this frame (metres), or +inf.</summary>
        public float NearestGap { get; private set; }
        /// <summary>Times the card was raised since the scene started (for checks).</summary>
        public int Raised { get; private set; }

        readonly OverlayHighlighter _glow = new OverlayHighlighter { highlightColor = Red, pulseHz = 2.2f, outlinePixels = 5f };
        readonly List<Vector4> _tips = new List<Vector4>(); // xyz = tip centre, w = tip radius
        Transform _glowing;
        float _shownAt;
        float _alpha;

        // Card (Dextra shell) or IMGUI fallback.
        Canvas _canvas;
        RectTransform _card;
        CanvasGroup _group;
        Text _line;
        GUIStyle _guiStyle;
        NoticePill _pill;
        float _pillLookAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Instance != null || RepoPaths.HasFlag("-noBootstrap")) return;
            new GameObject("ProximityWarning").AddComponent<ProximityWarning>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            NearestGap = float.PositiveInfinity;
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            _glow.Dispose();
            if (_canvas != null) Destroy(_canvas.gameObject);
            Instance = null;
        }

        void LateUpdate()
        {
            CholeCvsTask task = CholeCvsTask.Instance;
            bool on = task != null && task.Active && !task.Busy && task.Scene != null
                      && task.State != CholeCvsTask.TaskState.Done && task.Mode != Ids.ModeAssessed;

            string nearId = null;
            AnatomyStructure nearStructure = null;
            float nearest = float.PositiveInfinity;
            if (on)
            {
                CollectTips(task);
                for (int k = 0; k < Watched.Length; k++)
                {
                    TubeModel tube = task.Scene.Tube(Watched[k]);
                    if (tube == null || tube.Structure == null) continue;
                    float gap = Gap(tube);
                    if (gap < nearest) { nearest = gap; nearId = Watched[k]; nearStructure = tube.Structure; }
                }
            }
            NearestGap = nearest;

            float now = Time.unscaledTime;
            if (!Showing && nearId != null && nearest < WarnGapM) Raise(nearId, nearStructure, now);
            else if (Showing && (!on || (nearest > ClearGapM && now - _shownAt >= MinShowS))) Lower();
            else if (Showing && nearId != null && nearId != StructureId && nearest < WarnGapM) Raise(nearId, nearStructure, now);

            _glow.reducedMotion = ShellState.ReduceMotion;
            _glow.Tick();
            UpdateCard();
        }

        void Raise(string id, AnatomyStructure s, float now)
        {
            if (_glowing != null) _glow.Remove(Owner);
            _glowing = s != null ? s.transform : null;
            if (_glowing != null) _glow.Add(Owner, _glowing);
            StructureId = id;
            Showing = true;
            _shownAt = now;
            Raised++;
            Debug.Log("[ProximityWarning] tip " + (NearestGap * 1000f).ToString("F1") + " mm from " + id + ": glow and card on.");
        }

        void Lower()
        {
            _glow.Remove(Owner);
            _glowing = null;
            Showing = false;
            Debug.Log("[ProximityWarning] clear of " + StructureId + ".");
        }

        void CollectTips(CholeCvsTask task)
        {
            _tips.Clear();
            AddTip(task.Left);
            AddTip(task.Right);
            InstrumentRack rack = InstrumentRack.Instance;
            if (rack == null) return;
            AddTip(rack.Get(Ids.Hook));
            AddTip(rack.Get(Ids.ClipApplier));
            AddTip(rack.Get(Ids.Scissors));
        }

        void AddTip(Grasper g)
        {
            if (g != null && g.gameObject.activeInHierarchy) _tips.Add(new Vector4(g.TipPosition.x, g.TipPosition.y, g.TipPosition.z, g.TipRadius));
        }

        void AddTip(InstrumentBase inst)
        {
            if (inst != null && inst.gameObject.activeInHierarchy && inst.Visible)
                _tips.Add(new Vector4(inst.TipPosition.x, inst.TipPosition.y, inst.TipPosition.z, inst.TipRadius));
        }

        // Smallest gap between any tip sphere and the tube's capsules (0 when touching or inside).
        float Gap(TubeModel tube)
        {
            float best = float.PositiveInfinity;
            IReadOnlyList<CapsuleCollider> caps = tube.Capsules;
            for (int t = 0; t < _tips.Count; t++)
            {
                Vector3 p = _tips[t];
                float r = _tips[t].w;
                if (caps != null && caps.Count > 0)
                {
                    for (int i = 0; i < caps.Count; i++)
                        if (caps[i] != null) best = Mathf.Min(best, Mathf.Max(0f, ContactProbe.DistanceToCapsule(caps[i], p) - r));
                }
                else
                {
                    float d;
                    tube.ParamOf(p, out d);
                    best = Mathf.Min(best, Mathf.Max(0f, d - tube.Radius - r));
                }
            }
            return best;
        }

        /// <summary>The card's words for a structure ID: "Moving close to the right hepatic artery".</summary>
        public static string Line(string structureId)
        {
            int i = System.Array.IndexOf(Watched, structureId);
            string name = i >= 0 ? Names[i] : StepText.Humanize(structureId ?? "");
            return "Moving close to the " + name;
        }

        // ------------------------------------------------------------------ card

        void UpdateCard()
        {
            float target = Showing ? 1f : 0f;
            float secs = ShellState.ReduceMotion ? DextraTheme.ReducedFadeSeconds : Showing ? DextraTheme.EnterSeconds : 0.4f;
            _alpha = Mathf.MoveTowards(_alpha, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, secs));
            if (!ShellState.Active) return; // OnGUI draws it
            if (_card == null)
            {
                if (_alpha <= 0f) return;
                Build();
            }
            bool visible = _alpha > 0.001f;
            if (_card.gameObject.activeSelf != visible) _card.gameObject.SetActive(visible);
            if (!visible) return;
            _group.alpha = _alpha;
            string line = Line(StructureId);
            if (_line.text != line) _line.text = line;
            // Sits above the bottom-right notice pill when that is up.
            if (_pill == null && Time.unscaledTime >= _pillLookAt)
            {
                _pill = FindAnyObjectByType<NoticePill>();
                _pillLookAt = Time.unscaledTime + 1f;
            }
            float lift = _pill != null && _pill.Visible ? 40f + 12f : 0f;
            _card.anchoredPosition = new Vector2(-24f, 24f + lift);
        }

        void Build()
        {
            _canvas = UiKit.NewCanvas("Dextra.ProximityWarning", TaskHud.SortingOrder + 2);
            _card = UiKit.Glass(_canvas.transform, "ProximityCard", DextraTheme.RadiusCard, DextraTheme.FillBar, true,
                                new Color(0.22f, 0.05f, 0.07f));
            UiKit.Place(_card, new Vector2(1f, 0f), new Vector2(-24f, 24f), new Vector2(440f, 78f));
            _group = _card.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

            RectTransform bar = UiKit.NewRect(_card, "Accent");
            Image barImg = bar.gameObject.AddComponent<Image>();
            barImg.color = Red;
            barImg.raycastTarget = false;
            UiKit.At(bar, 0f, 14f, 4f, 50f);

            Text tag = UiKit.Label(_card, Tag, DextraTheme.SizeTag, Red);
            UiKit.At(tag.rectTransform, 20f, 10f, 400f, 20f);
            _line = UiKit.Label(_card, Line(StructureId), DextraTheme.SizeSecondary, DextraTheme.Ink);
            UiKit.At(_line.rectTransform, 20f, 34f, 404f, 34f);
            foreach (Graphic g in _card.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false; // never eats a click
        }

        void OnGUI()
        {
            if (ShellState.Active || _alpha <= 0.001f) return;
            if (_guiStyle == null)
            {
                _guiStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleLeft, fontSize = 16, wordWrap = true };
                _guiStyle.normal.textColor = Red;
            }
            Color was = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, _alpha);
            float w = 420f, h = 56f;
            GUI.Box(new Rect(Screen.width - w - 16f, Screen.height - h - 16f, w, h), Tag + "\n" + Line(StructureId), _guiStyle);
            GUI.color = was;
        }
    }
}
