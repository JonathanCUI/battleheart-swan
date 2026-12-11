Shader "Battleheart/Cast Rim"
{
    Properties
    {
        _BaseMap("Costume", 2D) = "white" {}
        _BaseColor("Costume tint", Color) = (1,1,1,1)
        _Energy("Energy", Float) = 0
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+4" "RenderType"="Transparent"}
        Pass
        {
            Blend One One
            ColorMask RGB
            ZWrite Off
            Cull Back
            Offset -1,-1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Energy;
            CBUFFER_END
            struct Input { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Surface { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; float2 uv:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            Surface Vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Surface o; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv,_BaseMap);
                return o;
            }
            half4 Frag(Surface i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half edge = 1 - saturate(dot(normalize(i.normalWS), GetWorldSpaceNormalizeViewDir(i.positionWS)));
                half4 cloth = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv) * _BaseColor;
                half3 front = cloth.rgb * half3(1.90,1.78,1.64);
                half3 outline = half3(.12,.16,.18) * edge * edge;
                half white = max(0.0h, _Energy - .60h) * .60h;
                return half4(((front + outline) * _Energy + white) * cloth.a, 0);
            }
            ENDHLSL
        }
    }
}
