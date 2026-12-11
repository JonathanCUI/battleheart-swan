Shader "Battleheart/Player Spell Guide"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Part ("Ground, tether or footprint", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Part;
            CBUFFER_END
            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_Part > .5 && _Part < 1.5)
                {
                    float edge = abs(i.uv.y * 2 - 1);
                    return half4(i.color.rgb, i.color.a * (1 - smoothstep(.3, 1, edge)));
                }
                // The radius is at 0.9 of the quad so the four notches can cross it.
                float2 p = (i.uv * 2 - 1) / .9;
                float r = length(p);
                float pixel = max(fwidth(r), .0001);
                float rim = 1 - smoothstep(.6 * pixel, 1.8 * pixel, abs(r - 1));
                if (_Part > 1.5)
                    return half4(i.color.rgb, rim * i.color.a);
                float axis = min(abs(p.x), abs(p.y));
                float tick = (1 - smoothstep(.005, .005 + fwidth(axis), axis))
                           * (1 - smoothstep(.033, .033 + pixel, abs(r - 1)));
                float pin = 1 - smoothstep(.004, .004 + pixel, abs(r - .03));
                float center = 1 - smoothstep(.006, .006 + pixel, r);
                float ink = max(max(rim * .87, tick), max(pin, center));
                float glow = .13 * (1 - smoothstep(0, pixel * 4, abs(r - 1)));
                return half4(lerp(i.color.rgb, half3(1,1,1), .46 * max(pin, center)),
                             max(ink, glow + .057 * (1 - smoothstep(1 - pixel, 1 + pixel, r))) * i.color.a);
            }
            ENDHLSL
        }
    }
}
