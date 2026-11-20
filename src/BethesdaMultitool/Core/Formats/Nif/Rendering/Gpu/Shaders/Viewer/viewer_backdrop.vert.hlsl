// Viewer background (Settings, Viewer background, the image kind): one oversized full-target triangle from
// SV_VertexID, no vertex buffer. Drawn by BethesdaViewerBackdropPass12 after the live frame's clear and before the
// scene, depth off, so every model draws over it. vUv runs 0 to 1 across the visible target, top left first.

struct VSOutput
{
    float4 Position : SV_Position;
    float2 vUv      : TEXCOORD0;
};

VSOutput main(uint vid : SV_VertexID)
{
    float2 corner = float2((vid << 1) & 2, vid & 2);
    VSOutput o;
    o.Position = float4(corner * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
    o.vUv = corner;
    return o;
}
