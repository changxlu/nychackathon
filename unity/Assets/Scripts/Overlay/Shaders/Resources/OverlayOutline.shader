// Inverted-hull outline for Contract 4 "highlight". Built-in render pipeline, no render feature.
// Drawn by OverlayHighlighter through Graphics.DrawMesh on top of the untouched original
// renderer: back faces are pushed out along the normal by a constant number of pixels, so only a
// rim shows around the silhouette. It lives in a Resources folder so player builds include it
// and Resources.Load<Shader>("OverlayOutline") finds it. If it is missing or unsupported the
// highlighter falls back to its colour pulse alone.
Shader "Hidden/SurgSim/OverlayOutline"
{
    Properties
    {
        _OutlineColor ("Outline colour", Color) = (1, 0.85, 0.2, 1)
        _OutlineWidth ("Outline width (pixels)", Range(0, 16)) = 4
    }
    SubShader
    {
        Tags { "Queue" = "Geometry+10" "RenderType" = "Opaque" "IgnoreProjector" = "True" }

        Pass
        {
            Name "OUTLINE"
            Cull Front
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _OutlineColor;
            float _OutlineWidth;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.pos = UnityObjectToClipPos(v.vertex);

                // Normal in view space, projected to clip xy, then made a unit direction in pixels
                // so the rim has the same thickness at any distance and aspect ratio.
                float3 viewNormal = mul((float3x3)UNITY_MATRIX_IT_MV, v.normal);
                float2 pixelDir = TransformViewToProjection(viewNormal.xy) * _ScreenParams.xy;
                pixelDir = pixelDir / max(length(pixelDir), 1e-5);
                o.pos.xy += pixelDir * (_OutlineWidth * 2.0) / _ScreenParams.xy * o.pos.w;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return _OutlineColor;
            }
            ENDCG
        }
    }
    Fallback Off
}
