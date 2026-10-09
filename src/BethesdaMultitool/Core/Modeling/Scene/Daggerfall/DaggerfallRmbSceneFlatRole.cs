namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     What FALL.EXE does with one RMB flat record in its default state (marker option off, by day), read from the block
///     loader and the draw path (RE-31; <see cref="DaggerfallRmbSceneFlatPlan" />).
/// </summary>
internal enum DaggerfallRmbSceneFlatRole
{
    /// <summary>Drawn as a mode-4 billboard of its (possibly remapped) TEXTURE record.</summary>
    Drawn,

    /// <summary>
    ///     A TEXTURE.199 editor marker: drawn only with the <c>marker</c> option ([0x1A5C25]), so the scene keeps it in its
    ///     markers row and draws no billboard.
    /// </summary>
    Marker,

    /// <summary>
    ///     A block-level flat whose word at +0xE is not zero: sub_1e928 hands it to sub_845f1 as a separate object (texture
    ///     and that word passed; not read) and zeroes the block flat's texture, so the block flat is never drawn.
    /// </summary>
    Person,

    /// <summary>A texture word of 0 or 0xFFFF, which the draw loops skip.</summary>
    Skipped
}
