Shader "MMS/WaterDrop"
{
 Properties {_LabClear("Clear fallback",Float)=0  _WaterClip("Water clip",Float)=0 _WaterY("Waterline",Float)=0 _DryInterior("Interior",Float)=0  _Color("Tint",Color)=(1,1,1,0.95) _Refraction("Refraction",Range(0,2))=1 _Rivulet("Rivulet",Float)=0 }
 SubShader { Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
 Pass { Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #pragma multi_compile_instancing
 #include "UnityCG.cginc"
 #include "AnimatedOceanClip.cginc"
 float _MMSWaterDebug,_MMSWaterFirstPerson;
 struct app {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;float3 normal:NORMAL;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct pix {float4 pos:SV_POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;float4 grab:TEXCOORD1;float3 world:TEXCOORD2;float3 surfaceNormal:TEXCOORD3;UNITY_VERTEX_OUTPUT_STEREO};
 UNITY_DECLARE_SCREENSPACE_TEXTURE(_MMS_WaterScene);float4 _MMS_WaterScene_TexelSize;fixed4 _Color;float _LabClear;float _Refraction,_Rivulet,_WaterClip,_WaterY,_DryInterior;
 pix vert(app v){pix o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(pix,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.pos=UnityObjectToClipPos(v.vertex);o.grab=ComputeScreenPos(o.pos);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.surfaceNormal=UnityObjectToWorldNormal(v.normal);o.color=v.color*_Color;o.uv=v.uv;return o;}
 fixed4 frag(pix i):SV_Target {
 UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
 if(_MMSWaterFirstPerson>.5){
  float3 eyeDelta=i.world-_WorldSpaceCameraPos;
  clip(dot(eyeDelta,eyeDelta)-.04);
 }
 if(_WaterClip>.5&&_DryInterior<.5)clip(i.world.y-MmsWaterHeight(i.world,_WaterY)-.001);
 float2 p=(i.uv-.5)*2;float r=lerp(dot(p,p),p.y*p.y,saturate(_Rivulet));clip(1-r);
 if(_Rivulet>.5)r=0;
 float mask=saturate((1-r)*6);float z=sqrt(saturate(1-r));float2 screen=i.grab.xy/i.grab.w;
 float2 gradient=float2(ddx(i.uv.y),ddy(i.uv.y));float width=1/max(length(gradient),.0001);
 float2 across=gradient/max(length(gradient),.0001);
 float2 slope=lerp(p,across*p.y,saturate(_Rivulet));
 float endFade=lerp(1,saturate(i.uv.x*14)*saturate((1-i.uv.x)*10),saturate(_Rivulet));
 if(_Rivulet>1.5){float3 vn=mul((float3x3)UNITY_MATRIX_V,normalize(i.surfaceNormal));slope=vn.xy;endFade=1;mask=1;}
 float2 texel=max(abs(_MMS_WaterScene_TexelSize.xy),rcp(max(float2(1,1),_ScreenParams.xy)));
 float2 offset=-slope*clamp(width*.58,1.8,10)*texel*_Refraction*mask;
 float3 normal=normalize(mul((float3x3)unity_CameraToWorld,float3(slope,z)));
 float3 view=normalize(_WorldSpaceCameraPos-i.world);if(_Rivulet>.5){normal=normalize(i.surfaceNormal);clip(dot(normal,view));z=saturate(dot(normal,view));if(_Rivulet<1.5)offset=-mul((float3x3)UNITY_MATRIX_V,normal).xy*clamp(width*.55,1.5,8)*texel*_Refraction;}
 float3 refracted=UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MMS_WaterScene,saturate(screen+offset)).rgb;
 float fresnel=.0204+.9796*pow(1-z,5);
 float3 reflected=DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,reflect(-view,normal),0),unity_SpecCube0_HDR);
 if(_LabClear>.5&&dot(reflected,float3(.2126,.7152,.0722))<.00001)reflected=refracted;
 float highlightWidth=max(.18,1.5/max(width,1));
 float glint=exp(-dot(p-float2(-.35,.3),p-float2(-.35,.3))/(highlightWidth*highlightWidth));
 glint=lerp(glint,pow(saturate(dot(normal,normalize(view+float3(.3,.8,.4)))),90)*.5,saturate(_Rivulet));
 float luminance=max(.2,dot(refracted,float3(.2126,.7152,.0722)));
 float rim=pow(1-z,3);
 float3 color=lerp(refracted,reflected,saturate(fresnel*.85))+glint*(.4+luminance)*1.7+rim*.11;
 if(_MMSWaterDebug>.5)return fixed4((_Rivulet>.5&&_Rivulet<1.5)?float3(.05,.35,1):float3(1,.85,.03),mask*endFade*.9);
 return fixed4(color,mask*endFade*i.color.a*.93);
 }
 ENDCG
 } } Fallback Off
}
