#ifndef SAFE_HAVEN_MESH_SURFACE_SEE_THROUGH
#define SAFE_HAVEN_MESH_SURFACE_SEE_THROUGH
// The Mesh Surface's fragments with the see-through clip in front (SeeThrough.hlsl), for a material marked "Fades Over the Player"
// (keyword _SEE_THROUGH_OCCLUDER): an overpass's underside and the rocks on its deck stipple away over the player below it, as roofs
// and the deck do (Docs/TerrainOverpasses_2026-12-11.md, step 4). Only what is over the player's head fades (SeeThroughOverheadClip),
// as on the deck: a player crossing it keeps the rocks at their side whole below head height. A keyword, not a switch read at run
// time: every other rock and cliff on this shader keeps a fragment with no discard, and so its early depth test. The colour, depth and
// depth-normals fragments clip alike, as depth priming needs; the shadow caster never does, so shadows stay whole. Included after
// MeshSurfaceTessellation.hlsl.
#include "Assets/_Project/Shaders/SeeThrough/SeeThrough.hlsl"

void MeshSeeThroughClip(float4 positionCS)
{
#if defined(_SEE_THROUGH_OCCLUDER)
    SeeThroughOverheadClip(positionCS);
#endif
}

#if defined(MESH_FORWARD)
void MeshForwardFragment(
    Varyings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    MeshSeeThroughClip(input.positionCS);
    LitPassFragment(input, outColor
#ifdef _WRITE_RENDERING_LAYERS
        , outRenderingLayers
#endif
    );
}
#endif

#if defined(MESH_DEPTH_ONLY)
half MeshDepthFragment(Varyings input) : SV_TARGET
{
    MeshSeeThroughClip(input.positionCS);
    return DepthOnlyFragment(input);
}
#endif

#if defined(MESH_DEPTH_NORMALS)
void MeshDepthNormalsFragment(
    Varyings input
    , out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    MeshSeeThroughClip(input.positionCS);
    DepthNormalsFragment(input, outNormalWS
#ifdef _WRITE_RENDERING_LAYERS
        , outRenderingLayers
#endif
    );
}
#endif
#endif
