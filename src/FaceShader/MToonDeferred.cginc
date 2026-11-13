// Preserve native MToon shading while supplying the depth and G-buffers
// required by Subnautica's deferred/underwater composition.
#include "Lighting.cginc"
// Deferred lights are applied through the G-buffer, not stale forward uniforms.
#define _LightColor0 half4(0,0,0,0)
#include "./MToonSM3.cginc"
#include "UnityGBuffer.cginc"
void frag_mms_deferred(v2f i,out half4 g0:SV_Target0,out half4 g1:SV_Target1,
                       out half4 g2:SV_Target2,out half4 emission:SV_Target3)
{
#ifdef _ALPHABLEND_ON
    clip(-1); // Authored transparent materials keep the original forward path.
#endif
    half4 color=frag_forward(i);
    float2 uv=TRANSFORM_TEX(i.uv0,_MainTex);
    float time=tex2D(_UvAnimMaskTexture,uv).r*_Time.y;
    uv+=float2(_UvAnimScrollX,_UvAnimScrollY)*time;
    float angle=_UvAnimRotation*6.28318530718*time;
    uv=mul(float2x2(cos(angle),-sin(angle),sin(angle),cos(angle)),uv-.5)+.5;
    half3 normal=half3(i.tspace0.z,i.tspace1.z,i.tspace2.z);
#ifdef _NORMALMAP
    half3 n=UnpackScaleNormal(tex2D(_BumpMap,uv),_BumpScale);
    normal=half3(dot(i.tspace0,n),dot(i.tspace1,n),dot(i.tspace2,n));
#endif
    normal=normalize(normal);
    normal*=step(0,dot(_WorldSpaceCameraPos.xyz-i.posWorld.xyz,normal))*2-1;
    normal*=lerp(1,-1,i.isOutline);
    UnityStandardData data;
    data.diffuseColor=lerp(_Color.rgb*tex2D(_MainTex,uv).rgb,half3(0,0,0),i.isOutline);
    data.specularColor=0;data.smoothness=0;
    data.occlusion=1;data.normalWorld=normal;
    UnityStandardDataToGbuffer(data,g0,g1,g2);
#ifndef UNITY_HDR_ON
    color.rgb=exp2(-color.rgb);
#endif
    emission=half4(color.rgb,1);
}
