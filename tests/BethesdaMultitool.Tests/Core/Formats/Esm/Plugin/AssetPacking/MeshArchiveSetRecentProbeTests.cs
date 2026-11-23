using System.Diagnostics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     <see cref="MeshArchiveSet.GetCacheIdentity" /> is the mesh admission key the reference renderer rebuilds on the
///     render thread. It equals Current qualification while nothing changes on disk, and inside one revalidation epoch
///     it answers from the selection's recent probes.
/// </summary>
public sealed class MeshArchiveSetRecentProbeTests
{
    private const string MeshPath = "meshes\\clutter\\crate.nif";
    private const string RequestedPath = "Meshes/Clutter/Crate.nif";
    private const string MissingPath = "meshes\\clutter\\absent.nif";
    private static readonly string[] ArchivedPaths = [MeshPath];
    private static readonly byte[] Payload = [1, 2, 3];
    private static readonly byte[] LoosePayload = [4, 5];

    /// <summary>The recent-probe key is the key Current probes build, for a hit and a miss, before and after a read.</summary>
    [Fact]
    public void CacheIdentityMatchesCurrentQualificationWhileNothingChanges()
    {
        using var directory = new TempDirectory();
        var archive = WriteArchive(directory.Path, TestContext.Current.CancellationToken);
        using var set = MeshArchiveSet.Open(LooseThenArchive(directory.Path, archive));

        Assert.Equal(CurrentIdentity(set, RequestedPath, MeshPath), set.GetCacheIdentity(RequestedPath));
        Assert.True(set.TryExtractFile(RequestedPath, out var data, out var source));
        Assert.Equal(Payload, data);
        Assert.Equal(archive, source);
        Assert.Equal(CurrentIdentity(set, RequestedPath, MeshPath), set.GetCacheIdentity(RequestedPath));
        Assert.Equal(CurrentIdentity(set, MissingPath, MissingPath), set.GetCacheIdentity(MissingPath));
    }

    /// <summary>
    ///     A loose override written between two calls does not change the key inside one epoch, while Current
    ///     qualification sees it at once. A run slower than half an epoch cannot show this and is skipped.
    /// </summary>
    [Fact]
    public void CacheIdentityReusesRecentProbesInsideOneEpoch()
    {
        using var directory = new TempDirectory();
        var archive = WriteArchive(directory.Path, TestContext.Current.CancellationToken);
        var started = Stopwatch.GetTimestamp();
        using var set = MeshArchiveSet.Open(LooseThenArchive(directory.Path, archive));
        var before = set.GetCacheIdentity(RequestedPath);
        var loose = Path.Combine(directory.Path, MeshPath.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(loose)!);
        File.WriteAllBytes(loose, LoosePayload);

        var reused = set.GetCacheIdentity(RequestedPath);
        var current = CurrentIdentity(set, RequestedPath, MeshPath);
        Assert.SkipWhen(Stopwatch.GetElapsedTime(started) >= AssetSelectionSession.RevalidationEpochLength / 2,
            "This run took longer than half a revalidation epoch, so reuse inside one epoch cannot be observed.");

        Assert.Equal(before, reused);
        Assert.NotEqual(before, current);
    }

    [Fact]
    public void RenamedMeshTracksDonorReadFailureAndRecovery()
    {
        const string requested = "Meshes/Old/Crate.nif";
        using var directory = new TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var archive = WriteArchive(directory.Path, token);
        using var set = MeshArchiveSet.Open(LooseThenArchive(directory.Path, archive),
            pathRenames: new Dictionary<string, string> { [@"meshes\old\crate.nif"] = MeshPath });
        var before = set.GetCacheIdentity(requested);
        Assert.Equal(CurrentIdentity(set, requested, MeshPath), before);

        set.Selection.Read<byte[]>(MeshPath, static _ => null, cancellationToken: token);
        var failed = set.GetCacheIdentity(requested);
        Assert.NotEqual(before, failed);
        Assert.Equal(CurrentIdentity(set, requested, MeshPath), failed);

        set.Selection.Read(MeshPath, cancellationToken: token);
        Assert.Equal(before, set.GetCacheIdentity(requested));
    }

    private static string CurrentIdentity(MeshArchiveSet set, string requested, string resolved) =>
        AssetCacheIdentity.Qualify(set.Selection, requested, resolved);

    private static AssetSourcePlan LooseThenArchive(string looseRoot, string archive) => new([
        new(looseRoot, AssetMountKind.LooseDirectory, "explicit-loose"),
        new(archive, AssetMountKind.Archive, "explicit")
    ]);

    private static string WriteArchive(string directory, CancellationToken token)
    {
        var path = Path.Combine(directory, "meshes.bsa");
        using var writer = BsaWriter.CreateWithAutoFlags(ArchivedPaths, compressFiles: false);
        writer.AddFile(MeshPath, Payload);
        writer.Write(path, token);
        return path;
    }

    /// <summary>A temporary directory deleted with everything in it.</summary>
    private sealed class TempDirectory : IDisposable
    {
        internal string Path { get; } = Directory.CreateTempSubdirectory("bmt-mesh-recent-probe-").FullName;

        public void Dispose() => Directory.Delete(Path, true);
    }
}
