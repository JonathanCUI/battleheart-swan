Shader "Battleheart/Mounted arrival"
{
    Properties { _BaseMap("Skin",2D)="white"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _RisePlane;
                float _Progress;
            CBUFFER_END
            struct Attributes {float3 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct Varyings {float4 positionCS:SV_POSITION; float3 normalWS:TEXCOORD0; float2 uv:TEXCOORD1; float h:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO};
            Varyings Vert(Attributes v){
                Varyings o; UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 w=TransformObjectToWorld(v.positionOS);
                o.positionCS=TransformWorldToHClip(w);o.h=dot(_RisePlane,float4(w,1));o.normalWS=TransformObjectToWorldNormal(v.normalOS);o.uv=v.uv;return o;
            }
            half4 Frag(Varyings i):SV_Target{
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float noise=sin(i.uv.x*96+i.uv.y*54)*.018+sin(i.uv.y*90)*.016;
                float edge=_Progress-i.h+noise;clip(edge);
                Light sun=GetMainLight(); half3 n=normalize(i.normalWS);
                half3 color=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*(SampleSH(n)+sun.color*saturate(dot(n,sun.direction)));
                return half4(lerp(color,half3(.31,.75,1),1-smoothstep(0,.075,edge)),1);
            }
            ENDHLSL
        }
    }
}
