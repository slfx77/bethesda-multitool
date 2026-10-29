namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Oblivion's cloud-layer rules read in Oblivion.exe 1.2.0416 (OB-SKYHDR; verified claims C1, C3, C4-C8, C16-C18;
///     docs/formats/oblivion-sky-hdr-20261028.md).
///     <para>
///         Layer identity (R1). Clouds::Initialize 0x53BDB0 (Clouds vtable 0xA56BE0, slot 2) walks the Clouds.nif
///         root's children 0 and 1 (<c>[root+0xB0][k]</c>, checked against the child count at +0xB6) and stores them at
///         Clouds+8+4k; a missing child raises <see cref="MissingLayerMessage" /> (0xA56BF0). The WTHR loader 0x4EDF20
///         stores DNAM at weather+0x18 and CNAM at +0x24, and Clouds::Update 0x53B730 binds layer k's texture from
///         weather+(3k+6)x4 (0x53B9D7), its color from Sky+0xA8 (NAM0 type 9) for layer 0 and Sky+0x54 (type 2) for
///         layer 1 (0x53B792..0x53B8B0), and its speed from DATA byte 2 for layer 0 and byte 1 for layer 1
///         (0x53B8CB..0x53B8EC). So root child 0 (CloudDome:0, 289 vertices) is DNAM + type 9 + byte 2, and child 1
///         (CloudDome:1, 145 vertices) is CNAM + type 2 + byte 1. Near miss: the layers swapped differ on 16 of the
///         verifier's 40 modeled values.
///     </para>
///     <para>
///         Vertex color selector (R3). Clouds::Initialize builds two (1, 0, 0) color entries (0x53BF8D..0x53BFE5) and
///         0x541790 gives child k entry k: it overwrites every vertex's RGB with (1, 0, 0) and keeps its alpha, after
///         creating a missing color array at (1, 1, 1, 1). SKYCLOUDS.vso then computes
///         <c>oD0.rgb = v.x c4 + v.y c5 + v.z c6</c>, so the tint is BlendColor0, the layer's NAM0 color for the hour.
///         Near misses over the 434 retail vertices: the stored RGB as the selector blackens 121 (all on CloudDome:1),
///         and texture alpha alone, without the vertex alpha, differs on 168.
///     </para>
///     <para>
///         Frame time (R2). Clouds::Update advances
///         <c>scroll[k] += wind/255 x dt x byte/255 x fWeatherCloudSpeedMax</c> with dt = [0xB33E9C], written by the timer 0x47D170: max(1, delta ms) x 0.001, 0.166 when the delta exceeds
///         166.67 ms, times fGlobalTimeMultiplier (1.0), and 0 while paused.
///     </para>
/// </summary>
internal static class Tes4SkyCloudRules
{
    /// <summary>Clouds.nif root children the engine requires (0 and 1).</summary>
    internal const int RequiredCloudLayers = 2;

    /// <summary>The engine's own text for a missing Clouds.nif child (0xA56BF0).</summary>
    internal const string MissingLayerMessage = "Missing expected geometry layer in Clouds.nif";

    /// <summary>The timer's cap, in seconds, for a frame longer than <see cref="FrameCapThresholdSeconds" />.</summary>
    internal const float FrameCapSeconds = 0.166f;

    /// <summary>
    ///     The frame delta above which the timer 0x47D170 reports <see cref="FrameCapSeconds" /> (166.67 ms).
    /// </summary>
    internal const float FrameCapThresholdSeconds = 0.16667f;

    /// <summary>The timer's floor: max(1, delta ms) x 0.001.</summary>
    internal const float FrameFloorSeconds = 0.001f;

    /// <summary>
    ///     The cloud layer's vertex colors after Clouds::Initialize: RGB (255, 0, 0) at every vertex, the stored alpha
    ///     kept, or 255 when the shape has no complete color array (0x541790 creates a missing array at (1, 1, 1, 1)
    ///     before the overwrite). The input is never mutated.
    /// </summary>
    /// <param name="stored">The shape's stored RGBA bytes, or null.</param>
    /// <param name="vertexCount">The shape's vertex count.</param>
    /// <returns>A new RGBA array of <paramref name="vertexCount" /> x 4 bytes.</returns>
    internal static byte[] LoadTimeVertexColors(byte[]? stored, int vertexCount)
    {
        if (vertexCount <= 0)
        {
            return [];
        }

        var keepAlpha = stored is not null && stored.Length >= vertexCount * 4;
        var colors = new byte[vertexCount * 4];
        for (var v = 0; v < vertexCount; v++)
        {
            colors[v * 4] = 255;
            colors[(v * 4) + 1] = 0;
            colors[(v * 4) + 2] = 0;
            colors[(v * 4) + 3] = keepAlpha ? stored![(v * 4) + 3] : (byte)255;
        }

        return colors;
    }

    /// <summary>
    ///     The frame time Clouds::Update integrates for a measured frame delta (the timer 0x47D170): 0.166 s when the
    ///     delta exceeds 0.16667 s, else at least 0.001 s. A non-finite or non-positive delta gives 0 (BMT has no
    ///     paused frame; the engine's paused frame also integrates 0). The engine's integer-millisecond quantization is not
    ///     reproduced (Open O-8).
    /// </summary>
    /// <param name="deltaSeconds">The measured frame delta in seconds.</param>
    /// <returns>The seconds to integrate this frame.</returns>
    internal static float CloudFrameSeconds(float deltaSeconds)
    {
        if (!float.IsFinite(deltaSeconds) || deltaSeconds <= 0f)
        {
            return 0f;
        }

        return deltaSeconds > FrameCapThresholdSeconds
            ? FrameCapSeconds
            : MathF.Max(deltaSeconds, FrameFloorSeconds);
    }
}
