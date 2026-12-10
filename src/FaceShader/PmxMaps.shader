Shader "Hidden/MMS/PmxMaps"
{
    Properties
    {
        _Packed ("Packed",2D)="white" {}
        _Metal ("Metal",2D)="white" {}
        _Rough ("Rough",2D)="white" {}
        _Smooth ("Smooth",2D)="white" {}
        _AO ("AO",2D)="white" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Packed,_Metal,_Rough,_Smooth,_AO;
            float _PackedOn,_MetalOn,_RoughOn,_SmoothOn,_AOOn,_Layout,_Metallic,_Roughness;
            float4 frag(v2f_img i):SV_Target
            {
                float metal=_Metallic,rough=_Roughness,ao=1;
                if(_PackedOn>0)
                {
                    float4 p=tex2D(_Packed,i.uv);
                    if(_Layout>1.5){metal=p.r;ao=p.b;rough=p.a;}
                    else {rough=_Layout>0?p.g:p.r;metal=_Layout>0?p.b:p.g;ao=_Layout>0?p.r:p.b;}
                }
                if(_MetalOn>0)metal=tex2D(_Metal,i.uv).r;
                if(_RoughOn>0)rough=tex2D(_Rough,i.uv).r;
                if(_SmoothOn>0)rough=1-tex2D(_Smooth,i.uv).r;
                if(_AOOn>0)ao=tex2D(_AO,i.uv).r;
                return saturate(float4(metal,ao,0,1-rough));
            }
            ENDCG
        }
    }
}
