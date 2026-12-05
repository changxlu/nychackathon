// SurgSim/MoistTissue: stylised moist-tissue shading for the optional TissueLook (switch -tissueLook).
// Stylised for orientation, not a validated tissue appearance.
// Broad Blinn-Phong specular, wrap diffuse, a slight fresnel rim, and optional world-space diagonal
// stripes (_Hatch) that mark hand-modelled teaching structures.
// Lives in a Resources folder so player builds include it (TissueLook loads it with Resources.Load).
// The base colour property is _Color on purpose: OverlayHighlighter pulses _Color through
// MaterialPropertyBlocks. Do not add _BaseColor, baseColorFactor or _BaseColorFactor.
Shader "SurgSim/MoistTissue"
{
    Properties
    {
        _Color ("Base Colour", Color) = (0.78, 0.55, 0.52, 1)
        _Gloss ("Gloss (Blinn-Phong exponent)", Float) = 24
        _SpecStrength ("Specular Strength", Range(0, 1)) = 0.35
        _Wrap ("Wrap Lighting", Range(0, 1)) = 0.5
        _FresnelStrength ("Fresnel Strength", Range(0, 1)) = 0.25
        _FresnelPower ("Fresnel Power", Float) = 4
        _Hatch ("Teaching Stripe Strength", Range(0, 1)) = 0
        _HatchPeriod ("Teaching Stripe Period (m)", Float) = 0.004
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 200

        CGPROGRAM
        // Legacy custom lighting function (no _GI function needed). Forward base and forward add
        // passes are generated, so the directional key light and point/spot lights both work.
        #pragma surface surf Moist
        #pragma target 3.0

        fixed4 _Color;
        half _Gloss;
        half _SpecStrength;
        half _Wrap;
        half _FresnelStrength;
        half _FresnelPower;
        half _Hatch;
        float _HatchPeriod;

        struct Input
        {
            float3 viewDir;
            float3 worldPos;
        };

        half4 LightingMoist(SurfaceOutput s, half3 lightDir, half3 viewDir, half atten)
        {
            half3 n = normalize(s.Normal);
            half3 l = normalize(lightDir);
            half3 v = normalize(viewDir);
            half w = saturate(_Wrap);
            half diffuse = saturate((dot(n, l) + w) / (1.0h + w));
            half3 h = normalize(l + v);
            half spec = pow(saturate(dot(n, h)), max(_Gloss, 1.0h)) * saturate(_SpecStrength);
            half4 c;
            c.rgb = (s.Albedo * _LightColor0.rgb * diffuse + _LightColor0.rgb * spec) * atten;
            c.a = s.Alpha;
            return c;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            float diag = (IN.worldPos.x + IN.worldPos.y + IN.worldPos.z) / max(_HatchPeriod, 1e-4);
            half stripe = 1.0h - saturate(_Hatch) * step(0.5, frac(diag));
            o.Albedo = _Color.rgb * stripe;
            half rim = 1.0h - saturate(dot(normalize(IN.viewDir), o.Normal));
            o.Emission = _Color.rgb * saturate(_FresnelStrength) * pow(rim, max(_FresnelPower, 0.01h)) * 0.6h;
            o.Alpha = 1.0h;
        }
        ENDCG
    }

    Fallback "Legacy Shaders/Diffuse"
}
