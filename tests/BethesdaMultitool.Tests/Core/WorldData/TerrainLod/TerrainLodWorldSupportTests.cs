using BethesdaMultitool.Core.WorldData.TerrainLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The world check the Fallout 76 ground's five grids (the clipmap) run at load (FO76-TERRLOD T9), so a
///     Starfield-style terrain file leaves the clipmap unloaded, with this reason in the log, instead of being read by
///     the Fallout 76 rule. The <c>.lod</c> grid's fifth field is refused by <c>TerrainClipmapLayout</c> itself
///     (<c>TerrainClipmapLayoutTests</c>).
/// </summary>
public sealed class TerrainLodWorldSupportTests
{
    /// <summary>
    ///     A Fallout 76 terrain file is accepted: no refusal. Near miss: a check that refuses every file turns the
    ///     clipmap off everywhere and leaves Fallout 76 on the near ground in every frame.
    /// </summary>
    [Fact]
    public void Fallout76TerrainFile_IsAccepted()
    {
        Assert.Null(TerrainLodWorldSupport.Refusal(false));
    }

    /// <summary>
    ///     A Starfield-style terrain file is refused, and the reason names it. Near miss: a check that accepts every
    ///     file loads a Starfield-layout file, which the clipmap's Fallout 76 reader was not written for.
    /// </summary>
    [Fact]
    public void StarfieldTerrainFile_IsRefused()
    {
        var refusal = TerrainLodWorldSupport.Refusal(true);
        Assert.NotNull(refusal);
        Assert.Contains("Starfield", refusal, StringComparison.Ordinal);
    }
}
