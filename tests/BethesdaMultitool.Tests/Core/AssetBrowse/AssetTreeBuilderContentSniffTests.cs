using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Caching;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The tree's content sniff (<see cref="AssetTreeBuilder" />'s head reader): a nameless entry of a BSA is named by its
///     first bytes, a nameless entry of an XnGine .SND bank is audio by its archive, and nothing else is read.
///     Daggerfall's ARCH3D.BSA lists its 10,251 meshes by number, so no name can say what they hold. The fixtures keep
///     the shape the sniff was written for, an <c>unknown_</c> hash name in a Morrowind.bsa layer, though Morrowind's
///     Xbox BSA itself now lists under names with an extension and is never sniffed. The sniff reads the listed copy
///     only, survives an entry that throws, and stops when its opening is canceled.
/// </summary>
public sealed class AssetTreeBuilderContentSniffTests
{
    private const string NamelessBsa = @"C:\fixture\Data Files\Morrowind.bsa";

    /// <summary>
    ///     A nameless DDS entry becomes a texture and decodes on the pane's route. Near miss: a kind changed but routed by
    ///     name lands in Arena's codec (an empty extension), which refuses it, and the tile shows the failure marker.
    /// </summary>
    [Fact]
    public void NamelessDdsEntry_IsATextureThatDecodes()
    {
        const string name = "unknown_0123456789ABCDEF";
        var dds = SyntheticDds.SolidDxt1(0x07E0);
        var fileSystem = new MemoryGameFileSystem(NamelessBsa, (name, dds));
        var root = AssetTreeBuilder.Build(fileSystem, "fixture", AssetTreeBuilder.HeadReader(fileSystem),
            TestContext.Current.CancellationToken);
        using var session = new AssetBrowseSession(fileSystem, "fixture", @"C:\fixture", root);
        var node = Assert.Single(root.Children);

        var tile = AssetThumbnailSource.Render(session, node, 4, null, null, 1, TestContext.Current.CancellationToken);

        Assert.Equal(AssetNodeKind.Texture, node.Kind);
        Assert.True(AssetImageDecoding.TakesTextureDecode(node));
        var pixels = Assert.NotNull(tile.Thumbnail).Rgba;
        Assert.Equal((0, 255, 0, 255), (pixels[0], pixels[1], pixels[2], pixels[3]));
        Assert.Throws<NotSupportedException>(() => SpriteRenderPipeline.DecodeBytes(dds, name, _ => null));
    }

    /// <summary>
    ///     The gallery's real route for a sniffed texture is the persistent tile (the Assets pane always passes its
    ///     producer): a nameless DDS entry is decoded there, stored under its hash-named path, and the next render is a hit.
    ///     Near miss: a producer whose guard still tests the .dds or .ddx name, which throws for every nameless texture
    ///     (each would show the failure marker).
    /// </summary>
    [Fact]
    public void NamelessDdsEntry_IsStoredOnThePersistentRoute()
    {
        // The persistent key needs fully qualified source labels, so the layer is labeled as the platform spells one.
        var source = OperatingSystem.IsWindows() ? @"C:\fixture" : "/fixture";
        var fileSystem = new MemoryGameFileSystem(Path.Combine(source, "Data Files", "Morrowind.bsa"),
            ("unknown_0123456789ABCDEF", SyntheticDds.SolidDxt1(0x07E0)));
        var root = AssetTreeBuilder.Build(fileSystem, "fixture", AssetTreeBuilder.HeadReader(fileSystem),
            TestContext.Current.CancellationToken);
        using var session = new AssetBrowseSession(fileSystem, "fixture", source, root);
        var node = Assert.Single(root.Children);
        var cache = Directory.CreateTempSubdirectory("bmt-sniff-tiles-").FullName;
        try
        {
            var producer = new DdsThumbnailProducer(new ApplicationThumbnailCache("BmtSniffTileTests", cache));

            var first = AssetThumbnailSource.Render(session, node, 4, producer, null, 1,
                TestContext.Current.CancellationToken);
            var second = AssetThumbnailSource.Render(session, node, 4, producer, null, 1,
                TestContext.Current.CancellationToken);

            var pixels = Assert.NotNull(first.Thumbnail).Rgba;
            Assert.Equal((0, 255, 0, 255), (pixels[0], pixels[1], pixels[2], pixels[3]));
            Assert.False(first.CacheHit);
            Assert.True(second.CacheHit);
            Assert.Single(Directory.GetFiles(cache, "*.thumb", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(cache, true);
        }
    }

    /// <summary>A NetImmerse head names a model; a RIFF WAVE head names audio.</summary>
    [Fact]
    public void NetImmerseAndRiffHeads_NameAModelAndAudio()
    {
        var fileSystem = new MemoryGameFileSystem(NamelessBsa,
            ("unknown_0000000000000001", Head("NetImmerse File Format, Version 4.0.0.2\n")),
            ("unknown_0000000000000002", Riff()));

        var root = AssetTreeBuilder.Build(fileSystem, "fixture", AssetTreeBuilder.HeadReader(fileSystem),
            TestContext.Current.CancellationToken);

        Assert.Equal(AssetNodeKind.Model, Leaf(root, "unknown_0000000000000001").Kind);
        Assert.Equal(AssetNodeKind.Audio, Leaf(root, "unknown_0000000000000002").Kind);
    }

    /// <summary>
    ///     A NetImmerse 4.0.0.2 head whose first block is NiSequenceStreamHelper is a <c>.kf</c> animation, unclassified as
    ///     a named <c>.kf</c> is; any other first block is a model. Morrowind's PC BSA, whose entries are named, settles the
    ///     rule (97 of 97 <c>.kf</c>, none of 5,798 <c>.nif</c>). Near miss: the header line alone, which called every
    ///     <c>.kf</c> a model (97 of the 2002 Xbox BSA's NetImmerse entries).
    /// </summary>
    [Theory]
    [InlineData("NiSequenceStreamHelper", AssetNodeKind.Raw)]
    [InlineData("NiNode", AssetNodeKind.Model)]
    [InlineData("NiSequenceStreamHelpe", AssetNodeKind.Model)]
    public void NetImmerseFirstBlock_TellsAKeyFrameFromAModel(string firstBlock, AssetNodeKind expected)
    {
        Assert.Equal(expected, AssetTreeBuilder.SniffKind(NetImmerseHead(firstBlock)));
    }

    /// <summary>
    ///     An XnGine mesh's version tag (v2.7, v2.6, v2.5: Daggerfall's ARCH3D.BSA) names a model. Near miss: a tag that
    ///     is not v2 and a digit stays unclassified.
    /// </summary>
    [Theory]
    [InlineData("v2.7", AssetNodeKind.Model)]
    [InlineData("v2.5", AssetNodeKind.Model)]
    [InlineData("v2.x", AssetNodeKind.Raw)]
    [InlineData("v3.0", AssetNodeKind.Raw)]
    public void XnGineMeshTag_NamesAModel(string tag, AssetNodeKind expected)
    {
        var fileSystem = new MemoryGameFileSystem(@"C:\fixture\ARENA2\ARCH3D.BSA", ("456", Head(tag + "\0\0\0\0")));

        var root = AssetTreeBuilder.Build(fileSystem, "fixture", AssetTreeBuilder.HeadReader(fileSystem),
            TestContext.Current.CancellationToken);

        Assert.Equal(expected, Assert.Single(root.Children).Kind);
    }

    /// <summary>
    ///     A nameless entry of an XnGine sound bank is audio by its archive and is never read: DAGGER.SND's records carry
    ///     no magic. Near miss: a head sniff, which finds nothing in them.
    /// </summary>
    [Fact]
    public void SoundBankEntry_IsAudioWithoutARead()
    {
        var fileSystem = new MemoryGameFileSystem(@"C:\fixture\ARENA2\DAGGER.SND", ("220", new byte[64]));

        var root = AssetTreeBuilder.Build(fileSystem, "fixture", AssetTreeBuilder.HeadReader(fileSystem),
            TestContext.Current.CancellationToken);

        var sound = Assert.Single(root.Children);
        Assert.Equal((AssetNodeKind.Audio, true, true),
            (sound.Kind, sound.IsDaggerfallSound, AssetAudioSource.CanPlay(sound)));
        Assert.Equal(0, fileSystem.Reads);
    }

    /// <summary>
    ///     Only a nameless leaf of a BSA is read: a named leaf, a nameless loose file and a nameless entry of any other
    ///     archive keep their kind unread, and a nameless BSA entry whose head names nothing stays unclassified.
    /// </summary>
    [Fact]
    public void OnlyNamelessBsaEntriesAreRead()
    {
        var token = TestContext.Current.CancellationToken;
        var dds = SyntheticDds.SolidDxt1(0x07E0);
        var loose = new MemoryGameFileSystem(@"C:\fixture\Data Files", ("nameless", dds), ("texture.dds", dds));
        var pack = new MemoryGameFileSystem(@"C:\fixture\PSP_GAME\USRDIR\GR.ARC", ("Rhalta_2", dds));
        var bsa = new MemoryGameFileSystem(NamelessBsa, ("unknown_00000000000000FF", new byte[64]));

        var looseRoot = AssetTreeBuilder.Build(loose, "loose", AssetTreeBuilder.HeadReader(loose), token);
        var packRoot = AssetTreeBuilder.Build(pack, "pack", AssetTreeBuilder.HeadReader(pack), token);
        var bsaRoot = AssetTreeBuilder.Build(bsa, "bsa", AssetTreeBuilder.HeadReader(bsa), token);

        Assert.Equal(AssetNodeKind.Raw, Leaf(looseRoot, "nameless").Kind);
        Assert.Equal(AssetNodeKind.Texture, Leaf(looseRoot, "texture.dds").Kind);
        Assert.Equal(AssetNodeKind.Raw, Assert.Single(packRoot.Children).Kind);
        Assert.Equal(AssetNodeKind.Raw, Assert.Single(bsaRoot.Children).Kind);
        Assert.Equal((0, 0, 1), (loose.Reads, pack.Reads, bsa.Reads));
    }

    /// <summary>
    ///     Without a head reader the tree classifies by name alone, as every tree built before the sniff did: a nameless
    ///     DDS stays unclassified. An entry over the sniff's ceiling is not read either.
    /// </summary>
    [Fact]
    public void NoReaderOrAnOversizedEntry_StaysUnread()
    {
        var token = TestContext.Current.CancellationToken;
        var oversized = new byte[AssetTreeBuilder.MaximumSniffEntryBytes + 1];
        "DDS "u8.CopyTo(oversized);
        var fileSystem = new MemoryGameFileSystem(NamelessBsa,
            ("unknown_0000000000000003", SyntheticDds.SolidDxt1(0x07E0)), ("unknown_0000000000000004", oversized));

        var plain = AssetTreeBuilder.Build(fileSystem, "fixture", cancellationToken: token);
        var sniffed = AssetTreeBuilder.Build(fileSystem, "fixture", AssetTreeBuilder.HeadReader(fileSystem), token);

        Assert.Equal(AssetNodeKind.Raw, Leaf(plain, "unknown_0000000000000003").Kind);
        Assert.Equal(AssetNodeKind.Texture, Leaf(sniffed, "unknown_0000000000000003").Kind);
        Assert.Equal(AssetNodeKind.Raw, Leaf(sniffed, "unknown_0000000000000004").Kind);
        Assert.Equal(1, fileSystem.Reads);
    }

    /// <summary>
    ///     The head must come from the layer that lists the entry. When the listed (winning) copy is over the ceiling, the
    ///     merged system falls through to a lower layer's copy of the same path; that copy is read but its head is not
    ///     used, so the entry stays unclassified. Near miss: a texture named from the lower copy while the tile reads the
    ///     winner's other bytes.
    /// </summary>
    [Fact]
    public void LowerLayerCopy_DoesNotNameTheEntry()
    {
        const string name = "unknown_0000000000000006";
        var upper = new MemoryGameFileSystem(@"C:\fixture\Data Files\A.bsa",
            (name, new byte[AssetTreeBuilder.MaximumSniffEntryBytes + 1]));
        var lower = new MemoryGameFileSystem(@"C:\fixture\Data Files\B.bsa", (name, SyntheticDds.SolidDxt1(0x07E0)));
        using var layered = new LayeredGameFileSystem([upper, lower]);

        var root = AssetTreeBuilder.Build(layered, "fixture", AssetTreeBuilder.HeadReader(layered),
            TestContext.Current.CancellationToken);

        var node = Assert.Single(root.Children);
        Assert.Equal(upper.Label, node.Source);
        Assert.Equal(AssetNodeKind.Raw, node.Kind);
        Assert.Equal((0, 1), (upper.Reads, lower.Reads));
    }

    /// <summary>
    ///     One nameless entry whose read throws something other than the four extraction failures the first sniff caught
    ///     (here an InvalidOperationException; in an archive, a decompressor's IndexOutOfRangeException) stays unclassified
    ///     and the rest of the tree builds. Near miss: the exception escaping the build and failing the whole opening,
    ///     which read no payload at all before the sniff existed.
    /// </summary>
    [Fact]
    public void AnEntryThatThrows_StaysUnclassified()
    {
        var inner = new MemoryGameFileSystem(NamelessBsa, ("unknown_0000000000000007", SyntheticDds.SolidDxt1(0x07E0)),
            ("texture.dds", SyntheticDds.SolidDxt1(0x07E0)));
        using var throwing = new ThrowingReadFileSystem(inner);

        var root = AssetTreeBuilder.Build(throwing, "fixture", AssetTreeBuilder.HeadReader(throwing),
            TestContext.Current.CancellationToken);

        Assert.Equal(AssetNodeKind.Raw, Leaf(root, "unknown_0000000000000007").Kind);
        Assert.Equal(AssetNodeKind.Texture, Leaf(root, "texture.dds").Kind);
        Assert.Equal(1, throwing.Attempts);
    }

    /// <summary>
    ///     A canceled opening stops the build before it reads a head, as Explore's superseding opening needs, with or
    ///     without a head reader: the builder observes its token while it enumerates. A tree built without a head reader
    ///     reads nothing. Near miss: a sniff that keeps reading after the user replaced the source.
    /// </summary>
    [Fact]
    public void CanceledSniff_StopsBeforeReading()
    {
        var fileSystem = new MemoryGameFileSystem(NamelessBsa, ("unknown_0000000000000005", SyntheticDds.SolidDxt1(0x07E0)));
        var canceled = new CancellationToken(canceled: true);

        Assert.Throws<OperationCanceledException>(() =>
            AssetTreeBuilder.Build(fileSystem, "fixture", AssetTreeBuilder.HeadReader(fileSystem), canceled));
        Assert.Throws<OperationCanceledException>(() => AssetTreeBuilder.Build(fileSystem, "fixture", null, canceled));
        Assert.Equal(0, fileSystem.Reads);

        var named = AssetTreeBuilder.Build(fileSystem, "fixture", null, TestContext.Current.CancellationToken);
        Assert.Equal(AssetNodeKind.Raw, Assert.Single(named.Children).Kind);
        Assert.Equal(0, fileSystem.Reads);
    }

    /// <summary>The sniff's signatures, head by head; anything else names nothing.</summary>
    [Theory]
    [InlineData("DDS ", AssetNodeKind.Texture)]
    [InlineData("NetImmerse File Format, Version 4.0.0.2", AssetNodeKind.Model)]
    [InlineData("Gamebryo File Format, Version 20.0.0.4", AssetNodeKind.Model)]
    [InlineData("v2.6", AssetNodeKind.Model)]
    public void SniffKind_NamesEachSignature(string head, AssetNodeKind expected)
    {
        Assert.Equal(expected, AssetTreeBuilder.SniffKind(Encoding.ASCII.GetBytes(head)));
    }

    /// <summary>Heads that name nothing: a RIFF that is not WAVE, a partial signature, an empty head.</summary>
    [Theory]
    [InlineData("RIFF\0\0\0\0AVI ")]
    [InlineData("NetImmerse")]
    [InlineData("DDS")]
    [InlineData("")]
    public void SniffKind_NamesNothingElse(string head)
    {
        Assert.Null(AssetTreeBuilder.SniffKind(Encoding.ASCII.GetBytes(head)));
    }

    private static AssetNode Leaf(AssetNode root, string name) => Assert.Single(root.Children, node => node.Name == name);

    /// <summary>A head padded to the sniff's length.</summary>
    private static byte[] Head(string text)
    {
        var bytes = new byte[Math.Max(AssetTreeBuilder.SniffHeadBytes, text.Length) + 8];
        Encoding.ASCII.GetBytes(text).CopyTo(bytes, 0);
        return bytes;
    }

    /// <summary>
    ///     A NetImmerse 4.0.0.2 head: the 40-byte header line, the version 0x04000002, one block, then the first block's
    ///     type as 4.0.0.2 stores it inline (a little-endian u32 length at +48, the name at +52), padded to the sniff's
    ///     length.
    /// </summary>
    private static byte[] NetImmerseHead(string firstBlock)
    {
        var bytes = new byte[AssetTreeBuilder.SniffHeadBytes];
        Encoding.ASCII.GetBytes("NetImmerse File Format, Version 4.0.0.2\n").CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40), 0x04000002);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(44), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(48), (uint)firstBlock.Length);
        Encoding.ASCII.GetBytes(firstBlock).CopyTo(bytes, 52);
        return bytes;
    }

    /// <summary>A minimal RIFF WAVE header.</summary>
    private static byte[] Riff()
    {
        var bytes = new byte[44];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 36);
        "WAVE"u8.CopyTo(bytes.AsSpan(8));
        return bytes;
    }

    /// <summary>
    ///     Lists the inner layer's entries but throws for every nameless read, as a decompressor fault inside an archive
    ///     would; named reads pass through. Counts the attempts.
    /// </summary>
    private sealed class ThrowingReadFileSystem(IGameFileSystem inner) : IGameFileSystem
    {
        /// <summary>The bounded reads attempted on a nameless entry.</summary>
        internal int Attempts { get; private set; }

        /// <inheritdoc />
        public string Label => inner.Label;

        /// <inheritdoc />
        public bool Exists(string path) => inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path) => inner.TryReadAllBytes(path);

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            if (Path.GetExtension(path).Length == 0)
            {
                Attempts++;
                throw new InvalidOperationException("A decompressor ran past its window.");
            }

            return inner.TryReadAllBytesBounded(path, maximumBytes);
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);

        /// <inheritdoc />
        public void Dispose() => inner.Dispose();
    }
}
