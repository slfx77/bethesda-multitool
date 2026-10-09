namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     What FALL.EXE does with one RMB flat record in its default state (marker option off, by day, a location entered in
///     play), read from the block loader and the draw path (RE-31 and B5; <see cref="DaggerfallRmbSceneFlatPlan" />).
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
    ///     A block-level flat whose word at +0xE (its faction) is not zero: sub_1e928 hands it to sub_845f1, which makes a
    ///     kind-8 person of the flat's own texture at the flat's composed position, and zeroes the block flat's texture.
    ///     FALL.EXE draws the person exactly like a misc flat (B5, <see cref="DaggerfallPersonFlats" />), so the scene draws
    ///     it as the flat's billboard unless its texture word is 0 or 0xFFFF, which the person draw skips.
    /// </summary>
    Person,

    /// <summary>A texture word of 0 or 0xFFFF, which the draw loops skip.</summary>
    Skipped
}
