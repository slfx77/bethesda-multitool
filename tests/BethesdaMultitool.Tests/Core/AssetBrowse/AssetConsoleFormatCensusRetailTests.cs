using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The header census over retail archives, opened in place as Explore opens a lone archive (opt-in with
///     <c>RUN_BUCKET_B=1</c>; skipped when the data is missing), with the extraction's PlayStation 3 rule.
///     <para>
///         Pinned counts: measured on 2026-12-08 with a read-only Python model of the census (its own BSA reader, the
///         same heads, the NIF version gate and the DDX magic), never this code. The Xbox 360 and PlayStation 3 mesh
///         archives each hold little-endian NIFs among the big-endian ones (29 and 33: interface test animations,
///         trigger boxes, terminal interfaces, and on the PlayStation 3 four Pip-Boy arms), so "every NIF big-endian"
///         is not what the archives hold. The Xbox 360 textures' 866 3XDR entries equal the count
///         <c>NifDdxThreeXdrChainRetailTests</c> pins from its own digest.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class AssetConsoleFormatCensusRetailTests
{
    /// <summary>
    ///     Xbox 360 Final <c>Fallout - Meshes.bsa</c>: 14,925 NIFs, all read; 14,896 big-endian, read as console (no
    ///     rule proves the Xbox 360), and 29 little-endian, PC form.
    /// </summary>
    [Fact]
    public void X360FinalMeshes_AreConsoleSaveTwentyNinePcFormFiles()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.NewVegasBuilds.X360Final2010("Fallout - Meshes.bsa");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The Xbox 360 Final Fallout - Meshes.bsa"));
        using var session = AssetBrowseSession.OpenArchive(path!);

        var census = AssetConsoleFormatCensus.Run(session, null, TestContext.Current.CancellationToken);

        Assert.Equal(14_925, census.CandidateCount);
        Assert.Equal(0, census.NotRead);
        Assert.Equal(14_896, Count(census, AssetConsoleFormat.ConsoleBigEndian));
        Assert.Equal(29, Count(census, AssetConsoleFormat.PcForm));
        Assert.Equal(AssetConsoleFormat.PcForm, FormatOf(census, @"meshes\triggers\trigactorbox01.nif"));
    }

    /// <summary>Xbox 360 Final <c>Fallout - Textures.bsa</c>: 22,616 DDX textures, all read: 21,750 3XDO and 866 3XDR.</summary>
    [Fact]
    public void X360FinalTextures_Are3XdoAnd3Xdr()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.NewVegasBuilds.X360Final2010("Fallout - Textures.bsa");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The Xbox 360 Final Fallout - Textures.bsa"));
        using var session = AssetBrowseSession.OpenArchive(path!);

        var census = AssetConsoleFormatCensus.Run(session, null, TestContext.Current.CancellationToken);

        Assert.Equal(22_616, census.CandidateCount);
        Assert.Equal(0, census.NotRead);
        Assert.Equal(21_750, Count(census, AssetConsoleFormat.Ddx3Xdo));
        Assert.Equal(866, Count(census, AssetConsoleFormat.Ddx3Xdr));
    }

    /// <summary>
    ///     PlayStation 3 Final <c>FALLOUT - MESHES.BSA</c>, read inside its install (EBOOT.BIN beside it proves the
    ///     platform): 14,858 NIFs, all read; 14,825 big-endian, read as PlayStation 3, none as plain console; 33 PC form.
    /// </summary>
    [Fact]
    public void Ps3FinalMeshes_ArePlayStation3SaveThirtyThreePcFormFiles()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.NewVegasBuilds.Ps3Final2010("FALLOUT - MESHES.BSA");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The PlayStation 3 Final FALLOUT - MESHES.BSA"));
        using var session = AssetBrowseSession.OpenArchive(path!);

        var census = AssetConsoleFormatCensus.Run(session, null, TestContext.Current.CancellationToken);

        Assert.Equal(14_858, census.CandidateCount);
        Assert.Equal(0, census.NotRead);
        Assert.Equal(14_825, Count(census, AssetConsoleFormat.PlayStation3));
        Assert.Equal(0, Count(census, AssetConsoleFormat.ConsoleBigEndian));
        Assert.Equal(33, Count(census, AssetConsoleFormat.PcForm));
    }

    /// <summary>PlayStation 3 Final <c>FALLOUT - TEXTURES.BSA</c>: 11,466 DDX textures, every one 3PZO.</summary>
    [Fact]
    public void Ps3FinalTextures_Are3Pzo()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.NewVegasBuilds.Ps3Final2010("FALLOUT - TEXTURES.BSA");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The PlayStation 3 Final FALLOUT - TEXTURES.BSA"));
        using var session = AssetBrowseSession.OpenArchive(path!);

        var census = AssetConsoleFormatCensus.Run(session, null, TestContext.Current.CancellationToken);

        Assert.Equal(11_466, census.CandidateCount);
        Assert.Equal(0, census.NotRead);
        Assert.Equal(11_466, Count(census, AssetConsoleFormat.Ddx3Pzo));
    }

    /// <summary>The PC retail disc's <c>Fallout - Meshes.bsa</c>: 14,881 NIFs, every one PC form.</summary>
    [Fact]
    public void SteamDiscMeshes_AreAllPcForm()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.NewVegasBuilds.SteamDisc2010("Fallout - Meshes.bsa");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The Steam Disc Final Fallout - Meshes.bsa"));
        using var session = AssetBrowseSession.OpenArchive(path!);

        var census = AssetConsoleFormatCensus.Run(session, null, TestContext.Current.CancellationToken);

        Assert.Equal(14_881, census.CandidateCount);
        Assert.Equal(0, census.NotRead);
        Assert.Equal(14_881, Count(census, AssetConsoleFormat.PcForm));
    }

    /// <summary>
    ///     Skyrim Special Edition <c>Skyrim - Meshes0.bsa</c> (v105): every one of its 18,862 NIFs is stored compressed
    ///     and larger than the head, so none can be read from its first bytes; each is left out (blank cell), none is
    ///     called not recognized.
    /// </summary>
    [Fact]
    public void SkyrimSpecialEditionMeshes0_IsNotReadByPrefix()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SteamGameFile("Skyrim Special Edition", @"Data\Skyrim - Meshes0.bsa");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Skyrim Special Edition's Skyrim - Meshes0.bsa"));
        using var session = AssetBrowseSession.OpenArchive(path!);

        var census = AssetConsoleFormatCensus.Run(session, null, TestContext.Current.CancellationToken);

        Assert.Equal(18_862, census.CandidateCount);
        Assert.Empty(census.Formats);
        Assert.Equal(18_862, census.NotRead);
    }

    /// <summary>How many read heads have this format.</summary>
    private static int Count(AssetConsoleFormatCensus census, AssetConsoleFormat format) =>
        census.Formats.Values.Count(value => value == format);

    /// <summary>The format of the candidate at this archive path.</summary>
    private static AssetConsoleFormat FormatOf(AssetConsoleFormatCensus census, string virtualPath) =>
        census.FormatOf(Assert.Single(census.Candidates,
            node => string.Equals(node.VirtualPath, virtualPath, StringComparison.OrdinalIgnoreCase)));
}
