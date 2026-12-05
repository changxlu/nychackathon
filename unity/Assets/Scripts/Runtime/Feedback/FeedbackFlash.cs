// Edge flash for feedback cues (unity/docs/feedback.md, "FeedbackFlash.cs"). Training only, not for clinical use.
using System;
using UnityEngine;

namespace SurgSim.Feedback
{
    /// <summary>
    /// Four thin bars along the screen edges, fading out over the cue's duration. Never covers the centre of the
    /// view or the instrument tips (Contract 4 overlay rule), draws no controls and consumes no input.
    /// Rate-limited: at most one accepted flash per max(minIntervalS, FeedbackConfig.MinFlashIntervalFloorS).
    /// </summary>
    public sealed class FeedbackFlash : MonoBehaviour
    {
        const float ThicknessFraction = 0.03f; // of the smaller screen side

        double _start = double.NegativeInfinity; // unscaled time the last accepted flash started
        double _duration;
        Color _color;
        bool _active;

        public int FlashesShown { get; private set; }

        /// <summary>Ignored if the last accepted flash started less than the minimum interval ago (unscaled time).</summary>
        public void Show(FlashSpec spec, double minIntervalS)
        {
            if (spec == null) return;
            try
            {
                double interval = minIntervalS > FeedbackConfig.MinFlashIntervalFloorS ? minIntervalS : FeedbackConfig.MinFlashIntervalFloorS;
                double now = Time.unscaledTimeAsDouble;
                if (now - _start < interval) return;

                _start = now;
                _duration = Clamp(spec.DurationS, 0.05, 1.0);
                _color = new Color((float)Clamp(spec.R, 0, 1), (float)Clamp(spec.G, 0, 1),
                                   (float)Clamp(spec.B, 0, 1), (float)Clamp(spec.A, 0, 1));
                _active = true;
                FlashesShown++;
            }
            catch (Exception e)
            {
                _active = false;
                Debug.LogWarning("[Feedback] flash failed: " + e.Message);
            }
        }

        void Awake()
        {
            useGUILayout = false; // no GUILayout calls here: skip the layout pass
        }

        void OnGUI()
        {
            if (!_active) return;
            try
            {
                if (Event.current == null || Event.current.type != EventType.Repaint) return;

                double elapsed = Time.unscaledTimeAsDouble - _start;
                if (!(elapsed >= 0) || elapsed >= _duration)
                {
                    _active = false;
                    return;
                }

                float w = Screen.width, h = Screen.height;
                float t = Mathf.Max(1f, Mathf.Round(ThicknessFraction * Mathf.Min(w, h)));
                Color c = _color;
                c.a = _color.a * (float)(1.0 - elapsed / _duration);

                Color saved = GUI.color;
                GUI.color = c;
                Texture2D tex = Texture2D.whiteTexture;
                GUI.DrawTexture(new Rect(0f, 0f, w, t), tex);              // top
                GUI.DrawTexture(new Rect(0f, h - t, w, t), tex);           // bottom
                GUI.DrawTexture(new Rect(0f, t, t, h - 2f * t), tex);      // left
                GUI.DrawTexture(new Rect(w - t, t, t, h - 2f * t), tex);   // right
                GUI.color = saved;
            }
            catch (Exception e)
            {
                _active = false;
                Debug.LogWarning("[Feedback] flash draw failed: " + e.Message);
            }
        }

        static double Clamp(double v, double lo, double hi)
        {
            if (!(v >= lo)) return lo; // NaN -> lo
            return v > hi ? hi : v;
        }
    }
}
