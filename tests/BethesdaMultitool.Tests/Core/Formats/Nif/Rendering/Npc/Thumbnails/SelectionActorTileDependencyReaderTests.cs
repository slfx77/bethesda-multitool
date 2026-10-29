using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins how a stored tile's inputs are verified before the tile is served (plan slice A4), over real source plans:
///     loose texture directories and a synthetic mesh archive. Unchanged bytes verify; bytes rewritten at the same length
///     and write time do not, in the next open; a new override with different bytes does not, while one with identical
///     bytes does; a miss stays a miss until the file appears; probes and bounded reads are repeated. Within one open an
///     unchanged candidate is read and hashed once.
/// </summary>
public sealed class SelectionActorTileDependencyReaderTests : IDisposable
{
    private const string FacePath = @"textures\face.dds";
    private static readonly DateTime Stamp = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "BMT-ActorTileReader-" + Guid.NewGuid().ToString("N"));

    public SelectionActorTileDependencyReaderTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>An unchanged read verifies; asking again in the same open reuses the verified hash without reading.</summary>
    [Fact]
    public void AnUnchangedReadVerifiesOnceAndIsReusedWithinTheOpen()
    {
        WriteLoose("lower", FacePath, [1, 2, 3]);
        using var textures = Textures("lower");
        var stated = StateTextureRead(textures, FacePath);
        using var meshes = Meshes(WriteArchive("meshes.bsa", [5]));
        var reader = new SelectionActorTileDependencyReader(meshes, textures);

        Assert.True(stated.Matches(reader.Observe(stated, TestContext.Current.CancellationToken)));
        Assert.True(stated.Matches(reader.Observe(stated, TestContext.Current.CancellationToken)));
        Assert.Equal(1, reader.PayloadReads);
    }

    /// <summary>Bytes rewritten at the same length and write time do not verify in the next open.</summary>
    [Fact]
    public void RewrittenBytesDoNotVerifyInTheNextOpen()
    {
        var face = WriteLoose("lower", FacePath, [1, 2, 3]);
        ActorTileDependency stated;
        using (var first = Textures("lower"))
        {
            stated = StateTextureRead(first, FacePath);
        }

        File.WriteAllBytes(face, [9, 9, 9]);
        File.SetLastWriteTimeUtc(face, Stamp);
        using var textures = Textures("lower");
        using var meshes = Meshes(WriteArchive("meshes.bsa", [5]));
        var observed = new SelectionActorTileDependencyReader(meshes, textures)
            .Observe(stated, TestContext.Current.CancellationToken);

        Assert.Equal(ActorTileDependencyOutcome.Read, observed.Outcome);
        Assert.NotEqual(stated.PayloadSha256, observed.PayloadSha256);
        Assert.False(stated.Matches(observed));
    }

    /// <summary>
    ///     A higher-priority override that appears later is read and compared by content: different bytes do not verify,
    ///     identical bytes do.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOverrideIsJudgedByItsBytes(bool identicalBytes)
    {
        WriteLoose("lower", FacePath, [1, 2, 3]);
        using var textures = Textures("upper", "lower");
        var stated = StateTextureRead(textures, FacePath);
        using var meshes = Meshes(WriteArchive("meshes.bsa", [5]));
        var reader = new SelectionActorTileDependencyReader(meshes, textures);
        Assert.True(stated.Matches(reader.Observe(stated, TestContext.Current.CancellationToken)));

        WriteLoose("upper", FacePath, identicalBytes ? [1, 2, 3] : [4, 5, 6]);

        Assert.Equal(identicalBytes, stated.Matches(reader.Observe(stated, TestContext.Current.CancellationToken)));
        Assert.Equal(2, reader.PayloadReads);
    }

    /// <summary>Every missing-input kind stops verifying on reopen when an optional source appears, including mesh/HKX probes.</summary>
    /// <param name="kind">The lookup retained by the tile manifest.</param>
    [Theory]
    [InlineData(ActorTileDependencyKind.TextureRead)]
    [InlineData(ActorTileDependencyKind.MeshRead)]
    [InlineData(ActorTileDependencyKind.MeshPathProbe)]
    [InlineData(ActorTileDependencyKind.MeshBoundedRead)]
    internal void AMissStaysAMissUntilTheFileAppears(ActorTileDependencyKind kind)
    {
        var lower = Path.Combine(_root, "lower");
        Directory.CreateDirectory(lower);
        using var textures = Textures("lower");
        // Bounded proof reads use the legacy archive index, which indexes loose NIF/TRI files from archive parents.
        var plan = AssetSourcePlan.FromPaths([lower, WriteArchive(Path.Combine("lower", "meshes.bsa"), [5])]);
        using var meshes = MeshArchiveSet.Open(plan);
        var path = kind switch
        {
            ActorTileDependencyKind.TextureRead => FacePath,
            ActorTileDependencyKind.MeshBoundedRead => @"meshes\actors\optional.nif",
            _ => @"meshes\actors\optional.hkx"
        };
        using var reads = meshes.Selection.CaptureReads();
        using var observations = meshes.CaptureObservations();
        AssetSelectionReceipt[] textureReads = [];
        switch (kind)
        {
            case ActorTileDependencyKind.TextureRead:
                textureReads = [textures.Read(path).Receipt];
                break;
            case ActorTileDependencyKind.MeshRead:
                Assert.False(meshes.TryExtractFile(path, out _, out _));
                break;
            case ActorTileDependencyKind.MeshPathProbe:
                Assert.False(meshes.TryResolvePath(path, out _, out _));
                break;
            case ActorTileDependencyKind.MeshBoundedRead:
                Assert.False(meshes.TryExtractFileBounded(path, 1024, out _, out _, out _));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
        var stated = Assert.Single(Stated(reads.Receipts, textureReads, observations.Observations).Items);
        var reader = new SelectionActorTileDependencyReader(meshes, textures);

        Assert.Equal(kind, stated.Kind);
        Assert.Equal(ActorTileDependencyOutcome.Missing, stated.Outcome);
        Assert.True(stated.Matches(reader.Observe(stated, TestContext.Current.CancellationToken)));
        Assert.Equal(0, reader.PayloadReads);

        WriteLoose("lower", path, [1]);
        if (kind == ActorTileDependencyKind.TextureRead)
            Assert.False(stated.Matches(reader.Observe(stated, TestContext.Current.CancellationToken)));
        using var reopenedMeshes = MeshArchiveSet.Open(plan);
        using var reopenedTextures = Textures("lower");
        var reopened = new SelectionActorTileDependencyReader(reopenedMeshes, reopenedTextures);
        var observed = reopened.Observe(stated, TestContext.Current.CancellationToken);
        Assert.False(stated.Matches(observed));
        if (kind == ActorTileDependencyKind.MeshBoundedRead)
        {
            Assert.Equal(ActorTileDependencyOutcome.Read, observed.Outcome);
            Assert.NotNull(observed.PayloadSha256);
            Assert.True(reopenedMeshes.TryExtractFileBounded(path, 1024, out var data, out _, out _));
            Assert.Equal(new byte[] { 1 }, data);
        }
    }

    /// <summary>A mesh read, a probe and a bounded read verify against the same archive and not against a changed one.</summary>
    [Fact]
    public void MeshReadsProbesAndBoundedReadsAreRepeated()
    {
        Directory.CreateDirectory(Path.Combine(_root, "lower"));
        using var textures = Textures("lower");
        ActorTileDependencySet stated;
        using (var meshes = Meshes(WriteArchive("first.bsa", [5])))
        {
            using var reads = meshes.Selection.CaptureReads();
            using var observations = meshes.CaptureObservations();
            Assert.True(meshes.TryExtractFile("meshes/head.nif", out _, out _));
            Assert.True(meshes.TryResolvePath("meshes/head.tri", out _, out _));
            Assert.False(meshes.TryResolvePath("meshes/locomotion/mtidle.kf", out _, out _));
            Assert.True(meshes.TryExtractFileBounded("meshes/head.tri", 1024, out _, out _, out _));
            stated = Stated(reads.Receipts, [], observations.Observations);
            Assert.Equal(4, stated.Items.Count);

            var reader = new SelectionActorTileDependencyReader(meshes, textures);
            Assert.All(stated.Items, dependency =>
                Assert.True(dependency.Matches(reader.Observe(dependency, TestContext.Current.CancellationToken)),
                    dependency.ToString()));
        }

        using var changed = Meshes(WriteArchive("second.bsa", [6]));
        var changedReader = new SelectionActorTileDependencyReader(changed, textures);
        var bounded = Assert.Single(stated.Items, static item => item.Kind == ActorTileDependencyKind.MeshBoundedRead);
        Assert.False(bounded.Matches(changedReader.Observe(bounded, TestContext.Current.CancellationToken)));
        var probe = Assert.Single(stated.Items, static item => item.Outcome == ActorTileDependencyOutcome.Present);
        Assert.True(probe.Matches(changedReader.Observe(probe, TestContext.Current.CancellationToken)));
    }

    /// <summary>A lookup that cannot even be asked (a path outside the data tree) is unavailable and never matches.</summary>
    [Fact]
    public void AnUnobservableLookupNeverMatches()
    {
        Directory.CreateDirectory(Path.Combine(_root, "lower"));
        using var textures = Textures("lower");
        using var meshes = Meshes(WriteArchive("meshes.bsa", [5]));
        var reader = new SelectionActorTileDependencyReader(meshes, textures);
        var outside = new ActorTileDependency(ActorTileDependencyKind.TextureRead, @"..\outside.dds", 0,
            ActorTileDependencyOutcome.Missing, null);

        var observed = reader.Observe(outside, TestContext.Current.CancellationToken);

        Assert.Equal(ActorTileDependencyOutcome.Unavailable, observed.Outcome);
        Assert.False(outside.Matches(observed));
    }

    private static ActorTileDependency StateTextureRead(AssetSelectionSession textures, string path)
    {
        var receipt = textures.Read(path).Receipt;
        var stated = Assert.Single(Stated([], [receipt], []).Items);
        Assert.Equal(ActorTileDependencyOutcome.Read, stated.Outcome);
        return stated;
    }

    private static ActorTileDependencySet Stated(IReadOnlyList<AssetSelectionReceipt> meshReads,
        IReadOnlyList<AssetSelectionReceipt> textureReads, IReadOnlyList<MeshArchiveObservation> observations)
    {
        var set = ActorTileDependencySet.TryCreate(meshReads, textureReads, observations, out var refusal);
        Assert.Equal(ActorTileRefusal.None, refusal);
        Assert.NotNull(set);
        return set;
    }

    private static MeshArchiveSet Meshes(string archive)
    {
        return MeshArchiveSet.Open(new AssetSourcePlan([new AssetMount(archive, AssetMountKind.Archive, "fixture")]));
    }

    private AssetSelectionSession Textures(params string[] layers)
    {
        foreach (var layer in layers)
        {
            Directory.CreateDirectory(Path.Combine(_root, layer));
        }

        return new AssetSelectionSession(new AssetSourcePlan(layers.Select(layer =>
            new AssetMount(Path.Combine(_root, layer), AssetMountKind.LooseDirectory, "fixture"))));
    }

    private string WriteLoose(string layer, string path, byte[] bytes)
    {
        var file = Path.Combine(_root, layer, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, bytes);
        File.SetLastWriteTimeUtc(file, Stamp);
        return file;
    }

    private string WriteArchive(string name, byte[] tri)
    {
        var path = Path.Combine(_root, name);
        (string Path, byte[] Data)[] files = [(@"meshes\head.nif", [1, 2, 3, 4]), (@"meshes\head.tri", tri)];
        using var writer = BsaWriter.CreateWithAutoFlags(files.Select(static file => file.Path));
        foreach (var file in files)
        {
            writer.AddFile(file.Path, file.Data);
        }

        writer.Write(path);
        return path;
    }
}
