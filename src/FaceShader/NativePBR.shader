Shader "MMS/NativePBR"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _MainTex ("Albedo", 2D) = "white" {}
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
    SubShader
    {
        Tags { "RenderType"="Opaque" "PerformanceChecks"="False" }
        LOD 300
        Cull [_Cull]
        // Preserve deferred depth/G-buffer output required by the game's
        // composition pipeline, as well as forward/additive/shadow rendering.
        UsePass "Standard/FORWARD"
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
            #include "UnityStandardCore.cginc"
            ENDCG
        }
        UsePass "Standard/ShadowCaster"
    }
    Fallback "VertexLit"
}

