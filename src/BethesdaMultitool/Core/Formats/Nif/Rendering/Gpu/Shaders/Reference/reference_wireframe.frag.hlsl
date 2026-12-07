// Mesh preview triangle edges. The preview draws the same posed vertex stream as the lit pass through a
// wireframe rasterizer, so this shader reads no interpolant and no texture. It is its own file so that it is
// not a shadow receiver: an entry point inside reference.frag.hlsl would take that file's runtime shadow
// options and fall outside the precompiled permutation inventory.
float4 main() : SV_Target
{
    return float4(0.85, 0.9, 1.0, 1.0);
}
