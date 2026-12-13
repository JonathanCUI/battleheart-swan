Shader "Battleheart/Fireball surface"
{
    Properties
    {
        [NoScaleOffset] _Noise("Fire turbulence", 2D) = "gray" {}
        [HideInInspector] _IgnitedAt("Birth",Float)=-1
        _Crust("Outer flame",Color)=(0.84,0.19,0.035,1)
        _Body("Orange",Color)=(1,0.46,0.045,1)
        _Hot("Flame",Color)=(1,0.78,0.18,1)
        _Heart("Heart",Color)=(1,0.93,0.62,1)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5"}
        Pass
        {
            // Preserve coverage for passthrough. Only the hot centre is fully opaque.
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
                half4 _Crust, _Body, _Hot, _Heart;
                float _IgnitedAt;
            CBUFFER_END
            struct A { float3 p:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 p:SV_POSITION;
                float3 local:TEXCOORD0;
                float3 ray:TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            V Vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.local = v.p * float3(1.95,1.95,3.8) - float3(0,0,.85);
                o.p = TransformObjectToHClip(o.local);
                o.ray = o.local - TransformWorldToObject(GetCameraPositionWS());
                return o;
            }

            // Sample moving eddies in shot space. +Z is forward, so the hottest
            // tongues peel off towards -Z independently of the viewing angle.
            half heatAt(float3 p, float t, float tail)
            {
                float wake = saturate(-p.z*.5);
                float2 uv = p.xy*.36 + float2(.19,-.13)*(p.z + t);
                float swirl = SAMPLE_TEXTURE2D(_Noise,sampler_Noise,uv).r;
                float fine = SAMPLE_TEXTURE2D(_Noise,sampler_Noise,
                    p.yx*.73 + float2(.25,.31)*(p.z + t*1.5) + swirl*.14).r;
                float noise = swirl*.64 + fine*.36 - .24;
                p.xy += wake*.13 * sin(float2(7,9)*p.z+t*float2(4,5));
                float radius = length(float3(p.xy, max(p.z,0) + min(p.z,0)*tail));
                return 1.0 - 1.86*radius + noise*(.95 + wake);
            }
            half4 Frag(V i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 ray=normalize(i.ray);
                float3 closest=i.local - ray*dot(i.local,ray);
                float t=_Time.y*3.7;
                float tail=lerp(1.0,.25,saturate((_Time.y-_IgnitedAt)*8.0));
                half h=0;
                // Five samples around the core give the flame depth in both eyes.
                [unroll] for (int k=-2;k<=2;k++)
                {
                    float3 p=closest+ray*(k*.25);
                    h=max(h,heatAt(p,t,tail));
                }
                // Guarantee a luminous centre even at the darkest part of the noise.
                h=max(h,1.0-2.3*length(closest));
                half3 c=lerp(_Crust.rgb,_Body.rgb,smoothstep(.06,.36,h));
                c=lerp(c,_Hot.rgb,smoothstep(.31,.62,h));
                c=lerp(c,_Heart.rgb*1.18,smoothstep(.53,.85,h));
                return half4(c,smoothstep(.01,.29,h));
            }
            ENDHLSL
        }
    }
}
