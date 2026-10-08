namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     How a Daggerfall scene builds its flat quads (<see cref="DaggerfallSceneFlats" />): the RDB rule of slice S3 (the RDB
///     loader's lift, TEXTURE.210 drawn full bright) or, since slice S4, the RMB block-level rule (no lift, never full
///     bright), each read from FALL.EXE (RE-26, <c>docs/formats/daggerfall-fall-exe-scene-placement-20261006.md</c> section
///     5). Everything else a quad declares is shared, because one draw path serves RDB, RMB and terrain flats
///     (sub_154D00 .. draw_flat): the size factor (256 + ScaleX) &amp; 0xFFFF, the mode-4 anchor, the camera-plane facing,
///     the texture layout and index-0 transparency.
/// </summary>
internal sealed class DaggerfallSceneFlatStyle
{
    /// <summary>The anchor rule of an RMB block-level flat.</summary>
    public const string RmbAnchorRule =
        "FALL.EXE draws an RMB flat bottom-anchored on its object position (mode 4, sub_154FD8, with the scale base " +
        "0x100 of every RDB, RMB and terrain flat) and never lifts it (the lift is rdb_parse_objects' alone, " +
        "0x3677F..0x367B9; RE-26 section 5: RMB flats are not lifted, so their stored Y is the base): the quad spans " +
        "y = 0 to height x factor native units above the stored position; a block-level flat's position also gains the " +
        "terrain height (sub_1E928 0x1EAB2..0x1EADE, through sub_14B45B), which a block read alone does not model";

    /// <summary>The brightness rule of an RMB block-level flat.</summary>
    public const string RmbBrightnessRule =
        "FALL.EXE does not draw RMB block-level flats (kind 0x38) full bright: at night it adds a light and a " +
        "brightness formula, by day brightness 0 and no light (0x83DCA..0x83E5C), so every RMB flat material is lit, " +
        "TEXTURE.210 included (the RDB full-bright rule covers RDB kinds 0x21, 0x22 and 0x2C only)";

    private DaggerfallSceneFlatStyle(bool lifted, bool fullBrightTexture210, string spriteFormat, string spriteKind,
        string anchorRule)
    {
        Lifted = lifted;
        FullBrightTexture210 = fullBrightTexture210;
        SpriteFormat = spriteFormat;
        SpriteKind = spriteKind;
        AnchorRule = anchorRule;
    }

    /// <summary>The RDB rule (slice S3): lifted by rdb_parse_objects, TEXTURE.210 unlit; the sprite ids of slice S3.</summary>
    public static DaggerfallSceneFlatStyle Rdb { get; } = new(true, true, DaggerfallSceneFlats.SpriteFormat,
        DaggerfallSceneFlats.SpriteKind, DaggerfallSceneFlats.AnchorRule);

    /// <summary>The RMB block-level rule (slice S4): not lifted, always lit, with its own sprite ids.</summary>
    public static DaggerfallSceneFlatStyle RmbBlock { get; } = new(false, false, "bmt.daggerfall.rmb.flat",
        "bmt.daggerfall.rmb.sprite", RmbAnchorRule);

    /// <summary>Whether the quad hangs from the RDB loader's lift (else its bottom is the stored position).</summary>
    public bool Lifted { get; }

    /// <summary>Whether a TEXTURE.210 sprite is drawn full bright (an unlit material).</summary>
    public bool FullBrightTexture210 { get; }

    /// <summary>The source format of a sprite document (an intermediate the composition re-states).</summary>
    public string SpriteFormat { get; }

    /// <summary>The native row kind of a sprite.</summary>
    public string SpriteKind { get; }

    /// <summary>The anchor rule every quad of this style follows.</summary>
    public string AnchorRule { get; }

    /// <summary>Whether a sprite of a TEXTURE archive is drawn full bright under this style.</summary>
    /// <param name="archive">The TEXTURE file number.</param>
    /// <returns>True for TEXTURE.210 under the RDB rule; false otherwise.</returns>
    public bool IsFullBright(int archive)
    {
        return FullBrightTexture210 && archive == DaggerfallSceneFlats.FullBrightArchive;
    }
}
