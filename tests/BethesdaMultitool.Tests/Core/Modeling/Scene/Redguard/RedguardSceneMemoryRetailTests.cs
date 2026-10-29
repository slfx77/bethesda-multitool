using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard.RedguardSceneRetailSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     Measures what <see cref="RedguardSceneMemoryTests" /> only pins as policy: whether the largest retail map fits the
///     estimate the Shared gate admits it against (<see cref="RedguardSceneMemory.Estimate" />). ISLAND (798,907 bytes,
///     468 distinct meshes, 2,777 placements, since RG-3DC 172 actor stills, and its terrain) is read for CONVERSION
///     through the production pixel codec,
///     and the growth of the process's peak commit over its commit just before the read must stay inside the estimate's
///     required available bytes (the 4 GiB floor).
/// </summary>
/// <remarks>
///     The measurement covers the read and the composition, with every TEXTURE decode and PNG encode a conversion makes;
///     the writers' share (the 512 MiB workspace the estimate also charges) is measured by the retail <c>scene convert</c>
///     acceptance, not here. Peak commit is the process counter (Windows PeakPagefileUsage, the commit the owner's
///     admission rule counts). Because the growth is taken against the commit just before the read, an earlier test's
///     higher peak in the same process can only make it larger, never hide ISLAND's own.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardSceneMemoryRetailTests
{
    /// <summary>
    ///     ISLAND's conversion read decodes TEXTURE records (a read that decoded none would measure nothing) and its peak
    ///     commit grows by no more than the estimate's required available bytes; the measured figures are written to the
    ///     test output for the receipt.
    /// </summary>
    [Fact]
    public async Task IslandConversionRead_PeakCommitGrowthStaysInsideItsAdmittedEstimate()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Peak commit is read from the Windows process counters.");
        var root = RequireRoot();
        var token = TestContext.Current.CancellationToken;
        using var cover = await CoverAsync(token);
        var map = Map(cover.RootElement, "ISLAND");
        var bytes = await WholeAsync(root, map, RedguardSceneSource.MaximumSourceBytes, token);
        RedguardSceneSource source;
        using (var borrowed = new MemoryStream(bytes, false))
        {
            source = RedguardSceneSource.Read(borrowed, "ISLAND.RGM", token);
        }

        Assert.Equal((468, 2777), (source.MeshNames.Count, source.PlacementCount));
        Assert.Equal((172, 2_949), (source.ActorPlacementCount, source.ComposedPlacementCount));
        var estimate = RedguardSceneMemory.Estimate(bytes.Length, source.MeshNames.Count + source.ActorMeshNames.Count,
            source.ComposedPlacementCount);
        Assert.Equal(ModelMemoryEstimate.MinimumAvailableBytes, estimate.RequiredAvailableBytes);

        await using var companions = ClassicModelCompanions.OpenDataRoots([root], RedguardSceneMemory.CompanionEntryBytes);
        var codec = new XnGineTextureTestSupport.SpyCodec();
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var commitBefore = process.PagedMemorySize64;
        var peakBefore = process.PeakPagedMemorySize64;
        var document = Read(bytes, map.GetProperty("path").GetString()!, companions, codec, token);
        process.Refresh();
        var peakAfter = process.PeakPagedMemorySize64;
        var growth = peakAfter - commitBefore;
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"ISLAND conversion read: commit before {commitBefore} B, peak before {peakBefore} B, peak after " +
            $"{peakAfter} B, growth {growth} B; estimate source {estimate.SourceBytes} B, companions " +
            $"{estimate.CompanionBytes} B, required {estimate.RequiredAvailableBytes} B; {codec.TextureDecodes} TEXTURE " +
            $"decodes, {codec.Encodes} PNG encodes, {document.Images.Count} images"));
        Assert.True(codec.TextureDecodes > 0, "the conversion read decoded no TEXTURE record, so it measured nothing");
        Assert.Equal(0, codec.BsiDecodes);
        Assert.InRange(growth, 0L, estimate.RequiredAvailableBytes);
    }

    /// <summary>Reads one retail map for conversion through the production reader and the given codec.</summary>
    private static ModelDocument Read(byte[] bytes, string path, ClassicModelCompanions companions,
        XnGineTextureTestSupport.SpyCodec codec, CancellationToken token)
    {
        var source = new InMemoryAssetSource("redguard-retail-memory");
        var item = new ModelSourceItem(source, source.Add(path, bytes));
        using var input = new MemoryStream(bytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                companions.ResolveAsync, ModelReadPurpose.Conversion);
            var document = new RedguardSceneModelReader(codec).Read(item, context, token).Document;
            SceneValidation.ValidateStructure(document, token);
            return document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
