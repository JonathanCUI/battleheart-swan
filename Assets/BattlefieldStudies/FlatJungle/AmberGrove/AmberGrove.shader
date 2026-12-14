Shader "Battleheart/Amber Grove"
{
 Properties{
  [MainTexture] _BaseMap("Base",2D)="white"{}
  [MainColor] _BaseColor("Color",Color)=(1,1,1,1)
  _Cutoff("Threshold",Float)=.44
  _Cull("Faces",Float)=2
  _Tree("Tree",Float)=0
  [NoScaleOffset] _Aperture("Canopy and contact",2D)="white"{}
  [NoScaleOffset] _DetailData("Earth relief",2D)="gray"{}
  [HideInInspector] _Opacity("Visibility",Float)=1
  [HideInInspector] _SrcBlend("Source",Float)=1
  [HideInInspector] _DstBlend("Destination",Float)=0
  _Gem("Emissive",Float)=0
  _Brass("Metal",Float)=0
  _HasNormal("Has normal",Float)=0
  _BumpMap("Normal",2D)="bump"{}
  _Surface("Surface",Float)=0
  _AlphaClip("Cutout",Float)=0
  _ZWrite("Write", Float)=1
 }
 SubShader{
  Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
  HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
    #include "Assets/BattlefieldStudies/FlatJungle/Wind/JungleBreeze.hlsl"
    TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
    TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
    TEXTURE2D(_DetailData); SAMPLER(sampler_DetailData);
    TEXTURE2D(_Aperture); SAMPLER(sampler_Aperture);
    CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    half4 _BaseColor;
    half _Cull,_Cutoff,_Tree,_Gem,_Brass,_HasNormal,_Opacity;
    CBUFFER_END
    struct In { float4 p:POSITION; float3 n:NORMAL; float4 t:TANGENT; float2 uv:TEXCOORD0; float4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };

    // Use identical vertex motion and cutouts across colour, depth and shadows.
    struct DepthOutput {
        float4 cp:SV_POSITION;
        float2 uv:TEXCOORD0;
        UNITY_VERTEX_OUTPUT_STEREO
    };
    half4 depthFragment(DepthOutput i) : SV_Target {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
        #if defined(_ALPHATEST_ON)
            clip(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).a*_BaseColor.a-_Cutoff);
        #endif
        return 0;
    }
  ENDHLSL
  Pass {
    Name "Woodlight"
    Tags { "LightMode"="UniversalForwardOnly" }
    ZWrite [_ZWrite]
    Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
    Cull [_Cull]
    HLSLPROGRAM
    #pragma vertex vert
    #pragma fragment frag
    #pragma target 3.0
    #pragma multi_compile_instancing
    #pragma shader_feature_local _ _GROUND _HERO _BOTANY _EDGE _WILD
    #pragma shader_feature_local _ALPHATEST_ON
    #pragma shader_feature_local_vertex _ _LEAF_KAPOKIER _LEAF_BANANA _LEAF_MUSA _LEAF_RATTLE _LEAF_TROPICA _LEAF_ELEPHANT _LEAF_SHRUB _LEAF_ASPLENIUM _LEAF_GRASS
    #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
    #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    float4x4 _GroveWorldToStage;
    half _GroveKey;
    // Linear RGB. The warm rim runs along the road. Cool sky fill separates dark units.
    static const half3 keyLight=half3(3.41,1.74,.75);
    static const half3 skyLight=half3(.31,.329,.55);
    static const half3 groundBounce=half3(.319,.171,.111);
    static const half3 edgeLight=half3(2.13,1.17,.49);
    static const float4 tentLamp=float4(-8.48,.53,2.96,.27);
    static const float4 backStone=float4(6.30,1.15,6.2,.245);
    static const float4 leftStone=float4(-15.45,.94,-.65,.25);
    struct Out { float4 cp:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; half3 normal:TEXCOORD2; float3 local:TEXCOORD3; half4 tint:TEXCOORD4;half4 tangent:TEXCOORD5; UNITY_VERTEX_OUTPUT_STEREO };
    Out vert(In i){
        UNITY_SETUP_INSTANCE_ID(i);
        Out o=(Out)0;
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
        float3 p=JungleBend(i.p.xyz,i.c,i.uv);
        o.world=TransformObjectToWorld(p);
        o.local=mul(_GroveWorldToStage,float4(o.world,1)).xyz;
        o.cp=TransformWorldToHClip(o.world);
        o.uv=TRANSFORM_TEX(i.uv,_BaseMap);
        o.normal=TransformObjectToWorldNormal(i.n);
        o.tangent=half4(TransformObjectToWorldDir(i.t.xyz),i.t.w*GetOddNegativeScale());
        o.tint=i.c;
        return o;
    }
    half peak(half3 a){return max(a.r,max(a.g,a.b));}
    half gray(half3 a){return dot(a,half3(.23,.675,.095));}
    half3 roll(half3 c){
        half3 h=max(0,c-.54h);
        return min(c,.54h)+.46h*h/(.46h+h);
    }
    half falloff(float3 pos,float4 s){
        float3 a=(pos-s.xyz)*s.w;
        half b=saturate(1-dot(a,a));
        return b*b;
    }
    half4 frag(Out i) : SV_Target {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
        half4 tex=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv)*_BaseColor;
        #if defined(_ALPHATEST_ON)
            clip(tex.a-_Cutoff);
        #endif
        float3 p=i.local;
        half3 N=normalize(i.normal);
        half3 V=GetWorldSpaceNormalizeViewDir(i.world);
        half3 L=GetMainLight().direction;
        half3 h=SafeNormalize(float3(V)+float3(L));
        half3 a=max(.001h,tex.rgb);
        half y=gray(a);
        float2 uv=p.xz-float2(1.264706,1.073529)*p.y;
        half4 crown=SAMPLE_TEXTURE2D(_Aperture,sampler_Aperture,uv*float2(.059,.066)+float2(.42,.545) + .0019 * sin(_JungleBreezeClock.x * float2(.65,.36)));
        half ft=saturate(crown.x*.81h+crown.y*.19h);
        half distant=smoothstep(.16,1.1,dot(p.xz*p.xz,float2(.0048,.017)));
        half path=saturate(1.19h-distant*.85h);
        half window=saturate((.3h+.70h*ft)*(.3h+.88h*path)+saturate(p.y*.155h));
        window=lerp(1,window,.94h);
        half shade=MainLightRealtimeShadow(TransformWorldToShadowCoord(i.world));
        half irradiance=shade*window;
        half wet=0,ao=1,spec=0;
        half3 specColor=1;
        half3 extra=0;
        half lamp=falloff(p,tentLamp)+falloff(p,float4(14.56,1.55,-1.49,.32))*.85;
        half spark=falloff(p,backStone)+falloff(p,leftStone);
        half3 localGlow=half3(1,.376,.064)*lamp*.83h + half3(.03,.88,.94)*spark*.31h;
        #if defined(_GROUND)
            half4 detail=SAMPLE_TEXTURE2D(_DetailData,sampler_DetailData,p.xz*float2(.105,.137));
            half grass=smoothstep(-.025,.095,a.g-a.r+(.52-detail.a)*.063);
            half baseTint=(detail.b-.5)*.99+(detail.a-.5)*.29;
            half3 soil=half3(1.32,1.10,.85);
            half3 meadow=half3(.64,.98,1.24);
            a=lerp(a,y.xxx,.10)*lerp(soil,meadow,grass);
            a*=1.06+baseTint;
            a*=lerp(half3(.79,.92,1.12),half3(1.08,1.02,.88),detail.a);
            N=normalize(N+half3(detail.r-.5,0,detail.g-.5)*.74h);
            ao=(1-.29*distant)*lerp(.8,1.07,crown.z);
            window=saturate((.10+ft*.87)*(.52+.64*path)+.11*path);
            window=lerp(1,window,.94h);
            half open=1-smoothstep(.015h,1,dot(p.xz*p.xz,float2(.019,.077)));
            window=lerp(window,.88h,open*.76h);
            irradiance=window*shade;
            a*=half3(1.058,.99,.97);
            ao*=SAMPLE_TEXTURE2D(_Aperture,sampler_Aperture,p.xz*float2(.02631579,.05263158)+.5).a;
            wet=.28h*(1-grass);
            spec=.018h;
        #elif defined(_BOTANY)
            half top=saturate(p.y*.33);
            half layer=saturate(.35+.7*N.y+.22*crown.z);
            half3 cool=lerp(half3(.33,.76,1.35),half3(.77,1.12,1.34),layer);
            half broad=1-_Tree;
            a=lerp(a,y.xxx,.112h)*cool;
            a.b+=.10*y;

            a*=lerp(half3(.47,.85,1),half3(1.35,1.12,.75),crown.z);

            ao=(.47+.53*saturate(p.y*1.45))*(.66+.35*top);
            half cluster=.56+.54*crown.y+.26*crown.z;
            a*=lerp(1,cluster,_Tree);
            // Keep the understorey green, reserve the amber tint for higher sunlit leaves.
            half amber=saturate((crown.z-.23)*1.18+.24*_Tree)*(.33+.52*top);
            a*=lerp(half3(.82,1.14,1.08),half3(2.21,.76,.68),amber);
            half subsurface=saturate(dot(-L,V)*.49+.38)*(.38+.62*saturate(-dot(N,L)));
            extra+=a*irradiance*subsurface*half3(1.33,1.03,.32)*keyLight*.97;
            extra+=a*pow(saturate(1-abs(dot(N,V))),3)*(.065+.175*irradiance)*edgeLight;
            spec=.069*broad+.01;
            wet=.19;
        #elif defined(_HERO)
            // Highlight enamel/gold/silver parts selectively, retain the hand-painted costume.
            half gold=smoothstep(.15,.52,a.r)*smoothstep(.13,.39,a.g)*saturate((a.g-a.b)*8);
            half steel=smoothstep(.18,.62,y)*(1-saturate((peak(a)-min(min(a.r,a.g),a.b))*4));
            half metal=saturate((gold+steel*.88+.27)*_Brass);
            spec=.025+metal*.69;
            specColor=lerp(1,half3(1,.65,.21),gold);
            wet=.33+.59*metal;
            half rim=pow(saturate(1-abs(dot(N,V))),3);
            half cut=saturate(dot(N,L)*.95+.17);
            half lift=saturate(p.y*.7);
            half3 edge=edgeLight*(.065+.58*cut)*rim*(.36+.64*lift);
            extra+=edge*(1+metal*.61);
            extra+=a*half3(1.12,1.10,1.16)*(.178+lift*.18);
            extra+=a*metal*rim*.34;
            extra+=a*half3(.094,.058,.03);
            a=lerp(a,y.xxx,.046)*1.12;
            ao=.51+.49*saturate(p.y*2.05);
            irradiance=lerp(.78,1,window)*(.25+.75*shade);
        #elif defined(_EDGE)
            a=lerp(half3(.042,.019,.012),half3(.15,.079,.041),smoothstep(-.44,.01,p.y));
            ao=.55;
        #elif defined(_WILD)
            a=i.tint.rgb;
            ao=.84;
            extra=a*.11;
            extra+=a*(1-i.tint.a)*2.35;
        #else
            if (_HasNormal>.5) {
                half3 nm=UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv));
                half3 binormal=cross(N,i.tangent.xyz)*i.tangent.w;
                N=normalize(N+.69*(nm.x*i.tangent.xyz+nm.y*binormal));
            }
            spec=_Brass*.42+.027;
            wet=_Brass;
            half rune=_Gem*saturate((a.g-a.r)*6)*saturate((a.b-a.r)*6);
            extra=half3(.07,1,1.24)*rune*.52;
            ao=(.41+.59*saturate(.06+p.y*1.38))*(1-.16*distant);
        #endif
        half dotNL=dot(N,L);
        half nl=saturate((dotNL+.14h)*.88h);
        half sky=saturate(N.y*.54+.5);
        half3 ambient=lerp(groundBounce,skyLight,sky);
        #if defined(_BOTANY)
            nl=max(nl,saturate(-dotNL)*.43);
            ambient*=.87+.21*abs(N.y);
        #endif
        half3 direct=keyLight*nl*irradiance;
        half3 fill=ambient+localGlow;
        half3 sheen=keyLight*specColor*spec*irradiance*pow(saturate(dot(N,h)),12+wet*98);
        half3 finalColor=a*(fill+direct)*ao+sheen+extra;
        finalColor+=localGlow*.018;
        return half4(roll(max(.0007h,finalColor*_GroveKey)),_Opacity);
    }
    ENDHLSL
  }
  Pass {
    Name "ShadowCaster"
    Tags { "LightMode"="ShadowCaster" }
    ZWrite On
    ZTest LEqual
    Cull [_Cull]
    ColorMask 0
    HLSLPROGRAM
    #pragma target 3.0
    #pragma vertex shadowVertex
    #pragma fragment depthFragment
    #pragma multi_compile_instancing
    #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
    #pragma shader_feature_local _ALPHATEST_ON
    #pragma shader_feature_local_vertex _ _LEAF_KAPOKIER _LEAF_BANANA _LEAF_MUSA _LEAF_RATTLE _LEAF_TROPICA _LEAF_ELEPHANT _LEAF_SHRUB _LEAF_ASPLENIUM _LEAF_GRASS
    float3 _LightDirection, _LightPosition;
    DepthOutput shadowVertex(In i) {
        UNITY_SETUP_INSTANCE_ID(i);
        DepthOutput o=(DepthOutput)0;
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
        float3 p=TransformObjectToWorld(JungleBend(i.p.xyz,i.c,i.uv));
        float3 n=TransformObjectToWorldNormal(i.n);
        #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
            float3 l=normalize(_LightPosition-p);
        #else
            float3 l=_LightDirection;
        #endif
        o.cp=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,n,l)));
        o.uv=TRANSFORM_TEX(i.uv,_BaseMap);
        return o;
    }
    ENDHLSL
  }
  Pass {
    Name "DepthOnly"
    Tags { "LightMode"="DepthOnly" }
    ZWrite On
    Cull [_Cull]
    ColorMask R
    HLSLPROGRAM
    #pragma target 3.0
    #pragma vertex depthVertex
    #pragma fragment depthFragment
    #pragma multi_compile_instancing
    #pragma shader_feature_local _ALPHATEST_ON
    #pragma shader_feature_local_vertex _ _LEAF_KAPOKIER _LEAF_BANANA _LEAF_MUSA _LEAF_RATTLE _LEAF_TROPICA _LEAF_ELEPHANT _LEAF_SHRUB _LEAF_ASPLENIUM _LEAF_GRASS
    DepthOutput depthVertex(In i) {
        UNITY_SETUP_INSTANCE_ID(i);
        DepthOutput o=(DepthOutput)0;
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
        o.cp=TransformObjectToHClip(JungleBend(i.p.xyz,i.c,i.uv));
        o.uv=TRANSFORM_TEX(i.uv,_BaseMap);
        return o;
    }
    ENDHLSL
  }
 }
}
