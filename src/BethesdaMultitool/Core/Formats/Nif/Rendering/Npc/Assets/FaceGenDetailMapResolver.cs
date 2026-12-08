using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;

/// <summary>
///     The FaceGen detail map (FaceGenMap1) chosen for a Fallout 3 or New Vegas head: an age and sex detail texture, or
///     the manager's default tile when no file is found.
/// </summary>
/// <param name="Path">The detail texture path that was found; null for the default tile.</param>
/// <param name="Texture">The decoded detail texture; null for the default tile.</param>
internal readonly record struct FaceGenDetailMap(string? Path, DecodedTexture? Texture)
{
    /// <summary>The engine's default detail tile, used when no age and sex detail texture is found.</summary>
    internal static FaceGenDetailMap DefaultTile => default;

    /// <summary>True when no detail texture was found and the default tile applies.</summary>
    internal bool IsDefaultTile => Texture is null;
}

/// <summary>
///     Finds and applies the Fallout 3 and New Vegas FaceGen detail map. The head skin shader computes
///     <c>(Base + 2 * (Map0 - 0.5)) * 4 * Map1</c>; BMT carries one diffuse per head, so the final multiplication by
///     four times the detail map is baked into the composed albedo here.
/// </summary>
internal static class FaceGenDetailMapResolver
{
    /// <summary>
    ///     The FaceGen age BMT assumes for every Fallout 3 and New Vegas NPC. BMT has no reader for the FaceGen age
    ///     control, and the games ship only age-10 detail files (for example <c>headhumanm10.dds</c>), which the
    ///     lookup reaches from every age from 10 to 100 by stepping down in tens, so any adult face resolves to the
    ///     same file as with its true age. A face younger than 10 would find no file in the engine and take the
    ///     default tile.
    /// </summary>
    internal const int AssumedFaceGenAge = 10;

    /// <summary>The oldest age the lookup accepts: GetAsNearestDetailDDSFile requires an age below 101.</summary>
    internal const int MaximumFaceGenAge = 100;

    // BSFaceGenManager's default detail tile: R 0x3E, G 0x41, B 0x3E (alpha 0x40). The Xbox manager stores the bytes
    // 3E 41 3E 40 one at a time at byte offsets 0 to 3 of each texel (facegen_default_fallback_texture.txt:362-373);
    // PC Fallout3.exe stores the dword 0x403E413E (file offset 0x1EF43F), the same bytes in memory. 0x83327BA0 is not
    // a D3D or GPU format code but the pixel format object passed to the NiPixelData constructor, 4 bytes a texel.
    // Its contents are not in the decompile; the channel order is read from its 3-byte neighbour 0x83327BE8, which
    // GetCompressedImage fills R, G, B at byte offsets 0, 1, 2
    // (facegen_esm_to_texture_pipeline_decompiled_pdb_xenon.txt:2542-2583), and from Gamebryo's PC RGBA32 layout,
    // red in byte 0. FaceGenHeadShaderFamilyResolver keeps the same bytes for its generic fallback. Oblivion's PC tile
    // (0x40 on every channel) is a different payload and stays on its own path.
    private const byte DefaultTileRed = 0x3E;
    private const byte DefaultTileGreen = 0x41;
    private const byte DefaultTileBlue = 0x3E;

    /// <summary>True for the games whose head composer binds this detail map: Fallout 3 and New Vegas.</summary>
    /// <param name="game">The actor's game.</param>
    /// <returns>Whether the head albedo takes the Fallout detail map.</returns>
    internal static bool AppliesTo(BethesdaGame game)
    {
        return game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
    }

    /// <summary>
    ///     The detail texture paths BSFaceGenManager::GetAsNearestDetailDDSFile tries, in order (Xbox 0x824881C8,
    ///     facegen_shader_binding_decompiled_pdb_xenon.txt:1092-1140): the head texture path cut at its extension, then
    ///     <c>M</c>, or <c>F</c> for a female, then the age, then <c>.dds</c> (format <c>Textures\%s%c%d.dds</c> at
    ///     0x82066648). It tries the exact age, then the age rounded down to a multiple of ten, stepping down by ten
    ///     while the age is not negative, so age 0 is tried last. An age outside 0 to 100 tries nothing.
    /// </summary>
    /// <param name="headTexturePath">The race head texture path, with its <c>textures\</c> prefix.</param>
    /// <param name="isFemale">Whether the head is female.</param>
    /// <param name="age">The FaceGen age.</param>
    /// <returns>The candidate paths, without repeats, in lookup order.</returns>
    internal static IReadOnlyList<string> CandidatePaths(string headTexturePath, bool isFemale, int age)
    {
        ArgumentNullException.ThrowIfNull(headTexturePath);
        if (age is < 0 or > MaximumFaceGenAge)
        {
            return [];
        }

        var separator = headTexturePath.LastIndexOfAny(['\\', '/']);
        var extension = headTexturePath.LastIndexOf('.');
        if (extension <= separator + 1)
        {
            return [];
        }

        var stem = headTexturePath[..extension];
        var sex = isFemale ? 'F' : 'M';
        var candidates = new List<string> { $"{stem}{sex}{age}.dds" };
        for (var rounded = age / 10 * 10; rounded >= 0; rounded -= 10)
        {
            if (rounded != age)
            {
                candidates.Add($"{stem}{sex}{rounded}.dds");
            }
        }

        return candidates;
    }

    /// <summary>Finds the first candidate detail texture the resolver can load, or the default tile.</summary>
    /// <param name="textureResolver">The texture resolver whose archives are probed.</param>
    /// <param name="headTexturePath">The race head texture path, with its <c>textures\</c> prefix.</param>
    /// <param name="isFemale">Whether the head is female.</param>
    /// <param name="age">The FaceGen age; <see cref="AssumedFaceGenAge" /> unless a caller knows better.</param>
    /// <returns>The detail texture found, or <see cref="FaceGenDetailMap.DefaultTile" />.</returns>
    internal static FaceGenDetailMap Resolve(
        NifTextureResolver textureResolver,
        string headTexturePath,
        bool isFemale,
        int age = AssumedFaceGenAge)
    {
        ArgumentNullException.ThrowIfNull(textureResolver);
        foreach (var candidate in CandidatePaths(headTexturePath, isFemale, age))
        {
            var texture = textureResolver.GetTexture(candidate);
            if (texture != null)
            {
                return new FaceGenDetailMap(candidate, texture);
            }
        }

        return FaceGenDetailMap.DefaultTile;
    }

    /// <summary>
    ///     Multiplies a composed head albedo by four times the detail map: the detail texture sampled at each output
    ///     texel, or the constant default tile.
    /// </summary>
    /// <param name="albedo">The composed BaseMap and Map0 albedo; it is not modified.</param>
    /// <param name="detailMap">The detail map from <see cref="Resolve" />.</param>
    /// <returns>A new texture with the detail term applied; alpha is kept.</returns>
    internal static DecodedTexture Apply(DecodedTexture albedo, FaceGenDetailMap detailMap)
    {
        ArgumentNullException.ThrowIfNull(albedo);
        return detailMap.Texture is { } detail
            ? FaceGenHeadShaderFamilyResolver.ApplyDetailModulation(albedo, detail)
            : ApplyDefaultTile(albedo);
    }

    /// <summary>
    ///     Multiplies a composed head albedo by four times the default tile. The tile is constant, so it is applied per
    ///     channel without filtering, with the same rounding as <see cref="FaceGenHeadShaderFamilyResolver" />.
    /// </summary>
    /// <param name="albedo">The composed albedo; it is not modified.</param>
    /// <returns>A new texture with the default detail term applied; alpha is kept.</returns>
    internal static DecodedTexture ApplyDefaultTile(DecodedTexture albedo)
    {
        ArgumentNullException.ThrowIfNull(albedo);
        var sourcePixels = albedo.Pixels;
        var outputPixels = new byte[sourcePixels.Length];
        for (var index = 0; index + 3 < sourcePixels.Length; index += 4)
        {
            outputPixels[index] = Modulate(sourcePixels[index], DefaultTileRed);
            outputPixels[index + 1] = Modulate(sourcePixels[index + 1], DefaultTileGreen);
            outputPixels[index + 2] = Modulate(sourcePixels[index + 2], DefaultTileBlue);
            outputPixels[index + 3] = sourcePixels[index + 3];
        }

        return DecodedTexture.FromBaseLevel(outputPixels, albedo.Width, albedo.Height);
    }

    private static byte Modulate(byte channelValue, byte modulationValue)
    {
        var scaled = channelValue * (modulationValue / 255f) * 4f;
        return (byte)Math.Clamp((int)MathF.Round(scaled), 0, 255);
    }
}
