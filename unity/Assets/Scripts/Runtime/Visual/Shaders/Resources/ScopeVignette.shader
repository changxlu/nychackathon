// Laparoscope-style circular vignette for SurgSim.Visual.ScopeView. Built-in render pipeline image
// effect: ScopeViewBlit calls Graphics.Blit(src, dst, material) from OnRenderImage on the camera.
// Stylised for orientation, not a validated scope image.
// It lives in a Resources folder so player builds include it and
// Resources.Load<Shader>("ScopeVignette") finds it. If it is missing or unsupported ScopeView logs
// once and stays off; the scene renders unchanged.
//
// Geometry (mirrored exactly by ScopeView.Darkness in C#):
//   p = ((uv.x - 0.5) * 2 * aspect, (uv.y - 0.5) * 2)   units of half the screen height
//   r = length(p)
//   d = maxDark * smoothstep(inner, outer, r)            with a guard when outer <= inner
//   out = src.rgb * (1 - d), alpha unchanged
Shader "Hidden/SurgSim/ScopeVignette"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _Inner ("Inner radius (half heights)", Float) = 1.15
        _Outer ("Outer radius (half heights)", Float) = 1.70
        _MaxDark ("Max darkness", Range(0, 1)) = 0.85
        _Aspect ("Aspect (width / height)", Float) = 1.7777778
    }
    SubShader
    {
        Pass
        {
            ZTest Always Cull Off ZWrite Off

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Inner;
            float _Outer;
            float _MaxDark;
            float _Aspect;

            fixed4 frag (v2f_img i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.uv);
                float2 p = float2((i.uv.x - 0.5) * 2.0 * _Aspect, (i.uv.y - 0.5) * 2.0);
                float r = length(p);
                float span = max(_Outer - _Inner, 1e-5);
                float t = saturate((r - _Inner) / span);
                float d = saturate(_MaxDark) * t * t * (3.0 - 2.0 * t);
                col.rgb *= (1.0 - d);
                return col;
            }
            ENDCG
        }
    }
    Fallback Off
}
