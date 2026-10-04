using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>The textures, palettes and texture rows of one XnGine read (<see cref="XnGineModelTextures.Resolve" />).</summary>
/// <param name="Resolutions">One resolution per primitive key, in primitive order.</param>
/// <param name="Images">The document images, one per distinct (companion, record or image).</param>
/// <param name="Samplers">The one sampler every image binds (none without an image).</param>
/// <param name="Palettes">The typed palettes, one per distinct palette.</param>
/// <param name="NativeStates">One <c>bmt.xngine.texture</c> row per image and one <c>bmt.xngine.material</c> row per material.</param>
/// <param name="Diagnostics">The texture and palette diagnostics.</param>
/// <param name="CompanionBytes">The companion bytes the read loaded.</param>
internal sealed record XnGineModelTexturesResult(
    IReadOnlyList<XnGineTextureResolution> Resolutions,
    IReadOnlyList<SceneImage> Images,
    IReadOnlyList<SceneSampler> Samplers,
    IReadOnlyList<ScenePalette> Palettes,
    IReadOnlyList<SceneNativeState> NativeStates,
    IReadOnlyList<SceneDiagnostic> Diagnostics,
    long CompanionBytes)
{
    /// <summary>The texel size a key's portable UVs divide by.</summary>
    /// <exception cref="ArgumentException">The key is not a primitive key of this read.</exception>
    public (int Width, int Height) SizeOf(XnGineTextureKey key)
    {
        foreach (var resolution in Resolutions)
        {
            if (resolution.Key.Key == key.Key)
            {
                return (resolution.Width, resolution.Height);
            }
        }

        throw new ArgumentException("The key is not a primitive key of this read.", nameof(key));
    }
}
