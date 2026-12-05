Shader "NYCH/TissueBenchSurface" {
Properties { _Color("Tint", Color) = (1,1,1,1) }
SubShader { Tags { "RenderType"="Opaque" "Queue"="Geometry" } Cull Off
Pass { CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct app {float4 vertex:POSITION; float3 normal:NORMAL; fixed4 color:COLOR;};
struct v2f{float4 pos:SV_POSITION; float3 n:TEXCOORD0; fixed4 color:COLOR;}; fixed4 _Color;
v2f vert(app v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.n=UnityObjectToWorldNormal(v.normal);o.color=v.color;return o;}
fixed4 frag(v2f i):SV_Target{float n2=dot(i.n,i.n);float light=n2>0.001?(.60+.40*abs(dot(i.n*rsqrt(max(.001,n2)),normalize(float3(-.3,.5,-.85))))):1.;return fixed4(_Color.rgb*i.color.rgb*light,1);}
ENDCG } } }
