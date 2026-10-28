using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>The scene companion path retains ordered roots, archive priority, ambiguity and strict expansion limits.</summary>
public sealed class Bs6SceneCompanionTests : IDisposable
{
    private readonly ClassicContainerFixture _fixture = new();
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-bs6-companions-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        _fixture.Dispose();
        Directory.Delete(_directory, true);
    }

    /// <summary>3D.BSA wins over 3D.BS6 and loose files; the first root wins over later roots.</summary>
    [Fact]
    public async Task Resolution_FollowsArchivesThenLoose_WithinOrderedRoots()
    {
        var first = Directory.CreateDirectory(Path.Combine(_directory, "first")).FullName;
        var second = Directory.CreateDirectory(Path.Combine(_directory, "second")).FullName;
        File.Copy(_fixture.WriteNamedBsa(("MODEL.3D", new byte[] { 1 }, false)), Path.Combine(first, "3D.BSA"));
        File.Copy(_fixture.WriteNamedBsa(("MODEL.3D", new byte[] { 2 }, false)), Path.Combine(first, "3D.BS6"));
        await File.WriteAllBytesAsync(Path.Combine(first, "MODEL.3D"), [3], TestContext.Current.CancellationToken);
        File.Copy(_fixture.WriteNamedBsa(("MODEL.3D", new byte[] { 4 }, false)), Path.Combine(second, "3D.BSA"));
        Assert.Equal(new byte[] { 1 }, await ReadAsync([first, second]));
        File.Delete(Path.Combine(first, "3D.BSA"));
        Assert.Equal(new byte[] { 2 }, await ReadAsync([first, second]));
        File.Delete(Path.Combine(first, "3D.BS6"));
        Assert.Equal(new byte[] { 3 }, await ReadAsync([first, second]));
        Assert.Equal(new byte[] { 4 }, await ReadAsync([second, first]));
    }

    /// <summary>Duplicate names in the winning archive stay ambiguous and never fall through to a usable loose file.</summary>
    [Fact]
    public async Task DuplicateArchiveNames_RemainAmbiguous()
    {
        File.Copy(_fixture.WriteNamedBsa(("MODEL.3D", new byte[] { 1 }, false),
            ("MODEL.3D", new byte[] { 2 }, false)), Path.Combine(_directory, "3D.BSA"));
        await File.WriteAllBytesAsync(Path.Combine(_directory, "MODEL.3D"), Bs6SceneTestSupport.Mesh(),
            TestContext.Current.CancellationToken);
        await using var companions = ClassicModelCompanions.OpenDataRoots([_directory]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("LEVEL.BS6", [0]));
        var matches = await companions.ResolveAsync(owner, "model.3d", TestContext.Current.CancellationToken);
        Assert.Equal(2, matches.Count);
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("MODEL");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0));
        Assert.Throws<NotSupportedException>(() => Bs6SceneTestSupport.Read(builder.Build(),
            resolver: (_, _, _) => ValueTask.FromResult(matches)));
    }

    /// <summary>
    ///     A warmed lookup projects only its matches, retains case-distinct ambiguity and ordering, and does not narrow
    ///     later full enumeration. The generous allocation bound excludes archive indexing and payload reads.
    /// </summary>
    [Fact]
    public async Task WarmLookup_DoesNotProjectUnrelatedArchiveEntries()
    {
        const int unrelatedCount = 10_000;
        var entries = new (string Name, byte[] Payload, bool Compressed)[unrelatedCount + 2];
        for (var i = 0; i < unrelatedCount; i++)
        {
            entries[i] = (FormattableString.Invariant($"N{i:D5}.3D"), [0], false);
        }

        // Reverse case order in the directory: exact lookup must still sort matches ordinally.
        entries[^2] = ("model.3d", [2], false);
        entries[^1] = ("MODEL.3D", [1], false);
        var archive = Path.Combine(_directory, "3D.BSA");
        File.Copy(_fixture.WriteNamedBsa(entries), archive);
        await using var companions = ClassicModelCompanions.OpenDataRoots([_directory]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("LEVEL.BS6", [0]));
        var token = TestContext.Current.CancellationToken;
        var warm = await companions.ResolveAsync(owner, "MoDeL.3D", token);
        Assert.Equal(2, warm.Count);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var pending = companions.ResolveAsync(owner, "MoDeL.3D", token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(pending.IsCompletedSuccessfully);
        var matches = await pending;
        Assert.InRange(allocated, 0L, 256L * 1024);
        Assert.Equal(new[] { "0/3d-bsa/MODEL.3D", "0/3d-bsa/model.3d" },
            matches.Select(static item => item.Reference.Path));
        Assert.Equal(warm.Select(static item => item.Reference), matches.Select(static item => item.Reference));
        for (var i = 0; i < matches.Count; i++)
        {
            Assert.Equal(1L, matches[i].Length);
            Assert.Equal(archive + "|" + (i == 0 ? "MODEL.3D" : "model.3d"), matches[i].Entry.Provenance);
            await using var stream = await matches[i].OpenReadAsync(token);
            Assert.Equal(i + 1, stream.ReadByte());
            Assert.Equal(-1, stream.ReadByte());
        }

        var count = 0;
        var firstUnrelatedPresent = false;
        await foreach (var entry in companions.EnumerateAsync("0/3d-bsa", token))
        {
            count++;
            firstUnrelatedPresent |= entry.Reference.Path == "0/3d-bsa/N00000.3D";
        }

        Assert.Equal(unrelatedCount + 2, count);
        Assert.True(firstUnrelatedPresent);
    }

    /// <summary>A three-byte compressed record expanding to eighteen bytes is refused under seventeen, before full extraction.</summary>
    [Fact]
    public async Task CompressedCompanion_UsesBoundedExtraction()
    {
        var archive = new byte[4 + 3 + 18];
        BinaryPrimitives.WriteUInt16LittleEndian(archive, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(archive.AsSpan(2), 0x0100);
        archive[6] = 15;
        Encoding.ASCII.GetBytes("MODEL.3D", archive.AsSpan(7, 12));
        BinaryPrimitives.WriteUInt16LittleEndian(archive.AsSpan(19), 0x0100);
        BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(21), 3);
        await File.WriteAllBytesAsync(Path.Combine(_directory, "3D.BSA"), archive, TestContext.Current.CancellationToken);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("LEVEL.BS6", [0]));
        await using (var tooSmall = ClassicModelCompanions.OpenDataRoots([_directory], 17))
        {
            var item = Assert.Single(await tooSmall.ResolveAsync(owner, "MODEL.3D", TestContext.Current.CancellationToken));
            await Assert.ThrowsAsync<InvalidDataException>(async () =>
            {
                await using var unexpected = await item.OpenReadAsync(TestContext.Current.CancellationToken);
            });
        }

        Assert.Equal(Enumerable.Repeat((byte)32, 18), await ReadAsync([_directory], 18));
    }

    /// <summary>Resolves an occurrence, reads its bytes, then releases every archive before the next assertion.</summary>
    private static async Task<byte[]> ReadAsync(IReadOnlyList<string> roots, long limit = 1024 * 1024)
    {
        await using var companions = ClassicModelCompanions.OpenDataRoots(roots, limit);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("LEVEL.BS6", [0]));
        var item = Assert.Single(await companions.ResolveAsync(owner, "model.3d", TestContext.Current.CancellationToken));
        await using var stream = await item.OpenReadAsync(TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        await stream.CopyToAsync(output, TestContext.Current.CancellationToken);
        return output.ToArray();
    }
}
