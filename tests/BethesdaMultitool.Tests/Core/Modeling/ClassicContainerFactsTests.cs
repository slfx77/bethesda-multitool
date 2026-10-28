using System.Text;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling;

/// <summary>
///     The container facts query (cut-1c plan section 2) through the production path: synthetic archives in temp files
///     opened by the asset session and <c>BethesdaBrowseSource</c>. Each kind reports its fields (index, id, stored
///     size and offset, LZSS flag and census, ROB segment type and 80-byte header), the stored bytes are the bytes as
///     shipped (compressed for an LZSS entry, so they differ from the decoded read), a loose folder and a non-BMT source
///     answer null, and the enumeration reports no declared length for an LZSS entry (the plan's slice-3 control: an
///     LZSS entry reporting its stored size as Length fails).
/// </summary>
public sealed class ClassicContainerFactsTests : IDisposable
{
    private static readonly byte[] PayloadA = Encoding.ASCII.GetBytes("MESH-A-PAYLOAD-BYTES-0123456789");
    private static readonly byte[] PayloadB = Encoding.ASCII.GetBytes("MESH-B");

    private readonly ClassicContainerFixture _fixture = new();

    public void Dispose()
    {
        _fixture.Dispose();
    }

    [Fact]
    public async Task NumberedBsa_ReportsKindIdIndexAndStoredBytes()
    {
        var path = _fixture.WriteNumberedBsa((44004u, PayloadB), (44005u, PayloadA));
        var source = _fixture.OpenArchive(path);

        var facts = ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "44005"));

        Assert.NotNull(facts);
        Assert.Equal(ClassicContainerKind.NumberedXnGineBsa, facts.Kind);
        Assert.Equal(Path.GetFileName(path), facts.ContainerName);
        Assert.Equal("44005", facts.EntryName);
        Assert.Equal(1, facts.EntryIndex);
        Assert.Equal(44005u, facts.EntryId);
        Assert.Equal(4 + PayloadB.Length, facts.StoredOffset);
        Assert.Equal(PayloadA.Length, facts.StoredSize);
        Assert.False(facts.IsCompressed);
        Assert.Equal(2, facts.EntryCount);
        Assert.Equal(0, facts.CompressedEntryCount);
        Assert.False(facts.ArchiveHasCompressedEntries);
        Assert.Null(facts.SegmentType);
        Assert.True(facts.SegmentHeader.IsEmpty);
        Assert.Equal(PayloadA, facts.ReadStoredBytes());

        var entry = await ClassicContainerFixture.FindEntryAsync(source, "44005");
        Assert.Equal(PayloadA.Length, entry.Length);
    }

    /// <summary>
    ///     A repeated id (ARCH3D's 10 ids over 24 records) is addressed per record since cut-1c slice 8 (plan D6): the bare
    ///     id names the FIRST record and <c>5090~1</c> the second, each with its own index and stored bytes, while both
    ///     report the directory's own name and id. Before the duplicate names, last-wins path lookup answered the bare id
    ///     with the LAST record (index 2) and nothing answered <c>5090~1</c>, so both halves fail on that behavior.
    /// </summary>
    [Fact]
    public void NumberedBsa_RepeatedId_TheBareIdNamesTheFirstRecord_AndTheSuffixTheLater()
    {
        var source = _fixture.OpenArchive(_fixture.WriteNumberedBsa((5090u, PayloadA), (1u, PayloadB), (5090u, PayloadB)));

        var first = ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "5090"));
        var later = ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "5090~1"));

        Assert.NotNull(first);
        Assert.Equal(0, first.EntryIndex);
        Assert.Equal(PayloadA, first.ReadStoredBytes());
        Assert.NotNull(later);
        Assert.Equal(2, later.EntryIndex);
        Assert.Equal(PayloadB, later.ReadStoredBytes());
        Assert.Equal("5090", first.EntryName);
        Assert.Equal("5090", later.EntryName);
        Assert.Equal(5090u, first.EntryId);
        Assert.Equal(5090u, later.EntryId);
        Assert.Equal(3, later.EntryCount);
    }

    [Fact]
    public async Task NamedBsa_LzssEntry_ReportsCompressedStoredBytes_AndNoDeclaredLength()
    {
        var compressed = ClassicContainerFixture.LzssLiteral(PayloadA);
        var source = _fixture.OpenArchive(_fixture.WriteNamedBsa(("ARMOR.3D", PayloadA, true), ("PLAIN.3D", PayloadB, false)));

        var facts = ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "ARMOR.3D"));

        Assert.NotNull(facts);
        Assert.Equal(ClassicContainerKind.NamedXnGineBsa, facts.Kind);
        Assert.Equal("ARMOR.3D", facts.EntryName);
        Assert.Equal(0, facts.EntryIndex);
        Assert.Null(facts.EntryId);
        Assert.True(facts.IsCompressed);
        Assert.Equal(compressed.Length, facts.StoredSize);
        Assert.NotEqual(PayloadA.Length, facts.StoredSize);
        Assert.Equal(compressed, facts.ReadStoredBytes());
        Assert.NotEqual(PayloadA, facts.ReadStoredBytes());
        Assert.Equal(2, facts.EntryCount);
        Assert.Equal(1, facts.CompressedEntryCount);
        Assert.True(facts.ArchiveHasCompressedEntries);

        // The source still decodes: the read is the payload, not the stored bytes.
        await using (var stream = await source.OpenReadAsync(new AssetReference(source.Id, "ARMOR.3D"), TestContext.Current.CancellationToken))
        {
            var decoded = new byte[PayloadA.Length + 1];
            var read = await stream.ReadAtLeastAsync(decoded, PayloadA.Length, throwOnEndOfStream: false, TestContext.Current.CancellationToken);
            Assert.Equal(PayloadA.Length, read);
            Assert.Equal(PayloadA, decoded[..read]);
        }

        // The slice-3 control: the LZSS entry declares NO length; reporting the stored size would be wrong by construction.
        var lzss = await ClassicContainerFixture.FindEntryAsync(source, "ARMOR.3D");
        Assert.Null(lzss.Length);
        Assert.NotEqual(compressed.Length, lzss.Length);

        // And the uncompressed sibling keeps its size.
        var plain = await ClassicContainerFixture.FindEntryAsync(source, "PLAIN.3D");
        Assert.Equal(PayloadB.Length, plain.Length);
        var plainFacts = ClassicContainerFacts.TryQuery(source, plain.Reference);
        Assert.NotNull(plainFacts);
        Assert.False(plainFacts.IsCompressed);
        Assert.Equal(1, plainFacts.EntryIndex);
        Assert.Equal(1, plainFacts.CompressedEntryCount);
    }

    [Fact]
    public async Task NamedBsa_WithoutLzss_KeepsEveryLength()
    {
        var source = _fixture.OpenArchive(_fixture.WriteNamedBsa(("A.3D", PayloadA, false), ("B.3D", PayloadB, false)));

        var facts = ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "B.3D"));
        Assert.NotNull(facts);
        Assert.Equal(ClassicContainerKind.NamedXnGineBsa, facts.Kind);
        Assert.Equal(0, facts.CompressedEntryCount);

        await foreach (var entry in source.EnumerateAsync(cancellationToken: TestContext.Current.CancellationToken))
        {
            Assert.NotNull(entry.Length);
        }
    }

    [Fact]
    public void Rob_ReportsSegmentTypeAndHeader()
    {
        var path = _fixture.WriteRob(("GR_COMP", 0u, PayloadA), ("BWAGA001", 512u, []), ("HBBLD01", 0u, PayloadB));
        var source = _fixture.OpenArchive(path);

        var facts = ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "HBBLD01.3D"));

        Assert.NotNull(facts);
        Assert.Equal(ClassicContainerKind.RedguardRob, facts.Kind);
        Assert.Equal("HBBLD01", facts.EntryName);
        Assert.Equal(2, facts.EntryIndex);
        Assert.Null(facts.EntryId);
        Assert.Equal(PayloadB.Length, facts.StoredSize);
        Assert.False(facts.IsCompressed);
        Assert.Equal(3, facts.EntryCount);
        Assert.Equal(0u, facts.SegmentType);
        Assert.Equal(ClassicContainerFacts.RobSegmentHeaderLength, facts.SegmentHeader.Length);
        Assert.Equal(80, ClassicContainerFacts.RobSegmentHeaderLength);
        var header = facts.SegmentHeader.Span;
        Assert.Equal((uint)(80 + PayloadB.Length), BitConverter.ToUInt32(header[..4]));
        Assert.Equal("HBBLD01", Encoding.ASCII.GetString(header.Slice(4, 7)));
        Assert.Equal(0, header[11]);
        Assert.Equal((uint)PayloadB.Length, BitConverter.ToUInt32(header[76..]));
        Assert.Equal(PayloadB, facts.ReadStoredBytes());

        var empty = ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "BWAGA001.3D"));
        Assert.NotNull(empty);
        Assert.Equal(512u, empty.SegmentType);
        Assert.Equal(1, empty.EntryIndex);
        Assert.Equal(0, empty.StoredSize);
        Assert.Empty(empty.ReadStoredBytes());
    }

    [Fact]
    public async Task LooseFolder_AnswersNoFacts_AndKeepsTheFileLength()
    {
        var path = _fixture.WriteLoose("44005", PayloadA);
        var source = _fixture.OpenFolder(path);

        Assert.Null(ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "44005")));
        var entry = await ClassicContainerFixture.FindEntryAsync(source, "44005");
        Assert.Equal(PayloadA.Length, entry.Length);
    }

    /// <summary>A warmed census reuses the directory while retaining each repeated-id occurrence and stored payload.</summary>
    [Fact]
    public void WarmCensus_DoesNotRebuildDirectoryForEachEntry()
    {
        const int count = 10_000;
        var entries = new (uint Id, byte[] Payload)[count];
        entries[0] = (50_000u, PayloadA);
        for (var index = 1; index < count - 1; index++)
        {
            entries[index] = ((uint)index, PayloadB);
        }

        entries[^1] = (50_000u, PayloadB);
        var source = _fixture.OpenArchive(_fixture.WriteNumberedBsa(entries));
        var firstReference = new AssetReference(source.Id, "50000");
        var laterReference = new AssetReference(source.Id, "50000~1");
        var first = ClassicContainerFacts.TryQuery(source, firstReference);
        var later = ClassicContainerFacts.TryQuery(source, laterReference);
        Assert.NotNull(first);
        Assert.NotNull(later);
        Assert.Equal(0, first.EntryIndex);
        Assert.Equal(count - 1, later.EntryIndex);
        Assert.Equal(PayloadA, first.ReadStoredBytes());
        Assert.Equal(PayloadB, later.ReadStoredBytes());

        var total = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var query = 0; query < 16; query++)
        {
            total += ClassicContainerFacts.TryQuery(source, laterReference)?.EntryIndex ?? -1;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(16 * (count - 1), total);
        Assert.InRange(allocated, 0L, 128L * 1024);
        Assert.Equal(count, later.EntryCount);
        Assert.Equal(0, later.CompressedEntryCount);
    }

    /// <summary>A new reader at a reused path gets the replacement directory, never a prior reader's census.</summary>
    [Fact]
    public void ReopenedContainer_UsesItsOwnDirectoryCensus()
    {
        var path = _fixture.WriteNumberedBsa((7u, PayloadA), (8u, PayloadB));
        using (var original = new ArchiveFileSystem(path))
        {
            var facts = ClassicContainerFacts.TryDescribe(original, "7");
            Assert.NotNull(facts);
            Assert.Equal(0, facts.EntryIndex);
            Assert.Equal(2, facts.EntryCount);
        }

        var replacement = _fixture.WriteNumberedBsa((8u, PayloadB), (9u, PayloadB), (7u, PayloadB));
        File.Copy(replacement, path, overwrite: true);
        using var reopened = new ArchiveFileSystem(path);
        var updated = ClassicContainerFacts.TryDescribe(reopened, "7");
        Assert.NotNull(updated);
        Assert.Equal(2, updated.EntryIndex);
        Assert.Equal(3, updated.EntryCount);
        Assert.Equal(PayloadB, updated.ReadStoredBytes());
    }

    /// <summary>The census does not extend a retired archive reader's lifetime.</summary>
    [Fact]
    public void Census_DoesNotRootRetiredReader()
    {
        var retired = DescribeAndRetire(_fixture.WriteNumberedBsa((7u, PayloadA)));
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(retired.IsAlive);
    }

    /// <summary>Queries then releases a reader outside the collecting caller's stack frame.</summary>
    /// <param name="path">A synthetic numbered archive.</param>
    /// <returns>A weak reference that must not retain the disposed reader.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference DescribeAndRetire(string path)
    {
        using var fileSystem = new ArchiveFileSystem(path);
        Assert.NotNull(ClassicContainerFacts.TryDescribe(fileSystem, "7"));
        return new WeakReference(fileSystem.Reader);
    }

    [Fact]
    public void ASourceWithoutFacts_AnswersNull()
    {
        var memory = new InMemoryAssetSource();
        var entry = memory.Add("meshes/44005", PayloadA);

        Assert.Null(ClassicContainerFacts.TryQuery(memory, entry.Reference));
    }

    [Fact]
    public void AbsentPath_AnswersNull_AndAForeignReferenceIsRefused()
    {
        var source = _fixture.OpenArchive(_fixture.WriteNumberedBsa((1u, PayloadA)));

        Assert.Null(ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "2")));
        Assert.Throws<ArgumentException>(() =>
            ClassicContainerFacts.TryQuery(source, new AssetReference("another-source", "1")));
    }
}
