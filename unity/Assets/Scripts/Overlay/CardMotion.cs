using UnityEngine;

namespace SurgSim.Overlay
{
    /// <summary>Where a card is in its life. Gone means the exit has finished and the card can be destroyed.</summary>
    public enum CardPhase { Entering, Shown, Exiting, Gone }

    /// <summary>
    /// One card's enter / exit animation (hologram card spec, sections 3 to 5).
    /// Times are Time.unscaledTime seconds passed in by the caller, so cards still animate while a
    /// "pause":true command has frozen the task. Pure maths: no Unity objects, Evaluate allocates nothing.
    ///
    /// Edge cases, all deliberate:
    ///  - Evaluate before the start time returns the start values (alpha 0 and the start scale for an
    ///    entrance, the values at the moment Exit was called for an exit). Time never runs backwards.
    ///  - Exit during Entering starts from the alpha and scale the card has at that moment, so nothing
    ///    jumps. It still takes the full exit time.
    ///  - Exit while Exiting or Gone does nothing (the first exit keeps running, a finished one stays Gone).
    ///  - Enter at any phase, Exiting and Gone included, restarts from alpha 0: a dock change is a fresh
    ///    entrance at the new place, never a slide and never a resumed fade.
    ///  - Scale never goes above 1 (no overshoot). Every returned value is clamped to 0..1 alpha and at most 1 scale.
    ///  - Reduced motion: the entrance keeps scale 1 and the exit keeps the scale the card already has
    ///    (1 unless the switch was turned on mid-entrance), and both fades take ReducedFadeSeconds.
    ///    The flag is read when a fade starts; flipping it mid-fade leaves that fade as it began.
    /// </summary>
    public sealed class CardMotion
    {
        public const float EnterSeconds = 0.25f, ExitSeconds = 0.15f, ReducedFadeSeconds = 0.1f;
        public const float EnterScaleFrom = 0.92f, ExitScaleTo = 0.97f;

        public CardPhase Phase { get; private set; }

        const float EndTolerance = 1e-4f; // seconds

        // The running tween: from (alpha, scale) at startTime to (alpha, scale) at startTime + duration.
        // Shown and Gone hold from == to, so Sample returns a constant for them.
        float startTime;
        float duration;
        float fromAlpha, fromScale;
        float toAlpha, toScale;

        CardMotion() { }

        /// <summary>New card: alpha 0 to 1 and scale 0.92 to 1 over 0.25 s, ease-out cubic. Reduced: scale stays 1, 0.1 s fade.</summary>
        public static CardMotion StartEntering(float now, bool reduced)
        {
            var m = new CardMotion();
            m.Enter(now, reduced);
            return m;
        }

        /// <summary>Fully visible at scale 1 with no fade: a same-id replacement, which must not blink.</summary>
        public static CardMotion StartShown()
        {
            var m = new CardMotion();
            m.Hold(CardPhase.Shown, 1f, 1f);
            return m;
        }

        /// <summary>
        /// Fresh entrance from alpha 0, whatever the phase (a dock change). During Exiting or Gone this
        /// cancels the exit and the card comes back from alpha 0, not from its half-faded alpha.
        /// </summary>
        public void Enter(float now, bool reduced)
        {
            Phase = CardPhase.Entering;
            startTime = now;
            duration = reduced ? ReducedFadeSeconds : EnterSeconds;
            fromAlpha = 0f;
            fromScale = reduced ? 1f : EnterScaleFrom;
            toAlpha = 1f;
            toScale = 1f;
        }

        /// <summary>
        /// Fade to alpha 0 and shrink to 0.97 over 0.15 s, ease-in cubic. Starts from the alpha and scale
        /// at now, so an exit during the entrance does not jump. Reduced: the scale is left as it is, 0.1 s fade.
        /// Does nothing while already Exiting or Gone.
        /// </summary>
        public void Exit(float now, bool reduced)
        {
            if (Phase == CardPhase.Exiting || Phase == CardPhase.Gone) return;

            float alpha, scale;
            Sample(now, out alpha, out scale);

            Phase = CardPhase.Exiting;
            // Exit called "before" an entrance began (now < startTime) would otherwise put the exit's
            // start in the past of the entrance; anchoring it at the later time keeps both monotonic.
            startTime = Mathf.Max(now, startTime);
            duration = reduced ? ReducedFadeSeconds : ExitSeconds;
            fromAlpha = alpha;
            fromScale = scale;
            toAlpha = 0f;
            // An exit that interrupts an entrance below 0.97 eases up to 0.97 while it fades: at most
            // 0.05, and the card is mostly transparent by then. Never above 1 either way.
            toScale = reduced ? scale : ExitScaleTo;
        }

        /// <summary>
        /// Alpha (0..1) and scale (at most 1) at now. Advances Phase: Entering becomes Shown and Exiting
        /// becomes Gone once their time is up. Before the start time it returns the start values.
        /// </summary>
        public void Evaluate(float now, out float alpha, out float scale)
        {
            Sample(now, out alpha, out scale);
            if (Phase == CardPhase.Entering || Phase == CardPhase.Exiting)
            {
                // Small tolerance: in float seconds, start + duration - start can land a hair under
                // duration (11.15f - 11f < 0.15f), which would hold the end back one frame.
                if (now - startTime >= duration - EndTolerance)
                {
                    // Lock in the exact end values so later calls return constants.
                    Hold(Phase == CardPhase.Entering ? CardPhase.Shown : CardPhase.Gone, toAlpha, toScale);
                    alpha = Mathf.Clamp01(toAlpha);
                    scale = Mathf.Min(toScale, 1f);
                }
            }
        }

        /// <summary>1 - (1 - t)^3, t clamped to 0..1.</summary>
        public static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float u = 1f - t;
            return 1f - u * u * u;
        }

        /// <summary>t^3, t clamped to 0..1.</summary>
        public static float EaseInCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t;
        }

        // Value of the running tween at now, without changing Phase.
        void Sample(float now, out float alpha, out float scale)
        {
            float e;
            if (Phase == CardPhase.Shown || Phase == CardPhase.Gone)
            {
                e = 1f; // from == to; any value works
            }
            else
            {
                // now < startTime gives t < 0, clamped to 0 inside the ease: the start values.
                float t = duration > 0f ? (now - startTime) / duration : 1f;
                e = Phase == CardPhase.Entering ? EaseOutCubic(t) : EaseInCubic(t);
            }
            alpha = Mathf.Clamp01(fromAlpha + (toAlpha - fromAlpha) * e);
            scale = Mathf.Min(fromScale + (toScale - fromScale) * e, 1f);
        }

        void Hold(CardPhase phase, float alpha, float scale)
        {
            Phase = phase;
            duration = 0f;
            fromAlpha = toAlpha = alpha;
            fromScale = toScale = scale;
        }
    }

    /// <summary>
    /// Whether an anchored card sits beside its structure or docks top-right (spec section 4), with a
    /// 40-unit dead band so a structure on the edge of the view does not make the card flicker.
    /// </summary>
    public static class CardDock
    {
        public const float Hysteresis = 40f;

        /// <summary>
        /// New docked state. anchorKnown false (no anchor, unresolved, behind the camera) -> true.
        /// Docked becomes true once the anchor point is more than 40 outside the canvas rect; false again once it is
        /// more than 40 inside it; otherwise the current state is kept. canvasArea is the canvas rect in
        /// canvas-local units (origin at centre).
        ///
        /// "More than 40 outside" means outside the rect grown by 40 on every side; "more than 40 inside"
        /// means strictly inside the rect shrunk by 40 on every side (axis by axis, so the grown rect has
        /// square corners). Exactly 40 counts as neither and keeps the current state. A non-finite anchor
        /// (NaN or infinity from a degenerate projection) is treated as unknown and docks. A canvas 80 or
        /// less across has an empty inner rect, so a docked card stays docked there; the 1920 by 1080
        /// reference canvas is far from that.
        /// </summary>
        public static bool Docked(bool currentlyDocked, bool anchorKnown, Vector2 anchor, Rect canvasArea)
        {
            if (!anchorKnown) return true;
            if (!IsFinite(anchor.x) || !IsFinite(anchor.y)) return true;

            bool farOutside =
                anchor.x < canvasArea.xMin - Hysteresis || anchor.x > canvasArea.xMax + Hysteresis ||
                anchor.y < canvasArea.yMin - Hysteresis || anchor.y > canvasArea.yMax + Hysteresis;
            if (farOutside) return true;

            bool wellInside =
                anchor.x > canvasArea.xMin + Hysteresis && anchor.x < canvasArea.xMax - Hysteresis &&
                anchor.y > canvasArea.yMin + Hysteresis && anchor.y < canvasArea.yMax - Hysteresis;
            if (wellInside) return false;

            return currentlyDocked;
        }

        static bool IsFinite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }
    }
}
