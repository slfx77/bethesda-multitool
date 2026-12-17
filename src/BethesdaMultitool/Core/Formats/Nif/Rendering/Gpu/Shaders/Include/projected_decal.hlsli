// A placed decal: a stain, puddle or patch of moss that the map projects onto whatever lies inside its box. The far
// sides of the box are drawn over the finished opaque picture. Each pixel takes the surface behind it from the scene's
// depth, keeps it when it lies in the box and faces the decal, and shades it as reference.frag.hlsl shades any other
// surface. Read in Fallout 4's decal shader and the compute shader that fills its matrices. The game writes the decal
// into its surface buffers before lighting; here it is lit on its own and laid over the lit surface.

static float3 gDecalAcross;   // one picture width across the picture
static float3 gDecalDown;     // one picture height down the picture
static float3 gDecalInto;     // one depth into the surface

// The steps of the picture's coordinates to the next pixel. The surface jumps at edges, so ddx and ddy of the
// coordinates would pick a far too small copy of the texture there.
static float2 gDecalUvDx;
static float2 gDecalUvDy;

struct DecalSurface
{
    float3 Position;
    float3 Normal;
    float3 StepX;
    float3 StepY;
    float3 Uvw;
    uint Coverage;
};

// The slot holds one kind of texture. Only a real branch keeps the other kind from being read there.
float DecalSceneNdc(uint slot, bool multisampled, int2 pixel, uint sampleIndex)
{
    float ndc;
    [branch]
    if (multisampled)
    {
        ndc = depthTexturesMsaa[NonUniformResourceIndex(slot)].Load(pixel, sampleIndex);
    }
    else
    {
        ndc = textures[NonUniformResourceIndex(slot)].Load(int3(pixel, 0)).r;
    }

    return ndc;
}

// Where a point lies in the box: 0 to 1 across, down and into it.
float3 DecalBoxCoordinates(float3 position, float3 boxPosition, float3 boxUvw)
{
    float3 offset = position - boxPosition;
    return boxUvw + float3(
        dot(offset, gDecalAcross) / dot(gDecalAcross, gDecalAcross),
        dot(offset, gDecalDown) / dot(gDecalDown, gDecalDown),
        dot(offset, gDecalInto) / dot(gDecalInto, gDecalInto));
}

bool InsideDecalBox(float3 uvw)
{
    return all(uvw >= 0.0) && all(uvw <= 1.0);
}

// The smaller of the two steps to the neighbors, which stays on the same surface at an edge.
float3 DecalStep(float3 center, float3 ray, float3 rayStep, uint slot, bool multisampled, int2 pixel, int2 pixelStep,
    uint sampleIndex, float nearPlane, float farPlane)
{
    float3 camera = uCameraPosFogPower.xyz;
    float after = LinearizeSceneDepth(DecalSceneNdc(slot, multisampled, pixel + pixelStep, sampleIndex), nearPlane, farPlane);
    float before = LinearizeSceneDepth(DecalSceneNdc(slot, multisampled, pixel - pixelStep, sampleIndex), nearPlane, farPlane);
    float3 forward = camera + (ray + rayStep) * after - center;
    float3 backward = center - (camera + (ray - rayStep) * before);
    return dot(forward, forward) < dot(backward, backward) ? forward : backward;
}

// The surface behind this pixel of the box's far side. Pixels without one are dropped.
DecalSurface FindDecalSurface(float4 pixelPosition, float3 boxPosition, float3 boxUvw, float4 depthView)
{
    bool multisampled = depthView.x < 0.0;
    uint slot = (uint)(abs(depthView.x) - 1.0);
    uint sampleCount = 1;
    if (multisampled)
    {
        uint depthWidth, depthHeight;
        depthTexturesMsaa[NonUniformResourceIndex(slot)].GetDimensions(depthWidth, depthHeight, sampleCount);
    }

    // The view ray that goes one unit deep. It changes evenly over the screen, so its steps are exact.
    float3 camera = uCameraPosFogPower.xyz;
    float3 ray = (boxPosition - camera) / LinearizeSceneDepth(pixelPosition.z, depthView.y, depthView.z);
    float3 rayDx = ddx(ray);
    float3 rayDy = ddy(ray);

    int2 pixel = (int2)pixelPosition.xy;
    DecalSurface surface = (DecalSurface)0;
    float nearest = -1.0;
    uint nearestSample = 0;
    [loop]
    for (uint sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
    {
        float ndc = DecalSceneNdc(slot, multisampled, pixel, sampleIndex);
        float3 position = camera + ray * LinearizeSceneDepth(ndc, depthView.y, depthView.z);
        float3 uvw = DecalBoxCoordinates(position, boxPosition, boxUvw);
        if (ndc > 0.0 && InsideDecalBox(uvw))
        {
            surface.Coverage |= 1u << sampleIndex;
            if (ndc > nearest)
            {
                nearest = ndc;
                nearestSample = sampleIndex;
                surface.Position = position;
                surface.Uvw = uvw;
            }
        }
    }

    clip(nearest);
    if (!multisampled)
    {
        // One depth stands for every sample of the pixel.
        surface.Coverage = 0xFFFFFFFFu;
    }

    surface.StepX = DecalStep(surface.Position, ray, rayDx, slot, multisampled, pixel, int2(1, 0), nearestSample,
        depthView.y, depthView.z);
    surface.StepY = DecalStep(surface.Position, ray, rayDy, slot, multisampled, pixel, int2(0, 1), nearestSample,
        depthView.y, depthView.z);
    float3 normal = normalize(cross(surface.StepX, surface.StepY));
    surface.Normal = dot(normal, camera - surface.Position) < 0.0 ? -normal : normal;
    // The game drops surfaces that face away from the decal by more than about 73 degrees.
    clip(dot(surface.Normal, -normalize(gDecalInto)) - 0.3);
    return surface;
}

// The coordinates within one quarter of the texture: 1 top left, 2 top right, 3 bottom left, 4 bottom right.
float2 DecalTextureUv(float2 uv, uint quarter)
{
    return quarter == 0u ? uv : (uv + float2((quarter - 1u) & 1u, (quarter - 1u) >> 1u)) * 0.5;
}
