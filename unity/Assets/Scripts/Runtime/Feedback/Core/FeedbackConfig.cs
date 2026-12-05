// Data model and reader for feedback.json (sound, rumble and edge flash cues). Pure C#: no UnityEngine.
// Design and binding API: unity/docs/feedback.md.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SurgSim.Feedback
{
    public enum CueClass { Neutral, Coaching }

    public enum Waveform { Sine, Triangle, Square, Noise }

    public sealed class ToneSpec
    {
        public Waveform Wave = Waveform.Sine;
        public double FreqHz = 440;      // 40..8000
        public double FreqEndHz = 0;     // 0 = no sweep, else 40..8000 (linear sweep across each pulse)
        public double DurationS = 0.08;  // 0.005..1.0, one pulse
        public double Volume = 0.3;      // 0..1
        public double AttackS = 0.005;   // 0..DurationS
        public double ReleaseS = 0.03;   // 0..DurationS
        public int Repeats = 1;          // 1..4
        public double GapS = 0.06;       // 0..0.5
    }

    public sealed class RumbleSpec
    {
        public double Amplitude = 0.3;   // 0..1
        public double DurationS = 0.05;  // 0.01..1.0
        public string Hand = "tool";     // "tool" | "both" | "left" | "right"
    }

    public sealed class FlashSpec
    {
        public double R = 1, G = 0, B = 0, A = 0.6;   // each 0..1
        public double DurationS = 0.35;               // 0.05..1.0
    }

    public sealed class CueSpec
    {
        public string Name;
        public CueClass Class = CueClass.Coaching;
        public bool Enabled = true;
        public double CooldownS = 0.15;  // 0..10, per cue and tool
        public ToneSpec Tone;            // null = silent
        public RumbleSpec Rumble;        // null = none
        public FlashSpec Flash;          // null = none
    }

    public sealed class FeedbackConfig
    {
        public const int SchemaVersion = 1;
        public const double MinFlashIntervalFloorS = 0.34;   // never more than 3 flashes in any second
        public static readonly string[] EventKeys = { "task_start", "task_end", "drop", "step_complete", "critical_contact", "clip_placed", "cut" };
        public static readonly string[] TissueKeys = { "soft", "duct", "vessel", "bone", "rigid", "default" };

        public double MasterVolume = 0.6;         // 0..1
        public double MasterRumble = 1.0;         // 0..1
        public bool FlashEnabled = true;
        public double MinFlashIntervalS = 0.5;    // clamped to >= MinFlashIntervalFloorS, <= 10
        public bool AssessedNeutral = true;
        public bool AssessedCoaching = false;
        public readonly Dictionary<string, CueSpec> Cues = new Dictionary<string, CueSpec>(StringComparer.Ordinal);
        public readonly Dictionary<string, string> EventCues = new Dictionary<string, string>(StringComparer.Ordinal);
        public readonly Dictionary<string, string> ContactCues = new Dictionary<string, string>(StringComparer.Ordinal);

        private static readonly string[] TopKeys = { "schema_version", "master_volume", "master_rumble", "flash", "assessed", "cues", "events", "contact" };
        private static readonly string[] FlashSettingsKeys = { "enabled", "min_interval_s" };
        private static readonly string[] AssessedKeys = { "neutral", "coaching" };
        private static readonly string[] CueKeys = { "class", "enabled", "cooldown_s", "tone", "rumble", "flash" };
        private static readonly string[] ToneKeys = { "wave", "freq_hz", "freq_end_hz", "duration_s", "volume", "attack_s", "release_s", "repeats", "gap_s" };
        private static readonly string[] RumbleKeys = { "amplitude", "duration_s", "hand" };
        private static readonly string[] FlashKeys = { "color", "duration_s" };
        private static readonly string[] WaveNames = { "sine", "triangle", "square", "noise" };
        private static readonly string[] ClassNames = { "neutral", "coaching" };
        private static readonly string[] HandNames = { "tool", "both", "left", "right" };

        // Same content as the shipped Resources/SurgSimFeedback/feedback.json, built in code.
        // Only the values the JSON states are set; everything else keeps the field initialisers.
        public static FeedbackConfig Defaults()
        {
            var c = new FeedbackConfig();
            c.MasterVolume = 0.6;
            c.MasterRumble = 1.0;
            c.FlashEnabled = true;
            c.MinFlashIntervalS = 0.5;
            c.AssessedNeutral = true;
            c.AssessedCoaching = false;

            c.AddCue(new CueSpec
            {
                Name = "touch_soft", Class = CueClass.Neutral, CooldownS = 0.15,
                Tone = new ToneSpec { Wave = Waveform.Sine, FreqHz = 170, DurationS = 0.06, Volume = 0.22, AttackS = 0.005, ReleaseS = 0.04 },
                Rumble = new RumbleSpec { Amplitude = 0.18, DurationS = 0.04, Hand = "tool" },
            });
            c.AddCue(new CueSpec
            {
                Name = "touch_duct", Class = CueClass.Neutral, CooldownS = 0.15,
                Tone = new ToneSpec { Wave = Waveform.Sine, FreqHz = 260, DurationS = 0.05, Volume = 0.22, AttackS = 0.005, ReleaseS = 0.035 },
                Rumble = new RumbleSpec { Amplitude = 0.22, DurationS = 0.04, Hand = "tool" },
            });
            c.AddCue(new CueSpec
            {
                Name = "touch_vessel", Class = CueClass.Neutral, CooldownS = 0.15,
                Tone = new ToneSpec { Wave = Waveform.Sine, FreqHz = 220, DurationS = 0.06, Volume = 0.22, AttackS = 0.005, ReleaseS = 0.04 },
                Rumble = new RumbleSpec { Amplitude = 0.22, DurationS = 0.05, Hand = "tool" },
            });
            c.AddCue(new CueSpec
            {
                Name = "touch_hard", Class = CueClass.Neutral, CooldownS = 0.15,
                Tone = new ToneSpec { Wave = Waveform.Triangle, FreqHz = 520, DurationS = 0.03, Volume = 0.25, AttackS = 0.002, ReleaseS = 0.02 },
                Rumble = new RumbleSpec { Amplitude = 0.35, DurationS = 0.03, Hand = "tool" },
            });
            c.AddCue(new CueSpec
            {
                Name = "clip", Class = CueClass.Neutral, CooldownS = 0.2,
                Tone = new ToneSpec { Wave = Waveform.Triangle, FreqHz = 1400, DurationS = 0.02, Volume = 0.3, AttackS = 0.001, ReleaseS = 0.012 },
                Rumble = new RumbleSpec { Amplitude = 0.6, DurationS = 0.03, Hand = "tool" },
            });
            c.AddCue(new CueSpec
            {
                Name = "cut", Class = CueClass.Neutral, CooldownS = 0.2,
                Tone = new ToneSpec { Wave = Waveform.Noise, DurationS = 0.045, Volume = 0.25, AttackS = 0.002, ReleaseS = 0.03 },
                Rumble = new RumbleSpec { Amplitude = 0.45, DurationS = 0.04, Hand = "tool" },
            });
            c.AddCue(new CueSpec
            {
                Name = "task_start", Class = CueClass.Neutral, CooldownS = 1.0,
                Tone = new ToneSpec { Wave = Waveform.Sine, FreqHz = 440, DurationS = 0.1, Volume = 0.2, AttackS = 0.01, ReleaseS = 0.06 },
            });
            c.AddCue(new CueSpec
            {
                Name = "task_end", Class = CueClass.Neutral, CooldownS = 1.0,
                Tone = new ToneSpec { Wave = Waveform.Sine, FreqHz = 660, FreqEndHz = 880, DurationS = 0.25, Volume = 0.25, AttackS = 0.01, ReleaseS = 0.1 },
                Rumble = new RumbleSpec { Amplitude = 0.3, DurationS = 0.15, Hand = "both" },
            });
            c.AddCue(new CueSpec
            {
                Name = "drop", Class = CueClass.Coaching, CooldownS = 0.3,
                Tone = new ToneSpec { Wave = Waveform.Sine, FreqHz = 330, FreqEndHz = 165, DurationS = 0.18, Volume = 0.35, AttackS = 0.005, ReleaseS = 0.08 },
                Rumble = new RumbleSpec { Amplitude = 0.5, DurationS = 0.12, Hand = "tool" },
            });
            c.AddCue(new CueSpec
            {
                Name = "step_done", Class = CueClass.Coaching, CooldownS = 0.5,
                Tone = new ToneSpec { Wave = Waveform.Sine, FreqHz = 520, FreqEndHz = 780, DurationS = 0.16, Volume = 0.25, AttackS = 0.01, ReleaseS = 0.07 },
            });
            c.AddCue(new CueSpec
            {
                Name = "critical_warning", Class = CueClass.Coaching, CooldownS = 1.0,
                Tone = new ToneSpec { Wave = Waveform.Square, FreqHz = 620, FreqEndHz = 440, DurationS = 0.13, Volume = 0.4, AttackS = 0.005, ReleaseS = 0.04, Repeats = 2, GapS = 0.07 },
                Rumble = new RumbleSpec { Amplitude = 0.9, DurationS = 0.3, Hand = "both" },
                Flash = new FlashSpec { R = 1, G = 0.15, B = 0.1, A = 0.55, DurationS = 0.4 },
            });

            c.EventCues["task_start"] = "task_start";
            c.EventCues["task_end"] = "task_end";
            c.EventCues["drop"] = "drop";
            c.EventCues["step_complete"] = "step_done";
            c.EventCues["critical_contact"] = "critical_warning";
            c.EventCues["clip_placed"] = "clip";
            c.EventCues["cut"] = "cut";

            c.ContactCues["soft"] = "touch_soft";
            c.ContactCues["duct"] = "touch_duct";
            c.ContactCues["vessel"] = "touch_vessel";
            c.ContactCues["bone"] = "touch_hard";
            c.ContactCues["rigid"] = "touch_hard";
            c.ContactCues["default"] = "touch_soft";
            return c;
        }

        private void AddCue(CueSpec cue)
        {
            Cues[cue.Name] = cue;
        }

        // Never throws, never returns null. Starts from an EMPTY config (not Defaults) and fills what the JSON gives;
        // scalar settings missing from the JSON keep the field initialisers. If the text is not a JSON object,
        // adds a problem and returns Defaults(). `problems` (may be null) gets one plain-English line per issue.
        public static FeedbackConfig Parse(string json, List<string> problems)
        {
            try
            {
                return ParseCore(json, problems);
            }
            catch (Exception e)
            {
                Report(problems, "config could not be read (internal " + e.GetType().Name + "); using the built-in defaults");
                return Defaults();
            }
        }

        // null if unmapped, cue missing or cue disabled
        public CueSpec CueForEvent(string eventKey)
        {
            if (eventKey == null) return null;
            string name;
            if (!EventCues.TryGetValue(eventKey, out name) || name == null) return null;
            CueSpec cue;
            if (!Cues.TryGetValue(name, out cue) || cue == null || !cue.Enabled) return null;
            return cue;
        }

        // The tissue's cue, else the "default" cue, else null. Null also when the chosen cue is disabled
        // (a disabled tissue cue silences that tissue; it does not fall back to "default").
        public CueSpec CueForContact(string tissueOrNull)
        {
            CueSpec cue = null;
            if (tissueOrNull != null) cue = MappedCue(ContactCues, tissueOrNull);
            if (cue == null) cue = MappedCue(ContactCues, "default");
            if (cue == null || !cue.Enabled) return null;
            return cue;
        }

        // mode "assessed" -> per class switches; anything else -> true. A null cue is never allowed.
        public bool AllowsInMode(CueSpec cue, string mode)
        {
            if (cue == null) return false;
            if (!string.Equals(mode, "assessed", StringComparison.Ordinal)) return true;
            return cue.Class == CueClass.Neutral ? AssessedNeutral : AssessedCoaching;
        }

        private CueSpec MappedCue(Dictionary<string, string> map, string key)
        {
            string name;
            if (!map.TryGetValue(key, out name) || name == null) return null;
            CueSpec cue;
            return Cues.TryGetValue(name, out cue) ? cue : null;
        }

        // ---------------------------------------------------------------- reading

        private static FeedbackConfig ParseCore(string json, List<string> problems)
        {
            if (json == null)
            {
                Report(problems, "config text is missing; using the built-in defaults");
                return Defaults();
            }
            object root;
            string error;
            if (!MiniJson.TryParse(json, out root, out error))
            {
                Report(problems, "config is not valid JSON (" + error + "); using the built-in defaults");
                return Defaults();
            }
            var o = root as Dictionary<string, object>;
            if (o == null)
            {
                Report(problems, "config is not a JSON object; using the built-in defaults");
                return Defaults();
            }

            var cfg = new FeedbackConfig();
            foreach (KeyValuePair<string, object> kv in o)
            {
                if (!Contains(TopKeys, kv.Key)) Report(problems, "unknown top-level key " + Q(kv.Key) + " (ignored)");
            }

            object raw;
            if (!o.TryGetValue("schema_version", out raw)) Report(problems, "schema_version is missing (expected 1)");
            else if (!(raw is double)) Report(problems, "schema_version should be the number 1");
            else if ((double)raw != SchemaVersion) Report(problems, "schema_version " + F((double)raw) + " is not supported (expected 1); read anyway");

            ReadNumber(o, "master_volume", "master_volume", 0, 1, ref cfg.MasterVolume, problems);
            ReadNumber(o, "master_rumble", "master_rumble", 0, 1, ref cfg.MasterRumble, problems);

            Dictionary<string, object> sub;
            if (TryGetObject(o, "flash", "flash", problems, out sub))
            {
                CheckKeys(sub, FlashSettingsKeys, "flash", problems);
                ReadBool(sub, "enabled", "flash.enabled", ref cfg.FlashEnabled, problems);
                ReadNumber(sub, "min_interval_s", "flash.min_interval_s", MinFlashIntervalFloorS, 10, ref cfg.MinFlashIntervalS, problems);
            }
            if (TryGetObject(o, "assessed", "assessed", problems, out sub))
            {
                CheckKeys(sub, AssessedKeys, "assessed", problems);
                ReadBool(sub, "neutral", "assessed.neutral", ref cfg.AssessedNeutral, problems);
                ReadBool(sub, "coaching", "assessed.coaching", ref cfg.AssessedCoaching, problems);
            }
            if (TryGetObject(o, "cues", "cues", problems, out sub))
            {
                foreach (KeyValuePair<string, object> kv in sub)
                {
                    CueSpec cue = ReadCue(kv.Key, kv.Value, problems);
                    if (cue != null) cfg.Cues[kv.Key] = cue;
                }
            }
            // Mappings are read after the cues so that every name can be checked.
            if (TryGetObject(o, "events", "events", problems, out sub))
                ReadMapping(sub, "events", EventKeys, "event", cfg.EventCues, cfg.Cues, problems);
            if (TryGetObject(o, "contact", "contact", problems, out sub))
                ReadMapping(sub, "contact", TissueKeys, "tissue", cfg.ContactCues, cfg.Cues, problems);
            return cfg;
        }

        private static CueSpec ReadCue(string name, object raw, List<string> problems)
        {
            string path = "cues." + Clean(name);
            var o = raw as Dictionary<string, object>;
            if (o == null)
            {
                Report(problems, path + " should be an object (cue ignored)");
                return null;
            }
            CheckKeys(o, CueKeys, path, problems);
            var cue = new CueSpec { Name = name };

            int index;
            if (ReadChoice(o, "class", path + ".class", ClassNames, cue.Class == CueClass.Neutral ? "neutral" : "coaching", problems, out index))
                cue.Class = index == 0 ? CueClass.Neutral : CueClass.Coaching;
            ReadBool(o, "enabled", path + ".enabled", ref cue.Enabled, problems);
            ReadNumber(o, "cooldown_s", path + ".cooldown_s", 0, 10, ref cue.CooldownS, problems);

            Dictionary<string, object> sub;
            if (TryGetObject(o, "tone", path + ".tone", problems, out sub)) cue.Tone = ReadTone(sub, path + ".tone", problems);
            if (TryGetObject(o, "rumble", path + ".rumble", problems, out sub)) cue.Rumble = ReadRumble(sub, path + ".rumble", problems);
            if (TryGetObject(o, "flash", path + ".flash", problems, out sub)) cue.Flash = ReadFlash(sub, path + ".flash", problems);

            if (cue.Tone == null && cue.Rumble == null && cue.Flash == null)
                Report(problems, path + " has no tone, rumble or flash, so it does nothing");
            return cue;
        }

        private static ToneSpec ReadTone(Dictionary<string, object> o, string path, List<string> problems)
        {
            CheckKeys(o, ToneKeys, path, problems);
            var t = new ToneSpec();
            int index;
            if (ReadChoice(o, "wave", path + ".wave", WaveNames, WaveNames[(int)t.Wave], problems, out index))
                t.Wave = (Waveform)index;
            ReadNumber(o, "freq_hz", path + ".freq_hz", 40, 8000, ref t.FreqHz, problems);
            ReadFreqEnd(o, path + ".freq_end_hz", ref t.FreqEndHz, problems);
            ReadNumber(o, "duration_s", path + ".duration_s", 0.005, 1.0, ref t.DurationS, problems);
            ReadNumber(o, "volume", path + ".volume", 0, 1, ref t.Volume, problems);
            // Attack and release are bounded by the (already validated) pulse duration.
            ReadNumber(o, "attack_s", path + ".attack_s", 0, t.DurationS, ref t.AttackS, problems);
            ReadNumber(o, "release_s", path + ".release_s", 0, t.DurationS, ref t.ReleaseS, problems);
            ReadInt(o, "repeats", path + ".repeats", 1, 4, ref t.Repeats, problems);
            ReadNumber(o, "gap_s", path + ".gap_s", 0, 0.5, ref t.GapS, problems);

            double sum = t.AttackS + t.ReleaseS;
            if (sum > t.DurationS + 1e-9)
            {
                double scale = t.DurationS / sum;
                Report(problems, path + " attack_s + release_s (" + F(sum) + ") is longer than duration_s (" + F(t.DurationS)
                    + "); both scaled down to fit");
                t.AttackS *= scale;
                t.ReleaseS *= scale;
            }
            return t;
        }

        private static RumbleSpec ReadRumble(Dictionary<string, object> o, string path, List<string> problems)
        {
            CheckKeys(o, RumbleKeys, path, problems);
            var r = new RumbleSpec();
            ReadNumber(o, "amplitude", path + ".amplitude", 0, 1, ref r.Amplitude, problems);
            ReadNumber(o, "duration_s", path + ".duration_s", 0.01, 1.0, ref r.DurationS, problems);
            int index;
            if (ReadChoice(o, "hand", path + ".hand", HandNames, r.Hand, problems, out index)) r.Hand = HandNames[index];
            return r;
        }

        private static FlashSpec ReadFlash(Dictionary<string, object> o, string path, List<string> problems)
        {
            CheckKeys(o, FlashKeys, path, problems);
            var f = new FlashSpec();
            object raw;
            if (o.TryGetValue("color", out raw))
            {
                var arr = raw as List<object>;
                bool ok = arr != null && (arr.Count == 3 || arr.Count == 4);
                if (ok)
                {
                    for (int i = 0; i < arr.Count; i++)
                    {
                        if (!(arr[i] is double)) ok = false;
                    }
                }
                if (!ok)
                {
                    Report(problems, path + ".color should be an array of 3 or 4 numbers (default colour kept)");
                }
                else
                {
                    f.R = Clamp((double)arr[0], path + ".color[0]", problems);
                    f.G = Clamp((double)arr[1], path + ".color[1]", problems);
                    f.B = Clamp((double)arr[2], path + ".color[2]", problems);
                    if (arr.Count == 4) f.A = Clamp((double)arr[3], path + ".color[3]", problems);
                }
            }
            ReadNumber(o, "duration_s", path + ".duration_s", 0.05, 1.0, ref f.DurationS, problems);
            return f;
        }

        private static void ReadMapping(Dictionary<string, object> o, string path, string[] validKeys, string keyKind,
            Dictionary<string, string> target, Dictionary<string, CueSpec> cues, List<string> problems)
        {
            foreach (KeyValuePair<string, object> kv in o)
            {
                if (!Contains(validKeys, kv.Key))
                {
                    Report(problems, path + ": unknown " + keyKind + " key " + Q(kv.Key) + " (ignored)");
                    continue;
                }
                if (kv.Value == null) continue; // explicit null: deliberately unmapped
                var name = kv.Value as string;
                if (name == null)
                {
                    Report(problems, path + "." + kv.Key + " should be a cue name (ignored)");
                    continue;
                }
                if (!cues.ContainsKey(name))
                {
                    Report(problems, path + "." + kv.Key + " names cue " + Q(name) + ", which does not exist (ignored)");
                    continue;
                }
                target[kv.Key] = name;
            }
        }

        // ---------------------------------------------------------------- field helpers

        // True when the key holds an object. Absent or JSON null: false, no problem (null means "none").
        private static bool TryGetObject(Dictionary<string, object> o, string key, string path, List<string> problems,
            out Dictionary<string, object> sub)
        {
            sub = null;
            object raw;
            if (!o.TryGetValue(key, out raw) || raw == null) return false;
            sub = raw as Dictionary<string, object>;
            if (sub == null)
            {
                Report(problems, path + " should be an object (ignored)");
                return false;
            }
            return true;
        }

        private static void ReadNumber(Dictionary<string, object> o, string key, string path, double min, double max,
            ref double field, List<string> problems)
        {
            object raw;
            if (!o.TryGetValue(key, out raw)) return;
            if (!(raw is double))
            {
                Report(problems, path + " should be a number (kept " + F(field) + ")");
                return;
            }
            double d = (double)raw;
            double c = d < min ? min : (d > max ? max : d);
            if (c != d) Report(problems, path + " " + F(d) + " is out of range " + F(min) + ".." + F(max) + " (clamped to " + F(c) + ")");
            field = c;
        }

        // 0 means no sweep; anything else must be 40..8000.
        private static void ReadFreqEnd(Dictionary<string, object> o, string path, ref double field, List<string> problems)
        {
            object raw;
            if (!o.TryGetValue("freq_end_hz", out raw)) return;
            if (!(raw is double))
            {
                Report(problems, path + " should be a number (kept " + F(field) + ")");
                return;
            }
            double d = (double)raw;
            double c = d;
            if (d < 0) c = 0;
            else if (d > 0 && d < 40) c = 40;
            else if (d > 8000) c = 8000;
            if (c != d) Report(problems, path + " " + F(d) + " is out of range (0, or 40..8000) (clamped to " + F(c) + ")");
            field = c;
        }

        private static void ReadInt(Dictionary<string, object> o, string key, string path, int min, int max,
            ref int field, List<string> problems)
        {
            object raw;
            if (!o.TryGetValue(key, out raw)) return;
            if (!(raw is double))
            {
                Report(problems, path + " should be a whole number (kept " + field.ToString(CultureInfo.InvariantCulture) + ")");
                return;
            }
            double d = (double)raw;
            double r = Math.Round(d, MidpointRounding.AwayFromZero);
            if (r != d) Report(problems, path + " " + F(d) + " should be a whole number (rounded to " + F(r) + ")");
            double c = r < min ? min : (r > max ? max : r);
            if (c != r) Report(problems, path + " " + F(r) + " is out of range " + min.ToString(CultureInfo.InvariantCulture) + ".."
                + max.ToString(CultureInfo.InvariantCulture) + " (clamped to " + F(c) + ")");
            field = (int)c;
        }

        private static void ReadBool(Dictionary<string, object> o, string key, string path, ref bool field, List<string> problems)
        {
            object raw;
            if (!o.TryGetValue(key, out raw)) return;
            if (!(raw is bool))
            {
                Report(problems, path + " should be true or false (kept " + (field ? "true" : "false") + ")");
                return;
            }
            field = (bool)raw;
        }

        // True with the index of the matched name. Wrong type or unknown name: problem, false (default kept).
        private static bool ReadChoice(Dictionary<string, object> o, string key, string path, string[] names, string current,
            List<string> problems, out int index)
        {
            index = -1;
            object raw;
            if (!o.TryGetValue(key, out raw)) return false;
            var s = raw as string;
            if (s == null)
            {
                Report(problems, path + " should be one of " + string.Join(", ", names) + " (kept " + current + ")");
                return false;
            }
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], s, StringComparison.Ordinal))
                {
                    index = i;
                    return true;
                }
            }
            Report(problems, path + " " + Q(s) + " is not one of " + string.Join(", ", names) + " (kept " + current + ")");
            return false;
        }

        private static double Clamp(double d, string path, List<string> problems)
        {
            double c = d < 0 ? 0 : (d > 1 ? 1 : d);
            if (c != d) Report(problems, path + " " + F(d) + " is out of range 0..1 (clamped to " + F(c) + ")");
            return c;
        }

        private static void CheckKeys(Dictionary<string, object> o, string[] allowed, string path, List<string> problems)
        {
            foreach (KeyValuePair<string, object> kv in o)
            {
                if (!Contains(allowed, kv.Key)) Report(problems, "unknown key " + Q(kv.Key) + " in " + path + " (ignored)");
            }
        }

        private static bool Contains(string[] values, string s)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (string.Equals(values[i], s, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static void Report(List<string> problems, string message)
        {
            if (problems != null) problems.Add(message);
        }

        private static string F(double d)
        {
            return d.ToString(CultureInfo.InvariantCulture);
        }

        private static string Q(string s)
        {
            return "\"" + Clean(s) + "\"";
        }

        // Keeps every problem on one line and short: control characters become '?', long names are cut.
        private static string Clean(string s)
        {
            if (s == null) return "";
            const int max = 64;
            var sb = new StringBuilder(s.Length < max ? s.Length : max + 3);
            for (int i = 0; i < s.Length && i < max; i++)
            {
                char c = s[i];
                sb.Append(c < ' ' || c == (char)0x7F || c == (char)0x2028 || c == (char)0x2029 ? '?' : c);
            }
            if (s.Length > max) sb.Append("...");
            return sb.ToString();
        }
    }
}
