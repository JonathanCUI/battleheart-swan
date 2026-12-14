Shader "Battleheart/Grove Glow" {
 SubShader{
 Tags{"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" "DisableBatching"="True"}
 Pass{
 Blend One One
 ZWrite Off
 Cull Off
 ColorMask RGB
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 float4 _JungleBreezeClock;
 half _GroveKey;
 struct V{float4 pos:POSITION;float2 uv:TEXCOORD0;float2 style:TEXCOORD1;half4 c:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct F{float4 pos:SV_POSITION;half2 uv:TEXCOORD0;half4 c:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
 F vert(V i){
  UNITY_SETUP_INSTANCE_ID(i);
  F o=(F)0; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
  // Particle trajectories are shared by the left and right eye. Lamp glows stay fixed.
  float t=_JungleBreezeClock.x;
  float phase=dot(i.pos.xyz,float3(3.72,2.31,7.25));
  float3 drift=.14*float3(sin(t*.84+phase),cos(t*.71+phase),sin(t*.56+phase*2));
  float3 pos=TransformWorldToView(TransformObjectToWorld(i.pos.xyz+drift*i.style.y));
  pos.xy+=i.uv*i.style.x*length(TransformObjectToWorldDir(float3(0,1,0),false));
  o.pos=mul(UNITY_MATRIX_P,float4(pos,1));
  o.uv=i.uv;o.c=half4(i.c.rgb*_GroveKey*(1-.53*i.style.y*(.5+.5*sin(phase+t*2.2))),i.style.y);return o;
 }
 half4 frag(F i):SV_Target{
   UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
   half r=dot(i.uv,i.uv);
   half fade=max(0,exp2(-6.8*r)-.009);
   half pin=exp2(-115*r)*.35+.74*saturate(1-58*r);
   return half4(i.c.rgb*lerp(fade,fade*.079+pin,i.c.w),0);
 }
 ENDHLSL
 }
 }
}
