Shader "Battleheart/Swan Blue Hand"
{
    Properties
    {
        _BodyColor ("Palm and fingers", Color) = (0.48, 0.70, 0.86, 0.14)
        _RimColor ("Silhouette", Color) = (0.64, 0.82, 0.94, 0.23)
        _TipColor ("Pinched fingertips", Color) = (0.76, 0.92, 1.0, 0.58)
        _Pinch ("Pinch amount", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BodyColor;
                half4 _RimColor;
                half4 _TipColor;
                half _Pinch;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half rim = 1 - saturate(abs(dot(normalize(input.normalWS), viewDir)));
                half4 tint = lerp(_BodyColor, _RimColor, rim * rim);

                // Both SDK hands share this UV layout. The highlight follows the
                // skinned fingertip even where another finger touches it.
                float2 uv = input.uv;
                half indexTip = (1 - smoothstep(0.046, 0.068, abs(uv.x - 0.345)))
                    * smoothstep(0.836, 0.891, uv.y);
                half thumbTip = (1 - smoothstep(0.242, 0.275, uv.x))
                    * smoothstep(0.310, 0.435, uv.y - uv.x);
                tint = lerp(tint, _TipColor, _Pinch * max(indexTip, thumbTip));
                return half4(tint.rgb * tint.a, tint.a);
            }
            ENDHLSL
        }
    }
}
