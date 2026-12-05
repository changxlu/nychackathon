using System;
using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SurgSim
{
    /// <summary>
    /// Owns the instruments that are not graspers and lets a hand swap what it holds.
    /// Desktop keys act on the active hand (the one DesktopInput moves): G = grasper, and one key
    /// per Registry entry (H = hook, X = scissors). LMB or Space is the instrument's action.
    ///
    /// Adding an instrument: one new InstrumentBase subclass file, and one line in Registry.
    ///
    /// Installs itself after scene load (not with -noBootstrap) and waits until the TelemetryHub
    /// and the graspers exist, so Bootstrap needs no change.
    ///
    /// How a swap works without touching Grasper or DesktopInput: the hand's grasper is hidden,
    /// unregistered from telemetry and parked at a fixed point away from the board. DesktopInput
    /// keeps moving that parked grasper; each frame the rack takes the movement it added, applies
    /// it to the instrument and puts the grasper back on the park point. Swapping back restores it.
    /// While DesktopInput is disabled (anatomy view) held instruments are hidden, like the graspers.
    /// </summary>
    [DefaultExecutionOrder(50)] // after DesktopInput.Update, before InstrumentBase.LateUpdate
    public class InstrumentRack : MonoBehaviour
    {
        public class Entry
        {
            public readonly string ToolId;
            public readonly KeyCode Key;
            public readonly Func<GameObject, InstrumentBase> Create;
            public readonly Color Color;
            public Entry(string toolId, KeyCode key, Func<GameObject, InstrumentBase> create, Color color)
            {
                ToolId = toolId; Key = key; Create = create; Color = color;
            }
        }

        /// <summary>One line per instrument. Keys must not clash with unity/README.md controls.</summary>
        public static readonly List<Entry> Registry = new List<Entry>
        {
            new Entry(Ids.Hook, KeyCode.H, go => go.AddComponent<Hook>(), new Color(0.85f, 0.85f, 0.90f)),
            new Entry(Ids.Scissors, KeyCode.X, go => go.AddComponent<Scissors>(), new Color(0.70f, 0.85f, 0.75f)),
        };

        public const KeyCode GrasperKey = KeyCode.G;

        public static InstrumentRack Instance;

        /// <summary>Reachable volume for instrument tips, world meters. Defaults match DesktopInput.</summary>
        public Vector3 Min = new Vector3(-0.09f, -0.004f, -0.06f);
        public Vector3 Max = new Vector3(0.09f, 0.10f, 0.06f);

        class Hand
        {
            public Grasper Grasper;
            public InstrumentBase Held;
            public Vector3 Park;
        }

        readonly List<Hand> _hands = new List<Hand>();
        readonly Dictionary<string, InstrumentBase> _instruments = new Dictionary<string, InstrumentBase>();
        TelemetryHub _hub;
        DesktopInput _input;
        PegTransferSceneBuilder _board;
        bool _ready;
        string _note;
        float _noteUntil;
        GUIStyle _label;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Instance != null) return;
            if (RepoPaths.HasFlag("-noBootstrap")) return;
            var go = new GameObject("InstrumentRack");
            go.AddComponent<InstrumentRack>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        /// <summary>The instrument for a tool ID, or null (also null before the rack is ready).</summary>
        public InstrumentBase Get(string toolId)
        {
            InstrumentBase inst;
            return toolId != null && _instruments.TryGetValue(toolId, out inst) ? inst : null;
        }

        /// <summary>What the hand of this grasper holds: an instrument, or null for the grasper itself.</summary>
        public InstrumentBase HeldBy(Grasper grasper)
        {
            Hand h = FindHand(grasper);
            return h != null ? h.Held : null;
        }

        /// <summary>
        /// Gives the hand of this grasper the instrument with that tool ID, or the grasper back when
        /// toolId is null or the grasper's own ID. False when refused (reason is shown on screen).
        /// </summary>
        public bool Equip(Grasper grasper, string toolId)
        {
            Hand hand = FindHand(grasper);
            if (!_ready || hand == null) return false;

            InstrumentBase want = null;
            if (toolId != null && toolId != grasper.ToolId)
            {
                want = Get(toolId);
                if (want == null) return Refuse("no instrument '" + toolId + "' in the rack");
            }
            if (want == hand.Held) return true;

            if (want != null)
            {
                for (int i = 0; i < _hands.Count; i++)
                    if (_hands[i] != hand && _hands[i].Held == want)
                        return Refuse("the other hand holds the " + want.DisplayName);
                if (hand.Held == null && grasper.Held != null)
                    return Refuse("put the object down before changing instrument");
            }

            // Where the tip is now.
            Vector3 tip = hand.Held != null ? hand.Held.TargetPosition : grasper.TargetPosition;

            if (hand.Held != null)
            {
                _hub.UnregisterTool(hand.Held);
                hand.Held.ResetTool();
                hand.Held.SetVisible(false);
                hand.Held = null;
            }

            if (want == null)
            {
                grasper.TargetPosition = tip;
                if (grasper.Closed && grasper.Held == null) grasper.SetClosed(false);
                grasper.SetVisible(InputLive());
                _hub.RegisterTool(grasper);
            }
            else
            {
                if (grasper.Closed && grasper.Held == null) grasper.SetClosed(false);
                _hub.UnregisterTool(grasper);
                grasper.SetVisible(false);
                grasper.TargetPosition = hand.Park;

                want.Pivot = grasper.Pivot;
                want.ResetTool();
                want.TargetPosition = tip;
                want.IsActive = grasper.IsActive;
                want.SetVisible(InputLive());
                _hub.RegisterTool(want);
                hand.Held = want;
            }
            return true;
        }

        bool Refuse(string why)
        {
            _note = why;
            _noteUntil = Time.unscaledTime + 3f;
            return false;
        }

        Hand FindHand(Grasper grasper)
        {
            if (grasper == null) return null;
            for (int i = 0; i < _hands.Count; i++) if (_hands[i].Grasper == grasper) return _hands[i];
            return null;
        }

        bool InputLive() { return _input != null && _input.isActiveAndEnabled; }

        bool TryGetReady()
        {
            _hub = TelemetryHub.Instance;
            if (_hub == null) return false;
            Grasper[] graspers = FindObjectsByType<Grasper>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (graspers.Length == 0) return false;
            for (int i = 0; i < graspers.Length; i++)
                if (string.IsNullOrEmpty(graspers[i].ToolId)) return false; // Init has not run yet

            DesktopInput[] inputs = FindObjectsByType<DesktopInput>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _input = inputs.Length > 0 ? inputs[0] : null;
            PegTransferSceneBuilder[] boards = FindObjectsByType<PegTransferSceneBuilder>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _board = boards.Length > 0 ? boards[0] : null;

            _hands.Clear();
            for (int i = 0; i < graspers.Length; i++)
            {
                Grasper g = graspers[i];
                // Inside DesktopInput's reach box with room on every side, above anything on the board.
                float side = g.ToolId == Ids.GrasperL ? -1f : 1f;
                _hands.Add(new Hand { Grasper = g, Park = new Vector3(side * 0.05f, 0.07f, 0f) });
            }

            for (int i = 0; i < Registry.Count; i++)
            {
                Entry e = Registry[i];
                if (_instruments.ContainsKey(e.ToolId)) continue;
                if (!Ids.IsValidTool(e.ToolId))
                {
                    Debug.LogError("[InstrumentRack] tool ID not in AGENTS.md 2.3, instrument skipped: " + e.ToolId);
                    continue;
                }
                var go = new GameObject(e.ToolId);
                InstrumentBase inst = e.Create(go);
                if (inst == null || inst.ToolId != e.ToolId)
                {
                    Debug.LogError("[InstrumentRack] registry entry '" + e.ToolId + "' created a different tool; skipped.");
                    Destroy(go);
                    continue;
                }
                inst.Init(graspers[0].Pivot, graspers[0].Home, e.Color);
                inst.SetVisible(false);
                _instruments[e.ToolId] = inst;
            }
            return true;
        }

        static bool PointerOverUi()
        {
            EventSystem es = EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }

        void Update()
        {
            if (!_ready)
            {
                _ready = TryGetReady();
                if (!_ready) return;
            }
            if (_hub == null || TelemetryHub.Instance != _hub) { _ready = false; return; } // scene was rebuilt

            bool live = InputLive();
            bool boardShown = _board != null && _board.gameObject.activeInHierarchy;

            Hand active = null;
            for (int i = 0; i < _hands.Count; i++)
                if (_hands[i].Grasper != null && _hands[i].Grasper.IsActive) active = _hands[i];

            if (live && active != null)
            {
                if (Input.GetKeyDown(GrasperKey)) Equip(active.Grasper, null);
                for (int i = 0; i < Registry.Count; i++)
                    if (Input.GetKeyDown(Registry[i].Key)) Equip(active.Grasper, Registry[i].ToolId);
            }

            for (int i = 0; i < _hands.Count; i++)
            {
                Hand hand = _hands[i];
                InstrumentBase inst = hand.Held;
                Grasper g = hand.Grasper;
                if (inst == null || g == null) continue;

                // Something else (CaseView, a restart) showed the swapped-out grasper again.
                if (g.gameObject.activeSelf) g.SetVisible(false);

                inst.ShadowOnBoard = boardShown;
                if (inst.Visible != live) inst.SetVisible(live);
                if (!live) continue;

                if (g.TargetPosition == g.Home && hand.Park != g.Home)
                {
                    inst.ResetTool(); // the task reset its tools (R)
                }
                else
                {
                    Vector3 p = inst.TargetPosition + (g.TargetPosition - hand.Park);
                    p.x = Mathf.Clamp(p.x, Min.x, Max.x);
                    p.y = Mathf.Clamp(p.y, Min.y, Max.y);
                    p.z = Mathf.Clamp(p.z, Min.z, Max.z);
                    inst.TargetPosition = p;
                }
                g.TargetPosition = hand.Park;

                inst.Pivot = g.Pivot;
                inst.IsActive = g.IsActive;
                if (hand == active)
                {
                    bool overUi = PointerOverUi();
                    if ((Input.GetMouseButtonDown(0) && !overUi) || Input.GetKeyDown(KeyCode.Space)) inst.Press();
                    inst.ActionHeld = (Input.GetMouseButton(0) && !overUi) || Input.GetKey(KeyCode.Space);
                }
                else
                {
                    inst.ActionHeld = false;
                }
            }
        }

        void OnGUI()
        {
            if (!_ready || !InputLive()) return;
            if (_label == null) { _label = new GUIStyle(GUI.skin.label); _label.wordWrap = true; }

            Hand active = null;
            for (int i = 0; i < _hands.Count; i++)
                if (_hands[i].Grasper != null && _hands[i].Grasper.IsActive) active = _hands[i];

            string keys = "G: grasper";
            for (int i = 0; i < Registry.Count; i++)
            {
                InstrumentBase inst = Get(Registry[i].ToolId);
                if (inst != null) keys += "   " + Registry[i].Key + ": " + inst.DisplayName;
            }
            string line = "Instrument (active hand)  " + keys;
            if (active != null && active.Held != null)
                line += "\nHolding " + active.Held.DisplayName + "   " + active.Held.ActionHelp
                      + (active.Held.Contact != null ? "   touching: " + active.Held.Contact : "");
            if (_note != null && Time.unscaledTime < _noteUntil) line += "\n" + _note;

            // Left edge, mid height: DesktopInput owns the top-left, the overlay the other areas.
            GUI.Label(new Rect(10f, Screen.height * 0.5f, Mathf.Max(380f, Screen.width * 0.5f - 230f), 70f), line, _label);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
