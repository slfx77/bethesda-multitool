using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using DDXConv;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Xbox 360 DDX route behind a texture's tile and its preview (<see cref="AssetTextureDecoding" />): a 3XDO or
///     3XDR relaid out by DDXConv, then decoded; judged by the one evaluation the model reader uses
///     (<see cref="NifDdxRelayoutVerdict" />), labeled approximate exactly when the gate's verdict on level 0, the level
///     drawn, fails; a format byte DDXConv does not map, declined with a reason on the tile and the pane alike; an
///     Oblivion XDDO or XDDC the rebuild refuses, a failure with its reason on both (the rebuild itself:
///     <c>OblivionXboxTexturePathTests</c>); and the persistent tile, which stores only exact pictures under a recipe
///     naming the DDXConv build and the gate rules and never reuses a v1 entry. The DDX fixtures are
///     <see cref="SyntheticDdxFiles" /> and
///     <see cref="SyntheticXdrChain" />, the builders the DDX gate's own tests use.
/// </summary>
public sealed class AssetTextureDecodingTests
{
    private const int Size = 64;

    /// <summary>A fully qualified source root on either operating system, as the persistent key requires.</summary>
    private static string FixtureRoot => OperatingSystem.IsWindows() ? @"C:\fixture" : "/fixture";

    /// <summary>The recipe every DDS tile was stored under before this wave.</summary>
    private const string V1Recipe =
        "bmt-dds-thumbnail/v1;DdsTextureDecoder;first-surface;base-mip;frame-0;rgba8;whole-nearest-up;alpha-weighted-box-down";

    /// <summary>
    ///     A single-level 64 x 64 DXT1 3XDR the gate passes decodes at its size with no label. Near miss: the DDS
    ///     decoder alone, the route every DDX took until now, decodes nothing.
    /// </summary>
    [Fact]
    public void ThreeXdrTheGatePasses_DecodesWithNoLabel()
    {
        var ddx = ExactThreeXdr();

        var decode = AssetTextureDecoding.Decode(ddx, TestContext.Current.CancellationToken);

        Assert.Null(DdsTextureDecoder.Decode(ddx));
        Assert.NotNull(decode.Texture);
        Assert.Equal((Size, Size), (decode.Texture.Width, decode.Texture.Height));
        Assert.Null(decode.ApproximationReason);
        Assert.Null(decode.Diagnostic);
        Assert.False(decode.Declined);
        Assert.NotNull(decode.Gate);
        Assert.True(decode.Gate.Passed);
    }

    /// <summary>
    ///     A 64 x 64 DXT1 3XDO stored as one 32 x 32-block tile (DDXConv's own fixture, <c>DdxXdrChainRebuildTests</c>)
    ///     decodes at its header size. Near miss: the DDS decoder alone decodes nothing.
    /// </summary>
    [Fact]
    public void ThreeXdo_DecodesAtItsHeaderSize()
    {
        var ddx = SyntheticDdxFiles.Build("3XDO", Size, Size, SyntheticDdxFiles.Dxt1,
            SyntheticDdxFiles.IndexStampedBlocks(1024, 8));

        var decode = AssetTextureDecoding.Decode(ddx, TestContext.Current.CancellationToken);

        Assert.Null(DdsTextureDecoder.Decode(ddx));
        Assert.NotNull(decode.Texture);
        Assert.Equal((Size, Size), (decode.Texture.Width, decode.Texture.Height));
    }

    /// <summary>
    ///     A 3XDR declaring seven levels whose header the engine would not load whole keeps DDXConv on its mip-0-only
    ///     route: the whole gate fails it ("declares 7", what the model reader records), but level 0, the level a tile and
    ///     the pane draw, converted exactly, so the picture carries no label. Near miss: labeling it by the whole gate,
    ///     which this wave first did although its base level is the same pixels as the one-level twin
    ///     (<see cref="ThreeXdrTheGatePasses_DecodesWithNoLabel" />).
    /// </summary>
    [Fact]
    public void ThreeXdrChainTheConverterDrops_IsExactAtItsBaseLevel()
    {
        var token = TestContext.Current.CancellationToken;
        var decode = AssetTextureDecoding.Decode(ChainOnlyThreeXdr(), token);
        var twin = AssetTextureDecoding.Decode(ExactThreeXdr(), token);

        Assert.NotNull(decode.Texture);
        Assert.NotNull(twin.Texture);
        Assert.Null(decode.ApproximationReason);
        Assert.Null(decode.Diagnostic);
        Assert.NotNull(decode.Gate);
        Assert.False(decode.Gate.Passed);
        Assert.Contains("declares 7", decode.Gate.Reason, StringComparison.Ordinal);
        Assert.Equal(twin.Texture.Pixels, decode.Texture.Pixels);
    }

    /// <summary>
    ///     A conversion whose failure can reach level 0 (a truncated read: a 3XDO with a stray byte after its stream, the
    ///     gate tests' own case) draws labeled approximate with the gate's reason. Near miss: a base-level reading that
    ///     dropped a counter, which leaves it unlabeled.
    /// </summary>
    [Fact]
    public void TruncatedDdx_IsLabeledApproximate()
    {
        var decode = AssetTextureDecoding.Decode(TruncatedThreeXdo(), TestContext.Current.CancellationToken);

        Assert.NotNull(decode.Texture);
        Assert.NotNull(decode.ApproximationReason);
        Assert.Contains("truncated read", decode.ApproximationReason, StringComparison.Ordinal);
        Assert.NotNull(decode.Diagnostic);
        Assert.Equal(AssetTextureDecoding.DdxApproximateKey + "|" + decode.ApproximationReason,
            decode.Diagnostic.Resolve(new KeyEchoCatalog()));
    }

    /// <summary>
    ///     A 3XDR built the engine's way, whose chain DDXConv rebuilds, passes: the label follows the gate, not the magic.
    ///     Near miss: labeling every 3XDR, which would mark all 866 of New Vegas's.
    /// </summary>
    [Fact]
    public void ThreeXdrTheEngineChainRebuilds_IsNotLabeled()
    {
        var ddx = SyntheticXdrChain.Build(SyntheticDdxFiles.Dxt1, Size, 7, out _);

        var decode = AssetTextureDecoding.Decode(ddx, TestContext.Current.CancellationToken);

        Assert.NotNull(decode.Texture);
        Assert.Null(decode.ApproximationReason);
    }

    /// <summary>
    ///     A format byte DDXConv does not map exactly (0x43 and 0x86, the 16 retail strips') is declined with its reason and
    ///     never converted: DDXConv would convert it as DXT1, and the bytes are no block format (0x86 is the Xenos
    ///     k_8_8_8_8, 0x43 k_1_5_5_5). Near miss: drawing that DXT1 picture labeled approximate, as this wave first did
    ///     (<see cref="UnmappedFormat_WouldDrawAPictureOfOtherBytes" /> shows the picture exists).
    /// </summary>
    [Theory]
    [InlineData(0x43, 16, "0x43")]
    [InlineData(0x86, 8, "0x86")]
    public void FormatTheConverterGuesses_IsDeclined(int format, int blockBytes, string hex)
    {
        var ddx = SyntheticDdxFiles.Build("3XDO", Size, Size, (byte)format,
            SyntheticDdxFiles.IndexStampedBlocks(256, blockBytes));

        var decode = AssetTextureDecoding.Decode(ddx, TestContext.Current.CancellationToken);

        Assert.True(decode.Declined);
        Assert.Null(decode.Texture);
        Assert.Null(decode.ApproximationReason);
        Assert.Null(decode.Gate);
        Assert.NotNull(decode.Diagnostic);
        Assert.Equal(AssetTextureDecoding.DdxFormatUnmappedKey + "|" + hex, decode.Diagnostic.Resolve(new KeyEchoCatalog()));
    }

    /// <summary>
    ///     The near miss <see cref="FormatTheConverterGuesses_IsDeclined" /> rules out is real: DDXConv relays a 0x43 DDX
    ///     out as a DXT1 DDS (<c>TextureUtilities.GetDxgiFormat</c>'s default) and the DDS decoder draws a picture from
    ///     it, a DXT1 reading of bytes that are not DXT1 blocks.
    /// </summary>
    [Fact]
    public void UnmappedFormat_WouldDrawAPictureOfOtherBytes()
    {
        var ddx = SyntheticDdxFiles.Build("3XDO", Size, Size, 0x43, SyntheticDdxFiles.IndexStampedBlocks(256, 16));

        var relayout = NifTextureCodec.Instance.RelayoutDdx(ddx, new DecodeDiagnostics());

        Assert.Equal("DXT1"u8.ToArray(), relayout.AsSpan(84, 4).ToArray());
        Assert.NotNull(DdsTextureDecoder.Decode(relayout));
    }

    /// <summary>
    ///     An Oblivion Xbox 360 container its rebuild refuses (here a mark and zeros: an XDDO with no head where one
    ///     must be, an XDDC that names no diffuse texture) is a failure with the rebuild's reason, not a decline. Near
    ///     miss: a crash, a bare failure marker, or the decline every such texture was given before the rebuild
    ///     existed.
    /// </summary>
    [Theory]
    [InlineData("XDDO")]
    [InlineData("XDDC")]
    public void MalformedOblivionXboxTexture_IsRefusedWithItsReason(string magic)
    {
        var bytes = new byte[96];
        Encoding.ASCII.GetBytes(magic).CopyTo(bytes, 0);
        Assert.False(OblivionXboxTextureContainer.TryRebuild(bytes, OblivionXboxTextureMember.First, out _,
            out var reason));

        var decode = AssetTextureDecoding.Decode(bytes, TestContext.Current.CancellationToken);

        Assert.False(decode.Declined);
        Assert.Null(decode.Texture);
        Assert.NotNull(decode.Diagnostic);
        Assert.Equal(AssetTextureDecoding.OblivionXboxRefusedKey + "|" + reason,
            decode.Diagnostic.Resolve(new KeyEchoCatalog()));
    }

    /// <summary>
    ///     The preview pane and the non-persistent tile route state the refusal the persistent tile states: a malformed
    ///     XDDO's pane preview carries the reason with no frames, its tile states the same reason, and the frame list
    ///     stays null. Near miss: the null preview (the pane's generic "no preview").
    /// </summary>
    [Fact]
    public void MalformedOblivionXboxTexture_ThePaneAndTheTileStateTheReason()
    {
        using var fixture = new Fixture();
        var bytes = new byte[96];
        "XDDO"u8.CopyTo(bytes);
        fixture.Write("texture.ddx", bytes);
        using var session = fixture.Open();
        var node = Node(session, "texture.ddx");

        var preview = AssetImagePreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);
        var tile = AssetThumbnailSource.Render(session, node, 16, null, null, 1, TestContext.Current.CancellationToken);

        Assert.NotNull(preview);
        Assert.Empty(preview.Frames);
        Assert.False(preview.IsDeclined);
        Assert.NotNull(preview.Reason);
        Assert.StartsWith(AssetTextureDecoding.OblivionXboxRefusedKey + "|",
            preview.Reason.Resolve(new KeyEchoCatalog()), StringComparison.Ordinal);
        Assert.False(tile.Declined);
        Assert.Null(tile.Thumbnail);
        Assert.NotNull(tile.Diagnostic);
        Assert.Equal(preview.Reason.Resolve(new KeyEchoCatalog()), tile.Diagnostic.Resolve(new KeyEchoCatalog()));
        Assert.Null(AssetImageDecoding.TryDecodeFrames(session, node));
    }

    /// <summary>A DDX DDXConv refuses (version 2) states DDXConv's reason and is not declined: the tile fails.</summary>
    [Fact]
    public void ConversionThatFails_StatesTheReason()
    {
        var ddx = SyntheticDdxFiles.Build("3XDR", Size, Size, SyntheticDdxFiles.Dxt1,
            SyntheticDdxFiles.IndexStampedBlocks(256, 8), version: 2);

        var decode = AssetTextureDecoding.Decode(ddx, TestContext.Current.CancellationToken);

        Assert.Null(decode.Texture);
        Assert.False(decode.Declined);
        Assert.NotNull(decode.Diagnostic);
        Assert.StartsWith(AssetTextureDecoding.DdxFailedKey + "|", decode.Diagnostic.Resolve(new KeyEchoCatalog()),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A DDX tile is the pane's picture scaled: one decode for both, and the tile describes the texture from the DDX
    ///     header. Near miss: the tile's old route, which drew nothing for a DDX.
    /// </summary>
    [Fact]
    public void DdxTile_IsThePanesPictureScaled()
    {
        using var fixture = new Fixture();
        fixture.Write("texture.ddx", ExactThreeXdr());
        using var session = fixture.Open();
        var node = Node(session, "texture.ddx");

        var tile = AssetThumbnailSource.Render(session, node, 16, fixture.Producer(), null, 1,
            TestContext.Current.CancellationToken, preserveNativePicturePixels: true);
        var pane = AssetImageDecoding.TryDecodeFrames(session, node);

        Assert.NotNull(pane);
        var frame = Assert.Single(pane);
        var expected = ThumbnailScaler.Fit(new RgbaThumbnail(frame.Width, frame.Height, frame.Rgba), 16, allowUpscale: false);
        Assert.Equal(expected.Rgba, Assert.NotNull(tile.Thumbnail).Rgba);
        Assert.Equal(AssetImageInfo.Single(Size, Size), tile.ImageInfo);
        Assert.Null(tile.Diagnostic);
    }

    /// <summary>
    ///     A DDX tile whose base level is approximate carries its label on every render and is never stored, so no hit can
    ///     drop the label. Near miss: storing it, after which the second render is a hit with no label.
    /// </summary>
    [Fact]
    public void ApproximateDdxTile_KeepsItsLabelAndIsNeverStored()
    {
        using var fixture = new Fixture();
        fixture.Write("texture.ddx", TruncatedThreeXdo());
        using var session = fixture.Open();
        var node = Node(session, "texture.ddx");
        var producer = fixture.Producer();

        var first = producer.Render(session, node, 16, 1, TestContext.Current.CancellationToken, preserveNativePicturePixels: true);
        var second = producer.Render(session, node, 16, 1, TestContext.Current.CancellationToken, preserveNativePicturePixels: true);

        Assert.NotNull(first.Thumbnail);
        Assert.False(second.CacheHit);
        Assert.NotNull(second.Diagnostic);
        Assert.StartsWith(AssetTextureDecoding.DdxApproximateKey + "|", second.Diagnostic.Resolve(new KeyEchoCatalog()),
            StringComparison.Ordinal);
        Assert.Empty(fixture.StoredTiles());
    }

    /// <summary>
    ///     A DDX whose only failures are in the levels after the first draws an exact base level, so its tile is stored and
    ///     the next render hits, with no label. Near miss: the whole gate's verdict, which never stores it and re-converts
    ///     it every session.
    /// </summary>
    [Fact]
    public void ChainOnlyFailure_IsStoredAndHits()
    {
        using var fixture = new Fixture();
        fixture.Write("texture.ddx", ChainOnlyThreeXdr());
        using var session = fixture.Open();
        var node = Node(session, "texture.ddx");

        var first = fixture.Producer().Render(session, node, 16, 1, TestContext.Current.CancellationToken);
        var second = fixture.Producer().Render(session, node, 16, 1, TestContext.Current.CancellationToken);

        Assert.False(first.CacheHit);
        Assert.Null(first.Diagnostic);
        Assert.True(second.CacheHit);
        Assert.Equal(Assert.NotNull(first.Thumbnail).Rgba, Assert.NotNull(second.Thumbnail).Rgba);
        Assert.Single(fixture.StoredTiles());
    }

    /// <summary>
    ///     A malformed Oblivion Xbox 360 tile states the rebuild's refusal and stores nothing; it is a failure, not a
    ///     decline (a well-formed one is drawn and stored: <c>OblivionXboxTexturePathTests</c>).
    /// </summary>
    [Fact]
    public void MalformedXddoTile_StatesWhyAndIsNeverStored()
    {
        using var fixture = new Fixture();
        var bytes = new byte[96];
        "XDDO"u8.CopyTo(bytes);
        fixture.Write("texture.ddx", bytes);
        using var session = fixture.Open();

        var tile = fixture.Producer().Render(session, Node(session, "texture.ddx"), 16, 1,
            TestContext.Current.CancellationToken);

        Assert.False(tile.Declined);
        Assert.Null(tile.Thumbnail);
        Assert.NotNull(tile.Diagnostic);
        Assert.StartsWith(AssetTextureDecoding.OblivionXboxRefusedKey + "|",
            tile.Diagnostic.Resolve(new KeyEchoCatalog()), StringComparison.Ordinal);
        Assert.Empty(fixture.StoredTiles());
    }

    /// <summary>
    ///     A DDX tile of a format DDXConv does not map is declined on the persistent route, with its size still described
    ///     from the DDX header, and nothing is stored. Near miss: the labeled DXT1 picture this wave first drew.
    /// </summary>
    [Fact]
    public void UnmappedFormatTile_IsDeclinedAndNeverStored()
    {
        using var fixture = new Fixture();
        fixture.Write("texture.ddx",
            SyntheticDdxFiles.Build("3XDO", 2, 8, 0x86, SyntheticDdxFiles.IndexStampedBlocks(2, 8)));
        using var session = fixture.Open();

        var tile = fixture.Producer().Render(session, Node(session, "texture.ddx"), 16, 1,
            TestContext.Current.CancellationToken);

        Assert.True(tile.Declined);
        Assert.Null(tile.Thumbnail);
        Assert.Equal(AssetImageInfo.Single(2, 8), tile.ImageInfo);
        Assert.NotNull(tile.Diagnostic);
        Assert.Equal(AssetTextureDecoding.DdxFormatUnmappedKey + "|0x86", tile.Diagnostic.Resolve(new KeyEchoCatalog()));
        Assert.Empty(fixture.StoredTiles());
    }

    /// <summary>
    ///     A tile written before Foundation BC2 decoding is regenerated once under the current recipe.
    /// </summary>
    [Theory]
    [InlineData(V1Recipe)]
    [InlineData("bmt-dds-thumbnail/v2;AssetTextureDecoding(DdsTextureDecoder,DDXConv-relayout-then-DdsTextureDecoder);" +
                "exact-only-stored;first-surface;base-mip;frame-0;rgba8;whole-nearest-up;alpha-weighted-box-down")]
    public void AnEntryStoredUnderAnOlderRecipeIsNotReused(string previousRecipe)
    {
        using var fixture = new Fixture();
        fixture.Write("texture.dds", SyntheticDds.SolidDxt1(0xF800));
        using var session = fixture.Open();
        var node = Node(session, "texture.dds");
        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, int.MaxValue);
        Assert.NotNull(read);
        var previous = PersistentThumbnailKey.TryCreate(previousRecipe, session.SourcePath, node.VirtualPath, read, 4, 1);
        Assert.NotNull(previous);
        var storage = fixture.CacheOwner().TryOpen(TestContext.Current.CancellationToken);
        Assert.NotNull(storage);
        var green = new byte[4 * 4 * 4];
        for (var i = 0; i < green.Length; i += 4)
        {
            green[i + 1] = 255;
            green[i + 3] = 255;
        }

        Assert.True(storage.TryStore(previous, new DecodedImage(4, 4, green), TestContext.Current.CancellationToken));

        var miss = fixture.Producer().Render(session, node, 4, 1, TestContext.Current.CancellationToken);
        var hit = fixture.Producer().Render(session, node, 4, 1, TestContext.Current.CancellationToken);

        Assert.StartsWith("bmt-dds-thumbnail/v3;", DdsThumbnailProducer.Recipe, StringComparison.Ordinal);
        Assert.False(miss.CacheHit);
        var pixels = Assert.NotNull(miss.Thumbnail).Rgba;
        Assert.Equal((255, 0, 0, 255), (pixels[0], pixels[1], pixels[2], pixels[3]));
        Assert.True(hit.CacheHit);
        Assert.Equal(pixels, Assert.NotNull(hit.Thumbnail).Rgba);
    }

    /// <summary>
    ///     A DDX tile's identity names the DDXConv build that converted it and the DDX gate's rule version: the live recipe
    ///     carries <see cref="NifModelTextureSource.DdxConvVersion" /> and <see cref="NifDdxGate.RulesVersion" />, and the
    ///     same bytes under another converter build or gate version give another key. Near miss: one constant recipe, which
    ///     a DDXConv pin bump or a gate change would leave serving the old pictures from the store.
    /// </summary>
    [Fact]
    public void DdxRecipe_NamesTheConverterAndTheGateRules()
    {
        var read = new GameFileReadResult(
            new GameFileEntry(@"textures\a.ddx", 4, Path.Combine(FixtureRoot, "textures.bsa")), [1, 2, 3, 4]);

        var live = Key(DdsThumbnailProducer.DdxRecipe, read);
        var otherConverter = Key(DdsThumbnailProducer.DdxRecipeFor("DDXConv 1.0.0+0000000", NifDdxGate.RulesVersion), read);
        var otherRules = Key(DdsThumbnailProducer.DdxRecipeFor(NifModelTextureSource.DdxConvVersion, "nif-ddx-gate/0"),
            read);

        Assert.StartsWith(DdsThumbnailProducer.Recipe + ";", DdsThumbnailProducer.DdxRecipe, StringComparison.Ordinal);
        Assert.Contains(NifModelTextureSource.DdxConvVersion, DdsThumbnailProducer.DdxRecipe, StringComparison.Ordinal);
        Assert.Contains(NifDdxGate.RulesVersion, DdsThumbnailProducer.DdxRecipe, StringComparison.Ordinal);
        Assert.NotEqual(Key(DdsThumbnailProducer.Recipe, read), live);
        Assert.NotEqual(live, otherConverter);
        Assert.NotEqual(live, otherRules);
    }

    /// <summary>
    ///     The producer stores an exact DDX tile under the DDX recipe, not under the DDS recipe a DDS tile keeps. Near miss:
    ///     a producer that keys every texture with <see cref="DdsThumbnailProducer.Recipe" />.
    /// </summary>
    [Fact]
    public void DdxTile_IsStoredUnderTheDdxRecipe()
    {
        using var fixture = new Fixture();
        fixture.Write("texture.ddx", ExactThreeXdr());
        using var session = fixture.Open();
        var node = Node(session, "texture.ddx");
        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, int.MaxValue);
        Assert.NotNull(read);

        var tile = fixture.Producer().Render(session, node, 16, 1, TestContext.Current.CancellationToken);
        var storage = fixture.CacheOwner().TryOpen(TestContext.Current.CancellationToken);

        Assert.NotNull(tile.Thumbnail);
        Assert.NotNull(storage);
        var ddxKey = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.DdxRecipe, session.SourcePath,
            node.VirtualPath, read, 16, 1);
        var ddsKey = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, session.SourcePath, node.VirtualPath,
            read, 16, 1);
        Assert.NotNull(ddxKey);
        Assert.NotNull(ddsKey);
        Assert.NotNull(storage.TryRead(ddxKey, TestContext.Current.CancellationToken));
        Assert.Null(storage.TryRead(ddsKey, TestContext.Current.CancellationToken));
    }

    /// <summary>Both Skyrim layouts pass the model and preview gates with the complete authored dimensions and levels.</summary>
    [Theory]
    [InlineData(true, 512, 10)]
    [InlineData(false, 32, 6)]
    public void SkyrimVersionFiveRetainsAllLevelsInModelAndPreview(bool expanded, int size, int levels)
    {
        var bytes = expanded ? SyntheticSkyrimDdx.Expanded() : SyntheticSkyrimDdx.Compact();
        var token = TestContext.Current.CancellationToken;
        var preview = AssetTextureDecoding.Decode(bytes, token);
        Assert.NotNull(preview.Texture);
        Assert.Equal((size, size), (preview.Texture.Width, preview.Texture.Height));
        Assert.Null(preview.ApproximationReason);
        Assert.NotNull(preview.Gate);
        Assert.True(preview.Gate.Passed, preview.Gate.Reason);

        var document = NifModelTextureSourceTests.ReadTextures(NifModelTextureSourceTests.PerPixel(0, @"textures\t\a.dds"),
            (@"textures\t\a.ddx", bytes)).Document;
        var source = Assert.Single(document.Images).Source;
        Assert.NotNull(source);
        Assert.NotNull(source.StandardPayload);
        Assert.Null(source.Derivation);
        Assert.Equal(levels, source.Descriptor.MipLevels.Count);
        Assert.All(source.Descriptor.MipLevels, mip => Assert.Equal(SceneTextureMipPresence.Authored, mip.Presence));

        using var fixture = new Fixture();
        fixture.Write("texture.ddx", bytes);
        using var session = fixture.Open();
        var node = Node(session, "texture.ddx");
        var first = fixture.Producer().Render(session, node, 16, 1, token);
        var cached = fixture.Producer().Render(session, node, 16, 1, token);
        Assert.NotNull(first.Thumbnail);
        Assert.False(first.CacheHit);
        Assert.True(cached.CacheHit);
        Assert.Equal(AssetImageInfo.Single(size, size), cached.ImageInfo);

        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, int.MaxValue);
        Assert.NotNull(read);
        var oldKey = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.DdxRecipe, session.SourcePath,
            node.VirtualPath, read, 16, 1);
        Assert.NotNull(oldKey);
        var storage = fixture.CacheOwner().TryOpen(token);
        Assert.NotNull(storage);
        Assert.Null(storage.TryRead(oldKey, token));
    }

    /// <summary>
    ///     The gallery's verdict is the model reader's: for the same DDX, the whole-gate result the texture decode reports
    ///     equals what <c>NifModelTextureSource.BuildDdx</c> records (a standard payload for a pass, a recovery derivation
    ///     with the same reason for a failure), because both evaluate <see cref="NifDdxRelayoutVerdict" />. Near miss: a
    ///     second copy of the facts that drops one (the fabricated-level trim, Shared's inspection, a counter).
    /// </summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("chainOnly")]
    [InlineData("storedTail")]
    [InlineData("truncated")]
    public void GalleryVerdict_EqualsTheModelReaders(string variant)
    {
        var ddx = variant switch
        {
            "exact" => ExactThreeXdr(),
            "chainOnly" => ChainOnlyThreeXdr(),
            "storedTail" => SyntheticDdxFiles.Build("3XDR", Size, Size, SyntheticDdxFiles.Dxt1,
                [.. SyntheticDdxFiles.IndexStampedBlocks(256, 8), .. StampedTail()]),
            _ => TruncatedThreeXdo()
        };

        var decode = AssetTextureDecoding.Decode(ddx, TestContext.Current.CancellationToken);
        var document = NifModelTextureSourceTests.ReadTextures(NifModelTextureSourceTests.PerPixel(0, @"textures\t\a.dds"),
            (@"textures\t\a.ddx", ddx)).Document;
        var source = Assert.Single(document.Images).Source;

        Assert.NotNull(decode.Gate);
        Assert.NotNull(source);
        Assert.Equal(variant == "exact", decode.Gate.Passed);
        if (decode.Gate.Passed)
        {
            Assert.NotNull(source.StandardPayload);
            Assert.Null(source.Derivation);
        }
        else
        {
            Assert.Null(source.StandardPayload);
            Assert.Equal(Assert.IsType<SceneImageDerivation>(source.Derivation).Reason, decode.Gate.Reason);
        }
    }

    /// <summary>
    ///     The English strings this wave's tiles and pane state exist, are not blank, use no em or en dash, and format with
    ///     exactly their arguments: one fewer throws, so no placeholder is missing an argument. They are read by key at run
    ///     time, so a typo would otherwise show only in the running GUI.
    /// </summary>
    [Theory]
    [InlineData(AssetTextureDecoding.DdxApproximateKey, 1)]
    [InlineData(AssetTextureDecoding.DdxFailedKey, 1)]
    [InlineData(AssetTextureDecoding.DdxUndecodedKey, 0)]
    [InlineData(AssetTextureDecoding.DdxFormatUnmappedKey, 1)]
    [InlineData(AssetTextureDecoding.OblivionXboxRefusedKey, 1)]
    [InlineData(AssetTextureDecoding.OblivionXboxUndecodedKey, 0)]
    [InlineData("AssetPreview_ImageFormatApproximate", 3)]
    public void WaveStrings_ExistAndTakeTheirArguments(string key, int arguments)
    {
        var culture = CultureInfo.GetCultureInfo("en-US");
        var values = Enumerable.Range(1, arguments).Select(value => (object?)value).ToArray();

        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
        Assert.DoesNotContain("{", string.Format(culture, text, values), StringComparison.Ordinal);
        if (arguments > 0)
        {
            Assert.Throws<FormatException>(() => string.Format(culture, text, values[..^1]));
        }
    }

    /// <summary>A 64 x 64 DXT1 3XDR declaring one level, which DDXConv converts and the gate passes.</summary>
    private static byte[] ExactThreeXdr() =>
        SyntheticDdxFiles.Build("3XDR", Size, Size, SyntheticDdxFiles.Dxt1, SyntheticDdxFiles.IndexStampedBlocks(256, 8));

    /// <summary>The same 3XDR declaring seven levels (mip-max 6), whose chain DDXConv's engine rebuild refuses.</summary>
    private static byte[] ChainOnlyThreeXdr() =>
        SyntheticDdxFiles.Build("3XDR", Size, Size, SyntheticDdxFiles.Dxt1, SyntheticDdxFiles.IndexStampedBlocks(256, 8),
            6);

    /// <summary>A 128 x 128 DXT1 3XDO with one stray byte after its stream: a truncated read (<c>NifDdxGateTests</c>).</summary>
    private static byte[] TruncatedThreeXdo() =>
    [
        .. SyntheticDdxFiles.Build("3XDO", 128, 128, SyntheticDdxFiles.Dxt1,
            SyntheticDdxFiles.IndexStampedBlocks(65536 / 8, 8)),
        0xAB
    ];

    /// <summary>768 bytes after mip 0 whose first 32 eight-byte blocks are non-zero (DDXConv's own tail case).</summary>
    private static byte[] StampedTail()
    {
        var tail = new byte[768];
        for (var block = 0; block < 32; block++)
        {
            tail[block * 8] = (byte)(block + 1);
        }

        return tail;
    }

    /// <summary>A persistent key for the given recipe over a fixed read.</summary>
    private static ThumbnailCacheKey Key(string recipe, GameFileReadResult read)
    {
        var key = PersistentThumbnailKey.TryCreate(recipe, FixtureRoot, read.Entry.Path, read, 16, 1);
        Assert.NotNull(key);
        return key;
    }

    private static AssetNode Node(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children, node => node.Name == name);

    /// <summary>A loose source and a dedicated cache directory, both in one temporary directory this test owns.</summary>
    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("bmt-ddx-tiles-").FullName;

        private string SourcePath => Path.Combine(_root, "source");

        private string CachePath => Path.Combine(_root, "cache");

        internal void Write(string name, byte[] bytes)
        {
            Directory.CreateDirectory(SourcePath);
            File.WriteAllBytes(Path.Combine(SourcePath, name), bytes);
        }

        internal ApplicationThumbnailCache CacheOwner() => new("BmtDdxTileTests", CachePath);

        internal DdsThumbnailProducer Producer() => new(CacheOwner());

        internal AssetBrowseSession Open()
        {
            var fileSystem = new LooseFileSystem(SourcePath);
            return new AssetBrowseSession(fileSystem, "source", SourcePath, AssetTreeBuilder.Build(fileSystem, "source"));
        }

        internal string[] StoredTiles() => Directory.Exists(CachePath)
            ? Directory.GetFiles(CachePath, "*.thumb", SearchOption.AllDirectories)
            : [];

        public void Dispose() => Directory.Delete(_root, true);
    }

    /// <summary>Resolves a message to its key and its arguments in invariant form, so a test can read both.</summary>
    private sealed class KeyEchoCatalog : IStringCatalog
    {
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        public string GetString(string key) => key;

        public string Format(string key, params object?[] arguments) =>
            key + "|" + string.Join("|", arguments.Select(argument => Convert.ToString(argument, CultureInfo.InvariantCulture)));
    }
}
