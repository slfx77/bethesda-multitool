// TES3 NiTextureEffect 0x6E37C0 builds its two projection rows from effect Z and -Y.
// D3D8 TCI_CAMERASPACEREFLECTIONVECTOR/COUNT2 is vertex generated. Expressing both
// axes and the reflected incident ray in world space cancels the camera rotation.
float2 MorrowindSphereUv(float3 worldPosition, float3 worldNormal, float3x3 world, float4 effectRotation)
{
    float3 q = effectRotation.xyz;
    float3 localU = float3(0.0, 0.0, 1.0);
    float3 localV = float3(0.0, 1.0, 0.0);
    localU += 2.0 * cross(q, cross(q, localU) + effectRotation.w * localU);
    localV += 2.0 * cross(q, cross(q, localV) + effectRotation.w * localV);
    float3 effectU = normalize(mul(world, localU));
    float3 effectV = normalize(mul(world, localV));
    float3 incident = normalize(worldPosition - uCameraPosFogPower.xyz);
    float3 reflected = reflect(incident, normalize(worldNormal));
    return 0.5 + float2(0.5 * dot(reflected, effectU), -0.5 * dot(reflected, effectV));
}
