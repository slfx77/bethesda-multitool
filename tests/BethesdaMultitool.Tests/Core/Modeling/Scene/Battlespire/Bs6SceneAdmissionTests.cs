using System.Buffers.Binary;
using BethesdaMultitool.Core.Compression;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>Cancellation, source-size and expansion bounds are checked before the guarded operation.</summary>
public sealed class Bs6SceneAdmissionTests
{
    /// <summary>A canceled pre-admission estimate does not open the source.</summary>
    [Fact]
    public async Task Estimate_PreCanceled_DoesNotOpen()
    {
        await using var source = new Bs6SceneTestSource();
        var input = Input(source);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => BethesdaSceneWorkflow.EstimateMemory(input, cancellation.Token));
        Assert.Equal(0, source.Opens);
    }

    /// <summary>The operation token reaches the estimator's source open and is not replaced by None.</summary>
    [Fact]
    public async Task Estimate_CancellationDuringOpen_Propagates()
    {
        await using var source = new Bs6SceneTestSource();
        var input = Input(source);
        using var cancellation = new CancellationTokenSource();
        source.OnOpen = cancellation.Cancel;
        Assert.Throws<OperationCanceledException>(() => BethesdaSceneWorkflow.EstimateMemory(input, cancellation.Token));
        Assert.Equal(cancellation.Token, source.LastToken);
        Assert.Equal(1, source.Opens);
    }

    /// <summary>Cancellation during companion discovery escapes the reader before that companion is opened.</summary>
    [Fact]
    public async Task Read_CancellationDuringResolution_StopsBeforeCompanionOpen()
    {
        await using var source = new Bs6SceneTestSource();
        var mesh = new ModelSourceItem(source, source.Add("same.3D", Bs6SceneTestSupport.Mesh()));
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0));
        var flat = new Bs6TestLevelBuilder();
        flat.AddFlat(1, "same", (0, 0, 0));
        foreach (var bytes in new[] { builder.Build(), flat.Build() })
        {
            for (var count = 0; count <= 2; count++)
            {
                using var cancellation = new CancellationTokenSource();
                ModelCompanionResolver resolver = (_, _, token) =>
                {
                    Assert.Equal(cancellation.Token, token);
                    cancellation.Cancel();
                    return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>(Enumerable.Repeat(mesh, count).ToArray());
                };
                Assert.Throws<OperationCanceledException>(() => Bs6SceneTestSupport.Read(bytes,
                    resolver: resolver, cancellationToken: cancellation.Token));
            }
        }

        Assert.Equal(0, source.Opens);
    }

    /// <summary>All distinct resource budgets and every placement are charged independently.</summary>
    [Fact]
    public void Estimate_CountsDistinctMeshesSpritesAndEveryPlacement()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        builder.AddMesh("SAME");
        builder.AddMesh("different");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0)).AddObject(2, 1, (1, 0, 0), (0, 0, 0));
        builder.AddObject(3, 2, (2, 0, 0), (0, 0, 0)).AddObject(4, 99, (0, 0, 0), (0, 0, 0));
        builder.AddFlat(1, "torch", (0, 0, 0)).AddFlat(2, "TORCH", (1, 0, 0));
        var bytes = builder.Build();
        var counts = Bs6SceneMemory.Measure(Bs6File.Parse(bytes, "test"));
        Assert.Equal(new Bs6ScenePrePass(2, 1, 3, 2), counts);
        var estimate = Bs6SceneMemory.Estimate(bytes.Length, counts);
        Assert.Equal(bytes.Length + 2 * 256L * 1024, estimate.SourceBytes);
        Assert.Equal(2 * (1024L * 1024 + 16L * 1024 * 1024) + 256L * 1024 + 16L * 1024 * 1024 +
            5 * 4096 + BethesdaMultitool.Core.Modeling.BethesdaModelWorkflow.WriterWorkspaceBytes,
            estimate.CompanionBytes);
    }

    /// <summary>Too many placements refuse the whole scene before any companion resolver is called.</summary>
    [Fact]
    public void ExcessPlacements_RefuseBeforeCompanionResolution()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        for (var i = 0; i <= ModelSceneComposer.MaximumPlacements; i++)
        {
            builder.AddObject(i, 0, (0, 0, 0), (0, 0, 0));
        }

        var calls = 0;
        ModelCompanionResolver resolver = (_, _, _) =>
        {
            calls++;
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        };
        Assert.Throws<NotSupportedException>(() => Bs6SceneTestSupport.Read(builder.Build(), resolver: resolver));
        Assert.Equal(0, calls);
    }

    /// <summary>A known oversized mesh stays unresolved without opening its source.</summary>
    [Fact]
    public async Task OversizedMesh_RefusesBeforeOpen()
    {
        await using var source = new Bs6SceneTestSource();
        var mesh = new ModelSourceItem(source, source.Add("large.3D", [1], Bs6SceneMemory.MeshRecordBound + 1));
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("large");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0));
        Assert.Throws<NotSupportedException>(() => Bs6SceneTestSupport.Read(builder.Build(),
            resolver: (_, _, _) => ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([mesh])));
        Assert.Equal(0, source.Opens);
    }

    /// <summary>Streaming sources cannot overrun the bound when no declared length exists.</summary>
    [Fact]
    public void UnknownLength_ReadStopsAtLimitPlusOne()
    {
        using var stream = new MemoryStream(new byte[100]);
        Assert.Throws<NotSupportedException>(() => Bs6SceneModelReader.ReadBounded(stream, 7,
            TestContext.Current.CancellationToken));
        Assert.Equal(8, stream.Position);
    }

    /// <summary>Cancellation raised by an EOF read cannot be lost because the read returned no payload.</summary>
    [Fact]
    public void CancellationDuringFinalRead_Propagates()
    {
        using var cancellation = new CancellationTokenSource();
        using var canceled = new Bs6SceneCancelingStream(cancellation);
        Assert.Throws<OperationCanceledException>(() => Bs6SceneModelReader.ReadBounded(canceled, 7, cancellation.Token));
        using var ordinary = new MemoryStream();
        Assert.Empty(Bs6SceneModelReader.ReadBounded(ordinary, 7, TestContext.Current.CancellationToken));
    }

    /// <summary>Every BSI frame is charged before a frame-zero request reaches the codec.</summary>
    [Fact]
    public void PixelExpansion_RefusesBeforeCallingCodec()
    {
        var bytes = Bs6SceneTestSupport.Sprite();
        var header = BsiFile.ReadHeaders(bytes, "test").Images[0].HeaderOffset;
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(header + 4), 1024);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(header + 6), 1024);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(header + 14), 2);
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var codec = new Bs6SceneTextureCodec(spy, TestContext.Current.CancellationToken);
        Assert.Throws<NotSupportedException>(() => codec.DecodeBsiImageFrame0(bytes, "large", 0));
        Assert.Equal(0, spy.Calls);
        Assert.Equal(new byte[] { 0, 1, 2, 3 },
            codec.DecodeBsiImageFrame0(Bs6SceneTestSupport.Sprite(), "small", 0));
        Assert.Equal(1, spy.BsiDecodes);
    }

    /// <summary>Many tiny frames charge bitmap and array overhead instead of relying on pixel count alone.</summary>
    [Fact]
    public void TinyFrames_ChargePerFrameOverhead()
    {
        byte[] otherFrame = [0xA5];
        var frames = Enumerable.Repeat(otherFrame, short.MaxValue).ToArray();
        frames[0] = [0x5A];
        frames[^1] = [0xC3];
        var bytes = XnGineTestTextureBuilder.Bsi(false,
            new XnGineTestTextureBuilder.BsiImage(1, 1, frames, new byte[768], new byte[256], null));
        var before = (byte[])bytes.Clone();
        var header = Assert.Single(BsiFile.ReadHeaders(bytes, "tiny").Images);
        Assert.Equal(1, header.Width);
        Assert.Equal(1, header.Height);
        Assert.Equal((int)short.MaxValue, header.FrameCount);
        Assert.Equal((long)short.MaxValue, header.DeclaredPixelBytes);
        Assert.Equal((int)short.MaxValue, header.Data.Length);
        Assert.Equal(0x5A, bytes[header.Data.Start]);
        Assert.Equal(0xC3, bytes[header.Data.End - 1]);
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var codec = new Bs6SceneTextureCodec(spy, TestContext.Current.CancellationToken);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(0x5A, Assert.Single(codec.DecodeBsiImageFrame0(bytes, "tiny", 0)));
        }

        Assert.Equal(3, spy.BsiDecodes);
        var refusal = Assert.Throws<NotSupportedException>(() => codec.DecodeBsiImageFrame0(bytes, "tiny", 0));
        Assert.Equal("BSI pixel preparation exceeds the scene texture allocation budget.", refusal.Message);
        Assert.Equal(3, spy.BsiDecodes);
        Assert.Equal(new byte[] { 0, 1, 2, 3 },
            codec.DecodeBsiImageFrame0(Bs6SceneTestSupport.Sprite(), "small", 0));
        Assert.Equal(4, spy.BsiDecodes);
        Assert.Equal(before, bytes);
    }

    /// <summary>A back-reference is checked before expansion, while the exact-bound neighbor decodes correctly.</summary>
    [Fact]
    public void LzssOutputBound_RejectsExpansion_AndAcceptsExactLimit()
    {
        byte[] compressed = [0, 0, 15];
        Assert.Throws<InvalidDataException>(() => LzssCodec.DecompressBattlespire(compressed, 17));
        Assert.Equal(Enumerable.Repeat((byte)32, 18), LzssCodec.DecompressBattlespire(compressed, 18));
    }

    /// <summary>A named synthetic input for testing the pre-admission source open.</summary>
    private static ModelInputItem Input(Bs6SceneTestSource source)
    {
        var item = new ModelSourceItem(source, source.Add("level.BS6", new Bs6TestLevelBuilder().Build()));
        return ModelInputItem.File(item, Path.Combine(Path.GetTempPath(), "level.BS6"));
    }
}
