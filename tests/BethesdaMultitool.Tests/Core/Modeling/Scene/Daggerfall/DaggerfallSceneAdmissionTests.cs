using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using Slot = BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall.DaggerfallTestDungeonBuilder.Slot;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The Daggerfall scene's memory pre-pass and bounds: distinct meshes, flat files and sprites and every placement are
///     charged; a dungeon's blocks are counted through the resolver (every enforced maximum without one); a scene above
///     the composer's placements is refused before any companion is asked for; the pixel budget refuses before the codec;
///     and a placed mesh's native rows are kept once however often it is placed.
/// </summary>
/// <remarks>
///     The estimate expectations here restate the cost model's own constants: they pin the admission policy (what each
///     counted resource is charged), not a measured bound. What is measured is checked elsewhere: the pre-pass counts the
///     policy is applied to equal the independent oracle's for every retail block and the three retail dungeons
///     (<see cref="DaggerfallSceneRetailTests" />), and the per-resource bounds stand on the retail maxima the remarks of
///     <see cref="DaggerfallSceneMemory" /> cite.
/// </remarks>
public sealed class DaggerfallSceneAdmissionTests
{
    /// <summary>
    ///     Two distinct ids (one placed twice), a slot with no id, three flats over two TEXTURE files and a light count as
    ///     2 meshes, 2 flat files, 3 sprites and 6 placements; the estimate charges each at its stated bound.
    /// </summary>
    [Fact]
    public void Estimate_ChargesDistinctResourcesAndEveryPlacement()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName).Reference(1, DaggerfallSceneTestSupport.OtherMeshName)
            .Reference(2, "ABC");
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        builder.AddModel(0, (1, 0, 0), (0, 0, 0), 0);
        builder.AddModel(0, (2, 0, 0), (0, 0, 0), 1);
        builder.AddModel(0, (3, 0, 0), (0, 0, 0), 2);
        builder.AddFlat(0, (0, 0, 0), 210, 0);
        builder.AddFlat(0, (0, 0, 0), 210, 1);
        builder.AddFlat(0, (0, 0, 0), 199, 0);
        builder.AddLight(0, (0, 0, 0), 5);
        var bytes = builder.Build();
        var block = DaggerfallSceneBlock.Parse(bytes, "N0000002.RDB");

        var counts = DaggerfallSceneMemory.Measure([new DaggerfallScenePlacedBlock(null, block, 0, 0)], true);
        Assert.Equal(new DaggerfallScenePrePass(1, 0, 2, 2, 3, 6), counts);
        var estimate = DaggerfallSceneMemory.Estimate(bytes.Length, counts);
        Assert.Equal(bytes.Length + 2 * 128L * 1024, estimate.SourceBytes);
        Assert.Equal(2 * (2L * 1024 * 1024 + 4L * 1024 * 1024) + 2 * 1024L * 1024 + 4096 + 3 * 4L * 1024 * 1024 +
                     6 * 4096L + BethesdaModelWorkflow.WriterWorkspaceBytes, estimate.CompanionBytes);
    }

    /// <summary>
    ///     A dungeon's estimate reads its blocks through the resolver (two slots of one block count its bytes once and its
    ///     placements twice); without a resolver it assumes every enforced maximum; the shell's estimator agrees.
    /// </summary>
    [Fact]
    public async Task DungeonEstimate_ReadsBlocksThroughTheResolver()
    {
        var blockBuilder = new DaggerfallTestBlockBuilder();
        blockBuilder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        blockBuilder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        blockBuilder.AddFlat(0, (0, 0, 0), 210, 0);
        var block = blockBuilder.Build();
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold", [new Slot(0, 0, 0, 0, true), new Slot(1, 0, 0, 0)]);
        await using var source = new InMemoryAssetSource("dungeon");
        var item = new ModelSourceItem(source, source.Add("Daggerfall/Test Hold", record));
        var blockEntry = source.Add("Daggerfall/N0000000.RDB", block);
        var calls = 0;
        ModelCompanionResolver resolver = (_, name, _) =>
        {
            calls++;
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>(name == "N0000000.RDB"
                ? [new ModelSourceItem(source, blockEntry)]
                : []);
        };
        var input = ModelInputItem.File(item, Path.Combine(Path.GetTempPath(), "Test Hold"));

        Assert.True(DaggerfallSceneMemory.TryEstimate(input, out var estimate, resolver,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, calls);
        Assert.Equal(record.Length + block.Length + 128L * 1024, estimate!.SourceBytes);
        Assert.Equal(2L * 1024 * 1024 + 4L * 1024 * 1024 + 1024L * 1024 + 4096 + 4L * 1024 * 1024 + 4 * 4096L +
                     BethesdaModelWorkflow.WriterWorkspaceBytes, estimate.CompanionBytes);
        Assert.Equal(estimate.SourceBytes,
            BethesdaSceneWorkflow.EstimateMemory(input, resolver, TestContext.Current.CancellationToken).SourceBytes);

        Assert.True(DaggerfallSceneMemory.TryEstimate(input, out var worst, null, TestContext.Current.CancellationToken));
        Assert.Equal(record.Length + 256L * 1024 + DaggerfallSceneMemory.MaximumDistinctMeshes * 128L * 1024,
            worst!.SourceBytes);
    }

    /// <summary>More placements than the composer admits refuse the scene before a single companion is asked for.</summary>
    [Fact]
    public void ExcessPlacements_RefuseBeforeCompanionResolution()
    {
        var builder = new DaggerfallTestBlockBuilder();
        for (var k = 0; k <= ModelSceneComposer.MaximumPlacements; k++)
        {
            builder.AddFlat(0, (k, 0, 0), 210, 0);
        }

        var bytes = builder.Build();
        Assert.True(bytes.Length <= DaggerfallRdbSceneFormat.MaximumSourceBytes);
        var calls = 0;
        ModelCompanionResolver resolver = (_, _, _) =>
        {
            calls++;
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        };
        Assert.Throws<NotSupportedException>(() => DaggerfallSceneTestSupport.ReadBlock(bytes, resolver: resolver));
        Assert.Equal(0, calls);
        var block = DaggerfallSceneBlock.Parse(bytes, "N0000002.RDB");
        Assert.Throws<NotSupportedException>(() =>
            DaggerfallSceneMemory.Measure([new DaggerfallScenePlacedBlock(null, block, 0, 0)], true));
    }

    /// <summary>
    ///     A record whose headers declare 2,000 x 2,000 pixels is refused by the pixel budget before the codec decodes
    ///     anything; a 2 x 2 record decodes through it.
    /// </summary>
    [Fact]
    public void PixelBudget_RefusesBeforeTheCodec()
    {
        var huge = new byte[26 + 20 + 28];
        BinaryPrimitives.WriteInt16LittleEndian(huge, 1);
        Encoding.ASCII.GetBytes("Huge", huge.AsSpan(2, 4));
        BinaryPrimitives.WriteInt32LittleEndian(huge.AsSpan(26 + 2), 46);
        BinaryPrimitives.WriteInt16LittleEndian(huge.AsSpan(46 + 4), 2000);
        BinaryPrimitives.WriteInt16LittleEndian(huge.AsSpan(46 + 6), 2000);
        BinaryPrimitives.WriteUInt16LittleEndian(huge.AsSpan(46 + 20), 1);
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var codec = new DaggerfallSceneTextureCodec(spy, TestContext.Current.CancellationToken);
        Assert.Throws<NotSupportedException>(() => codec.DecodeTextureRecordFrame0(huge, "TEXTURE.210", 0,
            BethesdaMultitool.Core.Games.BethesdaGame.Daggerfall));
        Assert.Equal(0, spy.Calls);
        Assert.Equal(new byte[] { 0, 1, 2, 3 }, codec.DecodeTextureRecordFrame0(
            DaggerfallSceneTestSupport.Sprites(0, (2, 2)), "TEXTURE.210", 0,
            BethesdaMultitool.Core.Games.BethesdaGame.Daggerfall));
        Assert.Equal(1, spy.TextureDecodes);
        Assert.Throws<NotSupportedException>(() => codec.DecodeBsiImageFrame0([0], "X.BSI", 0));
    }

    /// <summary>
    ///     A mesh placed three times contributes its XnGine native rows once (the placement shape carries none), the same
    ///     count as when it is placed once; copying them per placement would triple them.
    /// </summary>
    [Fact]
    public void PlacedMeshRows_AreKeptOnce()
    {
        static int XnGineRows(int placements)
        {
            var builder = new DaggerfallTestBlockBuilder();
            builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
            for (var k = 0; k < placements; k++)
            {
                builder.AddModel(0, (k, 0, 0), (0, 0, 0), 0);
            }

            return DaggerfallSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions())
                .Document.NativeStates.Count(static row => row.Kind.StartsWith("bmt.xngine.", StringComparison.Ordinal));
        }

        var once = XnGineRows(1);
        Assert.True(once > 0);
        Assert.Equal(once, XnGineRows(3));
    }

    /// <summary>A block declaring more bytes than the bound is refused before it is read.</summary>
    [Fact]
    public void OversizedBlock_IsRefusedBeforeReading()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        var bytes = builder.Build();
        var large = new byte[DaggerfallRdbSceneFormat.MaximumSourceBytes + 1];
        bytes.CopyTo(large, 0);
        Assert.Throws<NotSupportedException>(() => DaggerfallSceneTestSupport.ReadBlock(large,
            DaggerfallSceneTestSupport.Companions()));
        Assert.Equal(ModelProbeKind.Supported,
            DaggerfallRdbSceneModelProbe.Probe(DaggerfallRdbSceneModelReaderTests.Candidate(bytes)).Kind);
    }
}
