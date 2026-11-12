Shader "MMS/FlatFace"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} _MMSFaceTint ("Tint", Color) = (1,1,1,1) _Cull ("Cull", Float) = 2 _SrcBlend ("Source", Float)=1 _DstBlend ("Destination", Float)=0 _ZWrite ("Depth", Float)=1 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            ZWrite [_ZWrite] ZTest LEqual Cull [_Cull] Blend [_SrcBlend] [_DstBlend]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; fixed4 _MMSFaceTint;
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct Output { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; };
            Output vert(Input input)
            {
                Output output;
                output.vertex=UnityObjectToClipPos(input.vertex);
                output.uv=TRANSFORM_TEX(input.uv,_MainTex);
                return output;
            }
            fixed4 frag(Output input):SV_Target
            {
                return tex2D(_MainTex,input.uv)*_MMSFaceTint;
            }
            ENDCG
        }
    }
    Fallback Off
}
