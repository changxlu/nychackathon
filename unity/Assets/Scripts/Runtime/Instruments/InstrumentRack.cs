using System;
using System.Collections.Generic;
using SurgSim.Core;
using SurgSim.Shell;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SurgSim
{
    /// <summary>
    /// Owns the instruments that are not graspers and lets a hand swap what it holds.
    /// Desktop keys act on the active hand (the one DesktopInput moves): G = grasper, and one key
    /// per Registry entry (H = hook, X = scissors). LMB or Space is the instrument's action.
    ///
    /// Adding an instrument: one new InstrumentBase subclass file that also registers itself,
    /// without editing this file:
    ///   [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    ///   static void RegisterTool() { InstrumentRack.Register(new InstrumentRack.Entry(
    ///       Ids.ClipApplier, KeyCode.C, go => go.AddComponent&lt;ClipApplier&gt;(), color)); }
    /// Register replaces an entry with the same tool ID, so it is safe when domain reload is off.
    /// An entry added after the rack is ready is picked up on the next frame.
    ///
    /// Installs itself after scene load (not with -noBootstrap) and waits until the TelemetryHub
    /// and the graspers exist, so Bootstrap needs no change.
    ///
    /// How a swap works: the hand's grasper is hidden, unregistered from telemetry and parked at
    /// the centre of DesktopInput's reach box. DesktopInput keeps moving that parked grasper; each
    /// frame the rack takes the movement it added, applies it to the instrument and puts the
    /// grasper back on the park point. Swapping back restores it. The instrument takes its port
    /// pivot, its home and its reach box from the hand, so a scene that moves them (chole_cvs)
    /// moves the instruments too. While DesktopInput is disabled (anatomy view) held instruments
    /// are hidden, like the graspers.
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

        /// <summary>
        /// One entry per instrument. Keys must not clash with unity/README.md controls. Other files
        /// add theirs through Register, at SubsystemRegistration time or later.
        /// </summary>
        public static readonly List<Entry> Registry = new List<Entry>
        {
            new Entry(Ids.Hook, KeyCode.H, go => go.AddComponent<Hook>(), new Color(0.85f, 0.85f, 0.90f)),
            new Entry(Ids.Scissors, KeyCode.X, go => go.AddComponent<Scissors>(), new Color(0.70f, 0.85f, 0.75f)),
        };

        /// <summary>
        /// Adds an instrument to the rack, or replaces the entry that has the same tool ID (statics
        /// survive between Play sessions when domain reload is off, so a plain Add would pile up).
        /// </summary>
        public static void Register(Entry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.ToolId) || entry.Create == null) return;
            for (int i = 0; i < Registry.Count; i++)
                if (Registry[i] != null && Registry[i].ToolId == entry.ToolId) { Registry[i] = entry; return; }
            Registry.Add(entry);
        }

        public const KeyCode GrasperKey = KeyCode.G;

        public static InstrumentRack Instance;

        /// <summary>
        /// Reachable volume for instrument tips, world meters. Only used when there is no DesktopInput;
        /// with one, the instruments use its Min and Max, which a task scene may move.
        /// </summary>
        public Vector3 Min = DesktopInput.DefaultMin;
        public Vector3 Max = DesktopInput.DefaultMax;

        /// <summary>
        /// Show "touching: &lt;structure&gt;" for the held instrument. A task turns it off in assessed
        /// mode, where naming the structure under the tip would be a hint (Contract 4).
        /// </summary>
        public bool ShowContactName = true;

        /// <summary>True once the hub and the graspers were found and the instruments exist.</summary>
        public bool Ready { get { return _ready; } }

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
        int _registrySeen;   // Registry.Count when the instruments were last created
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
                if (hand.Held == null && grasper.HeldStructure != null)
                    return Refuse("let go of the tissue before changing instrument");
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
                hand.Park = ParkPoint();
                grasper.TargetPosition = hand.Park;

                want.Pivot = grasper.Pivot;
                want.Home = grasper.Home;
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

        Vector3 ReachMin { get { return _input != null ? _input.Min : Min; } }
        Vector3 ReachMax { get { return _input != null ? _input.Max : Max; } }

        // Where a swapped-out grasper waits: the centre of the reach box, so DesktopInput's clamp
        // never moves it and the movement read back from it is the input's alone. It is hidden and
        // cannot bite there (Grasper.SetClosed, DesktopInput).
        Vector3 ParkPoint() { return (ReachMin + ReachMax) * 0.5f; }

        /// <summary>
        /// Puts every held instrument back on its hand's home, idle, with the hand's pivot. A task
        /// calls this on restart, after it reset the graspers and whenever it moved pivots or homes.
        /// </summary>
        public void ResetHeld()
        {
            for (int i = 0; i < _hands.Count; i++)
            {
                Hand hand = _hands[i];
                if (hand.Held == null || hand.Grasper == null) continue;
                hand.Held.Pivot = hand.Grasper.Pivot;
                hand.Held.Home = hand.Grasper.Home;
                hand.Held.ResetTool();
                hand.Park = ParkPoint();
                hand.Grasper.TargetPosition = hand.Park;
            }
        }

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
                _hands.Add(new Hand { Grasper = graspers[i], Park = ParkPoint() });

            CreateInstruments();
            return true;
        }

        // One instrument per Registry entry that has none yet. Runs again when the Registry grew.
        void CreateInstruments()
        {
            _registrySeen = Registry.Count;
            if (_hands.Count == 0 || _hands[0].Grasper == null) return;
            Grasper first = _hands[0].Grasper;
            for (int i = 0; i < Registry.Count; i++)
            {
                Entry e = Registry[i];
                if (e == null || e.Create == null || string.IsNullOrEmpty(e.ToolId)) continue;
                if (_instruments.ContainsKey(e.ToolId)) continue;
                if (!Ids.IsValidTool(e.ToolId))
                {
                    Debug.LogError("[InstrumentRack] tool ID not in AGENTS.md 2.3, instrument skipped: " + e.ToolId);
                    continue;
                }
                if (e.Key == GrasperKey || KeyTakenBefore(i))
                    Debug.LogError("[InstrumentRack] key " + e.Key + " of '" + e.ToolId + "' is already used by another instrument.");
                var go = new GameObject(e.ToolId);
                InstrumentBase inst = e.Create(go);
                if (inst == null || inst.ToolId != e.ToolId)
                {
                    Debug.LogError("[InstrumentRack] registry entry '" + e.ToolId + "' created a different tool; skipped.");
                    Destroy(go);
                    continue;
                }
                // Pivot and home are replaced by the hand's when the instrument is equipped.
                inst.Init(first.Pivot, first.Home, e.Color);
                inst.SetVisible(false);
                _instruments[e.ToolId] = inst;
            }
        }

        static bool KeyTakenBefore(int index)
        {
            for (int i = 0; i < index; i++)
                if (Registry[i] != null && Registry[i].Key == Registry[index].Key && Registry[i].ToolId != Registry[index].ToolId) return true;
            return false;
        }

        // First entry for its tool ID (a plain Registry.Add from another file may have doubled one).
        static bool IsFirstEntry(int index)
        {
            for (int i = 0; i < index; i++)
                if (Registry[i] != null && Registry[index] != null && Registry[i].ToolId == Registry[index].ToolId) return false;
            return Registry[index] != null;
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
            if (_registrySeen != Registry.Count) CreateInstruments(); // another file registered an instrument

            bool live = InputLive();
            bool boardShown = _board != null && _board.gameObject.activeInHierarchy;

            Hand active = null;
            for (int i = 0; i < _hands.Count; i++)
                if (_hands[i].Grasper != null && _hands[i].Grasper.IsActive) active = _hands[i];

            // A shell screen (Home, menu, debrief, controls, a confirm) has the keyboard and mouse: no hotkeys, no action.
            bool blocked = ShellState.BlockWorldInput;

            if (live && active != null && !blocked)
            {
                if (Input.GetKeyDown(GrasperKey)) Equip(active.Grasper, null);
                for (int i = 0; i < Registry.Count; i++)
                    if (IsFirstEntry(i) && Input.GetKeyDown(Registry[i].Key)) Equip(active.Grasper, Registry[i].ToolId);
            }

            Vector3 min = ReachMin, max = ReachMax;
            Vector3 park = ParkPoint();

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

                inst.Pivot = g.Pivot;
                inst.Home = g.Home;
                if (park != hand.Park)
                {
                    // The reach box moved (a task scene changed the workspace): park again. What
                    // DesktopInput did to the parked grasper this frame was its clamp, not movement.
                    hand.Park = park;
                    inst.TargetPosition = ClampToReach(inst.TargetPosition, min, max);
                }
                else if (g.TargetPosition == g.Home && hand.Park != g.Home)
                {
                    inst.ResetTool(); // the peg task reset its tools (R); other tasks call ResetHeld
                }
                else
                {
                    inst.TargetPosition = ClampToReach(inst.TargetPosition + (g.TargetPosition - hand.Park), min, max);
                }
                g.TargetPosition = hand.Park;

                inst.IsActive = g.IsActive;
                if (hand == active && !blocked)
                {
                    bool overUi = PointerOverUi();
                    if ((Input.GetMouseButtonDown(0) && !overUi) || Input.GetKeyDown(KeyCode.Space)) inst.Act();
                    inst.ActionHeld = (Input.GetMouseButton(0) && !overUi) || Input.GetKey(KeyCode.Space);
                }
                else
                {
                    inst.ActionHeld = false;
                }
            }
        }

        static Vector3 ClampToReach(Vector3 p, Vector3 min, Vector3 max)
        {
            p.x = Mathf.Clamp(p.x, min.x, max.x);
            p.y = Mathf.Clamp(p.y, min.y, max.y);
            p.z = Mathf.Clamp(p.z, min.z, max.z);
            return p;
        }

        void OnGUI()
        {
            if (!_ready || !InputLive() || DesktopInput.LegacyGuiHidden) return;
            if (_label == null) { _label = new GUIStyle(GUI.skin.label); _label.wordWrap = true; }

            Hand active = null;
            for (int i = 0; i < _hands.Count; i++)
                if (_hands[i].Grasper != null && _hands[i].Grasper.IsActive) active = _hands[i];

            string keys = "G: grasper";
            for (int i = 0; i < Registry.Count; i++)
            {
                if (!IsFirstEntry(i)) continue;
                InstrumentBase inst = Get(Registry[i].ToolId);
                if (inst != null) keys += "   " + Registry[i].Key + ": " + inst.DisplayName;
            }
            string line = "Instrument (active hand)  " + keys;
            if (active != null && active.Held != null)
                line += "\nHolding " + active.Held.DisplayName + "   " + active.Held.ActionHelp
                      + (ShowContactName && active.Held.Contact != null ? "   touching: " + active.Held.Contact : "");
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
