namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     What FALL.EXE's FLATS.CFG gate does with a person's texture (sub_845f1, B5; <see cref="DaggerfallPersonFlats" />): the
///     gate hides a person only while the options word has bit 2, which the scenes' default state does not have.
/// </summary>
internal enum DaggerfallPersonGate
{
    /// <summary>FLATS.CFG was not read, so whether the gate applies is not known.</summary>
    Unknown,

    /// <summary>FLATS.CFG lists the texture without the '?' flag: never hidden by the gate.</summary>
    Never,

    /// <summary>
    ///     FLATS.CFG gives the texture the '?' flag: hidden while the options word has bit 2 (DAGGER.GRD exists, or the
    ///     location is built while a save loads).
    /// </summary>
    Parental,

    /// <summary>
    ///     FLATS.CFG does not list the texture: the gate reads byte 6 of linear address 0, the real-mode interrupt table
    ///     (0x70 under DOSBox-X, bit 1 clear, so never hidden there; on another machine that byte decides).
    /// </summary>
    Unlisted
}
