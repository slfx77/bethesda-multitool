using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.Modeling.OblivionPsp;

/// <summary>
///     The Oblivion PSP member model reader, <c>bmt.oblivionpsp.clump</c>, and its source over the
///     synthetic pack of <see cref="OblivionPspClumpTestData" />: the probe (media type and CLUMP header, both required), the
///     registry's selection, the refusal of a served chunk read outside its pack, the source's listing and served bytes,
///     and the chunk census.
/// </summary>
public sealed class OblivionPspClumpModelReaderTests : IDisposable
{
    /// <summary>Box's two model addresses, in catalog order.</summary>
    private static readonly string[] BoxAddresses = ["Box/0001.clump", "Box/0002.rws"];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-psp-clump-reader-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     The crate's CLUMP bytes with the member source's media type are claimed, Tentative, over the 12-byte chunk header,
    ///     the evidence naming the chunk's library id. Wrong implementations it catches: a probe by content alone (the same
    ///     bytes without the media type are NotAModel), a probe by media type alone (an RWS group start with the media type
    ///     is NotAModel), and a probe that reads past the prefix (11 bytes with the media type are NotAModel).
    /// </summary>
    [Fact]
    public void Probe_ClaimsOnlyServedClumps()
    {
        var reader = new OblivionPspClumpModelReader();
        var crate = CrateClump();

        var claimed = reader.Probe(Served(crate));

        Assert.Equal(ModelProbeKind.Supported, claimed.Kind);
        Assert.Equal(ModelProbeConfidence.Tentative, claimed.Confidence);
        Assert.Equal(0, claimed.Evidence!.ByteOffset);
        Assert.Equal(12, claimed.Evidence.ByteLength);
        Assert.EndsWith("; library id 0x1C020065", claimed.Evidence.Description, StringComparison.Ordinal);
        Assert.Equal(ModelProbeKind.NotAModel, reader.Probe(Bare(crate)).Kind);
        Assert.Equal(ModelProbeKind.NotAModel, reader.Probe(Served(GroupStart("E"))).Kind);
        Assert.Equal(ModelProbeKind.NotAModel, reader.Probe(Served(crate[..11])).Kind);
        Assert.False(reader.SupportsInspectionWithoutPixelDecoding);
        Assert.Equal("bmt.oblivionpsp.clump", reader.FormatId);
    }

    /// <summary>
    ///     Through the whole mesh registry, a served crate and a served effect clump select the member model reader alone,
    ///     and their bare bytes select nothing. Wrong implementation it catches: another registered probe that also claims a
    ///     synthetic clump (two recognitions make the selection ambiguous, and every mesh command would refuse the member).
    /// </summary>
    [Fact]
    public void Registry_SelectsTheMemberReaderAlone()
    {
        var registry = BethesdaModelRegistration.CreateReaders();
        foreach (var clump in new[] { CrateClump(), FxClump() })
        {
            var served = registry.Probe(Served(clump), Token);
            Assert.Equal(ModelSourceSelectionKind.Supported, served.Kind);
            Assert.IsType<OblivionPspClumpModelReader>(served.Reader);
            Assert.Single(served.Matches);
            Assert.Equal(ModelSourceSelectionKind.NotAModel, registry.Probe(Bare(clump), Token).Kind);
        }
    }

    /// <summary>
    ///     The crate's bytes copied to a loose file and read through a folder source are refused, naming the input forms: a
    ///     member model binds its textures through its whole pack. Wrong implementation it catches: a reader that builds the
    ///     clump from the served bytes alone (it would bind no texture of the member's context).
    /// </summary>
    [Fact]
    public async Task Read_RefusesAnotherSource()
    {
        await File.WriteAllBytesAsync(Path.Combine(_directory, "0001.clump"), CrateClump(), Token);
        await using var folder = new FolderAssetSource(_directory);
        AssetEntry? entry = null;
        await foreach (var candidate in folder.EnumerateAsync(cancellationToken: Token))
        {
            entry = candidate;
        }

        Assert.NotNull(entry);
        var item = new ModelSourceItem(folder, entry);
        await using var input = await item.OpenReadAsync(Token);
        await using var cache = BethesdaModelRegistration.CreateCache();
        var context = new ModelReadContext(item, input, cache);

        var refused = Assert.Throws<NotSupportedException>(() =>
            new OblivionPspClumpModelReader().Read(item, context, Token));
        Assert.Contains("binds its textures through its whole pack", refused.Message, StringComparison.Ordinal);
        Assert.Contains("GR.ARC", refused.Message, StringComparison.Ordinal);
        Assert.Contains("<member>/<NNNN>.clump or .rws", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The source lists Box's two models (ordinals 1 and 2; the HAnim resource and the RWS without a CLUMP are no model),
    ///     nothing for Global (a dictionary only) and nothing for LegalScreen.jpg (skipped unread), each with the media type
    ///     and the served length; the served bytes are the crate's CLUMP payload and the effect RWS's inner CLUMP chunk, byte
    ///     for byte. A prefix naming Box reads Box alone; an address or an unknown name lists nothing. Wrong implementations
    ///     it catches: the RWS without a clump listed (three entries), the resource wrapper or the whole RWS payload served
    ///     (other lengths and bytes), the jpg member read (three members read), and every member read for a prefix.
    /// </summary>
    [Fact]
    public async Task Source_ListsModelsOfEveryMember()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        await using (var source = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install)))
        {
            var entries = await EntriesAsync(source, null);

            Assert.Equal(BoxAddresses, entries.Select(static entry => entry.Reference.Path));
            Assert.Equal((long?)CrateClump().Length, entries[0].Length);
            Assert.Equal((long?)FxClump().Length, entries[1].Length);
            Assert.All(entries, static entry => Assert.Equal(OblivionPspMemberSource.ClumpMediaType, entry.MediaType));
            Assert.Equal(2, source.MembersRead);
            Assert.Equal(1, source.SkippedMembers);
            Assert.Equal(CrateClump(), await ReadAllAsync(source, entries[0].Reference));
            Assert.Equal(FxClump(), await ReadAllAsync(source, entries[1].Reference));
        }

        await using var one = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install));
        Assert.Equal(BoxAddresses, (await EntriesAsync(one, "box")).Select(static entry => entry.Reference.Path));
        Assert.Equal(1, one.MembersRead);
        Assert.Empty(await EntriesAsync(one, "Box/0001.clump"));
        Assert.Empty(await EntriesAsync(one, "Missing"));
        Assert.Equal(1, one.MembersRead);
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await ReadAllAsync(one, new AssetReference(one.Id, "Box/0004.rws")));
        await Assert.ThrowsAsync<ArgumentException>(async () =>
            await ReadAllAsync(one, new AssetReference("another", "Box/0001.clump")));
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await ReadAllAsync(one, new AssetReference(one.Id, "Box/00002.rws")));
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await ReadAllAsync(one, new AssetReference(one.Id, "Box/0002.RWS")));
        Assert.Equal(FxClump(), await ReadAllAsync(one, new AssetReference(one.Id, "box/0002.rws")));
    }

    /// <summary>
    ///     The crate's census: its five CLUMP children (STRUCT, FRAMELIST, GEOMETRYLIST, ATOMIC, EXTENSION), four Typed and
    ///     the extension Dropped. The effect clump's six: its first ATOMIC Typed (it draws a mesh), its second Dropped as a
    ///     particle emitter. Wrong implementations it catches: a census of the RWS payload instead of the served chunk (other
    ///     children), and every ATOMIC Typed (the emitter would be Typed).
    /// </summary>
    [Fact]
    public async Task Coverage_ClassifiesEveryChild()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        await using var source = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install));
        var entries = await EntriesAsync(source, "Box");
        var crate = source.BuildModel("Box/0001.clump", Token);
        var fx = source.BuildModel("Box/0002.rws", Token);

        var crateCoverage = OblivionPspClumpCoverage.Build(entries[0].Reference, CrateClump(), crate, Token);
        var fxCoverage = OblivionPspClumpCoverage.Build(entries[1].Reference, FxClump(), fx, Token);

        Assert.Equal(5, crateCoverage.TotalCount);
        Assert.Equal(4, crateCoverage.TypedCount);
        Assert.Equal(1, crateCoverage.DroppedCount);
        Assert.Equal(ModelSourceCoverageKind.Typed, crateCoverage.GetClassification("chunk:0@0xC").Kind);
        Assert.Equal(6, fxCoverage.TotalCount);
        Assert.Equal(4, fxCoverage.TypedCount);
        Assert.Equal(2, fxCoverage.DroppedCount);
        var atomics = fxCoverage.Elements.Where(static element => element.Kind == "0x0014").ToArray();
        Assert.Equal(2, atomics.Length);
        Assert.Equal(ModelSourceCoverageKind.Typed, fxCoverage.GetClassification(atomics[0].Identity).Kind);
        var emitter = fxCoverage.GetClassification(atomics[1].Identity);
        Assert.Equal(ModelSourceCoverageKind.Dropped, emitter.Kind);
        Assert.Contains("particle emitter", emitter.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The census against the placed atomics, on the crate with a frame association and a camera appended (bytes the
    ///     clump reader would refuse, which the census walks on its own): the later STRUCT and the camera are Dropped with
    ///     their reasons; with no placed atomic, the ATOMIC is Dropped as unplaced. A walk over the crate with five bytes
    ///     after it, over the crate cut by one byte, or over an RWS group start throws. Wrong implementations it catches:
    ///     every STRUCT Typed (the association would be Typed), an atomic Typed without being placed, a walk that stops at the
    ///     first bad header without refusing.
    /// </summary>
    [Fact]
    public async Task Coverage_AttachmentsAndUnplacedAtomics_AreDropped()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        await using var source = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install));
        var crate = CrateClump();
        var placed = source.BuildModel("Box/0001.clump", Token).Atomics;
        var reference = new AssetReference(source.Id, "Box/0001.clump");
        var withCamera = Parent(0x10, crate[12..], Chunk(0x01, I32(0)),
            Parent(0x05, Chunk(0x01, new byte[4]), Chunk(0x03, [])));

        var coverage = OblivionPspClumpCoverage.ForAtomics(reference, withCamera, placed, Token);
        var unplaced = OblivionPspClumpCoverage.ForAtomics(reference, crate, [], Token);

        Assert.Equal(7, coverage.TotalCount);
        Assert.Equal(4, coverage.TypedCount);
        Assert.Equal(3, coverage.DroppedCount);
        var association = coverage.GetClassification(coverage.Elements[5].Identity);
        Assert.Equal("0x0001", coverage.Elements[5].Kind);
        Assert.Contains("frame association", association.Reason, StringComparison.Ordinal);
        Assert.Equal("0x0005", coverage.Elements[6].Kind);
        Assert.Contains("camera or light", coverage.GetClassification(coverage.Elements[6].Identity).Reason,
            StringComparison.Ordinal);
        Assert.Equal(3, unplaced.TypedCount);
        var atomic = unplaced.GetClassification(unplaced.Elements[3].Identity);
        Assert.Equal(ModelSourceCoverageKind.Dropped, atomic.Kind);
        Assert.Contains("frame chain", atomic.Reason, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => OblivionPspClumpCoverage.Walk([.. crate, 1, 2, 3, 4, 5], Token));
        Assert.Throws<InvalidDataException>(() => OblivionPspClumpCoverage.Walk(crate.AsSpan(..^1), Token));
        Assert.Throws<InvalidDataException>(() => OblivionPspClumpCoverage.Walk(GroupStart("E"), Token));
        Assert.Equal(5, OblivionPspClumpCoverage.Walk(crate, Token).Count);
    }

    /// <summary>
    ///     Under the retail table the synthetic pack is not recognized, so the effect clump's <c>glow</c> binds nowhere in
    ///     its context and its miss names the members holding it: Global, never Box itself. The index is built once: the
    ///     first build reads Box, then Box and Global for the index (3 members read); a second build reads nothing more.
    ///     Wrong implementations it catches: the model's own member named as a holder, and the index rebuilt per name or per
    ///     build (more members read).
    /// </summary>
    [Fact]
    public async Task Holders_AreNamedFromAnIndexBuiltOnce()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        await using var source = OblivionPspMemberSource.Open(install.Root, OblivionPspPersistentStreamTable.Retail);

        var first = source.BuildModel("Box/0002.rws", Token);
        var readAfterFirst = source.MembersRead;
        _ = source.BuildModel("Box/0002.rws", Token);

        var problem = first.Atomics[0].Materials[0].Texture?.Problem;
        Assert.NotNull(problem);
        Assert.Contains("held by Global", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("held by Box", problem, StringComparison.Ordinal);
        Assert.Equal(3, readAfterFirst);
        Assert.Equal(3, source.MembersRead);
    }

    private static ModelSourceCandidate Served(byte[] bytes)
    {
        return new ModelSourceCandidate(new AssetEntry(new AssetReference("test", "Box/0001.clump"), bytes.Length,
            OblivionPspMemberSource.ClumpMediaType), bytes);
    }

    private static ModelSourceCandidate Bare(byte[] bytes)
    {
        return new ModelSourceCandidate(new AssetEntry(new AssetReference("test", "Box/0001.clump"), bytes.Length),
            bytes);
    }

    private static async Task<List<AssetEntry>> EntriesAsync(OblivionPspMemberSource source, string? prefix)
    {
        var entries = new List<AssetEntry>();
        await foreach (var entry in source.EnumerateAsync(prefix, Token))
        {
            entries.Add(entry);
        }

        return entries;
    }

    private static async Task<byte[]> ReadAllAsync(OblivionPspMemberSource source, AssetReference reference)
    {
        await using var stream = await source.OpenReadAsync(reference, Token);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Token);
        return copy.ToArray();
    }
}
