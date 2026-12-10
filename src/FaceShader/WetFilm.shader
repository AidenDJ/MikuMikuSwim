Shader "MMS/WetFilm"
{
 Properties { [HideInInspector] _SourceCull("Surface culling",Float)=2 [Toggle(MMS_WET_DECALS)] _WetDecals("Surface water decals",Float)=0 _SourceColorMap("Source base color",2D)="white"{} _SourceTint("Source tint",Color)=(1,1,1,1) _BaseWet("Whole body wetness",Range(0,1))=0 _LocalWetOnly("Contact wetness only",Float)=0 _RainDrops("ZMD drops RGBA",2D)="gray"{} _RainDrips("ZMD drips RGBA",2D)="gray"{} _RainMask("ZMD drip mask",2D)="white"{} _RainWet("ZMD wetness",2D)="white"{} _RainWet2("ZMD wet variation",2D)="white"{} _SourceAlpha("Source opacity",2D)="white"{} _SourceCutoff("Source cutout",Float)=.05 _SourceOpacity("Source opacity",Float)=1 _HasSourceAlpha("Source uses alpha",Float)=0 _RunoffBurst("Fresh surface drainage",Range(0,1))=0 _RefractStrength("Water refraction",Float)=.02  _SmoothMap("Authored smoothness",2D)="white"{} _Smoothness("Smoothness",Range(0,1))=.35 _HasSmoothMap("Use smoothness map",Float)=0  _FlowNormal("Flow normal",2D)="bump"{} _Wet("Wetness",Range(0,1))=0 _WaterY("Waterline",Float)=0 _DryInterior("Interior",Float)=0 _DrainTime("Drain time",Float)=0 }
 SubShader { Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" } Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull [_SourceCull] Offset -1,-1
 Pass { Tags { "LightMode"="ForwardBase" } Stencil { Ref 1 ReadMask 1 WriteMask 1 Comp Always Pass Replace }
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #pragma multi_compile_fwdbase
 #pragma multi_compile_fog
 #pragma multi_compile_local __ MMS_WET_DECALS
 #include "UnityCG.cginc"
 #include "AnimatedOceanClip.cginc"
 float _MMSWaterDebug;
 #include "Lighting.cginc"
 #include "AutoLight.cginc"
 sampler2D _SourceColorMap;float4 _SourceColorMap_ST,_SourceTint;UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
 sampler2D _MMS_WaterScene;float4 _MMS_WaterScene_TexelSize;
 sampler2D _SourceAlpha;float4 _SourceAlpha_ST;float _SourceCutoff,_SourceOpacity,_HasSourceAlpha;sampler2D _SmoothMap;float4 _SmoothMap_ST;float _Smoothness,_HasSmoothMap,_RefractStrength;
 sampler2D _RainDrops,_RainDrips,_RainMask,_RainWet,_RainWet2;
 float4 RainTri(sampler2D map,float3 p,float3 normal){float3 w=pow(abs(normal),10);w/=max(.0001,w.x+w.y+w.z);float3 gx=ddx(p)*3,gy=ddy(p)*3;return tex2Dgrad(map,p.zy*3,gx.zy,gy.zy)*w.x+tex2Dgrad(map,p.xz*3,gx.xz,gy.xz)*w.y+tex2Dgrad(map,p.xy*3,gx.xy,gy.xy)*w.z;}
 int _MoistureCount,_MovingCount;float4 _MoistureP[32],_MoistureN[32],_MovingA[16],_MovingB[16],_MovingN[16];
 int _FlowCount;float4 _FlowA[16],_FlowB[16],_FlowN[16];
 sampler2D _FlowNormal;float _BaseWet,_LocalWetOnly;float _Wet,_WaterY,_DryInterior,_DrainTime,_RunoffBurst;
 float _MMSSurfaceHair,_MMSWaterFirstPerson;
 struct app { float4 vertex:POSITION; float3 normal:NORMAL;float2 uv:TEXCOORD0;float3 rest:TEXCOORD2;float3 restNormal:TEXCOORD3; };
 struct pix { float4 pos:SV_POSITION;float3 world:TEXCOORD0;float3 normal:TEXCOORD1;float3 local:TEXCOORD2; UNITY_FOG_COORDS(3) SHADOW_COORDS(4) float4 grab:TEXCOORD5;float4 uv:TEXCOORD6;float3 restNormal:TEXCOORD7; };
 pix vert(app v) {pix o;
 #if !defined(MMS_WET_DECALS)
 v.vertex.xyz+=v.normal*.0004;
 #endif
 o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.normal=UnityObjectToWorldNormal(v.normal);o.local=v.rest;o.restNormal=v.restNormal;
 o.uv=float4(TRANSFORM_TEX(v.uv,_SmoothMap),v.uv);o.grab=ComputeScreenPos(o.pos);UNITY_TRANSFER_FOG(o,o.pos);TRANSFER_SHADOW(o);return o;}
 fixed4 frag(pix i, fixed facingSide:VFACE):SV_Target {
 float sourceAlpha=lerp(1,tex2D(_SourceAlpha,i.uv.zw*_SourceAlpha_ST.xy+_SourceAlpha_ST.zw).a*_SourceOpacity,_HasSourceAlpha);clip(sourceAlpha-_SourceCutoff);
 if(_MMSSurfaceHair>.5){
  sourceAlpha*=smoothstep(.06,.35,sourceAlpha);

  clip(sourceAlpha-.003);
 }
 if(_MMSWaterFirstPerson>.5){
  float3 eyeDelta=i.world-_WorldSpaceCameraPos;
  float eyeDistanceSq=dot(eyeDelta,eyeDelta);
  float nearLimit=_MMSSurfaceHair>.5?.21:.20;
  clip(eyeDistanceSq-nearLimit*nearLimit);
  sourceAlpha*=smoothstep(nearLimit*nearLimit,_MMSSurfaceHair>.5?.1156:.0784,eyeDistanceSq);
 }
 clip(_Wet-.002);
 float waterFade=1;
 if(_DryInterior<.5){
  float above=i.world.y-MmsWaterHeight(i.world,_WaterY);
  clip(above-.002);
  #if defined(MMS_WET_DECALS)
  waterFade=smoothstep(.002,.025,above);
  #endif
 }
 float3 n=normalize(i.normal),view=normalize(_WorldSpaceCameraPos-i.world);
 #if defined(MMS_WET_DECALS)
 n*=facingSide<0?-1:1;
 #endif
 float authoredSmooth=lerp(_Smoothness,tex2D(_SmoothMap,i.uv.xy).a,saturate(_HasSmoothMap));
 float3 down=float3(0,-1,0)-n*dot(float3(0,-1,0),n);
 down=normalize(down+float3(.0001,0,0));float3 side=normalize(cross(n,down));
 // Persistent beads are attached in mesh UVs. Physical surface tracks use
 // bind-pose coordinates, which skin with the surface instead of sliding with a bone.
 float permeability=saturate(1-((authoredSmooth-.5)*1.5+.5));
 float factor=1-saturate(permeability-.508);
 // The only free surface water comes from simulated packets; textures describe
 // absorbed wetness, not repeating rain or fixed standing droplets.
 float beads=0;float2 dropNormal=0;
 float flowMask=0;
 float3 surfaceRestNormal=normalize(i.restNormal.xyz);
 [loop]for(int k=0;k<_FlowCount;k++){
 float3 a=_FlowA[k].xyz,b=_FlowB[k].xyz,ab=b-a;
 float t=saturate(dot(i.local-a,ab)/max(1e-10,dot(ab,ab)));
 float3 delta=i.local-lerp(a,b,t);float distSq=dot(delta,delta);float width=max(.0005,_FlowA[k].w),widthSq=width*width;
 [branch]if(distSq>widthSq*4)continue;float profile=saturate(1-distSq/widthSq);
 float alignment=smoothstep(.05,.5,dot(surfaceRestNormal,_FlowN[k].xyz));
 // A moving droplet head plus a short tapered tail, never a persistent stripe.
 float head=exp(-dot(i.local-b,i.local-b)/widthSq);
 float packet=max(head,profile*profile*smoothstep(0,1,t)*.65);
 flowMask=max(flowMask,packet*alignment*_FlowB[k].w);
 }
 float localMoisture=0,movingWater=0,movingHead=0;
 [loop]for(int m=0;m<_MoistureCount;m++){float3 delta=i.local-_MoistureP[m].xyz;float distanceSq=dot(delta,delta);float radius=max(.001,_MoistureP[m].w),radiusSq=radius*radius;[branch]if(distanceSq>radiusSq*9)continue;float profile=exp(-distanceSq/radiusSq);float align=smoothstep(-.1,.5,dot(surfaceRestNormal,_MoistureN[m].xyz));localMoisture=max(localMoisture,profile*_MoistureN[m].w*align);}
 [loop]for(int r=0;r<_MovingCount;r++){
  float3 a=_MovingA[r].xyz,b=_MovingB[r].xyz,ab=b-a;
  float width=max(.0008,_MovingA[r].w),invWidth=rcp(width*width);
  float t=saturate(dot(i.local-a,ab)/max(1e-10,dot(ab,ab)));
  float3 delta=i.local-lerp(a,b,t);
  float distance=dot(delta,delta)*invWidth;
  [branch]if(distance>1.7)continue;
  float alignment=smoothstep(.05,.5,dot(surfaceRestNormal,_MovingN[r].xyz))*_MovingB[r].w;
  float3 headDelta=i.local-b;
  float bead=saturate(1-dot(headDelta,headDelta)*invWidth);
  float tail=saturate(1-distance*1.8)*smoothstep(0,.8,t)*.55;
  movingHead=max(movingHead,bead*bead*alignment);
  movingWater=max(movingWater,max(bead*bead,tail*tail)*alignment);
 }
 float2 runoffNormal=0;
 float wetSample=.5;if(_LocalWetOnly<.5)wetSample=tex2D(_RainWet,i.uv.zw*3.36).r;
 float wetMask=saturate((wetSample-.5)*1.64+.5+.55)*_Wet;
 if(_LocalWetOnly<.5)wetMask*=lerp(.7,1,tex2D(_RainWet2,i.uv.zw*2).r);if(_LocalWetOnly>.5)wetMask=max(max(saturate(_BaseWet),localMoisture)*_Wet,max(flowMask,movingWater)*_Wet);
 #if defined(MMS_WET_DECALS)
 float3 weight=pow(abs(surfaceRestNormal),4);
 weight/=max(.0001,weight.x+weight.y+weight.z);
 float3 decalCoord=i.local*11;
 float3 decalDx=ddx(decalCoord),decalDy=ddy(decalCoord);
 float stationary=tex2Dgrad(_FlowNormal,decalCoord.xz,decalDx.xz,decalDy.xz).b;
 float2 wallZ=decalCoord.zy+float2(.17,_DrainTime*.40);
 float2 wallX=decalCoord.xy+float2(.53,_DrainTime*.40);
 float headZ=tex2Dgrad(_FlowNormal,wallZ,decalDx.zy,decalDy.zy).b;
 float headX=tex2Dgrad(_FlowNormal,wallX,decalDx.xy,decalDy.xy).b;
 float tailZ=tex2Dgrad(_FlowNormal,wallZ-float2(0,.075),decalDx.zy,decalDy.zy).b;
 float tailX=tex2Dgrad(_FlowNormal,wallX-float2(0,.075),decalDx.xy,decalDy.xy).b;
 // Shape each texture projection before blending. Mixed normals must not
 // push a bead's height below the visibility threshold.
 float headMask=dot(smoothstep(.055,.42,float3(headZ,stationary,headX)),weight);
 float trailMask=dot(smoothstep(.10,.48,float2(tailZ,tailX)),weight.xz)*.24;
 float decalMask=max(headMask,trailMask)*smoothstep(.06,.5,_Wet);
 #endif
 float height=_LocalWetOnly>.5?movingWater*_Wet:saturate(beads*(1-flowMask)+flowMask)*_Wet;
 float3 dpdx=ddx(i.world),dpdy=ddy(i.world);float2 duvdx=ddx(i.uv.zw),duvdy=ddy(i.uv.zw);
 float determinant=duvdx.x*duvdy.y-duvdx.y*duvdy.x;
 float3 tangent=abs(determinant)>1e-7?normalize((dpdx*duvdy.y-dpdy*duvdx.y)/determinant):side;
 float3 bitangent=normalize(cross(n,tangent));
 float2 combined=(dropNormal+runoffNormal)*_Wet;
 float3 waterNormal=normalize(n+tangent*combined.x+bitangent*combined.y);
 float3 cx=cross(dpdy,n),cy=cross(n,dpdx);float jac=dot(dpdx,cx);
 float ridgeHeight=_LocalWetOnly>.5?(movingWater*.0012+flowMask*.00022)*_Wet:flowMask*.0012*_Wet;
 #if defined(MMS_WET_DECALS)
 ridgeHeight+=decalMask*.0007;
 wetMask=saturate(wetMask*.64+decalMask*.7);
 #endif
 float3 ridgeGradient=abs(jac)>1e-12?(cx*ddx(ridgeHeight)+cy*ddy(ridgeHeight))/jac:0;
 waterNormal=normalize(waterNormal-clamp(ridgeGradient,-.8,.8));
 float4 flow=float4(combined*.5+.5,flowMask,1);
 float3 light=normalize(UnityWorldSpaceLightDir(i.world));float3 halfDir=normalize(light+view);
 UNITY_LIGHT_ATTENUATION(atten,i,i.world);
 float wetRoughness=max(.025,(1-authoredSmooth)*lerp(1,.35,wetMask));
 if(_LocalWetOnly>.5)wetRoughness=lerp(1-authoredSmooth,.035,saturate(wetMask*1.3));
 float spec=pow(saturate(dot(waterNormal,halfDir)),lerp(30,250,1-wetRoughness))*atten;
 float facing=saturate(dot(n,view));float edgeFade=smoothstep(.04,.28,facing);float fresnel=.02+.98*pow(1-saturate(dot(waterNormal,view)),5);
 half3 reflection=DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,reflect(-view,waterNormal),wetRoughness*6),unity_SpecCube0_HDR);
 half3 ambient=max(0,ShadeSH9(float4(waterNormal,1)));
 float2 screen=i.grab.xy/i.grab.w;
 float3 viewNormal=mul((float3x3)UNITY_MATRIX_V,waterNormal-n);
 float2 bend=viewNormal.xy*_RefractStrength*lerp(.15,1,saturate(height));
 half3 background=tex2D(_MMS_WaterScene,saturate(screen+bend)).rgb;
 // Transparent model materials may not be in the opaque scene copy. Never
 // paste the floor seen behind them onto their wet overlay.
 float rawDepth=SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,screen);float orthoDepth=rawDepth;
 #if defined(UNITY_REVERSED_Z)
 orthoDepth=1-rawDepth;
 #endif
 float sceneEye=lerp(LinearEyeDepth(rawDepth),lerp(_ProjectionParams.y,_ProjectionParams.z,orthoDepth),unity_OrthoParams.w);float modelEye=-mul(UNITY_MATRIX_V,float4(i.world,1)).z;
 if(abs(sceneEye-modelEye)>.02){half3 albedo=tex2D(_SourceColorMap,i.uv.zw*_SourceColorMap_ST.xy+_SourceColorMap_ST.zw).rgb*_SourceTint.rgb;background=albedo*(ambient+_LightColor0.rgb*saturate(dot(n,light))*atten);}

 background*=1-permeability*(_LocalWetOnly>.5?.15:.5)*wetMask;
 if(_LocalWetOnly>.5&&dot(reflection,float3(.2126,.7152,.0722))<.00001)reflection=background;
 half3 wetLighting=_LightColor0.rgb*spec;
 #ifdef VERTEXLIGHT_ON
 [unroll]for(int l=0;l<4;l++){float3 toLight=float3(unity_4LightPosX0[l],unity_4LightPosY0[l],unity_4LightPosZ0[l])-i.world;float d2=max(.00001,dot(toLight,toLight));float3 ld=toLight*rsqrt(d2);float lightSpec=pow(saturate(dot(waterNormal,normalize(ld+view))),lerp(30,250,1-wetRoughness));wetLighting+=unity_LightColor[l].rgb*lightSpec/(1+d2*unity_4LightAtten0[l]);}
 #endif
 float coatReflectivity=max(fresnel,movingWater*.14+wetMask*.055);
 half3 col=lerp(background,reflection,saturate(coatReflectivity))+wetLighting*lerp(.7,3,wetMask);
 #if defined(MMS_WET_DECALS)
 col+=reflection*decalMask*.14;
 #endif
 float localWet=_Wet*saturate(.35+height+wetMask);
 float alpha=localWet*saturate(.35+height*.9+wetMask*.3+fresnel*.5+spec*.6);
 if(_LocalWetOnly>.5)alpha=wetMask*.85;
 if(_MMSWaterDebug>.5){
  float3 marker=lerp(float3(0,1,.85),float3(.05,.28,1),saturate(movingWater*5));
  marker=lerp(marker,float3(1,.85,.03),saturate(movingHead*5));
  #if defined(MMS_WET_DECALS)
  float markerAlpha=decalMask*.55;
  float coatAlpha=alpha*(1-markerAlpha);
  alpha=coatAlpha+markerAlpha;
  col=(col*coatAlpha+marker*markerAlpha)/max(alpha,.0001);
  #else
  float markerStrength=saturate(height*2+wetMask*.25);
  return fixed4(marker,markerStrength*_Wet*.85*edgeFade*sourceAlpha);
  #endif
 }
 col+=wetLighting*movingWater*.9;
 fixed4 result=fixed4(col,alpha*edgeFade*sourceAlpha*waterFade);UNITY_APPLY_FOG(i.fogCoord,result);return result;
 }
 ENDCG
 } } Fallback Off
}
