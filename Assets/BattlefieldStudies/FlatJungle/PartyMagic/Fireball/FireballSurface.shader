Shader "Battleheart/Fireball surface"
{
 Properties {
    _Crust("Outer flame",Color)=(0.84,0.19,0.035,1)
    _Body("Orange",Color)=(1,0.46,0.045,1)
    _Hot("Flame",Color)=(1,0.78,0.18,1)
    _Heart("Heart",Color)=(1,0.93,0.62,1)
 }
 SubShader {
    Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
    Pass {
      HLSLPROGRAM
      #pragma vertex Vert
      #pragma fragment Frag
      #pragma multi_compile_instancing
      #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
      CBUFFER_START(UnityPerMaterial)
        half4 _Crust,_Body,_Hot,_Heart;
      CBUFFER_END
      struct A {float3 p:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID};
      struct V {float4 p:SV_POSITION; float3 sphere:TEXCOORD0; float3 n:TEXCOORD1; float3 w:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO};
      float flow(float3 p,float t){
        return sin(5.1*p.x+3.4*p.z+t+1.4*sin(3.8*p.y-2*p.z-t))
             + .55*sin(6.2*p.y+2.4*p.x-1.3*t+1.1*sin(4*p.z+t));
      }
      V Vert(A v){
         V o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
         float3 n=normalize(v.p);float t=_Time.y*3.5;
         float3 p=v.p*(1+.038*flow(n,t));
         o.w=TransformObjectToWorld(p);o.p=TransformWorldToHClip(o.w);
         o.n=TransformObjectToWorldNormal(n);o.sphere=n;return o;
      }
      half4 Frag(V i):SV_Target {
         UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
         float3 n=normalize(i.sphere);float t=_Time.y*3.5;
         half facing=saturate(dot(normalize(i.n),GetWorldSpaceNormalizeViewDir(i.w)));
         float f=flow(n,t);
         half3 color=lerp(_Crust.rgb,_Body.rgb,smoothstep(.04,.65,facing+.16*f));
         half veins=1-smoothstep(.11,.56,abs(f+.19*sin(n.z*10+t)));
         color=lerp(color,_Hot.rgb,saturate(veins*.84+.21*facing));
         half heart=smoothstep(.47,1.02,facing)*smoothstep(.01,1.20,f+.33);
         return half4(lerp(color,_Heart.rgb,heart*.88),1);
      }
      ENDHLSL
    }
 }
}
