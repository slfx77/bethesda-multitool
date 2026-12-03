using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifPackedStructTestSupport;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     A measurement, never a gate: 100,000 synthetic Fallout 76 vertices (BS 155, attributes 0x1B: half positions with
///     the bitangent X, UVs, normals, tangents; 20 bytes a vertex; finite values from a fixed seed, no game data) in two
///     BSTriShape blocks of 50,000 (Num Vertices is a ushort). It times, best of three after a warm-up, with the bytes
///     the thread allocated: the element-by-element walker against the packed walker, the tree stream decoder against
///     the packed one, and the canonical digest of the element trees against the template digest; then the full read
///     through the model reader, timed the same way. It prints milliseconds, microseconds per vertex and the ratio,
///     asserts nothing about time, and asserts the two paths' streams and digests are equal. Explicit: run it by name
///     (--explicit on).
/// </summary>
[Trait("Category", TestCategories.Benchmark)]
public sealed class NifBsVertexDataBulkBenchmarkTests
{
    private const int Fallout76Attributes = BsVertexAttributes.Vertex | BsVertexAttributes.Uvs |
                                            BsVertexAttributes.Normals | BsVertexAttributes.Tangents;

    private const int VerticesPerShape = 50_000;

    private const int Shapes = 2;

    private const int Rounds = 3;

    private const int Seed = 20261202;

    private readonly ITestOutputHelper _output;

    /// <summary>Creates the benchmark.</summary>
    /// <param name="output">Where the figures are written.</param>
    public NifBsVertexDataBulkBenchmarkTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>Measures the three pairs and the full read (see the type summary); checks the paths agree.</summary>
    [Fact(Explicit = true)]
    public void BulkVertexDecode_Cost()
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = Scene(155, Fallout76Attributes, VerticesPerShape, Seed, finite: true, shapes: Shapes);
        const int vertices = VerticesPerShape * Shapes;
        var genericDecoder = OpenGeneric(bytes);
        var packedDecoder = OpenPacked(bytes);

        var genericWalk = Measure(() => DecodeShapes(genericDecoder));
        var packedWalk = Measure(() => DecodeShapes(packedDecoder));
        var genericBlocks = DecodeShapes(genericDecoder);
        var packedBlocks = DecodeShapes(packedDecoder);
        var treeStreams = Measure(() => TreeStreams(genericBlocks, token));
        var packedStreams = Measure(() => PackedStreams(packedBlocks, token));
        var treeDigest = Measure(() => Digests(genericBlocks));
        var packedDigest = Measure(() => Digests(packedBlocks));
        var meshes = 0;
        var fullRead = Measure(() => meshes = NifModelTestSupport.Read(bytes).Document.Meshes.Count);

        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{vertices:N0} vertices in {Shapes} BSTriShape blocks; BS 155, attributes 0x{Fallout76Attributes:X3}, " +
            $"{Stride(155, Fallout76Attributes)} bytes a vertex; {Environment.ProcessorCount} logical processors."));
        Print("walker", genericWalk, packedWalk, vertices);
        Print("streams", treeStreams, packedStreams, vertices);
        Print("digest", treeDigest, packedDigest, vertices);
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"full read (NifModelTestSupport.Read, packed): {fullRead.Milliseconds:F1} ms, " +
            $"{fullRead.Milliseconds * 1000 / vertices:F3} microseconds per vertex, " +
            $"{fullRead.Allocated:N0} bytes allocated, {meshes} meshes."));

        var tree = TreeStreams(genericBlocks, token);
        var packed = PackedStreams(packedBlocks, token);
        for (var shape = 0; shape < Shapes; shape++)
        {
            NifVertexDataPackedDecoderTests.AssertSameStreams(tree[shape], packed[shape]);
        }

        Assert.Equal(Digests(genericBlocks), Digests(packedBlocks));
    }

    private void Print(string step, (double Milliseconds, long Allocated) element,
        (double Milliseconds, long Allocated) bulk, int vertices)
    {
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{step}: element by element {element.Milliseconds:F1} ms " +
            $"({element.Milliseconds * 1000 / vertices:F3} microseconds per vertex, {element.Allocated:N0} bytes " +
            $"allocated); packed {bulk.Milliseconds:F1} ms ({bulk.Milliseconds * 1000 / vertices:F3} microseconds " +
            $"per vertex, {bulk.Allocated:N0} bytes allocated); ratio {element.Milliseconds / bulk.Milliseconds:F1}"));
    }

    /// <summary>One warm-up call, then the best of <see cref="Rounds" /> timed calls and the bytes it allocated.</summary>
    private static (double Milliseconds, long Allocated) Measure(Action action)
    {
        action();
        var best = double.MaxValue;
        long allocated = 0;
        for (var round = 0; round < Rounds; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var timer = Stopwatch.StartNew();
            action();
            var elapsed = timer.Elapsed.TotalMilliseconds;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (elapsed < best)
            {
                best = elapsed;
                allocated = bytes;
            }
        }

        return (best, allocated);
    }

    private static NifDecodedBlock[] DecodeShapes(NifBlockDecoder decoder)
    {
        var blocks = new NifDecodedBlock[Shapes];
        for (var shape = 0; shape < Shapes; shape++)
        {
            blocks[shape] = decoder.Decode(ShapeBlock + shape, NifDecodeMode.Strict);
        }

        return blocks;
    }

    private static NifVertexDataStreams[] TreeStreams(NifDecodedBlock[] blocks, CancellationToken token)
    {
        var streams = new NifVertexDataStreams[blocks.Length];
        for (var i = 0; i < blocks.Length; i++)
        {
            streams[i] = NifVertexDataTreeDecoder.Decode(blocks[i], blocks[i].Root.Get<NifArrayValue>("Vertex Data"),
                Fallout76Attributes, true, token);
        }

        return streams;
    }

    private static NifVertexDataStreams[] PackedStreams(NifDecodedBlock[] blocks, CancellationToken token)
    {
        var streams = new NifVertexDataStreams[blocks.Length];
        for (var i = 0; i < blocks.Length; i++)
        {
            var packed = Assert.IsType<NifPackedStructArray>(blocks[i].Root.Get<NifArrayValue>("Vertex Data").Items);
            streams[i] = NifVertexDataPackedDecoder.Decode(blocks[i], packed, Fallout76Attributes, true, token);
        }

        return streams;
    }

    private static string[] Digests(NifDecodedBlock[] blocks)
    {
        var digests = new string[blocks.Length];
        for (var i = 0; i < blocks.Length; i++)
        {
            digests[i] = NifModelNativeValues.Sha256(blocks[i].Root.Get("Vertex Data"));
        }

        return digests;
    }
}
