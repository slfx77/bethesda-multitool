using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The production <see cref="IBosLevelSceneTextureCodec" />: world textures through <see cref="BosWorldTextureCodec" />
///     (slice S3), the water texture through <see cref="BosTexture" /> (PS2) or <see cref="BosXboxTexture" /> (Xbox), and
///     the PNG through <see cref="IndexedPngEncoder" />. Nothing here maps an index to a color: the indices leave unchanged.
/// </summary>
internal sealed class BosLevelSceneTextureCodec : IBosLevelSceneTextureCodec
{
    /// <summary>The shared instance (the codec holds no state).</summary>
    public static BosLevelSceneTextureCodec Instance { get; } = new();

    /// <inheritdoc />
    public bool TryDecodeWorldTexture(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor,
        out BosWorldTextureImage image, out string error)
    {
        return BosWorldTextureCodec.TryDecode(chunk, descriptor, out image, out error);
    }

    /// <inheritdoc />
    public bool TryDecodeTexture(byte[] section, string name, out BosTexture texture, out string error)
    {
        return BosTexture.TryParse(section, name, out texture, out error);
    }

    /// <inheritdoc />
    public bool TryDecodeXboxTexture(byte[] section, string name, out BosXboxTexture texture, out string error)
    {
        return BosXboxTexture.TryParse(section, name, out texture, out error);
    }

    /// <inheritdoc />
    public byte[] EncodeIndexedPng(int width, int height, byte[] indices, byte[] paletteRgb, byte[] transparency)
    {
        return IndexedPngEncoder.Encode(width, height, indices, paletteRgb, transparency);
    }
}
