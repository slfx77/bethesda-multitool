using System.Security.Cryptography;
using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Core.Modeling.Starfield;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The census end to end over a private temporary directory (plan sections 1, 4 and 9): a NIF, a Starfield
///     <c>.mesh</c> and an XnGine <c>.3D</c> written by the tests' independent builders, plus a non-model neighbor, each
///     probed through every registered reader and read through the Shared lifetime under an ample memory gate; the rows
///     carry each reader's key, block types and tags, and the non-model is a row without a digest. A starved gate leaves
///     the first item NotAttempted and stops the census, so the next item is NotAttempted without being probed.
/// </summary>
/// <remarks>
///     Control: one changed byte per reader (a hidden root node, a tangent W code, the XnGine version tag) changes
///     exactly the named tag, so the tags are read from the files' bytes, not from their names.
/// </remarks>
public sealed class MeshCensusWorkflowTests : IDisposable
{
    private static readonly float[] QuadVertices = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 1f, 1f, 0.5f];
    private static readonly float[] QuadNormals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f];
    private static readonly ushort[] QuadTriangles = [0, 1, 2, 1, 3, 2];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-mesh-census-").FullName;

    /// <summary>Removes the temporary directory.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    [Fact]
    public async Task ADirectory_IsCensusedThroughEveryReader_AndANonModelIsARowWithoutADigest()
    {
        var nifBytes = Nif(hidden: false);
        Write("quad.nif", nifBytes);
        Write("quad.mesh", StarfieldMeshTestBuilder.Quad().Build());
        Write("square.3d", XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 1714));
        Write("notes.txt", "not a model"u8.ToArray());

        var document = await RunAsync([_directory]);

        Assert.Equal(0, document.ExitCode);
        Assert.False(document.Stopped);
        Assert.Equal(4, document.Files.Count);
        var input = Assert.Single(document.Inputs);
        Assert.Equal(MeshCensusInputKind.Directory, input.Kind);
        Assert.Equal(4, input.Items);

        var nif = Row(document, "quad.nif");
        Assert.Equal(MeshCensusVerdict.Supported, nif.Verdict);
        Assert.Equal(MeshCensusVocabulary.NifFormatId, nif.Reader);
        Assert.Equal("20.2.0.7/uv11/bs34/LE", nif.Key);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(nifBytes)), nif.Sha256);
        Assert.Equal(nifBytes.Length, nif.Size);
        Assert.Equal(1, nif.BlockTypes!["NiNode"]);
        Assert.Equal(1, nif.BlockTypes["NiTriShape"]);
        Assert.Equal(1, nif.BlockTypes["NiTriShapeData"]);
        Assert.Equal(3, nif.BlockTypes.Values.Sum());
        Assert.Equal(["normals=1", "uvsets=0"], nif.Tags);
        Assert.Empty(nif.Undecidable);
        Assert.NotNull(nif.Memory);
        Assert.False(nif.ExplicitlyNamed);

        var mesh = Row(document, "quad.mesh");
        Assert.Equal(MeshCensusVerdict.Supported, mesh.Verdict);
        Assert.Equal(StarfieldMeshModelFormatMetadata.TailVariant, mesh.Key);
        Assert.Equal("Starfield .mesh v2 with meshlet tail", mesh.Key);
        Assert.Equal(
        [
            "cell:colors=nocol", "cell:lods=lod0", "cell:meshlets=m1", "cell:uv1=nouv1", "cell:version=v2",
            "cell:weights=w0", "normalW:1", "tangentW:3"
        ], mesh.Tags);

        var xngine = Row(document, "square.3d");
        Assert.Equal(MeshCensusVerdict.Supported, xngine.Verdict);
        Assert.Equal("XnGine v2.7 mesh, 8-byte plane headers", xngine.Key);
        Assert.Contains("tag=v2.7", xngine.Tags);
        Assert.Contains("planeheader=8", xngine.Tags);
        Assert.Contains("container=loose", xngine.Tags);
        Assert.Contains(xngine.Tags, static tag => tag.StartsWith("game=", StringComparison.Ordinal));

        var text = Row(document, "notes.txt");
        Assert.Equal(MeshCensusVerdict.NotAModel, text.Verdict);
        Assert.Null(text.Sha256);
        Assert.Null(text.Reader);
        Assert.Null(text.Key);

        Assert.Equal(3, document.Keys.Count);
        Assert.Equal(3, document.Cover.Count);
        Assert.All(document.Cover, static key => Assert.Single(key.Files));
        Assert.Equal(3, document.Totals.Supported);
        Assert.Equal(1, document.Totals.NotModels);
    }

    [Fact]
    public async Task Control_OneChangedByte_ChangesExactlyTheNamedTag()
    {
        Write("plain.nif", Nif(hidden: false));
        Write("hidden.nif", Nif(hidden: true));
        var changed = StarfieldMeshTestBuilder.Quad();
        changed.Tangents =
        [
            StarfieldMeshTestBuilder.PackDec4(1023, 512, 512, 0), StarfieldMeshTestBuilder.PackDec4(1023, 512, 512, 3),
            StarfieldMeshTestBuilder.PackDec4(1023, 512, 512, 3), StarfieldMeshTestBuilder.PackDec4(1023, 512, 512, 3)
        ];
        Write("plain.mesh", StarfieldMeshTestBuilder.Quad().Build());
        Write("changed.mesh", changed.Build());
        Write("v27.3d", XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 1714));
        Write("v26.3d", XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 1714, tag: "v2.6"));

        var document = await RunAsync([_directory]);

        Assert.Equal(["hidden=1"], Difference(Row(document, "hidden.nif"), Row(document, "plain.nif")));
        Assert.Empty(Difference(Row(document, "plain.nif"), Row(document, "hidden.nif")));
        Assert.Equal(["tangentW:03"], Difference(Row(document, "changed.mesh"), Row(document, "plain.mesh")));
        Assert.Equal(["tangentW:3"], Difference(Row(document, "plain.mesh"), Row(document, "changed.mesh")));
        Assert.Contains("tag=v2.6", Row(document, "v26.3d").Tags);
        Assert.DoesNotContain("tag=v2.7", Row(document, "v26.3d").Tags);
        Assert.Contains("tag=v2.7", Row(document, "v27.3d").Tags);
        Assert.NotEqual(Row(document, "v26.3d").Key, Row(document, "v27.3d").Key);
    }

    /// <summary>
    ///     A gate that never sees 4 GiB available times out after its one-minute wait (on a clock that advances by every
    ///     timer it is asked for, so the test does not wait), leaving the first item NotAttempted; the census then stops,
    ///     the second item is NotAttempted without a probe (no reader, no key), and the census exits 1.
    /// </summary>
    [Fact]
    public async Task AStarvedGate_LeavesTheFirstItemNotAttempted_AndStopsTheCensus()
    {
        Write("a.nif", Nif(hidden: false));
        Write("b.nif", Nif(hidden: true));
        var clock = new SkippingTimeProvider();
        var starved = new ModelMemoryGate(() => new ModelMemorySample(1024 * 1024), clock);

        var document = await MeshCensusWorkflow.RunAsync([_directory], MeshCensusOptions.Default, starved,
            TestContext.Current.CancellationToken, clock);

        Assert.Equal(2, document.Files.Count);
        var first = document.Files[0];
        var second = document.Files[1];
        Assert.Equal(MeshCensusVerdict.NotAttempted, first.Verdict);
        Assert.Equal(MeshCensusOperation.AdmissionReason, first.Reason);
        Assert.True(first.StopsCensus);
        Assert.Equal(MeshCensusVocabulary.NifFormatId, first.Reader);
        Assert.Equal(MeshCensusVerdict.NotAttempted, second.Verdict);
        Assert.Equal(MeshCensusOperation.StoppedReason, second.Reason);
        Assert.Null(second.Reader);
        Assert.True(document.Stopped);
        Assert.True(document.Totals.Stopped);
        Assert.Equal(2, document.Totals.Failed);
        Assert.Equal(1, document.ExitCode);
    }

    /// <summary>The tags of <paramref name="row" /> that <paramref name="other" /> lacks.</summary>
    private static string[] Difference(MeshCensusRecord row, MeshCensusRecord other)
    {
        Assert.Equal(MeshCensusVerdict.Supported, row.Verdict);
        Assert.Equal(MeshCensusVerdict.Supported, other.Verdict);
        return [.. row.Tags.Except(other.Tags, StringComparer.Ordinal)];
    }

    /// <summary>The one row whose entry is <paramref name="name" />.</summary>
    private static MeshCensusRecord Row(MeshCensusDocument document, string name)
    {
        return Assert.Single(document.Files, record => string.Equals(record.Entry, name, StringComparison.Ordinal));
    }

    /// <summary>0 NiNode "Root" [1] (hidden when asked: flags bit 0), 1 NiTriShape "Shape" (data 2), 2 NiTriShapeData.</summary>
    private static byte[] Nif(bool hidden)
    {
        var builder = new NifTestFileBuilder(false, 34);
        NifModelTestSupport.AddNode(builder, builder.AddString("Root"), [1], flags: hidden ? 0x0Fu : 0x0Eu);
        NifModelTestSupport.AddTriShape(builder, builder.AddString("Shape"), 2);
        NifModelTestSupport.AddTriShapeData(builder,
            new NifTestGeometryStreams { Vertices = QuadVertices, Normals = QuadNormals }, QuadTriangles);
        return builder.Build();
    }

    /// <summary>Runs the census with an ample gate (every sample reports 64 GiB available).</summary>
    private static Task<MeshCensusDocument> RunAsync(string[] inputs)
    {
        return MeshCensusWorkflow.RunAsync(inputs, MeshCensusOptions.Default,
            new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024)),
            TestContext.Current.CancellationToken);
    }

    /// <summary>Writes a file into the temporary directory.</summary>
    private void Write(string name, byte[] bytes)
    {
        File.WriteAllBytes(Path.Combine(_directory, name), bytes);
    }

    /// <summary>
    ///     A clock that advances by each timer's due time and fires it at once on the thread pool, so a gate's admission
    ///     wait elapses without real time passing.
    /// </summary>
    private sealed class SkippingTimeProvider : TimeProvider
    {
        private long _ticks;

        /// <inheritdoc />
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        /// <inheritdoc />
        public override long GetTimestamp()
        {
            return Interlocked.Read(ref _ticks);
        }

        /// <inheritdoc />
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime != Timeout.InfiniteTimeSpan)
            {
                Interlocked.Add(ref _ticks, Math.Max(dueTime.Ticks, 1));
                ThreadPool.QueueUserWorkItem(_ => callback(state));
            }

            return new FiredTimer();
        }

        /// <summary>A timer with nothing left to fire.</summary>
        private sealed class FiredTimer : ITimer
        {
            /// <inheritdoc />
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                return false;
            }

            /// <inheritdoc />
            public void Dispose()
            {
            }

            /// <inheritdoc />
            public ValueTask DisposeAsync()
            {
                return ValueTask.CompletedTask;
            }
        }
    }
}
