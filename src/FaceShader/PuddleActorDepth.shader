Shader "Hidden/MMS/PuddleActorDepth"
{
 Properties { _ActorAlpha("Alpha",2D)="white"{} _ActorCutoff("Cutoff",Float)=0 _ActorOpacity("Opacity",Float)=1 _ActorCull("Cull",Float)=2 }
 SubShader { Pass {
  ZTest LEqual ZWrite On Cull [_ActorCull] ColorMask R
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _ActorAlpha;
  float4 _ActorAlpha_ST;
  float _ActorCutoff,_ActorOpacity;
  struct Input {float4 vertex:POSITION;float2 uv:TEXCOORD0;};
  struct Output {float4 position:SV_POSITION;float2 uv:TEXCOORD0;float depth:TEXCOORD1;};
  Output vert(Input v) {Output o;o.position=UnityObjectToClipPos(v.vertex);o.uv=TRANSFORM_TEX(v.uv,_ActorAlpha);o.depth=-UnityObjectToViewPos(v.vertex).z;return o;}
  float frag(Output i):SV_Target {clip(tex2D(_ActorAlpha,i.uv).a*_ActorOpacity-_ActorCutoff);return i.depth;}
  ENDCG
 } } Fallback Off
}
