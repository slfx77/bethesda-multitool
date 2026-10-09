using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     What the RMB scene does with one flat record, decided by FALL.EXE's rules for its default state, marker option off,
///     by day and entered in play (RE-31, read from FALL.EXE 1.07 and the 1.0 CD and independently verified, 2026-10-08;
///     the person objects by B5, 2026-10-09): its role, and for a drawn flat the TEXTURE record the engine draws, which for
///     the block's own flats of archives 502 to 504 and 510 is the climate's nature archive
///     (<see cref="DaggerfallRmbClimate.NatureArchive" />).
/// </summary>
/// <remarks>
///     <para>
///         A block-level (misc) flat, in the loader's order (sub_1e928, <see cref="MiscEvidence" />): a non-zero word at
///         +0xE makes it a kind-8 person object of its own texture at its own position and zeroes the flat's texture
///         (<see cref="DaggerfallRmbSceneFlatRole.Person" />); the person is drawn like a misc flat (mode 4, scale base
///         0x100, brightness 0) unless its texture word is 0 or 0xFFFF (<see cref="SkippedWord" />), and the scene's default
///         state shows every person (<see cref="DaggerfallPersonFlats" />: the FLATS.CFG gate hides none there). Else
///         archives 502 to 504 and 510 become the nature archive with the record masked to 6 bits; then the draw loop skips
///         texture words 0 and 0xFFFF and draws TEXTURE.199 only with the marker option. TEXTURE.210 flats carry a night
///         light whose height is read from record (texture word &amp; 0x31) (<see cref="NightLightRecord" />), which by day
///         is not lit; a person of TEXTURE.210 would carry none.
///     </para>
///     <para>
///         A sub-block flat (sub_84a7c, <see cref="SubBlockEvidence" />): TEXTURE.199 goes to sub_849e4, which creates an
///         object at the composed point only for (record &amp; 0x1F) in 10, 11, 15, 16, 18 and 19
///         (<see cref="MarkerObject" />), and the draw loop draws it only with the marker option; any other archive passes
///         the FLATS.CFG gate (sub_504d8: it zeroes the texture when FLATS.CFG gives it the '?' flag and the options word
///         [[0x195BF8]] has bit 2, DAGGER.GRD or a save-load build, B5; the default state hides nothing, so it is not
///         modeled) and is drawn, TEXTURE.210 at full brightness with a light.
///     </para>
/// </remarks>
/// <param name="Role">What the engine does with the flat.</param>
/// <param name="Archive">The TEXTURE file drawn (after the nature remap), or the record's own archive when not drawn.</param>
/// <param name="Record">The record drawn (after the 6-bit mask of a remap), or the record's own when not drawn.</param>
/// <param name="Remapped">Whether the archive was remapped to the climate's nature archive.</param>
/// <param name="MarkerObject">Whether a sub-block TEXTURE.199 marker also creates an object (sub_849e4).</param>
/// <param name="NightLightRecord">For a block-level TEXTURE.210 flat, the record its night light's height is read from.</param>
internal sealed record DaggerfallRmbSceneFlatPlan(
    DaggerfallRmbSceneFlatRole Role,
    int Archive,
    int Record,
    bool Remapped,
    bool MarkerObject,
    int? NightLightRecord)
{
    /// <summary>The rule the plans follow (2 since B12: a person object is drawn).</summary>
    public const string RuleId = "bmt.daggerfall.rmb.flat-roles/2";

    /// <summary>The TEXTURE set of the editor markers.</summary>
    public const int EditorArchive = DaggerfallSceneFlats.EditorArchive;

    /// <summary>The TEXTURE set of the lights.</summary>
    public const int LightArchive = DaggerfallSceneFlats.FullBrightArchive;

    /// <summary>The evidence of a block-level flat's plan.</summary>
    public const string MiscEvidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-31, verified V7/V8): sub_1e928 (0x1EAB2..0x1EBF9) moves each block flat " +
        "to (X0 + x, H + y, Z0 + z); a non-zero word at +0xE hands it to sub_845f1, which makes a kind-8 person of the " +
        "flat's texture at that position, drawn like a misc flat (B5, " + DaggerfallPersonFlats.RuleId + "), and zeroes " +
        "the flat's texture (75 retail flats); archives 502, 503, 504 and 510 become " +
        "([0x1A94D0] << 7) + (texture & 0x3F), the climate's nature archive (10 retail flats, all 504); a TEXTURE.210 flat " +
        "gets +0x10 = min(height of record (texture & 0x31), 255), the night light's height (2,138 of the 2,145 retail " +
        "210 flats change record under the mask); the draw loop (0x83D3F..0x83EC1) skips texture words 0 and 0xFFFF, draws " +
        "TEXTURE.199 only when the marker option [0x1A5C25] is set, and draws the rest as mode-4 billboards with the scale " +
        "base 0x100, a TEXTURE.210 flat adding a light at Y - 3 x (+0x10) of brightness 0 by day";

    /// <summary>The evidence of a sub-block flat's plan.</summary>
    public const string SubBlockEvidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-31, verified V9): sub_84a7c (0x84CEF..0x84D8F) turns a sub-block " +
        "flat's (x, z) by the sub-block's yaw through sub_8302d (the model-offset turn) and adds (X0 + slot.x, H - 6, " +
        "Z0 - slot.z); TEXTURE.199 goes to sub_849e4, which creates an object only for (record & 0x1F) in 10, 11, 15, 16, " +
        "18, 19; other archives pass the FLATS.CFG gate sub_504d8 (B5: '?' and options bit 2, which the default state " +
        "lacks); the kind-0x2B draw loop (0x83A45..0x83B39) skips " +
        "texture words 0 and 0xFFFF, draws TEXTURE.199 only with the marker option, and draws the rest as mode-4 billboards " +
        "at the composed point, TEXTURE.210 at full brightness 0x3F with a light at (X, Y - 16, Z) of radius +0xE & 0xFF";

    private static readonly int[] ObjectMarkerRecords = [10, 11, 15, 16, 18, 19];

    /// <summary>
    ///     For a person, whether its texture word is 0 or 0xFFFF, which sub_830c7's kind-8 branch skips (B5); no retail
    ///     person carries one.
    /// </summary>
    public bool SkippedWord { get; init; }

    /// <summary>Whether the flat (or the person object it becomes) is drawn as a billboard.</summary>
    public bool IsDrawn => Role == DaggerfallRmbSceneFlatRole.Drawn ||
                           (Role == DaggerfallRmbSceneFlatRole.Person && !SkippedWord);

    /// <summary>The plan of a block-level (misc) flat (see the type remarks).</summary>
    /// <param name="flat">The flat record.</param>
    /// <param name="climate">The scene's climate set (its nature archive).</param>
    /// <returns>The plan.</returns>
    public static DaggerfallRmbSceneFlatPlan ForMisc(DaggerfallRmbFlat flat, DaggerfallRmbClimate climate)
    {
        ArgumentNullException.ThrowIfNull(climate);
        var archive = flat.TextureArchive;
        if (flat.FactionId != 0)
        {
            // B5: the person takes the flat's own texture word, before any nature remap, and no night light.
            return new DaggerfallRmbSceneFlatPlan(DaggerfallRmbSceneFlatRole.Person, archive, flat.TextureRecord, false,
                false, null) { SkippedWord = IsSkipped(flat.TextureBits) };
        }

        if (IsNatureArchive(archive))
        {
            return new DaggerfallRmbSceneFlatPlan(DaggerfallRmbSceneFlatRole.Drawn, climate.NatureArchive,
                flat.TextureBits & 0x3F, true, false, null);
        }

        if (IsSkipped(flat.TextureBits))
        {
            return new DaggerfallRmbSceneFlatPlan(DaggerfallRmbSceneFlatRole.Skipped, archive, flat.TextureRecord, false,
                false, null);
        }

        if (archive == EditorArchive)
        {
            return new DaggerfallRmbSceneFlatPlan(DaggerfallRmbSceneFlatRole.Marker, archive, flat.TextureRecord, false,
                false, null);
        }

        return new DaggerfallRmbSceneFlatPlan(DaggerfallRmbSceneFlatRole.Drawn, archive, flat.TextureRecord, false, false,
            archive == LightArchive ? flat.TextureBits & 0x31 : (int?)null);
    }

    /// <summary>The plan of a sub-block's exterior flat (see the type remarks).</summary>
    /// <param name="flat">The flat record.</param>
    /// <returns>The plan.</returns>
    public static DaggerfallRmbSceneFlatPlan ForSubBlock(DaggerfallRmbFlat flat)
    {
        var archive = flat.TextureArchive;
        if (archive == EditorArchive)
        {
            return new DaggerfallRmbSceneFlatPlan(DaggerfallRmbSceneFlatRole.Marker, archive, flat.TextureRecord, false,
                ObjectMarkerRecords.Contains(flat.TextureBits & 0x1F), null);
        }

        return IsSkipped(flat.TextureBits)
            ? new DaggerfallRmbSceneFlatPlan(DaggerfallRmbSceneFlatRole.Skipped, archive, flat.TextureRecord, false, false,
                null)
            : new DaggerfallRmbSceneFlatPlan(DaggerfallRmbSceneFlatRole.Drawn, archive, flat.TextureRecord, false, false,
                null);
    }

    /// <summary>The plan of a flat object of a block, or null for a model.</summary>
    /// <param name="entry">An object of the block.</param>
    /// <param name="climate">The scene's climate set.</param>
    /// <returns>The plan, or null.</returns>
    public static DaggerfallRmbSceneFlatPlan? Of(DaggerfallRmbSceneObject entry, DaggerfallRmbClimate climate)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Flat is not { } flat)
        {
            return null;
        }

        return entry.Kind == DaggerfallRmbSceneObjectKind.SubBlockFlat ? ForSubBlock(flat) : ForMisc(flat, climate);
    }

    /// <summary>Whether a block flat's archive is one FALL.EXE remaps to the nature archive: 502, 503, 504 or 510.</summary>
    /// <param name="archive">The TEXTURE file number.</param>
    /// <returns>True for 502 to 504 and 510.</returns>
    public static bool IsNatureArchive(int archive)
    {
        return archive is >= 502 and <= 504 or 510;
    }

    /// <summary>Whether the draw loops skip a texture word: 0 and 0xFFFF.</summary>
    /// <param name="textureBits">The flat's texture word.</param>
    /// <returns>True for 0 and 0xFFFF.</returns>
    public static bool IsSkipped(ushort textureBits)
    {
        return textureBits is 0 or 0xFFFF;
    }
}
