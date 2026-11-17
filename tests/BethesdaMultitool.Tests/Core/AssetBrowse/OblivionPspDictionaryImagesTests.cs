using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     An Oblivion PSP loose texture dictionary member (a GR.ARC member named <c>NAME.txd</c>, the June 2006 build's five)
///     in Explore &gt; Assets (<see cref="OblivionPspDictionaryImages" />): the tree lists it as a texture by its name and
///     layer with no read, and the picture decode reads it under the dictionary bound before any whole read and returns
///     one frame per raster, each carrying the raster's name as its label. The dictionaries are synthetic
///     (<see cref="OblivionPspFixtures" />): 16 x 16 four-bit rasters, texel (x, y) the CLUT index (x + y) % 16, CLUT
///     entry i the stored bytes i * 16, then the CLUT word's bytes 1 to 3. Stated reasons are read through a catalog that
///     echoes the key and its arguments; their English is pinned by <see cref="Reasons_AreTheEnglishResources" />.
/// </summary>
public sealed class OblivionPspDictionaryImagesTests
{
    private const string Pack = @"C:\fixture\PSP_GAME\USRDIR\GR.ARC";

    /// <summary>The CLUT word: entry i stores bytes (i * 16, 0x60, 0x30, 0xC0), so the four channels all differ.</summary>
    private const uint Clut = 0xC0306000;

    /// <summary>A 32-character raster name: it fills the name field, which then holds no NUL.</summary>
    private const string FullFieldName = "ABCDEFGHIJKLMNOPQRSTUVWXYZ012345";

    private static readonly string[] TwoNames = ["a", "b"];
    private static readonly string[] OrdinalLabels = ["raster 0", "a", "raster 2"];
    private static readonly string[] RockMoss = ["rock", "moss"];
    private static readonly string[] OnlyA = ["a"];
    private static readonly IStringCatalog Keys = new KeyEchoCatalog();

    /// <summary>A 2D state that says every file opens: a source with a world adapter never asks it.</summary>
    private static readonly Func<AssetNode, AssetLevel2DOpenState> Every2DFileOpens =
        static _ => AssetLevel2DOpenState.Opens;

    /// <summary>
    ///     The rule is the name and the layer: a root path ending .txd in any case, in a layer whose file name is GR.ARC.
    ///     Catches: a substring match on the layer (GR.ARC.bak), a layer name that only ends with GR.ARC (XGR.ARC), the
    ///     rule without the root check (a nested path), an extension match on a longer suffix (.txd.bak), a rule by name
    ///     alone (Data Files, a null layer).
    /// </summary>
    /// <param name="path">The entry's virtual path.</param>
    /// <param name="layer">The layer's label.</param>
    /// <param name="expected">Whether the entry is a pack dictionary member.</param>
    [Theory]
    [InlineData("1_1_Prison.txd", @"C:\x\PSP_GAME\USRDIR\GR.ARC", true)]
    [InlineData("1_1_PRISON.TXD", "x/gr.arc", true)]
    [InlineData(@"sub\1_1_Prison.txd", @"C:\x\PSP_GAME\USRDIR\GR.ARC", false)]
    [InlineData("sub/1_1_Prison.txd", @"C:\x\PSP_GAME\USRDIR\GR.ARC", false)]
    [InlineData("1_1_Prison.txd", @"C:\x\Data Files", false)]
    [InlineData("1_1_Prison.txd", @"C:\x\GR.ARC.bak", false)]
    [InlineData("1_1_Prison.txd", @"C:\x\XGR.ARC", false)]
    [InlineData("1_1_Prison.txd", null, false)]
    [InlineData("1_1_Prison", @"C:\x\PSP_GAME\USRDIR\GR.ARC", false)]
    [InlineData("1_1_Prison.txd.bak", @"C:\x\PSP_GAME\USRDIR\GR.ARC", false)]
    public void PackDictionary_IsDecidedByNameAndLayer(string path, string? layer, bool expected)
    {
        Assert.Equal(expected, OblivionPspDictionaryImages.IsPackDictionary(path, layer));
    }

    /// <summary>
    ///     In a GR.ARC layer a root <c>NAME.txd</c> lists as a texture, read by nobody; a nameless member (Rhalta_2) and a
    ///     nested <c>.txd</c> stay Raw, and so does a <c>.txd</c> in any other layer. Catches: the kind by extension in
    ///     every layer (x.txd would be a texture), the rule without the root check (Nested.txd), a bounded read to decide
    ///     (the read counts would not be 0), and the tree as it was (1_1_Prison.txd Raw).
    /// </summary>
    [Fact]
    public void Tree_ListsARootPackDictionaryAsATextureWithoutARead()
    {
        var token = TestContext.Current.CancellationToken;
        var dictionary = OblivionPspFixtures.Dictionary(Clut, "a");
        using var pack = new MemoryGameFileSystem(Pack, ("1_1_Prison.txd", dictionary), ("Rhalta_2", dictionary),
            (@"sub\Nested.txd", dictionary));
        using var loose = new MemoryGameFileSystem(@"C:\fixture\Data Files", ("x.txd", dictionary));

        var packRoot = AssetTreeBuilder.Build(pack, "pack", AssetTreeBuilder.HeadReader(pack), token);
        var looseRoot = AssetTreeBuilder.Build(loose, "loose", AssetTreeBuilder.HeadReader(loose), token);

        Assert.Equal(AssetNodeKind.Texture, Leaf(packRoot, "1_1_Prison.txd").Kind);
        Assert.Equal(AssetNodeKind.Raw, Leaf(packRoot, "Rhalta_2").Kind);
        Assert.Equal(AssetNodeKind.Raw, Assert.Single(Leaf(packRoot, "sub").Children).Kind);
        Assert.Equal(AssetNodeKind.Raw, Leaf(looseRoot, "x.txd").Kind);
        Assert.Equal((0, 0), (pack.Reads, loose.Reads));
    }

    /// <summary>
    ///     The picture decode returns one frame per raster in stored order, labeled by the raster, each the decoder's base
    ///     level: texel (0, 0) is CLUT entry 0, stored bytes (0, 0x60, 0x30, 0xC0); texel (1, 0) and (0, 1) entry 1 (red
    ///     16); texel (15, 0) entry 15 (red 240); texel (15, 1) entry 0 again. The pane's source gives the same frames.
    ///     Catches: the tree and decode as they were (Raw, so no picture: null), frames reversed (b, a), a channel order
    ///     other than the CLUT's stored one (blue first would read 0x30 at byte 0), the member's file name as every label,
    ///     a pixel arrangement off by one texel.
    /// </summary>
    [Fact]
    public void Decode_GivesOneFramePerRasterInStoredOrder()
    {
        var token = TestContext.Current.CancellationToken;
        using var pack = new MemoryGameFileSystem(Pack,
            ("1_1_Prison.txd", OblivionPspFixtures.Dictionary(Clut, "a", "b")));
        var root = AssetTreeBuilder.Build(pack, "pack", cancellationToken: token);
        using var session = new AssetBrowseSession(pack, "pack", @"C:\fixture", root);
        var node = Leaf(root, "1_1_Prison.txd");

        var decoded = AssetImageDecoding.TryDecode(session, node, cancellationToken: token);
        var preview = AssetImagePreviewSource.TryLoad(session, node, token);

        Assert.NotNull(decoded);
        Assert.Null(decoded.Diagnostic);
        Assert.Equal(TwoNames, decoded.Frames.Select(static frame => frame.Label));
        Assert.All(decoded.Frames, static frame =>
            Assert.Equal((16, 16, 1024), (frame.Width, frame.Height, frame.Rgba.Length)));
        var texels = decoded.Frames[0].Rgba;
        Assert.Equal((0, 0x60, 0x30, 0xC0), (texels[0], texels[1], texels[2], texels[3]));
        Assert.Equal((16, 16, 240, 0), (texels[4], texels[16 * 4], texels[15 * 4], texels[(16 + 15) * 4]));
        Assert.NotNull(preview);
        Assert.Equal(new AssetImageInfo(16, 16, 2), preview.Info);
        Assert.Equal(TwoNames, preview.Frames.Select(static frame => frame.Label));
    }

    /// <summary>
    ///     A frame's label is the raster's exact name; a raster whose name field is empty, or holds no NUL (32 characters),
    ///     is "raster" and its zero-based ordinal. Catches: the decoder's display name (empty, or the 32 characters), a
    ///     label that keeps the empty name, a one-based ordinal.
    /// </summary>
    [Fact]
    public void Labels_AreTheExactNameElseTheOrdinal()
    {
        var token = TestContext.Current.CancellationToken;
        using var pack = new MemoryGameFileSystem(Pack,
            ("1_1_Prison.txd", OblivionPspFixtures.Dictionary(Clut, string.Empty, "a", FullFieldName)));
        var root = AssetTreeBuilder.Build(pack, "pack", cancellationToken: token);
        using var session = new AssetBrowseSession(pack, "pack", @"C:\fixture", root);

        var decoded = OblivionPspDictionaryImages.TryDecode(session, Leaf(root, "1_1_Prison.txd"),
            OblivionPspDictionaryImages.MaximumDecodedBytes, token);

        Assert.NotNull(decoded);
        Assert.Equal(OrdinalLabels, decoded.Frames.Select(static frame => frame.Label));
    }

    /// <summary>
    ///     A raster that stores two levels (16 x 16, then 8 x 8: 128 more bytes at the 16-byte row pitch) gives one frame,
    ///     its base level. Catches: one frame per stored level (two frames), the last stored level as the frame (8 x 8,
    ///     256 bytes).
    /// </summary>
    [Fact]
    public void MipmappedRaster_ShowsItsBaseLevelOnly()
    {
        var token = TestContext.Current.CancellationToken;
        byte[] twoLevels = [.. OblivionPspFixtures.Raster("m", Clut), .. new byte[128]];
        using var pack = new MemoryGameFileSystem(Pack, ("Mip.txd", DictionaryOf(twoLevels)));
        var root = AssetTreeBuilder.Build(pack, "pack", cancellationToken: token);
        using var session = new AssetBrowseSession(pack, "pack", @"C:\fixture", root);

        var decoded = OblivionPspDictionaryImages.TryDecode(session, Leaf(root, "Mip.txd"),
            OblivionPspDictionaryImages.MaximumDecodedBytes, token);

        Assert.NotNull(decoded);
        Assert.Null(decoded.Diagnostic);
        var frame = Assert.Single(decoded.Frames);
        Assert.Equal(("m", 16, 16, 1024), (frame.Label, frame.Width, frame.Height, frame.Rgba.Length));
        Assert.Equal((0, 240), (frame.Rgba[0], frame.Rgba[15 * 4]));
    }

    /// <summary>
    ///     A raster that does not decode (its structure one byte longer than any mip chain: the decoder's layout refusal) is
    ///     skipped and named with the decoder's reason; the raster stored after it still shows. With no raster left the
    ///     decode is the diagnostic alone, which the pane and the tile state. Catches: the whole member refused for one
    ///     raster, a skipped raster dropped silently, a frame for the bad raster, no reason when nothing decodes, a decode
    ///     that stops trying after the first raster that fails.
    /// </summary>
    [Fact]
    public void UndecodableRaster_IsSkippedAndNamed()
    {
        var token = TestContext.Current.CancellationToken;
        var bad = WithTrailingByte(OblivionPspFixtures.Raster("bad", Clut));
        using var pack = new MemoryGameFileSystem(Pack,
            ("Mixed.txd", DictionaryOf(bad, OblivionPspFixtures.Raster("a", Clut))), ("Bad.txd", DictionaryOf(bad)));
        var root = AssetTreeBuilder.Build(pack, "pack", cancellationToken: token);
        using var session = new AssetBrowseSession(pack, "pack", @"C:\fixture", root);
        var badNode = Leaf(root, "Bad.txd");

        var mixed = AssetImageDecoding.TryDecode(session, Leaf(root, "Mixed.txd"), cancellationToken: token);
        var none = AssetImageDecoding.TryDecode(session, badNode, cancellationToken: token);
        var pane = AssetImagePreviewSource.TryLoad(session, badNode, token);
        var tile = AssetThumbnailSource.Render(session, badNode, 16, null, null, 1, token);

        Assert.NotNull(mixed);
        Assert.Equal(OnlyA, mixed.Frames.Select(static frame => frame.Label));
        Assert.NotNull(mixed.Diagnostic);
        Assert.Equal(OblivionPspDictionaryImages.RastersUndecodedKey + "|1|2|bad: " + RwPspTexture.LayoutMismatch,
            mixed.Diagnostic.Resolve(Keys));
        Assert.NotNull(none);
        Assert.Empty(none.Frames);
        Assert.NotNull(none.Diagnostic);
        Assert.Equal(OblivionPspDictionaryImages.RastersUndecodedKey + "|1|1|bad: " + RwPspTexture.LayoutMismatch,
            none.Diagnostic.Resolve(Keys));
        Assert.NotNull(pane);
        Assert.Empty(pane.Frames);
        Assert.NotNull(pane.Reason);
        Assert.Equal(none.Diagnostic.Resolve(Keys), pane.Reason.Resolve(Keys));
        Assert.Null(tile.Thumbnail);
        Assert.NotNull(tile.Diagnostic);
        Assert.Equal(none.Diagnostic.Resolve(Keys), tile.Diagnostic.Resolve(Keys));
    }

    /// <summary>
    ///     Ten rasters that do not decode and one that does: the diagnostic counts ten of eleven, names the first eight
    ///     and counts the rest. Catches: an unbounded list (r8 and r9 named), a count of all ten as "more", a list cut
    ///     before eight, the two counts exchanged.
    /// </summary>
    [Fact]
    public void ManySkippedRasters_AreListedThenCounted()
    {
        var token = TestContext.Current.CancellationToken;
        var rasters = Enumerable.Range(0, 10)
            .Select(static index =>
                WithTrailingByte(OblivionPspFixtures.Raster("r" + index.ToString(CultureInfo.InvariantCulture), Clut)))
            .Append(OblivionPspFixtures.Raster("ok", Clut))
            .ToArray();
        using var pack = new MemoryGameFileSystem(Pack, ("Ten.txd", DictionaryOf(rasters)));
        var root = AssetTreeBuilder.Build(pack, "pack", cancellationToken: token);
        using var session = new AssetBrowseSession(pack, "pack", @"C:\fixture", root);

        var decoded = OblivionPspDictionaryImages.TryDecode(session, Leaf(root, "Ten.txd"),
            OblivionPspDictionaryImages.MaximumDecodedBytes, token);

        Assert.NotNull(decoded);
        Assert.Equal("ok", Assert.Single(decoded.Frames).Label);
        Assert.NotNull(decoded.Diagnostic);
        var text = decoded.Diagnostic.Resolve(Keys);
        Assert.StartsWith(OblivionPspDictionaryImages.RastersUndecodedMoreKey + "|10|11|r0: ", text,
            StringComparison.Ordinal);
        Assert.Contains("; r7: ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("r8: ", text, StringComparison.Ordinal);
        Assert.EndsWith("; r7: " + RwPspTexture.LayoutMismatch + "|2", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A member that is not one texture dictionary states the reader's reason, and a dictionary that declares no raster
    ///     says so. Catches: null for either (the generic no-preview), the two keys exchanged, a reason without the
    ///     reader's text.
    /// </summary>
    [Fact]
    public void UnreadableAndEmptyDictionaries_StateTheirReasons()
    {
        var token = TestContext.Current.CancellationToken;
        using var pack = new MemoryGameFileSystem(Pack,
            ("NotOne.txd", OblivionPspFixtures.Chunk(0x0001, OblivionPspFixtures.U32(0))), ("Empty.txd", DictionaryOf()));
        var root = AssetTreeBuilder.Build(pack, "pack", cancellationToken: token);
        using var session = new AssetBrowseSession(pack, "pack", @"C:\fixture", root);

        var unread = AssetImageDecoding.TryDecode(session, Leaf(root, "NotOne.txd"), cancellationToken: token);
        var empty = AssetImageDecoding.TryDecode(session, Leaf(root, "Empty.txd"), cancellationToken: token);

        Assert.NotNull(unread);
        Assert.Empty(unread.Frames);
        Assert.NotNull(unread.Diagnostic);
        Assert.Equal(
            OblivionPspDictionaryImages.UnreadKey + "|Expected exactly one complete texture dictionary root.",
            unread.Diagnostic.Resolve(Keys));
        Assert.NotNull(empty);
        Assert.Empty(empty.Frames);
        Assert.NotNull(empty.Diagnostic);
        Assert.Equal(OblivionPspDictionaryImages.EmptyKey, empty.Diagnostic.Resolve(Keys));
    }

    /// <summary>
    ///     The rasters of one member share one decoding admission, counted as the decoder counts it (eight RGBA bytes per
    ///     structure byte, computed here from the fixture's raster bytes): at exactly two rasters' worth both decode; one
    ///     byte less and the second is skipped and named; less than one raster's worth and none decodes. Catches: an
    ///     admission per raster only (both would decode one byte short), a budget that refuses the whole member, a budget
    ///     counted after the decode.
    /// </summary>
    [Fact]
    public void DecodingAdmission_StopsAtItsExactEdge()
    {
        var token = TestContext.Current.CancellationToken;
        var admission = OblivionPspFixtures.Raster("a", Clut).Length * 8L;
        using var pack = new MemoryGameFileSystem(Pack, ("Two.txd", OblivionPspFixtures.Dictionary(Clut, "a", "b")));
        var root = AssetTreeBuilder.Build(pack, "pack", cancellationToken: token);
        using var session = new AssetBrowseSession(pack, "pack", @"C:\fixture", root);
        var node = Leaf(root, "Two.txd");

        var both = OblivionPspDictionaryImages.TryDecode(session, node, 2 * admission, token);
        var first = OblivionPspDictionaryImages.TryDecode(session, node, (2 * admission) - 1, token);
        var none = OblivionPspDictionaryImages.TryDecode(session, node, admission - 1, token);

        Assert.NotNull(both);
        Assert.Equal(TwoNames, both.Frames.Select(static frame => frame.Label));
        Assert.Null(both.Diagnostic);
        Assert.NotNull(first);
        Assert.Equal(OnlyA, first.Frames.Select(static frame => frame.Label));
        Assert.NotNull(first.Diagnostic);
        Assert.StartsWith(OblivionPspDictionaryImages.RastersUndecodedKey + "|1|2|b: ", first.Diagnostic.Resolve(Keys),
            StringComparison.Ordinal);
        Assert.NotNull(none);
        Assert.Empty(none.Frames);
        Assert.NotNull(none.Diagnostic);
        Assert.StartsWith(OblivionPspDictionaryImages.RastersUndecodedKey + "|2|2|a: ", none.Diagnostic.Resolve(Keys),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A member listed over the dictionary bound has no picture, is declined with its reason, and is never read: the
    ///     tree, built with the head reader, asks the layer for nothing, and the decode asks neither the bounded nor the
    ///     whole-file read; its reason hands over the bound, 67,108,864 bytes, as a number. At exactly the bound the member is read
    ///     through the bounded read, asked with exactly the bound, and decodes. The listed size is declared by the test
    ///     layer, so no 64 MiB array is allocated. Catches: the whole-file read (it would decode the small valid bytes and
    ///     count 1), a read to classify, a bound other than the dictionary bound, a refusal at the bound itself, no reason.
    /// </summary>
    [Fact]
    public void OverTheDictionaryBound_HasNoPictureAndNoRead()
    {
        var token = TestContext.Current.CancellationToken;
        var dictionary = OblivionPspFixtures.Dictionary(Clut, "a");
        using var over = new DeclaredSizeFileSystem(Pack, "Big.txd", dictionary,
            OblivionPspWorldZone.MaximumDictionaryBytes + 1L);
        using var edge = new DeclaredSizeFileSystem(Pack, "Edge.txd", dictionary,
            OblivionPspWorldZone.MaximumDictionaryBytes);
        var overRoot = AssetTreeBuilder.Build(over, "over", AssetTreeBuilder.HeadReader(over), token);
        var edgeRoot = AssetTreeBuilder.Build(edge, "edge", cancellationToken: token);
        // The tree named Big.txd with the head reader attached and asked the layer for nothing, bounded or whole.
        Assert.Equal((0, -1L), (over.WholeReads, over.LastBound));
        using var overSession = new AssetBrowseSession(over, "over", @"C:\fixture", overRoot);
        using var edgeSession = new AssetBrowseSession(edge, "edge", @"C:\fixture", edgeRoot);
        var big = Leaf(overRoot, "Big.txd");

        var refused = AssetImageDecoding.TryDecode(overSession, big, cancellationToken: token);
        var atBound = AssetImageDecoding.TryDecode(edgeSession, Leaf(edgeRoot, "Edge.txd"), cancellationToken: token);

        Assert.Equal(AssetNodeKind.Texture, big.Kind);
        Assert.NotNull(refused);
        Assert.Empty(refused.Frames);
        Assert.True(refused.Declined);
        Assert.NotNull(refused.Diagnostic);
        Assert.Equal(OblivionPspDictionaryImages.OverBoundKey + "|67108864", refused.Diagnostic.Resolve(Keys));
        Assert.Equal((0, -1L), (over.WholeReads, over.LastBound));
        Assert.NotNull(atBound);
        Assert.Single(atBound.Frames);
        Assert.Equal((0, 67_108_864L), (edge.WholeReads, edge.LastBound));
    }

    /// <summary>
    ///     When the listing layer's copy cannot be read, the layered read falls through to a lower layer's copy of the same
    ///     path; those bytes are another file, so the decode refuses them. Catches: a decode that does not compare the
    ///     read's layer with the node's (it would show the lower copy's raster).
    /// </summary>
    [Fact]
    public void ACopyFromAnotherLayer_IsRefused()
    {
        var token = TestContext.Current.CancellationToken;
        var dictionary = OblivionPspFixtures.Dictionary(Clut, "a");
        using var upper = new DeclaredSizeFileSystem(Pack, "X.txd", dictionary, dictionary.Length, readable: false);
        using var lower = new MemoryGameFileSystem(@"C:\other\PSP_GAME\USRDIR\GR.ARC", ("X.txd", dictionary));
        using var layered = new LayeredGameFileSystem([upper, lower]);
        var root = AssetTreeBuilder.Build(layered, "layered", cancellationToken: token);
        using var session = new AssetBrowseSession(layered, "layered", @"C:\fixture", root);
        var node = Leaf(root, "X.txd");

        var decoded = AssetImageDecoding.TryDecode(session, node, cancellationToken: token);

        Assert.Equal(Pack, node.Source);
        Assert.Null(decoded);
        Assert.Equal(1, lower.Reads);
        Assert.Equal((0, (long)OblivionPspWorldZone.MaximumDictionaryBytes), (upper.WholeReads, upper.LastBound));
    }

    /// <summary>
    ///     The whole route on the synthetic build tree, opened as Explore opens it (the real GR.ARC layer): Delta.txd lists
    ///     as a texture (Alpha stays Raw), previews as its two rasters rock and moss, 16 x 16, and its tile is the first
    ///     raster with the frame count; it keeps its zone target (oblivion-psp/zone/delta), yet the image route stands
    ///     before the map card. Control: the same node listed Raw, as before this package, routes to the map card.
    ///     Catches: a layer label the rule does not recognize on a real mount, the map card taking a texture member.
    /// </summary>
    [Fact]
    public async Task ABuildTree_ShowsTheDictionaryRastersBeforeItsMapCard()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var session = AssetBrowseSession.TryOpenGameRoot(install.Root, cancellationToken: token);
        Assert.NotNull(session);
        var delta = Leaf(session.Root, "Delta.txd");
        var alpha = Leaf(session.Root, "Alpha");

        var preview = AssetImagePreviewSource.TryLoad(session, delta, token);
        var tile = AssetThumbnailSource.Render(session, delta, 16, null, null, 1, token);

        Assert.Equal(AssetNodeKind.Texture, delta.Kind);
        Assert.Equal(AssetNodeKind.Raw, alpha.Kind);
        Assert.True(OblivionPspDictionaryImages.IsCandidate(delta));
        Assert.NotNull(preview);
        Assert.Equal(RockMoss, preview.Frames.Select(static frame => frame.Label));
        Assert.Equal(new AssetImageInfo(16, 16, 2), preview.Info);
        var texels = preview.Frames[1].Rgba;
        Assert.Equal((16, 0xA0, 0x20, 0xFF), (texels[4], texels[5], texels[6], texels[7]));
        Assert.NotNull(tile.Thumbnail);
        Assert.Equal(new AssetImageInfo(16, 16, 2), tile.ImageInfo);

        await using var world = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 5);
        Assert.NotNull(world);
        var catalog = await world.LoadCatalogAsync(token);
        var target = AssetMapTarget.Resolve(delta, true, world, catalog, Every2DFileOpens);
        var asBefore = new AssetNode(delta.Name, delta.VirtualPath, AssetNodeKind.Raw, delta.Size, delta.Source);

        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, "oblivion-psp/zone/delta", true, null, false),
            target);
        Assert.Equal(AssetPreviewSurface.Image, AssetPreviewRouting.Select(null, delta, true, target));
        Assert.Equal(AssetPreviewSurface.MapCard, AssetPreviewRouting.Select(null, asBefore, true, target));
    }

    /// <summary>
    ///     The five stated reasons are entries of the English resources with these values (the resources the GUI shows).
    ///     Catches: a key the resources do not hold (the GUI would show the key), a value whose placeholders the code does
    ///     not fill.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="expected">Its English value.</param>
    [Theory]
    [InlineData(OblivionPspDictionaryImages.OverBoundKey,
        "No preview: the member is larger than the dictionary bound of {0:N0} bytes.")]
    [InlineData(OblivionPspDictionaryImages.UnreadKey, "No preview: this texture dictionary does not read ({0}).")]
    [InlineData(OblivionPspDictionaryImages.EmptyKey, "No preview: this texture dictionary holds no raster.")]
    [InlineData(OblivionPspDictionaryImages.RastersUndecodedKey, "{0} raster(s) of {1} did not decode: {2}")]
    [InlineData(OblivionPspDictionaryImages.RastersUndecodedMoreKey,
        "{0} raster(s) of {1} did not decode: {2}; and {3} more.")]
    public void Reasons_AreTheEnglishResources(string key, string expected)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var value), key);
        Assert.Equal(expected, value);
    }

    /// <summary>A child of a node, by name.</summary>
    private static AssetNode Leaf(AssetNode parent, string name) =>
        Assert.Single(parent.Children, node => node.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A raster structure with one byte appended: no mip chain reproduces its length.</summary>
    private static byte[] WithTrailingByte(byte[] raster) => [.. raster, 0];

    /// <summary>
    ///     A texture dictionary of the given raster structures, laid out as <see cref="OblivionPspFixtures.Dictionary" />.
    /// </summary>
    private static byte[] DictionaryOf(params byte[][] rasters)
    {
        var natives = rasters.Select(static raster => OblivionPspFixtures.Parent(0x0015,
            OblivionPspFixtures.Chunk(0x0001, raster), OblivionPspFixtures.Chunk(0x0003, [])));
        byte[][] children =
        [
            OblivionPspFixtures.Chunk(0x0001, OblivionPspFixtures.U32((9u << 16) | (uint)rasters.Length)),
            .. natives,
            OblivionPspFixtures.Chunk(0x0003, [])
        ];
        return OblivionPspFixtures.Parent(0x0016, children);
    }

    /// <summary>A catalog that resolves a message to its key and its arguments, separated by '|'.</summary>
    private sealed class KeyEchoCatalog : IStringCatalog
    {
        /// <inheritdoc />
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        /// <inheritdoc />
        public string GetString(string key) => key;

        /// <inheritdoc />
        public string Format(string key, params object?[] arguments) =>
            key + "|" + string.Join("|",
                arguments.Select(static argument => Convert.ToString(argument, CultureInfo.InvariantCulture)));
    }

    /// <summary>
    ///     One listed entry whose size the layer declares (not its bytes' length), as an archive lists an entry: the bounded
    ///     read declines when the declared size is over the bound, as every BMT layer does before extracting, and always
    ///     when the entry is not readable. Counts the whole-file reads and keeps the last bound asked.
    /// </summary>
    private sealed class DeclaredSizeFileSystem(
        string label, string entryPath, byte[] bytes, long declaredSize, bool readable = true) : IGameFileSystem
    {
        /// <summary>The whole-file reads made.</summary>
        internal int WholeReads { get; private set; }

        /// <summary>The bound of the last bounded read, or -1 before one.</summary>
        internal long LastBound { get; private set; } = -1;

        /// <inheritdoc />
        public string Label => label;

        /// <inheritdoc />
        public bool Exists(string path) => Matches(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => Matches(path) ? Entry() : null;

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path)
        {
            WholeReads++;
            return readable && Matches(path) ? [.. bytes] : null;
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            LastBound = maximumBytes;
            return readable && Matches(path) && declaredSize <= maximumBytes
                ? new GameFileReadResult(Entry(), [.. bytes])
                : null;
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => [Entry()];

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            new([Entry()], false);

        /// <inheritdoc />
        public void Dispose()
        {
        }

        private GameFileEntry Entry() => new(entryPath, declaredSize, label);

        private bool Matches(string path) =>
            string.Equals(path.Replace('/', '\\'), entryPath, StringComparison.OrdinalIgnoreCase);
    }
}
