Shader "MMS/WetPuddle" {
 Properties { [HideInInspector] _ReceiverDepthLimits("Receiver depth below and above",Vector)=(.06,.06,0,0) [HideInInspector] _WaterStencilTest("Receiver stencil test",Float)=6 [HideInInspector] _ReceiverDepthProjection("Match receiver depth",Float)=0 [HideInInspector] _ContactSurface("Receive on geometry",Float)=0 [HideInInspector] _WaterDepthTest("Depth test",Float)=8 [HideInInspector] _WaterCull("Cull",Float)=1 [HideInInspector] _WaterDepthBias("Depth bias",Float)=0 _WaterDetail("Near water detail",Float)=1 _BirthTime("Last deposited water",Float)=0 _DistanceFade("Distance fade",Range(0,1))=1 _WaterMapRect("Occupied region",Vector)=(1,1,0,0) _PreviousWaterMap("Previous water",2D)="black"{} _MapBlendStart("Map update time",Float)=0 _MapBlendDuration("Map transition",Float)=0 _WaterMap("Simulated impact water",2D)="black"{} _FlowNormal("Water distortion",2D)="bump"{} _RefractStrength("Refraction",Float)=.02 _Liquid("Liquid",Range(0,1))=1 _Depth("Water depth",Float)=.001 _Wet("Wetness",Range(0,1))=1}
 SubShader {Tags{"Queue"="Transparent+8" "RenderType"="Transparent"}
 Pass {Tags {"LightMode"="ForwardBase"} Stencil { Ref 1 ReadMask 1 WriteMask 0 Comp [_WaterStencilTest] Pass Keep } Blend SrcAlpha OneMinusSrcAlpha ZWrite Off ZTest [_WaterDepthTest] Cull [_WaterCull] Offset [_WaterDepthBias], [_WaterDepthBias]
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #pragma multi_compile_fwdbase
 #include "UnityCG.cginc"
 float _ContactSurface,_WaterDetail,_ReceiverDepthProjection;float4 _ReceiverDepthLimits;float _MMSWaterDebug,_DistanceFade,_BirthTime,_MMSPoolSeconds,_MMSStainSeconds;
 #include "Lighting.cginc"
 sampler2D _MMS_WaterScene,_FlowNormal,_WaterMap,_PreviousWaterMap;float _MapBlendStart,_MapBlendDuration;float4 _WaterMap_TexelSize,_WaterMapRect;float _RefractStrength;UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);float _Wet,_Liquid,_Depth;
 sampler2D _MMSPuddleActorDepth;
 float _MMSPuddleHasActor;
 struct app {float4 vertex:POSITION;};
 struct pix {float4 pos:SV_POSITION;float4 screen:TEXCOORD0;float3 world:TEXCOORD1;float eye:TEXCOORD2;};
 pix vert(app v){pix o;o.pos=UnityObjectToClipPos(v.vertex);o.screen=ComputeScreenPos(o.pos);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.eye=-mul(UNITY_MATRIX_V,float4(o.world,1)).z;return o;}
 float4 WaterField(float2 uv){float blend=_MapBlendDuration>0?saturate((_Time.y-_MapBlendStart)/max(.001,_MapBlendDuration)):1;blend=blend*blend*(3-2*blend);return lerp(tex2D(_PreviousWaterMap,uv),tex2D(_WaterMap,uv),blend);}
 fixed4 frag(pix i):SV_Target {
 float2 uv=i.screen.xy/i.screen.w;
 float3 world=i.world;
 if(_ContactSurface<.5||_ReceiverDepthProjection>.5)
 {
 float raw=SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,uv);
 float orthoDepth=raw;
 #if defined(UNITY_REVERSED_Z)
 orthoDepth=1-raw;
 #endif
 float eye=lerp(LinearEyeDepth(raw),lerp(_ProjectionParams.y,_ProjectionParams.z,orthoDepth),unity_OrthoParams.w);
 if(_MMSPuddleHasActor>.5){float actorEye=tex2D(_MMSPuddleActorDepth,uv).r;if(actorEye>0)clip(actorEye-eye-.014);}
 world=_WorldSpaceCameraPos+(i.world-_WorldSpaceCameraPos)*(eye/max(.0001,i.eye));
 float3 ortho=i.world-UNITY_MATRIX_V[2].xyz*(eye-i.eye);
 world=lerp(world,ortho,unity_OrthoParams.w);
 float3 floorNormal=normalize(UnityObjectToWorldNormal(float3(0,0,1)));float3 sceneNormal=normalize(cross(ddy(world),ddx(world)));clip(abs(dot(sceneNormal,floorNormal))-.55);
 float planeDistance=dot(world-mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz,floorNormal);clip(planeDistance+_ReceiverDepthLimits.x);clip(_ReceiverDepthLimits.y-planeDistance);clip(dot(floorNormal,normalize(_WorldSpaceCameraPos-world))+.02);
 }
 float3 local=mul(unity_WorldToObject,float4(world,1)).xyz;
 clip(1-abs(local.x));clip(1-abs(local.y));float2 mapUV=(local.xy*.5+.5)*_WaterMapRect.xy+_WaterMapRect.zw;
 float4 field=WaterField(mapUV);clip(field.a-.004);float age=max(0,_Time.y-_BirthTime);float poolLife=max(1,_MMSPoolSeconds),stainLife=max(1,_MMSStainSeconds);float lifeFade=1-smoothstep(poolLife,poolLife+stainLife,age);if(_ContactSurface>.5)lifeFade=1;clip(lifeFade-.002);float liquid=field.b*(_ContactSurface>.5?1:(1-smoothstep(poolLife*.8,poolLife,age)));
 if(_WaterDetail<.5){float3 baseColor=tex2D(_MMS_WaterScene,uv).rgb;if(_MMSWaterDebug>.5)return fixed4(.85,.1,1,_Wet*saturate(field.a*1.5)*.85*_DistanceFade*lifeFade);return fixed4(baseColor*lerp(.82,.97,liquid),_Wet*saturate(field.a*1.5)*.65*_DistanceFade*lifeFade);}
 float2 texel=_WaterMap_TexelSize.xy;float2 gradient=float2(WaterField(mapUV+float2(texel.x,0)).r-WaterField(mapUV-float2(texel.x,0)).r,WaterField(mapUV+float2(0,texel.y)).r-WaterField(mapUV-float2(0,texel.y)).r);
 float edge=saturate(field.a*1.5);
 float3 n=normalize(UnityObjectToWorldNormal(float3(0,0,1))),view=normalize(_WorldSpaceCameraPos-world);
 if(dot(n,view)<0)n=-n;
 float3 tangent=normalize(UnityObjectToWorldDir(float3(1,0,0))),bitangent=normalize(UnityObjectToWorldDir(float3(0,1,0)));
 float2 waterUV=float2(dot(world,tangent),dot(world,bitangent))*3;
 // Continuous downhill microflow inside the mass-conserving liquid footprint.
 // Stains remain still; the normal field only moves where liquid actually exists.
 float wall=saturate(1-abs(n.y));float2 downhill=float2(dot(float3(0,-1,0),tangent),dot(float3(0,-1,0),bitangent));
 waterUV-=downhill*_Time.y*.18*wall;
 float2 ripples=(tex2D(_FlowNormal,waterUV+_Time.y*float2(.02,.015)).rg+tex2D(_FlowNormal,waterUV*1.17+_Time.y*float2(-.017,.01)).rg-1)*.65;
 float2 slope=(gradient*.65+ripples)*liquid;
 n=normalize(n+tangent*slope.x+bitangent*slope.y);
 float fresnel=.02+.98*pow(1-saturate(dot(n,view)),5);
 float3 refractionNormal=_ContactSurface>.5?n-normalize(UnityObjectToWorldNormal(float3(0,0,1))):n;
 float2 bend=mul((float3x3)UNITY_MATRIX_V,refractionNormal).xy*_RefractStrength*liquid;
 float3 background=tex2D(_MMS_WaterScene,saturate(uv+bend)).rgb;
 float3 reflection=DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,reflect(-view,n),0),unity_SpecCube0_HDR);
 float spec=pow(saturate(dot(n,normalize(view+UnityWorldSpaceLightDir(world)))),lerp(25,200,liquid));
 if(_MMSWaterDebug>.5)return fixed4(.85,.1,1,_Wet*edge*.85*_DistanceFade*lifeFade);
 return fixed4(lerp(background*lerp(.78,.98,liquid),reflection,fresnel*liquid)+_LightColor0.rgb*spec*.6*liquid,_Wet*edge*lerp(.65,.85,liquid)*_DistanceFade*lifeFade);
 }
 ENDCG
 }}Fallback Off
}
