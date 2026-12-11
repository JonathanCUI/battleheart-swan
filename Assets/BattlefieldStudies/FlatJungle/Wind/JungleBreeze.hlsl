#ifndef BATTLEHEART_JUNGLE_BREEZE_INCLUDED
#define BATTLEHEART_JUNGLE_BREEZE_INCLUDED

float4x4 _JungleBreezeWorldToBoard;
float4x4 _JungleBreezeBoardToWorld;
float4 _JungleBreezeClock;

// Baked vertex colors: parent flex, blade tip flex, parent phase, individual blade phase.
// The bark submeshes, dry sheaths, and woody twigs on foliage atlases have zero flex.
float3 JungleBend(float3 positionOS, float4 leaf, float2 uv)
{
    // Each species has a parent and a blade response (travel in board units, angular frequency).
#if defined(_LEAF_KAPOKIER)
    const float4 response = float4(.052, 1.13, .066, 2.83);
#elif defined(_LEAF_BANANA)
    const float4 response = float4(.100, .96, .071, 1.81);
#elif defined(_LEAF_MUSA)
    const float4 response = float4(.057, 1.36, .042, 2.37);
#elif defined(_LEAF_RATTLE)
    const float4 response = float4(.043, 1.64, .027, 2.94);
#elif defined(_LEAF_TROPICA)
    const float4 response = float4(.039, 1.49, .032, 2.70);
#elif defined(_LEAF_ELEPHANT)
    const float4 response = float4(.043, 1.05, .029, 1.69);
#elif defined(_LEAF_SHRUB)
    const float4 response = float4(.032, 1.77, .025, 3.12);
#elif defined(_LEAF_ASPLENIUM)
    const float4 response = float4(.044, 1.48, .036, 2.57);
#elif defined(_LEAF_GRASS)
    const float4 response = float4(.038, 2.01, .023, 3.46);
#else
    #define BATTLEHEART_RIGID_MATERIAL
#endif
#if defined(BATTLEHEART_RIGID_MATERIAL)
    return positionOS;
#else
    float3 board = mul(_JungleBreezeWorldToBoard, float4(TransformObjectToWorld(positionOS), 1)).xyz;
    float t = _JungleBreezeClock.x;
    float travel = dot(board.xz, float2(.15,.087));
    float gust = .80 + .20 * sin(.63*t - travel);
    float parentPhase = leaf.b * 6.283185;
    float bladePhase = leaf.a * 6.283185;
    float parent = sin(t*response.y - travel + parentPhase*.74);
    // The tip lags behind the petiole; separate blades have different tempos and orientations.
    float flutter = sin(t * response.w * (.89 + .22*leaf.a) + bladePhase
                        + parent*.47 - .63*leaf.g - travel*.55);
    float bend = response.x * leaf.r * gust * parent;
    float flick = response.z * leaf.g * gust * flutter;
    float3 delta = float3(.92*bend + (.25 + .43*leaf.b)*flick,
                          (.22*leaf.a-.11)*bend + (.44 + .34*leaf.a)*flick,
                          .39*bend + (.85 - 1.55*leaf.a)*flick);
#if defined(_LEAF_BANANA) || defined(_LEAF_KAPOKIER)
    // Side lobes follow the midrib, with a small delayed lift varying along either edge.
    // Centers are the individual blades or sprays on the original leaf atlases.
    #if defined(_LEAF_BANANA)
        float midrib = uv.x < .334 ? .170 : (uv.x < .505 ? .400 : .815);
        float side = clamp((uv.x - midrib) * 7.4, -1.0, 1.0);
        float edgeTravel = .035;
    #else
        float midrib = uv.x < .50 ? .245 : .735;
        float side = clamp((uv.x - midrib) * 4.7, -1.0, 1.0);
        float edgeTravel = .026;
    #endif
    float fold = sin(t * (response.w + .26) + bladePhase + uv.y*8.3 + side*1.7);
    float lift = leaf.g * side * side * edgeTravel * gust * fold;
    delta.y += lift;
    delta.xz += float2(.22, -.30) * side * lift;
#endif
    return positionOS + mul((float3x3)GetWorldToObjectMatrix(),
               mul((float3x3)_JungleBreezeBoardToWorld, delta * _JungleBreezeClock.y));
#endif
}
#endif
