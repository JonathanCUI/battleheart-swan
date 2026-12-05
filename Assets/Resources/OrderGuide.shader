Shader "Battleheart/Order Guide"
{
    Properties
    {
        _Ink ("Command color", Color) = (.32,.88,.50,1)
        _Style ("Line alpha, dot alpha, expansion", Vector) = (.43,1,0,0)
        _StartDisc ("Origin XZ and radius", Vector) = (0,0,0,0)
        _EndDisc ("Destination XZ and radius", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Ink;
                float4 _Style;
                float4 _StartDisc, _EndDisc;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 growthAndKind : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 discOffsets : TEXCOORD0;
                half kind : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o=(Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p=v.positionOS.xyz;
                p.xz+=v.growthAndKind.xy*_Style.z;
                float kind=v.growthAndKind.z;
                float3 world=TransformObjectToWorld(p);
                o.positionCS=TransformWorldToHClip(world);
                if (kind>2.5)
                {
                    // Keep the disc at the projected foot contact in each eye, with
                    // just enough depth clearance to show its centre under the boots.
                    float clearance=length(TransformObjectToWorldDir(float3(.45,0,0),false));
                    float4 lifted=TransformWorldToHClip(world+GetWorldSpaceNormalizeViewDir(world)*clearance);
                    if (lifted.w>0.00001)
                        o.positionCS.z=lifted.z/lifted.w*o.positionCS.w;
                }
                o.discOffsets=float4(p.xz-_StartDisc.xy,p.xz-_EndDisc.xy);
                o.kind=kind;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Each covered pixel blends once. A fading disc cannot reveal the strip underneath.
                float endRadius=_EndDisc.z*(1+_Style.z);
                bool inEnd=dot(i.discOffsets.zw,i.discOffsets.zw)<endRadius*endRadius;
                if (i.kind>1.5)
                {
                    if (!inEnd) discard;
                }
                else
                {
                    bool inStart=dot(i.discOffsets.xy,i.discOffsets.xy)<_StartDisc.z*_StartDisc.z;
                    if (inEnd || inStart!=(i.kind>.5)) discard;
                }
                return half4(_Ink.rgb,i.kind<.5 ? _Style.x : _Style.y);
            }
            ENDHLSL
        }
    }
}
