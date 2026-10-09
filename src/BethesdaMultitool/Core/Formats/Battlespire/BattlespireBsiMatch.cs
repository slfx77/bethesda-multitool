namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>Which rule answered a Battlespire texture stem's BSI.BSA lookup (<see cref="BattlespireBsiLookup" />).</summary>
internal enum BattlespireBsiMatch
{
    /// <summary>
    ///     The first entry GAME.EXE's findfirst pattern matches is the stem's own name, <c>STEM.BSI</c> (686 of the 701
    ///     retail name keys).
    /// </summary>
    Exact,

    /// <summary>
    ///     The first entry the pattern matches is a LONGER name: <c>strut0</c> takes <c>STRUT01.BSI</c>, and <c>gold</c>
    ///     takes <c>GOLD00.BSI</c> though <c>GOLD.BSI</c> follows it in the directory (7 of the 701 retail name keys).
    /// </summary>
    Prefix,

    /// <summary>
    ///     No entry matches, so GAME.EXE draws the plane as the solid fill word 0xFFFE
    ///     (<see cref="BattlespireTextureName.UnresolvedFillWord" />), white: the 8 retail hand keys of EPUNCH.3D.
    /// </summary>
    Unresolved,

    /// <summary>
    ///     A model read's companion source answers names only (Shared's sibling resolver), so only <c>STEM.BSI</c> could be
    ///     asked and the first-match rule was not applied. BMT's classic companions answer GAME.EXE's pattern and never
    ///     produce this, and neither does <see cref="BattlespireTextureResolver" />.
    /// </summary>
    ExactNameOnly
}
