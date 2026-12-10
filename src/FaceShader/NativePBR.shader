Shader "MMS/NativePBR"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        [HideInInspector] _MMSModelFill ("Model fill", Range(0,1)) = 0
        [HideInInspector] _MMSMaterialGlow ("Selected material glow", Float) = 0
        [HideInInspector] _MMSAmbientBridge("Ambient transition bridge",Float)=0
        [HideInInspector] _MMSGameLighting ("Game lighting", Float) = 0
        [HideInInspector] _MMSCharacterSurface ("Character surface", Float) = 0
        [HideInInspector] _MMSCharacterToon ("Character PBR Toon", Float) = 0
        [HideInInspector] _MMSCharacterMaps ("Character maps enabled", Vector) = (0,0,0,0)
        [HideInInspector] _MMSCharacterRamp ("Diffuse ramp", 2D) = "gray" {}
        [HideInInspector] _MMSCharacterSpecularRamp ("Specular ramp", 2D) = "white" {}
        [HideInInspector] _MMSCharacterSpecularRampOn ("Specular ramp enabled", Float) = 0
        [HideInInspector] _MMSCharacterSDF ("Face SDF", 2D) = "white" {}
        [HideInInspector] _MMSCharacterHairMask ("Hair mask", 2D) = "white" {}
        [HideInInspector] _MMSCharacterHairNoise ("Hair anisotropy", 2D) = "gray" {}
        [HideInInspector] _MMSCharacterEmission ("Authored emission", 2D) = "black" {}
        [HideInInspector] _MMSCharacterEdge ("Emissive hem mask", 2D) = "black" {}
        [HideInInspector] _MMSCharacterEmissionFlags ("Character emission maps", Vector) = (0,0,0,0)
        [HideInInspector] _AffectedByDayNightCycle ("Day/night", Float) = 1
        [HideInInspector] _Outdoors ("Outdoors", Float) = 1
        _IBLreductionAtNight ("IBL reduction at night", Range(0,1)) = 0.99
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _MainTex ("Albedo", 2D) = "white" {}
        _MMSSphereMap ("PMX sphere", 2D) = "black" {}
        _MMSSphereMode ("PMX sphere mode", Float) = 0
        [HideInInspector] _MMSSphereUseSpecular ("PMX specular enabled", Float) = 0
        _MMSSphereSpecular ("PMX specular", Color) = (0,0,0,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _GlossMapScale ("Smoothness Scale", Range(0,1)) = 1
        [Enum(Metallic Alpha,0,Albedo Alpha,1)] _SmoothnessTextureChannel ("Smoothness Channel", Float) = 0
        [Gamma] _Metallic ("Metallic", Range(0,1)) = 0
        _MetallicGlossMap ("Metallic", 2D) = "white" {}
        [ToggleOff] _SpecularHighlights ("Specular Highlights", Float) = 1
        [ToggleOff] _GlossyReflections ("Glossy Reflections", Float) = 1
        _BumpScale ("Normal Scale", Float) = 1
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _Parallax ("Height Scale", Range(0.005,0.08)) = 0.02
        _ParallaxMap ("Height Map", 2D) = "black" {}
        _OcclusionStrength ("Occlusion Strength", Range(0,1)) = 1
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,0)
        _EmissionMap ("Emission Map", 2D) = "white" {}
        _DetailMask ("Detail Mask", 2D) = "white" {}
        _DetailAlbedoMap ("Detail Albedo", 2D) = "grey" {}
        _DetailNormalMapScale ("Detail Normal Scale", Float) = 1
        [Normal] _DetailNormalMap ("Detail Normal", 2D) = "bump" {}
        [Enum(UV0,0,UV1,1)] _UVSec ("Secondary UV", Float) = 0
        [HideInInspector] _Mode ("Mode", Float) = 0
        [HideInInspector] _SrcBlend ("Src", Float) = 1
        [HideInInspector] _DstBlend ("Dst", Float) = 0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MMSSphereMap;
    float _MMSSphereMode,_MMSSphereUseSpecular;
    half _MMSModelFill,_MMSMaterialGlow;
    float _MMSCharacterSurface;
    float _MMSCharacterToon;
    float4 _MMSCharacterToonExposure;
    float4 _MMSCharacterLightDirection;
    float4 _MMSCharacterMaps;
    float _MMSCharacterSpecularRampOn;
    float4 _MMSCharacterHeadForward, _MMSCharacterHeadUp, _MMSCharacterHeadRight, _MMSCharacterHeadPosition;
    UNITY_DECLARE_TEX2D(_MMSCharacterRamp);
    UNITY_DECLARE_TEX2D_NOSAMPLER(_MMSCharacterSpecularRamp);
    UNITY_DECLARE_TEX2D_NOSAMPLER(_MMSCharacterSDF);
    UNITY_DECLARE_TEX2D_NOSAMPLER(_MMSCharacterHairMask);
    UNITY_DECLARE_TEX2D_NOSAMPLER(_MMSCharacterHairNoise);
    UNITY_DECLARE_TEX2D_NOSAMPLER(_MMSCharacterEmission);
    UNITY_DECLARE_TEX2D_NOSAMPLER(_MMSCharacterEdge);
    float4 _MMSCharacterEmissionFlags;
    float4 _MMSCharacterRamp_TexelSize, _MMSCharacterSpecularRamp_TexelSize;
    UNITY_DECLARE_TEX2D(_MMSCharacterShadow);
    float4x4 _MMSCharacterShadowMatrix;
    float4 _MMSCharacterShadowDepth;
    float _MMSCharacterShadowOn;
    half _MMSAmbientBridge;
    half4 _MMSTargetSHAr,_MMSTargetSHAg,_MMSTargetSHAb,_MMSTargetSHBr,_MMSTargetSHBg,_MMSTargetSHBb,_MMSTargetSHC;
    half3 MmsTargetAmbient(half3 normal){half4 n=half4(normal,1);half3 c=half3(dot(_MMSTargetSHAr,n),dot(_MMSTargetSHAg,n),dot(_MMSTargetSHAb,n));half4 b=n.xyzz*n.yzzx;c+=half3(dot(_MMSTargetSHBr,b),dot(_MMSTargetSHBg,b),dot(_MMSTargetSHBb,b));c+=_MMSTargetSHC.rgb*(n.x*n.x-n.y*n.y);
    #ifdef UNITY_COLORSPACE_GAMMA
    c=LinearToGammaSpace(max(0,c));
    #endif
    return c;}

    half4 _MMSSphereSpecular;
    half3 MmsSphere(float3 normalWorld)
    {
        float3 viewNormal=mul((float3x3)UNITY_MATRIX_V,normalWorld);
        return tex2D(_MMSSphereMap,viewNormal.xy*0.5+0.5).rgb;
    }

    half MmsFaceSdf(float2 uv, half3 lightDirection, half fallback)
    {
        half3 planeLight = lightDirection - _MMSCharacterHeadUp.xyz * dot(lightDirection, _MMSCharacterHeadUp.xyz);
        half lengthSquared = dot(planeLight, planeLight);
        if (lengthSquared < 0.003) return fallback;
        planeLight *= rsqrt(lengthSquared);
        half ahead = dot(planeLight, _MMSCharacterHeadForward.xyz);
        half side = dot(planeLight, _MMSCharacterHeadRight.xyz);
        half2 sdf = UNITY_SAMPLE_TEX2D_SAMPLER(_MMSCharacterSDF,_MMSCharacterRamp,float2(side > 0 ? uv.x : 1 - uv.x,uv.y)).rg;
        half low = max(ahead - 0.10,0);
        half front = 1 - smoothstep(low, max(ahead + 0.10,low + 0.001), 1 - sdf.g);
        half rear = saturate(ahead + 1);
        half back = 1 - smoothstep(rear - 0.10, min(rear + 0.10, 1), 1 - sdf.r);
        return lerp(fallback,lerp(back,front,smoothstep(-0.10,0.10,ahead)),smoothstep(0.003,0.05,lengthSquared));
    }

    half MmsCharacterShadow(float3 position,half3 normal,half3 lightDirection)
    {
        if (_MMSCharacterShadowOn < 0.5) return 0;
        float4 projected = mul(_MMSCharacterShadowMatrix,float4(position,1));
        float2 uv = projected.xy * 0.5 + 0.5;
        #if UNITY_UV_STARTS_AT_TOP
        uv.y = 1 - uv.y;
        #endif
        const float texel = 1.0/512.0;
        if (any(uv < 2 * texel) || any(uv > 1 - 2 * texel)) return 0;
        float depth = dot(_MMSCharacterShadowDepth,float4(position,1));
        if (depth <= 0 || depth >= 1) return 0;
        // Compare each texel against the depth of the geometric receiver at
        // that texel. A single depth across the kernel self-shadows sloped cloth.
        float2 dx = ddx(uv), dy = ddy(uv);
        float zx = ddx(depth), zy = ddy(depth);
        float determinant = dx.x * dy.y - dx.y * dy.x;
        float2 gradient = abs(determinant) > 1e-10
            ? clamp(float2(zx * dy.y - zy * dx.y,dx.x * zy - dy.x * zx) / determinant,-4,4) : 0;
        float facing = saturate(dot(normal,lightDirection));
        float bias = 0.0023 + 0.0035 * (1 - facing);
        float2 center = (floor(uv / texel) + 0.5) * texel;
        half shade = 0, total = 0;
        [unroll] for (int y=-1;y<=1;y++)
        [unroll] for (int x=-1;x<=1;x++)
        {
            float2 tap = center + float2(x,y)*texel;
            float2 offset = tap - uv;
            float2 tent = max(0,1.6-abs(offset/texel));
            half weight = tent.x * tent.y;
            float caster = UNITY_SAMPLE_TEX2D(_MMSCharacterShadow,tap).r;
            float delta = caster - (depth + dot(gradient, offset) + bias);
            shade += smoothstep(0,0.003,delta) * weight;
            total += weight;
        }
        return shade/max(total,0.01) * smoothstep(0.02,0.24,facing);
    }

    half3 MmsCharacterEmission(float2 uv)
    {
        half3 color = 0;
        if (_MMSCharacterEmissionFlags.x > 0.5)
            color += UNITY_SAMPLE_TEX2D_SAMPLER(_MMSCharacterEmission,_MMSCharacterRamp,uv).rgb * 1.30;
        if (_MMSCharacterEmissionFlags.y > 0.5)
        {
            half mask = UNITY_SAMPLE_TEX2D_SAMPLER(_MMSCharacterEdge,_MMSCharacterRamp,uv).r;
            color += mask * half3(1.55,0.28,0.025) + mask * mask * half3(1.6,0.95,0.42);
        }
        return color;
    }

    half3 MmsPbrToonKey(half3 view)
    {
        return normalize(view * 0.90 + UNITY_MATRIX_V[1].xyz * 0.57 + UNITY_MATRIX_V[0].xyz * 0.30);
    }

    half3 MmsPbrToonLight(half3 albedo, half3 normal, half3 view, half3 sceneLight,
        float2 uv, half3 reflectance, half smoothness, half occlusion)
    {
        half surface = _MMSCharacterSurface;
        if (_MMSCharacterToon < 0.5 || surface < 0.5) return 0;

        // A character-local key provides soft cel bands on the camera-facing
        // side, while the host lights still shade the underlying material.
        half3 key = MmsPbrToonKey(view);
        half incidence = dot(normal,key);
        half band = smoothstep(0.03,0.52,incidence);
        half skin = surface == 2;
        half face = surface == 6;
        if (skin) band = smoothstep(-0.32,0.69,incidence);
        if (face)
        {
            band = smoothstep(-0.16,0.75,incidence);
            if (_MMSCharacterMaps.y > 0.5 && _MMSCharacterHeadUp.w > 0.5)
                band = lerp(band,MmsFaceSdf(uv,key,band),0.45);
        }
        half sceneVisibility = saturate(dot(normal,sceneLight));
        half exposure = _MMSCharacterToonExposure.w > 0.5 ? _MMSCharacterToonExposure.x : 0.85;
        half fill = lerp(0.17,0.39,band);
        if (skin) fill = lerp(0.29,0.58,band);
        else if (face) fill = lerp(0.36,0.61,band);
        else if (surface == 4) fill = lerp(0.35,0.51,band);
        else if (surface == 3) fill = lerp(0.23,0.51,band);
        else if (surface == 5) fill = lerp(0.22,0.43,band);
        else if (surface == 7) fill = lerp(0.11,0.28,band);
        half grazing = 1 - saturate(dot(normal,view));
        half rim = grazing * grazing * grazing * saturate(incidence);
        half3 tint = lerp(half3(0.92,0.96,1.02),half3(1.03,0.97,0.94),band);
        if (face) tint = lerp(half3(0.97,0.93,0.93),half3(1.04,0.99,0.96),band);
        if (surface == 4) tint = 1;
        half cavity = lerp(0.60,1,occlusion);
        half3 diffuse = albedo * tint * (fill * lerp(1,0.40,sceneVisibility) + rim * (face ? 0.07 : 0.16));
        half3 highlight = 0;
        if (surface == 3 || surface == 7 || surface == 1)
        {
            half halfNormal = saturate(dot(normal,normalize(key+view)));
            half lobe = pow(halfNormal,lerp(9,56,smoothness)) * saturate(incidence);
            highlight = reflectance * lobe * (surface == 7 ? 1.15 : surface == 3 ? 0.82 : 0.30);
        }
        return (diffuse * (surface == 4 || face ? 1 : cavity) + highlight * cavity) * exposure;
    }

    void MmsCharacterLighting(half3 normal, half3 view, half3 lightDirection,
        float3 position, float2 uv, inout half3 diffuse, inout half3 specular,
        inout half smoothness, inout half occlusion)
    {
        half surface = _MMSCharacterSurface;
        if (surface < 0.5) return;
        half halfLambert = dot(normal, lightDirection) * 0.5 + 0.5;
        half skin = surface == 2 || surface == 6;
        half rim = 1 - saturate(dot(normal, view));
        half ramp = smoothstep(lerp(0.43, 0.33, skin), lerp(0.61, 0.70, skin), halfLambert);
        if (_MMSCharacterMaps.y > 0.5 && _MMSCharacterHeadUp.w > 0.5)
            ramp = MmsFaceSdf(uv,lightDirection,ramp);
        half shadow = MmsCharacterShadow(position,normal,lightDirection);
        ramp *= 1 - 0.72 * shadow;
        half3 shade = lerp(half3(0.49, 0.55, 0.68), half3(0.88, 0.72, 0.67), skin);
        if (surface == 4)
        {
            diffuse *= lerp(0.80, 1.10, ramp);
            return;
        }
        half3 diffuseTint = lerp(shade, half3(1.04, 1.02, 1.00), ramp);
        if (_MMSCharacterMaps.x > 0.5)
        {
            half rampInput = _MMSCharacterMaps.y > 0.5 ? ramp : halfLambert;
            float x = lerp(0.5 * _MMSCharacterRamp_TexelSize.x, 1 - 0.5 * _MMSCharacterRamp_TexelSize.x, rampInput);
            half3 authoredRamp = UNITY_SAMPLE_TEX2D(_MMSCharacterRamp,float2(x,0.5)).rgb;
            diffuseTint *= lerp(half3(1,1,1), authoredRamp * 1.45, 0.65);
        }
        diffuse *= diffuseTint;
        if (surface == 3)
        {
            half3 mask = half3(1,1,1);
            half noise = 0;
            if (_MMSCharacterMaps.z > 0.5)
            {
                mask = UNITY_SAMPLE_TEX2D_SAMPLER(_MMSCharacterHairMask,_MMSCharacterRamp,uv).rgb;
                occlusion *= mask.b;
            }
            if (_MMSCharacterMaps.w > 0.5)
                noise = UNITY_SAMPLE_TEX2D_SAMPLER(_MMSCharacterHairNoise,_MMSCharacterRamp,uv).r * 2 - 1;
            // Recover the strand axis from UV V and the skinned surface.
            float2 dxUv = ddx(uv), dyUv = ddy(uv);
            float3 strand = ddy(position) * dxUv.x - ddx(position) * dyUv.x;
            strand -= normal * dot(normal, strand);
            float lengthSquared = dot(strand, strand);
            if (lengthSquared > 1e-20)
            {
                half3 strandLight = _MMSCharacterToon > 0.5
                    ? lerp(lightDirection,MmsPbrToonKey(view),0.72) : lightDirection;
                half3 halfDirection = normalize(view + strandLight + normal * 0.0001);
                half tangentDot = dot(strand * rsqrt(lengthSquared), halfDirection) + noise * 0.14;
                half band = 1 - saturate(tangentDot * tangentDot);
                band *= band;
                band *= band;
                if (_MMSCharacterMaps.z > 0.5 && _MMSCharacterHeadUp.w > 0.5)
                {
                    float3 radial = position - _MMSCharacterHeadPosition.xyz - _MMSCharacterHeadUp.xyz * 0.15;
                    float3 ringAxis = cross(radial, UNITY_MATRIX_V[0].xyz);
                    if (dot(ringAxis,ringAxis) > 1e-8)
                    {
                        half ringDot = dot(normalize(ringAxis),normalize(_MMSCharacterHeadForward.xyz + view + normal * 0.0001)) + noise * 0.14;
                        half ring = pow(saturate(1 - ringDot * ringDot),16);
                        band = lerp(ring,band,mask.r);
                    }
                }
                specular = saturate(specular + 0.14 * band * halfLambert * mask.g);
                smoothness = max(smoothness, lerp(0.22, 0.77, band));
            }
        }
        else if (skin)
        {
            smoothness = min(smoothness * 0.65,surface == 6 ? 0.28 : 0.38);
            specular *= surface == 6 ? 0.42 : 0.58;
        }
        else if (surface == 1)
        {
            // Cloth stays broad and subdued; colored metal keeps its response.
            half metalResponse = smoothstep(0.06,0.25,max(specular.r,max(specular.g,specular.b)));
            smoothness *= lerp(0.72,1,metalResponse);
            specular *= lerp(0.65,1,metalResponse);
        }
        else if (surface == 5)
        {
            smoothness *= 0.65;
            specular = saturate(specular + 0.035 * rim * rim);
        }
        // Shape the grazing response in reflectance so it still follows the
        // host's lighting and shadows, including underwater lighting.
        specular = saturate(specular + (skin ? 0.012 : 0.042) * rim * rim * ramp);
        specular *= 1 - shadow * 0.45;
        if (_MMSCharacterSpecularRampOn > 0.5)
        {
            float x = lerp(0.5 * _MMSCharacterSpecularRamp_TexelSize.x, 1 - 0.5 * _MMSCharacterSpecularRamp_TexelSize.x, smoothness);
            specular *= UNITY_SAMPLE_TEX2D_SAMPLER(_MMSCharacterSpecularRamp,_MMSCharacterRamp,float2(x,0.5)).rgb;
        }
    }
    ENDCG
    SubShader
    {
        Tags { "RenderType"="Opaque" "PerformanceChecks"="False" }
        LOD 300
        Cull [_Cull]
        // Preserve deferred depth/G-buffer output required by the game's
        // composition pipeline, as well as forward/additive/shadow rendering.
        Pass
        {
            Name "FORWARD"
            Tags { "LightMode"="ForwardBase" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vertForwardBase
            #pragma fragment fragSphereForward
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_local _EMISSION
            #pragma shader_feature_local _METALLICGLOSSMAP
            #pragma shader_feature_local _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local _DETAIL_MULX2
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local _GLOSSYREFLECTIONS_OFF
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #define UNITY_SETUP_BRDF_INPUT MetallicSetup
            #include "UnityStandardCore.cginc"
            half4 fragSphereForward(VertexOutputForwardBase i):SV_Target
            {
                UNITY_APPLY_DITHER_CROSSFADE(i.pos.xy);
                FRAGMENT_SETUP(s)
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if(_MMSSphereMode>0.5)
                {
                    if(_MMSSphereUseSpecular>.5)s.specColor=_MMSSphereSpecular.rgb;
                    half3 sphere=MmsSphere(s.normalWorld);
                    if(_MMSSphereMode<1.5)s.diffColor*=sphere;
                    else s.diffColor+=sphere;
                }
                UnityLight mainLight=MainLight();
                UNITY_LIGHT_ATTENUATION(atten,i,s.posWorld);
                half occlusion=Occlusion(i.tex.xy);
                MmsCharacterLighting(s.normalWorld,-s.eyeVec,mainLight.dir,s.posWorld,i.tex.xy,
                    s.diffColor,s.specColor,s.smoothness,occlusion);
                UnityGI gi=FragmentGI(s,occlusion,i.ambientOrLightmapUV,atten,mainLight);
                half4 color=UNITY_BRDF_PBS(s.diffColor,s.specColor,s.oneMinusReflectivity,
                    s.smoothness,s.normalWorld,-s.eyeVec,gi.light,gi.indirect);
                half3 baseColor=tex2D(_MainTex,i.tex.xy).rgb*_Color.rgb;
                color.rgb+=Emission(i.tex.xy)+baseColor*(_MMSModelFill+_MMSMaterialGlow);
                color.rgb+=MmsCharacterEmission(i.tex.xy);
                color.rgb+=MmsPbrToonLight(baseColor,s.normalWorld,-s.eyeVec,mainLight.dir,i.tex.xy,s.specColor,s.smoothness,occlusion);
                UNITY_EXTRACT_FOG_FROM_EYE_VEC(i);
                UNITY_APPLY_FOG(_unity_fogCoord,color.rgb);
                return OutputForward(color,s.alpha);
            }
            ENDCG
        }
        UsePass "Standard/FORWARD_DELTA"
        Pass
        {
            Name "DEFERRED"
            Tags { "LightMode"="Deferred" }
            ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vertDeferred
            #pragma fragment fragDeferred
            #pragma exclude_renderers nomrt
            // Match Standard's local keyword scope across the reused passes.
            // Mixing global declarations here with local UsePass keywords
            // strips the feature variants from the player shader bundle.
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_local _EMISSION
            #pragma shader_feature_local _METALLICGLOSSMAP
            #pragma shader_feature_local _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local _DETAIL_MULX2
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local _GLOSSYREFLECTIONS_OFF
            #pragma multi_compile_prepassfinal
            #pragma multi_compile_instancing
            // Compute native material IBL in its own G-buffer emission term,
            // rather than spawning an environment volume affecting the world.
            #ifdef UNITY_ENABLE_REFLECTION_BUFFERS
            #undef UNITY_ENABLE_REFLECTION_BUFFERS
            #endif
            #define UNITY_ENABLE_REFLECTION_BUFFERS 0
            #define UNITY_SETUP_BRDF_INPUT MetallicSetup
            #define fragDeferred fragStandardDeferred
            #include "UnityStandardCore.cginc"
            #undef fragDeferred
            float _MMSGameLighting, _AffectedByDayNightCycle, _Outdoors;
            float _IBLreductionAtNight, _UweLocalLightScalar;
            void fragDeferred(VertexOutputDeferred i,
                out half4 g0 : SV_Target0, out half4 g1 : SV_Target1,
                out half4 g2 : SV_Target2, out half4 emission : SV_Target3
            #if defined(SHADOWS_SHADOWMASK) && (UNITY_ALLOWED_MRT_COUNT > 4)
                , out half4 shadowMask : SV_Target4
            #endif
            )
            {
                UNITY_APPLY_DITHER_CROSSFADE(i.pos.xy);
                FRAGMENT_SETUP(s)
                UNITY_SETUP_INSTANCE_ID(i);
                half3 sphere=0;
                if(_MMSSphereMode>0.5)
                {
                    if(_MMSSphereUseSpecular>.5)s.specColor=_MMSSphereSpecular.rgb;
                    sphere=MmsSphere(s.normalWorld);
                    if(_MMSSphereMode<1.5)s.diffColor*=sphere;
                    else s.diffColor+=sphere;
                }
                UnityLight light = DummyLight();
                half occlusion = Occlusion(i.tex.xy);
                // Host lighting and shadows are still applied to this G-buffer.
                half3 characterLight = _MMSCharacterLightDirection.w > 0.5
                    ? _MMSCharacterLightDirection.xyz : half3(0.31,0.88,-0.36);
                MmsCharacterLighting(s.normalWorld,-s.eyeVec,characterLight,s.posWorld,i.tex.xy,
                    s.diffColor,s.specColor,s.smoothness,occlusion);
                UnityGI gi = FragmentGI(s, occlusion, i.ambientOrLightmapUV,
                    1, light, true);
                if (_MMSGameLighting > 0.5)
                {
                    // Match MarmosetUBER: the game's deferred sun/caustics
                    // pass supplies dynamic biome/depth/day-night ambient.
                    // Adding static sky SH here would bake daylight into RT3.
                    if (_AffectedByDayNightCycle > 0) {
                        // The native deferred pass still adds current outdoor
                        // irradiance. In HDR, apply only the temporal delta;
                        // indoors the interpolated SH supplies the full IBL.
                        #ifdef UNITY_HDR_ON
                        if(_MMSAmbientBridge>.5)gi.indirect.diffuse=(ShadeSH9(half4(s.normalWorld,1))-MmsTargetAmbient(s.normalWorld))*occlusion;
                        else gi.indirect.diffuse=0;
                        #else
                        gi.indirect.diffuse=0;
                        #endif
                    }
                    half reduction = min(max((1 - _UweLocalLightScalar) *
                        _AffectedByDayNightCycle, 0), _IBLreductionAtNight);
                    gi.indirect.specular *= 1 - reduction;
                }
                half3 radiance = UNITY_BRDF_PBS(s.diffColor, s.specColor,
                    s.oneMinusReflectivity, s.smoothness, s.normalWorld,
                    -s.eyeVec, gi.light, gi.indirect).rgb;
                // Sphere highlights are reflectance, not authored emission.
                // The game therefore lights and shadows them with the surface.
                #ifdef _EMISSION
                    radiance += Emission(i.tex.xy);
                #endif
                half3 baseColor=tex2D(_MainTex,i.tex.xy).rgb*_Color.rgb;
                radiance += baseColor*(_MMSModelFill+_MMSMaterialGlow);
                radiance += MmsCharacterEmission(i.tex.xy);
                radiance += MmsPbrToonLight(baseColor,s.normalWorld,-s.eyeVec,characterLight,i.tex.xy,s.specColor,s.smoothness,occlusion);
                #ifndef UNITY_HDR_ON
                    radiance = exp2(-radiance);
                #endif
                UnityStandardData data;
                data.diffuseColor = s.diffColor;
                data.occlusion = occlusion;
                data.specularColor = s.specColor;
                data.smoothness = s.smoothness;
                data.normalWorld = s.normalWorld;
                UnityStandardDataToGbuffer(data, g0, g1, g2);
                emission = half4(radiance, 1);
                #if defined(SHADOWS_SHADOWMASK) && (UNITY_ALLOWED_MRT_COUNT > 4)
                    shadowMask = UnityGetRawBakedOcclusions(i.ambientOrLightmapUV.xy, IN_WORLDPOS(i));
                #endif
                // Subnautica's SunAndCaustics deferred light interprets RT2.a
                // as ((1-dayNight)*2 + (1-outdoors))/3, unlike stock Unity.
                // Standard writes 1, which disables the game's solar lighting
                // and its shadows. Dynamic characters participate in both.
                // Stock Unity ignores this channel, including PDA previews.
                g2.a = _MMSGameLighting > 0.5
                    ? ((1 - _AffectedByDayNightCycle) * 2 + (1 - _Outdoors)) / 3
                    : 0;
            }
            ENDCG
        }
        UsePass "Standard/ShadowCaster"
        Pass
        {
            Name "MMS_CHARACTER_SHADOW"
            Tags { "LightMode"="MMSCharacterShadow" }
            ZWrite On ZTest LEqual Cull [_Cull]
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _ALPHATEST_ON
            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color;
            half _Cutoff;
            struct ShadowVertex { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct ShadowPixel { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float depth:TEXCOORD1; };
            ShadowPixel vert(ShadowVertex i)
            {
                ShadowPixel o;
                float4 world = mul(unity_ObjectToWorld,i.vertex);
                o.pos = mul(_MMSCharacterShadowMatrix,world);
                o.depth = dot(_MMSCharacterShadowDepth,world);
                o.uv = TRANSFORM_TEX(i.uv,_MainTex);
                return o;
            }
            float frag(ShadowPixel i):SV_Target
            {
                #ifdef _ALPHATEST_ON
                clip(tex2D(_MainTex,i.uv).a * _Color.a - _Cutoff);
                #endif
                return saturate(i.depth);
            }
            ENDCG
        }
    }
    Fallback "VertexLit"
}

