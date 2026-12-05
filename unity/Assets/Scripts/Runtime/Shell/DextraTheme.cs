using System;
using UnityEngine;

namespace SurgSim.Shell
{
    /// <summary>
    /// Dextra design tokens (spec section 2). Colours, radii, fill alphas, type sizes and motion timings.
    /// Peach marks labels, kind tags and the current step. Teal marks clickable things only.
    /// </summary>
    public static class DextraTheme
    {
        // ------------------------------------------------------------------ colours
        public static readonly Color Bg = new Color32(0x0C, 0x17, 0x28, 0xFF);
        public static readonly Color BgDeep = new Color32(0x08, 0x10, 0x1D, 0xFF);
        public static readonly Color Glow = new Color32(0x13, 0x29, 0x4B, 0xFF);
        public static readonly Color Ink = new Color32(0xEE, 0xF2, 0xF8, 0xFF);
        public static readonly Color Muted = new Color32(0xA3, 0xAF, 0xC2, 0xFF);
        public static readonly Color Peach = new Color32(0xF3, 0xB7, 0x9A, 0xFF);
        public static readonly Color Teal = new Color32(0x6B, 0xD0, 0xB8, 0xFF);

        /// <summary>The same colour with another alpha.</summary>
        public static Color A(Color c, float alpha) { c.a = alpha; return c; }

        // ------------------------------------------------------------------ radii (reference px)
        public const int RadiusModal = 24;
        public const int RadiusCard = 16;   // cards and the Dex bubble
        public const int RadiusButton = 12;
        public const int RadiusKeycap = 4;

        // ------------------------------------------------------------------ glass alphas
        public const float FillBar = 0.72f;   // bars, cards, bubble
        public const float FillModal = 0.82f; // modal panels
        public const float FillFloor = 0.65f; // never lower behind text
        public const float ShadowAlpha = 0.35f;
        public const float SheenAlpha = 0.07f;
        public const float RimAlpha = 0.14f;
        public const float TopLineAlpha = 0.24f;
        public const float DisabledAlpha = 0.35f;
        public const float DimmedAlpha = 0.35f; // element under a tool tip

        // ------------------------------------------------------------------ type sizes
        public const int SizeBody = 22;
        public const int SizeSecondary = 18;
        public const int SizeSmall = 16;
        public const int SizeTag = 14;    // Peach kind tags, keycaps; nothing smaller
        public const int SizeButton = 20;

        // ------------------------------------------------------------------ motion (unscaled seconds)
        public const float EnterSeconds = 0.25f;
        public const float ExitSeconds = 0.15f;
        public const float PressSeconds = 0.08f;
        public const float ReducedFadeSeconds = 0.1f;
        public const float EnterScaleFrom = 0.96f;
        public const float PressScale = 0.98f;

        // ------------------------------------------------------------------ fonts
        static Font sans;
        static Font serif;

        /// <summary>Unity's built-in LegacyRuntime.ttf, as OverlayRenderer uses.</summary>
        public static Font Sans
        {
            get
            {
                if (sans == null) sans = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return sans;
            }
        }

        static readonly string[] SerifNames = { "Iowan Old Style", "Palatino", "Georgia", "Times New Roman" };

        /// <summary>Screen titles only. The first installed OS serif of SerifNames, else Sans.</summary>
        public static Font Serif
        {
            get
            {
                if (serif != null) return serif;
                try
                {
                    string[] installed = Font.GetOSInstalledFontNames();
                    bool any = false;
                    if (installed != null)
                        foreach (var want in SerifNames)
                            if (Array.IndexOf(installed, want) >= 0) { any = true; break; }
                    if (any) serif = Font.CreateDynamicFontFromOSFont(SerifNames, 40);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Shell] Serif font unavailable, using sans: " + e.Message);
                }
                if (serif == null) serif = Sans;
                return serif;
            }
        }
    }
}
