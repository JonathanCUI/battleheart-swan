Shader "Battleheart/Skill Release Rays"
{
    Properties
    {
        [PerRendererData] _BurstAge ("Seconds from action contact", Float) = 1
        [PerRendererData] _RayDelay ("Ray delay for instant casts", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+4" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _BurstAge;
                float _RayDelay;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 timing : TEXCOORD1;
                float2 axis : TEXCOORD2;
                // Depth from the caster, trail length, edge softness and brightness.
                float4 profile : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 ink : TEXCOORD0;
                half softness : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float age = _BurstAge;
                bool flash = v.profile.w < 0.0;
                float depth = 0.0;
                float2 xy;
                half power;
                if (flash)
                {
                    float bloom = smoothstep(-.018, .027, age);
                    xy = v.positionOS.xy * (.16 + .85 * bloom);
                    power = smoothstep(-.03, .002, age) * (1.0 - smoothstep(.030, .119, age));
                }
                else
                {
                    float t = saturate((age - _RayDelay - v.timing.x) / (v.timing.y - v.timing.x));
                    float remaining = 1.0 - t;
                    float tip = remaining * remaining;
                    float trail = v.profile.y * sin(PI * t) * sqrt(remaining);
                    float radius = tip + trail * v.uv.x;
                    float2 crossSection = v.positionOS.xy - v.uv.x * v.axis;
                    xy = v.axis * radius + crossSection * sin(PI * t);
                    depth = v.profile.x * radius;
                    power = v.profile.w * smoothstep(0.0, .20, t) * (1.0 - smoothstep(.78, 1.0, t));
                }
                float3 centerVS = TransformWorldToView(TransformObjectToWorld(float3(0,0,0)));
                float unit = length(GetObjectToWorldMatrix()._m00_m10_m20);
                // Let the lower rays skim the board towards the viewer.
                float3 offsetVS = float3(xy, .38 + depth + .75 * max(0.0, -xy.y));
                o.positionCS = mul(UNITY_MATRIX_P, float4(centerVS + unit * offsetVS, 1));
                o.softness = v.profile.z;
                o.ink = half4(v.uv, power, flash ? 1 : 0);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (i.ink.w > .5h)
                {
                    half2 p = i.ink.xy;
                    half r2 = dot(p,p);
                    half center = 1.0h - smoothstep(.008h,.24h,r2);
                    half halo = saturate(exp2(-6.8h*r2)-.014h);
                    half glint = saturate(1.0h-abs(p.y)*21.0h) * saturate(1.0h-abs(p.x));
                    return half4((half3(.48,.68,.85)*halo + half3(1,.98,.92)*(center + glint*.5h)) * i.ink.z,0);
                }
                half d = abs(i.ink.y);
                half mantle = (1.0h - d) * (1.0h - d);
                // An off-centre white seam leaves one translucent flank even on bright ground.
                half seamDistance = abs(i.ink.y + .19h);
                half core = 1.0h - smoothstep(.08h, lerp(.50h,.31h,i.softness), seamDistance);
                half head = 1.0h - smoothstep(.24h,.95h,i.ink.x);
                half ends = smoothstep(0.0h,.055h,i.ink.x)*(1.0h-smoothstep(.69h,1.0h,i.ink.x));
                half3 veil = lerp(half3(.38,.54,.65),half3(.21,.36,.46),i.softness);
                half3 light = veil * mantle + half3(1.02,.97,.84) * core * (.43h+.72h*head) * (1.0h-.65h*i.softness);
                return half4(light * ends * i.ink.z,0);
            }
            ENDHLSL
        }
    }
}
