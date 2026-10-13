using System.Collections.Frozen;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The measured binding tables the object alpha rule (<see cref="BosObjectAlpha" />) needs where the data in hand does
///     not carry the PS2 binding: a texture exported alone (no mesh), and an Xbox mesh (no ALPHA_1, no PRIM). Keyed by the
///     <see cref="BosAssetHash" /> tag, which both discs share. Every entry was measured on the retail discs by this
///     package's census (TestOutput/bos-objalpha-impl-20261012/scratch/scripts) and is re-measured by the Bucket-B test
///     BosObjectAlphaRetailTests, which fails on any drift.
/// </summary>
/// <remarks>
///     <para>
///         Texture bindings (census_bindings.py over the OBJ-ALPHA verifier's pair cache): the (mesh, texture) pairs of the
///         55 PS2 DDFs by the spec-15.1 slot tables, each type-1 slot with the first type-2 slot after it and class 1's
///         <c>+0xB8</c> / <c>+0xBC</c>, WITHOUT the class-3 records whose <c>+0xC0</c> is not 0 (the class-3 slot fix-up at
///         0x0012F808 skips them, bnel 0x0012F820): 738 pairs, 524 with a PS2 mesh and a decodable texture, binding 437
///         textures. By the ALPHA_1 classes binding them: 374 0x01 only, 1 0x01 and 0x29, 36 0x09 only, 15 0x29 only,
///         1 0x09 and 0x29, 1 0x29 and 0x48, 9 0x48 only. A texture is <see cref="BosObjectTextureBinding.Additive" />
///         when every binding is 0x48 (9), <see cref="BosObjectTextureBinding.Auxiliary" /> when none is 0x01 and not all
///         are 0x48 (53), else <see cref="BosObjectTextureBinding.Transparency" />, the default for every tag not listed.
///         ⚑ An oracle outside these tables agrees: the Xbox port stores a' = 2a on exactly the 7 additive textures whose
///         Xbox index image equals the PS2 one and a' = (256 - 2a) &amp; 0xFF on all 536 other index-equal TFX-3 twins
///         (46 auxiliary, 320 bound to 0x01, 170 bound to no object mesh; 3 more read both ways, census_polarity.py).
///     </para>
///     <para>
///         Xbox mesh class (census_meshes.py, all 648 mesh tags of both discs): the Xbox mesh's <c>+0x10</c> flags byte
///         equals the PS2 twin's <c>+0x10</c> low byte on 648 of 648, and flags &amp; 0x18 gives the PS2 ALPHA_1 class on
///         636 (0x10 -> 0x09, 0x18 -> 0x29, 0x08 -> 0x48, else 0x01); the 12 others are listed. ⛔ Rivals: "0x88 additive,
///         else 0x01" misses 170, "0x10 environment, else 0x01" misses 83. PRIM: the PS2 draws a context-1 batch with
///         blending off (0x11C) in exactly three meshes, on every batch of each; the Xbox stores no PRIM.
///     </para>
/// </remarks>
internal static class BosObjectAlphaTable
{
    /// <summary>The Xbox flag that marks an environment pass (reflect.xpu, PS2 flag 0x10).</summary>
    private const int XboxEnvironmentFlag = 0x10;

    /// <summary>The Xbox flag the blended classes carry (with 0x80 the additive draw at 0x00077EA0).</summary>
    private const int XboxBlendFlag = 0x08;

    /// <summary>The textures bound only to ALPHA_1 0x48 meshes (Corona_16_Warehouse, the COR_ glows, cobwebs, fireballs).</summary>
    private static readonly uint[] AdditiveTextureTags =
    [
        0x2DFD7523, 0x51D7D45F, 0x93B9C0EB, 0xA12D5EC7, 0xAB6334CA, 0xAF92C940,
        0xAFEF6DFC, 0xC2DF853D, 0xF8275956
    ];

    /// <summary>
    ///     The textures bound to no ALPHA_1 0x01 mesh and not only to 0x48 meshes: 36 bound only to 0x09, 15 only to 0x29,
    ///     4B930CAE to 0x09 and 0x29, 8411DFDF to 0x29 and 0x48 (the IntDiner windows; the Xbox stores it inverted).
    /// </summary>
    private static readonly uint[] AuxiliaryTextureTags =
    [
        // 0x09 only
        0x0E36F903, 0x15826445, 0x1C634426, 0x2AEAD32B, 0x2B6AEDB5, 0x3CF10232,
        0x3F69B3BB, 0x608FA1CE, 0x63E285C0, 0x7085233D, 0x70A55897, 0x72690F63,
        0x757E1E41, 0x7940C37B, 0x7B4F5195, 0x808CC1F0, 0x82A226EC, 0x83AC8FE1,
        0x8A09F271, 0x98547A2E, 0x9B87DB4D, 0xA7192B8A, 0xABBAA956, 0xB10ADFAA,
        0xBE41D7DC, 0xC320CBD2, 0xC3947A73, 0xC9D22D12, 0xCB302AF1, 0xE08C06C7,
        0xE2662366, 0xE71B9D7A, 0xEA5AB4EC, 0xED42B464, 0xF8CBEC4F, 0xFC176EE4,

        // 0x29 only
        0x13455EDA, 0x1E79F138, 0x1FA79638, 0x36764657, 0x39E2BC9E, 0x4B49A74A,
        0x4D7C2274, 0x5B729125, 0x5BDA4034, 0x66C532D3, 0xA438AE78, 0xB872F852,
        0xBBE14D04, 0xC9F3EC7A, 0xF589F684,

        // 0x09 and 0x29; 0x29 and 0x48
        0x4B930CAE, 0x8411DFDF
    ];

    /// <summary>The meshes the PS2 draws with only context-1 batches of blending off (PRIM 0x11C).</summary>
    private static readonly uint[] UnblendedMeshTags =
    [
        0x90B64264, // apple
        0xBF8FDF63, // DOOR_Chain_Link_Gate_5019
        0xE17D69FC // hardwood
    ];

    /// <summary>The Xbox meshes whose flags &amp; 0x18 miss the PS2 twin's ALPHA_1 class, with that class.</summary>
    private static readonly (uint Tag, BosObjectAlphaClass Class)[] XboxClassExceptionEntries =
    [
        // Flags 0x18 (an environment pass plus 0x08) on ALPHA_1 0x48 meshes: the IntDiner windows (BAR, T_GAZ).
        (0x25E50731, BosObjectAlphaClass.Additive), (0x3ADC327B, BosObjectAlphaClass.Additive),
        (0x74E5A365, BosObjectAlphaClass.Additive), (0xA2212BD6, BosObjectAlphaClass.Additive),
        (0xA80F45BC, BosObjectAlphaClass.Additive), (0xE07215C4, BosObjectAlphaClass.Additive),
        (0xF02DF729, BosObjectAlphaClass.Additive), (0xF4D09AC1, BosObjectAlphaClass.Additive),

        // Flags 0x00 on an ALPHA_1 0x48 mesh: Corona_19_IntDiner_IW_2B, which the Xbox draws as an alpha-tested card.
        (0xAB6318E2, BosObjectAlphaClass.Additive),

        // Flags 0x08 or 0x09 on ALPHA_1 0x01 meshes, which the Xbox draws additive: WIN_grg_win03b, FOG_test / FOG_smoke,
        // cult_object_4_glass_top_5817.
        (0x45ACD7B7, BosObjectAlphaClass.Translucent), (0xAB5864F1, BosObjectAlphaClass.Translucent),
        (0xBE083FA1, BosObjectAlphaClass.Translucent)
    ];

    /// <summary>The 9 additive-only texture tags.</summary>
    public static FrozenSet<uint> AdditiveTextures { get; } = AdditiveTextureTags.ToFrozenSet();

    /// <summary>The 53 auxiliary texture tags.</summary>
    public static FrozenSet<uint> AuxiliaryTextures { get; } = AuxiliaryTextureTags.ToFrozenSet();

    /// <summary>The 3 mesh tags the PS2 draws with blending off.</summary>
    public static FrozenSet<uint> UnblendedMeshes { get; } = UnblendedMeshTags.ToFrozenSet();

    /// <summary>The 12 Xbox class exceptions.</summary>
    public static FrozenDictionary<uint, BosObjectAlphaClass> XboxClassExceptions { get; } =
        XboxClassExceptionEntries.ToFrozenDictionary(static entry => entry.Tag, static entry => entry.Class);

    /// <summary>What a texture's alpha means outside a mesh, by the meshes that bind it (see the type remarks).</summary>
    /// <param name="textureTag">The texture's tag.</param>
    /// <returns>The binding; <see cref="BosObjectTextureBinding.Transparency" /> for a tag not listed.</returns>
    public static BosObjectTextureBinding Binding(uint textureTag)
    {
        if (AdditiveTextures.Contains(textureTag))
        {
            return BosObjectTextureBinding.Additive;
        }

        return AuxiliaryTextures.Contains(textureTag)
            ? BosObjectTextureBinding.Auxiliary
            : BosObjectTextureBinding.Transparency;
    }

    /// <summary>True for a texture bound only to ALPHA_1 0x48 meshes, whose Xbox palette stores a' = 2a.</summary>
    /// <param name="textureTag">The texture's tag.</param>
    /// <returns>Whether it is additive-only.</returns>
    public static bool IsAdditiveTexture(uint textureTag)
    {
        return AdditiveTextures.Contains(textureTag);
    }

    /// <summary>True for a mesh the PS2 draws with blending off on every context-1 batch (PRIM 0x11C).</summary>
    /// <param name="meshTag">The mesh's tag.</param>
    /// <returns>Whether its PS2 twin is unblended.</returns>
    public static bool IsUnblendedOnPs2(uint meshTag)
    {
        return UnblendedMeshes.Contains(meshTag);
    }

    /// <summary>The PS2 class an Xbox mesh's flags give alone: 0x10 -> 0x09, 0x18 -> 0x29, 0x08 -> 0x48, else 0x01.</summary>
    /// <param name="renderFlags">The Xbox mesh's <c>+0x10</c>.</param>
    /// <returns>The class.</returns>
    public static BosObjectAlphaClass XboxFlagClass(byte renderFlags)
    {
        return (renderFlags & (XboxEnvironmentFlag | XboxBlendFlag)) switch
        {
            XboxEnvironmentFlag => BosObjectAlphaClass.Environment,
            XboxEnvironmentFlag | XboxBlendFlag => BosObjectAlphaClass.FixedAdditive,
            XboxBlendFlag => BosObjectAlphaClass.Additive,
            _ => BosObjectAlphaClass.Translucent
        };
    }

    /// <summary>The PS2 class of an Xbox mesh: the exception table's entry, else <see cref="XboxFlagClass" />.</summary>
    /// <param name="meshTag">The mesh's tag.</param>
    /// <param name="renderFlags">The Xbox mesh's <c>+0x10</c>.</param>
    /// <param name="fromTable">True when the exception table answered.</param>
    /// <returns>The class.</returns>
    public static BosObjectAlphaClass XboxClass(uint meshTag, byte renderFlags, out bool fromTable)
    {
        fromTable = XboxClassExceptions.TryGetValue(meshTag, out var listed);
        return fromTable ? listed : XboxFlagClass(renderFlags);
    }
}
