using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;

/// <summary>
///     How a game bakes the FaceGen texture delta (FaceGenMap0) from EGT symmetric morphs: how many leading morphs
///     contribute and how the accumulated signed delta is encoded into one byte per channel.
/// </summary>
/// <param name="MorphLimit">
///     The number of leading EGT symmetric morphs that contribute; <see cref="int.MaxValue" /> uses every morph the
///     coefficients and the EGT both provide.
/// </param>
/// <param name="Encoding">How the accumulated signed delta is encoded into a byte per channel.</param>
internal readonly record struct FaceGenEngineTextureRecipe(
    int MorphLimit,
    FaceGenTextureMorpher.DeltaTextureEncodingMode Encoding)
{
    /// <summary>
    ///     The Fallout 3 and New Vegas setting <c>uiEGTClampSize:General</c>, value 30 (0x1E): the Xbox MemDebug
    ///     .data at 0x83245318, the four <c>push dword [0x10FE2F0]</c> before the calls to 0x5FB240 in Fallout3.exe,
    ///     and <c>push 0x1E</c> beside the setting name in the New Vegas GECK at 0xCF7343. No default INI overrides it.
    ///     BSFaceGenModel::ApplyCoordinateTexturingToMesh caps its morph loop with it
    ///     (facegen_esm_to_texture_pipeline_decompiled_pdb_xenon.txt:678-739); heads and bodies both pass it
    ///     (body_tint_decompiled.txt:1227).
    /// </summary>
    internal const int FalloutEgtClampSize = 30;

    /// <summary>A morph limit that keeps every morph the coefficients and the EGT both provide.</summary>
    internal const int AllMorphs = int.MaxValue;

    /// <summary>
    ///     Selects the recipe of <paramref name="game" />. Fallout 3 and New Vegas bake from the first 30 morphs and
    ///     encode with floor: byte = trunc((floor(clamp(v, -255, 255)) + 255) * 0.5), the encoder
    ///     BSFaceGenImage::GetCompressedImage (New Vegas GECK 0x6899A0 with the constants -255, 255 and 0.5, Xbox
    ///     0x8247F6A0, facegen_esm_to_texture_pipeline_decompiled_pdb_xenon.txt:2565-2582). Every other game keeps
    ///     the recipe BMT used before: every morph, truncating encode.
    /// </summary>
    /// <param name="game">The game whose FaceGen texture bake is reproduced.</param>
    /// <returns>The morph limit and delta encoding of that game.</returns>
    internal static FaceGenEngineTextureRecipe For(BethesdaGame game)
    {
        return game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas
            ? new FaceGenEngineTextureRecipe(
                FalloutEgtClampSize,
                FaceGenTextureMorpher.DeltaTextureEncodingMode.EngineCompressed255Half)
            : new FaceGenEngineTextureRecipe(
                AllMorphs,
                FaceGenTextureMorpher.DeltaTextureEncodingMode.EngineCompressed255HalfTruncate);
    }

    /// <summary>A short provenance description, for generated asset recipes and logs.</summary>
    /// <returns>The morph limit and the encoding in words.</returns>
    internal string Describe()
    {
        var morphs = MorphLimit == AllMorphs ? "all EGT morphs" : $"first {MorphLimit} EGT morphs";
        var encoding = Encoding switch
        {
            FaceGenTextureMorpher.DeltaTextureEncodingMode.EngineCompressed255Half => "floor encode",
            FaceGenTextureMorpher.DeltaTextureEncodingMode.EngineCompressed255HalfTruncate => "truncating encode",
            FaceGenTextureMorpher.DeltaTextureEncodingMode.Centered128 => "128-centered encode",
            _ => Encoding.ToString()
        };
        return $"{morphs}, {encoding}";
    }
}
