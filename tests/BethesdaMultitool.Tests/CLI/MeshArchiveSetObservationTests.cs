using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Pins the two mesh lookups a <see cref="MeshArchiveSet" /> answers without a read receipt, as an open observation
///     scope records them (plan slice A4): a path probe's answer, a bounded read's miss, the SHA-256 of the bytes it
///     returned, and a failure, which still propagates. Outside a scope nothing is recorded, and what each lookup returns
///     is the same with or without one. Synthetic archives only.
/// </summary>
public sealed class MeshArchiveSetObservationTests
{
    private static readonly byte[] Head = [1, 2, 3, 4];
    private static readonly byte[] Tri = [5, 6, 7];

    /// <summary>A probe records whether the path resolves, under its normalized spelling.</summary>
    [Fact]
    public void AProbeIsRecordedWithItsAnswer()
    {
        using var directory = new TempDirectory();
        using var archives = MeshArchiveSet.Open(WriteArchive(directory), null);
        using var scope = archives.CaptureObservations();

        Assert.True(archives.TryResolvePath("Meshes/Head.NIF", out _, out _));
        Assert.False(archives.TryResolvePath("meshes/missing.kf", out _, out _));

        MeshArchiveObservation[] expected =
        [
            new(MeshArchiveObservationKind.PathProbe, @"meshes\head.nif", 0, MeshArchiveObservationOutcome.Present),
            new(MeshArchiveObservationKind.PathProbe, @"meshes\missing.kf", 0, MeshArchiveObservationOutcome.Missing)
        ];
        Assert.Equal(expected, scope.Observations);
    }

    /// <summary>A bounded read records the SHA-256 of exactly the bytes it returned, and a miss as a miss.</summary>
    [Fact]
    public void ABoundedReadIsRecordedWithTheHashOfItsBytes()
    {
        using var directory = new TempDirectory();
        using var archives = MeshArchiveSet.Open(WriteArchive(directory), null);
        using var scope = archives.CaptureObservations();

        Assert.True(archives.TryExtractFileBounded("meshes/selected.tri", 1024, out var tri, out _, out _));
        Assert.False(archives.TryExtractFileBounded("meshes/absent.tri", 1024, out _, out _, out _));

        Assert.Equal(Tri, tri);
        MeshArchiveObservation[] expected =
        [
            new(MeshArchiveObservationKind.BoundedRead, @"meshes\selected.tri", 1024,
                MeshArchiveObservationOutcome.Read, Convert.ToHexStringLower(SHA256.HashData(Tri))),
            new(MeshArchiveObservationKind.BoundedRead, @"meshes\absent.tri", 1024,
                MeshArchiveObservationOutcome.Missing)
        ];
        Assert.Equal(expected, scope.Observations);
    }

    /// <summary>A bounded read over its limit is recorded as failed and still throws to its caller.</summary>
    [Fact]
    public void AFailedBoundedReadIsRecordedAndStillThrows()
    {
        using var directory = new TempDirectory();
        using var archives = MeshArchiveSet.Open(WriteArchive(directory), null);
        using var scope = archives.CaptureObservations();

        Assert.Throws<InvalidDataException>(() =>
            archives.TryExtractFileBounded("meshes/head.nif", 1, out _, out _, out _));

        var failed = Assert.Single(scope.Observations);
        Assert.Equal(MeshArchiveObservationOutcome.Failed, failed.Outcome);
        Assert.Equal(nameof(InvalidDataException), failed.Failure);
        Assert.Null(failed.PayloadSha256);
    }

    /// <summary>A disposed scope records nothing more, and lookups without a scope return what they always returned.</summary>
    [Fact]
    public void NothingIsRecordedOutsideAScope()
    {
        using var directory = new TempDirectory();
        using var archives = MeshArchiveSet.Open(WriteArchive(directory), null);
        var closed = archives.CaptureObservations();
        closed.Dispose();

        Assert.True(archives.TryResolvePath("meshes/head.nif", out _, out _));
        Assert.True(archives.TryExtractFileBounded("meshes/head.nif", 1024, out var head, out _, out _));
        Assert.Throws<InvalidDataException>(() =>
            archives.TryExtractFileBounded("meshes/head.nif", 1, out _, out _, out _));

        Assert.Equal(Head, head);
        Assert.Empty(closed.Observations);
    }

    /// <summary>An inner scope's observations reach the scope it was opened inside; after it closes, the outer one still records.</summary>
    [Fact]
    public void AnInnerScopeReachesItsEnclosingScope()
    {
        using var directory = new TempDirectory();
        using var archives = MeshArchiveSet.Open(WriteArchive(directory), null);
        using var outer = archives.CaptureObservations();
        using (var inner = archives.CaptureObservations())
        {
            Assert.True(archives.TryResolvePath("meshes/head.nif", out _, out _));
            Assert.Single(inner.Observations);
        }

        Assert.False(archives.TryResolvePath("meshes/other.nif", out _, out _));

        Assert.Equal(2, outer.Observations.Count);
        Assert.Equal(@"meshes\other.nif", outer.Observations[1].RequestedPath);
    }

    /// <summary>One synthetic archive with a head NIF and its TRI.</summary>
    private static string WriteArchive(TempDirectory directory)
    {
        var path = Path.Combine(directory.Path, "meshes.bsa");
        (string Path, byte[] Data)[] files = [(@"meshes\head.nif", Head), (@"meshes\selected.tri", Tri)];
        using var writer = BsaWriter.CreateWithAutoFlags(files.Select(static file => file.Path));
        foreach (var file in files)
        {
            writer.AddFile(file.Path, file.Data);
        }

        writer.Write(path);
        return path;
    }

    /// <summary>A unique directory under the temp path, deleted afterwards.</summary>
    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Directory.CreateDirectory(Path);
        }

        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "MeshArchiveSetObservationTests_" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, true);
            }
        }
    }
}
