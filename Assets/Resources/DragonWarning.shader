Shader "Battleheart/Dragon Warning"
{
    Properties { _Fear("Fear",Float)=0
                _Progress("Progress", Float) = 0
                 _Bounds("Radius, Cos, Sin, Plane",Vector)=(1,-1,0,1.07) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+3" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Bounds;
                float4x4 _ToMark;
                float _Progress, _Fear;
            CBUFFER_END
            struct V {float4 vertex:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct F {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
            F Vert(V v){
                F o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=TransformObjectToHClip(v.vertex.xyz);o.uv=mul(_ToMark,v.vertex).xz;return o;
            }
            half4 Frag(F i):SV_Target{
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float d=length(i.uv);
                float edge=_Bounds.x-d;
                if(_Bounds.y>0)edge=min(edge,i.uv.y*_Bounds.z-abs(i.uv.x)*_Bounds.y);
                float aa=max(.009, fwidth(edge)*.65);
                clip(edge+aa);
                float alpha=smoothstep(-aa,aa,edge);
                float rim=1-smoothstep(.048-aa,.048+aa,edge);
                float fill=_Progress*_Bounds.x-d;
                float pulse=1-smoothstep(.015,.07+aa,abs(fill));
                float hot=smoothstep(.74,1,_Progress);
                float inside=smoothstep(-aa,aa,fill);
                half3 base=lerp(half3(.88,.029,.008),half3(1,.138,.01),inside*.65+hot*.28);
                half3 color=lerp(base,half3(1,.36,.025),pulse*.87);
                color=lerp(color,half3(1,.33+.45*hot,.045+.22*hot),rim);
                half3 dread=lerp(half3(.195,.012,.44),half3(.55,.035,.91),inside);
                dread=lerp(dread,half3(.98,.52,1),saturate(rim+pulse*.85));
                color=lerp(color,dread,_Fear);
                return half4(color,alpha*saturate(.21+.18*inside+.13*hot+.59*rim+.39*pulse));
            }
            ENDHLSL
        }
    }
}