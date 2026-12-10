Shader "MMS/RunoffGlass" {
Properties { _Mask("Coating coverage",2D)="white" {}  _Coat("Coating",Float)=0 _Wet("Wetness",Float)=1 _Sea("Waterline",Float)=-100000 _Top("Wet ceiling",Float)=100000 }
SubShader {
 Tags { "Queue"="Transparent+16" "RenderType"="Transparent" }
 GrabPass { "_MMSRunoffScene" }
 Pass {
 ZWrite Off Offset -1,-1
 Blend SrcAlpha OneMinusSrcAlpha
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 #include "Lighting.cginc"
 sampler2D _MMSRunoffScene,_Mask; float4 _Mask_ST;
 float _Wet,_Coat,_Sea,_Top;
 struct A {float4 vertex:POSITION;float3 normal:NORMAL;float4 color:COLOR;float2 uv:TEXCOORD0;};
 struct V {float4 pos:SV_POSITION; float4 grab:TEXCOORD0; float3 world:TEXCOORD1;float3 n:TEXCOORD2; float4 color:COLOR;float2 uv:TEXCOORD3;};
 V vert(A v){V o;o.pos=UnityObjectToClipPos(v.vertex);o.grab=ComputeGrabScreenPos(o.pos);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.n=UnityObjectToWorldNormal(v.normal);o.color=v.color;o.uv=TRANSFORM_TEX(v.uv,_Mask);return o;}
 fixed4 frag(V i):SV_Target {
 clip(i.world.y-_Sea);
 float coverage=1;
 if(_Coat>.5){clip(_Top-i.world.y);coverage=tex2D(_Mask,i.uv).a;clip(coverage-.03); }
 float3 n=normalize(i.n),v=normalize(_WorldSpaceCameraPos-i.world);
 float facing=saturate(dot(n,v));
 float fres=.0204+.9796*pow(1-facing,5);
 float wet=_Coat>.5?_Wet*coverage:i.color.a;
 float thickness=_Coat>.5?.00018:i.color.r*.02;
 float2 offset=mul((float3x3)UNITY_MATRIX_V,n).xy*thickness*1.25/max(.15,i.grab.w);
 fixed3 scene=tex2D(_MMSRunoffScene,i.grab.xy/i.grab.w+offset).rgb;
 half4 env=UNITY_SAMPLE_TEXCUBE(unity_SpecCube0,reflect(-v,n));
 half3 reflection=DecodeHDR(env,unity_SpecCube0_HDR);
 float3 reflected=reflect(-v,n);
 reflection=max(reflection,ShadeSH9(float4(reflected,1)).rgb*.7);
 float3 l=normalize(UnityWorldSpaceLightDir(i.world));
 float nh=saturate(dot(n,normalize(l+v)));
 float shine=pow(nh,72)*1.4+pow(nh,12)*.12;
 return float4(lerp(scene*lerp(.79,.99,saturate(thickness*400)),reflection,fres)+_LightColor0.rgb*shine,wet);
 }
 ENDCG
 }
}
}
