Shader "Battleheart/Corpse Fade"
{
    Properties
    {
        _BaseMap("Albedo", 2D) = "white" {}
        _BaseColor("Tint", Color) = (1,1,1,1)
        _SpecColor("Specular", Color) = (0,0,0,1)
        _Smoothness("Smoothness", Range(0,1)) = .5
        _Metallic("Metallic", Range(0,1)) = 0
        _Cull("Cull", Float) = 2
        _Opacity("Visibility", Range(0,1)) = 1
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
        Cull [_Cull]
        Pass
        {
            Name "Fade"
            Tags {"LightMode"="UniversalForwardOnly"}
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex CorpseVertex
            #pragma fragment CorpseFragment
            #pragma multi_compile_local _ _CORPSE_SIMPLE_LIT
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #if defined(_CORPSE_SIMPLE_LIT)
                #include "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLitInput.hlsl"
                #include "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLitForwardPass.hlsl"
                #define OriginalVertex LitPassVertexSimple
                #define OriginalFragment LitPassFragmentSimple
            #else
                #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
                #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
                #define OriginalVertex LitPassVertex
                #define OriginalFragment LitPassFragment
            #endif
            float _Opacity;
            Varyings CorpseVertex(Attributes input) { return OriginalVertex(input); }
            half4 CorpseFragment(Varyings input) : SV_Target
            {
                half4 tint;
                OriginalFragment(input, tint);
                return half4(tint.rgb, _Opacity);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags {"LightMode"="ShadowCaster"}
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment FadeShadow
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            float _Opacity;
            half4 FadeShadow(Varyings input) : SV_Target
            {
                clip(_Opacity - InterleavedGradientNoise(floor(input.positionCS.xy), 0));
                return ShadowPassFragment(input);
            }
            ENDHLSL
        }
    }
}
