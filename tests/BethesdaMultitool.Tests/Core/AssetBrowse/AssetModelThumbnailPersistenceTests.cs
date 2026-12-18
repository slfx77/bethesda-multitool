// SPDX-License-Identifier: 0BSD
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Exercises cross-open reuse and content invalidation through real optional stores and source selection.</summary>
public sealed class AssetModelThumbnailPersistenceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-model-tiles-").FullName;
    private static readonly string PrimaryHash = Convert.ToHexStringLower(SHA256.HashData("model"u8));
    private static readonly DecodedImage Image = new(1, 1, new byte[] { 30, 60, 90, 200 });
    private static readonly Guid Code = new("a90db036-e4a0-43eb-baa0-f1ca8698da59");
    private CancellationToken Token => TestContext.Current.CancellationToken;
    private string Low => Directory.CreateDirectory(Path.Combine(_root, "low")).FullName;
    private string High => Directory.CreateDirectory(Path.Combine(_root, "high")).FullName;
    private AssetSourcePlan Plan => AssetSourcePlan.FromPaths([High, Low]);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void ReopenReturnsTheSamePixelsIncludingUntexturedModels()
    {
        var identity = Identity();
        Assert.True(Store().TryStore(identity, PrimaryHash, [], true, Image, Token));
        Assert.Equal(Image.Pixels.ToArray(), Store().TryLoad(identity, PrimaryHash, Plan, 1, Token)!.Pixels.ToArray());
    }

    [Theory]
    [InlineData("rewrite")]
    [InlineData("override")]
    [InlineData("delete")]
    [InlineData("missing-appears")]
    public void ChangedTextureOrLookupInvalidatesDespiteUnchangedMetadata(string change)
    {
        var path = Path.Combine(Low, "texture.dds");
        if (change != "missing-appears") File.WriteAllBytes(path, [1, 2, 3, 4]);
        var identity = Identity();
        using (var source = new AssetSelectionSession(Plan))
            Assert.True(Store().TryStore(identity, PrimaryHash, [source.Read("texture.dds").Receipt], true, Image, Token));
        Assert.NotNull(Store().TryLoad(identity, PrimaryHash, Plan, 1, Token));
        switch (change)
        {
            case "rewrite":
                var stamp = File.GetLastWriteTimeUtc(path);
                File.WriteAllBytes(path, [4, 3, 2, 1]);
                File.SetLastWriteTimeUtc(path, stamp);
                break;
            case "override": File.WriteAllBytes(Path.Combine(High, "texture.dds"), [4, 3, 2, 1]); break;
            case "delete": File.Delete(path); break;
            case "missing-appears": File.WriteAllBytes(path, [1, 2, 3, 4]); break;
        }
        Assert.Null(Store().TryLoad(identity, PrimaryHash, Plan, 1, Token));
    }

    [Fact]
    public void TimestampOnlyChangePreservesContentIdentity()
    {
        var path = Path.Combine(Low, "texture.dds");
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        using (var source = new AssetSelectionSession(Plan))
            Assert.True(Store().TryStore(Identity(), PrimaryHash, [source.Read("texture.dds").Receipt], true, Image, Token));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-20));
        Assert.NotNull(Store().TryLoad(Identity(), PrimaryHash, Plan, 1, Token));
    }

    [Fact]
    public void RecipeCodeOccurrenceAndPrimaryContentCannotAlias()
    {
        var prepared = Prepared();
        byte[] Key(string source = "archive.bsa", string path = "model.nif", string? hash = null,
            int extent = 1, double scale = 1, Guid? code = null) => AssetModelThumbnailPersistence.Identity(
                prepared, source, path, hash ?? PrimaryHash, extent, scale, code ?? Code)!;
        var identity = Key();
        Assert.True(Store().TryStore(identity, PrimaryHash, [], true, Image, Token));
        byte[][] changed = [Key(source: "other.bsa"), Key(path: "duplicate/model.nif"),
            Key(hash: new string('a', 64)), Key(extent: 2), Key(scale: 1.5), Key(code: Guid.Empty)];
        foreach (var key in changed)
        {
            Assert.False(identity.SequenceEqual(key));
            Assert.Null(Store().TryLoad(key, PrimaryHash, Plan, 1, Token));
        }
        Assert.Null(Store().TryLoad(identity, new string('b', 64), Plan, 1, Token));
        Assert.Null(Store().TryLoad(identity, PrimaryHash, Plan, 2, Token));
    }

    [Fact]
    public void ChangedCompanionPreparationCannotServeOldPixels()
    {
        var original = Identity();
        Assert.True(Store().TryStore(original, PrimaryHash, [], true, Image, Token));
        var prepared = Prepared() with { PreparationSha256 = new string('a', 64) };
        var changed = AssetModelThumbnailPersistence.Identity(prepared, "archive.bsa", "model.nif",
            PrimaryHash, 1, 1, Code)!;
        Assert.NotNull(Store().TryLoad(original, PrimaryHash, Plan, 1, Token));
        Assert.Null(Store().TryLoad(changed, PrimaryHash, Plan, 1, Token));
    }

    [Fact]
    public void UnstatedDependenciesAndFallbackProfilesNeverPublish()
    {
        Assert.False(Store().TryStore(Identity(), PrimaryHash, null, true, Image, Token));
        Assert.False(Store().TryStore(Identity(), PrimaryHash, [], false, Image, Token));
        Assert.Null(Store().TryLoad(Identity(), PrimaryHash, Plan, 1, Token));
        Assert.Null(AssetModelThumbnailPersistence.Identity(Prepared() with { PreparationSha256 = null },
            "archive.bsa", "model.nif", PrimaryHash, 1, 1, Code));
    }

    [Fact]
    public void CancellationDoesNotPublishOrServeArtwork()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => Store().TryStore(Identity(), PrimaryHash, [], true, Image, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => Store().TryLoad(Identity(), PrimaryHash, Plan, 1, cancellation.Token));
    }

    [Fact]
    public void CorruptManifestIsAMissAndDoesNotDeletePixels()
    {
        Assert.True(Store().TryStore(Identity(), PrimaryHash, [], true, Image, Token));
        var manifest = Assert.Single(Directory.EnumerateFiles(Path.Combine(_root, "manifests"), "*.btm", SearchOption.AllDirectories));
        File.WriteAllBytes(manifest, [1, 2, 3]);
        Assert.Null(Store().TryLoad(Identity(), PrimaryHash, Plan, 1, Token));
        Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(_root, "pixels"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void StarfieldTilesAloneTakeTheLayerStackMarker()
    {
        // The owner answers still describe the same layer stack. v3 invalidates opaque pixels from the old
        // opacity path binding; v2 drew the stack but could retain Data-prefixed missing-texture receipts.
        const string expected =
            "starfield-layer-stack/v3;8.1a=root;8.4=default01;8.6=core+veg2;8.8=inherit;8.9=white;8.10=draw";
        var starfield = GameIdentity(BethesdaGame.Starfield);
        var fallout3 = GameIdentity(BethesdaGame.Fallout3);
        Assert.Equal("starfield-layer-stack/v3", AssetModelThumbnailPersistence.StarfieldLayerStackTileRule);
        // Near miss: a marker left at v1 would serve the tiles the generic program drew.
        Assert.Equal(-1, starfield.AsSpan().IndexOf("starfield-layer-stack/v1"u8));
        Assert.Equal(-1, starfield.AsSpan().IndexOf("starfield-layer-stack/v2"u8));
        // Near miss (part-b2): the provisional answers would serve the tiles drawn before the reads.
        Assert.Equal(-1, starfield.AsSpan().IndexOf("8.4=refuse"u8));
        Assert.Equal(-1, starfield.AsSpan().IndexOf("8.9=keep"u8));
        // Near miss (SF-PLANTS-STILL): the held-back answer would serve the tiles drawn with plants on the base layer.
        Assert.Equal(-1, starfield.AsSpan().IndexOf("8.6=core;"u8));
        Assert.Equal(94, expected.Length);
        Assert.Equal(expected, AssetModelThumbnailPersistence.StarfieldLayerStackTileRule + ";" +
            StarfieldBlenderParameterMap.OwnerAnswerRevision);

        // Starfield: the marker and the answer string, as one string written right after the game.
        var (starfieldRule, starfieldGame, starfieldNext) = ReadThroughGame(starfield);
        Assert.StartsWith("bmt-nif-tile/v6;", starfieldRule, StringComparison.Ordinal);
        Assert.Equal((int)BethesdaGame.Starfield, starfieldGame);
        Assert.Equal(expected, starfieldNext);
        Assert.True(starfield.AsSpan().IndexOf(Encoding.UTF8.GetBytes(expected)) > 0);

        // Fallout 3: the same scene keeps today's identity, the source policy directly after the game. (Fallout 4 took
        // this control's place before FO4-MESHLOD gave Fallout 4 a marker of its own.)
        var (fallout3Rule, fallout3Game, fallout3Next) = ReadThroughGame(fallout3);
        Assert.Equal(starfieldRule, fallout3Rule);
        Assert.Equal((int)BethesdaGame.Fallout3, fallout3Game);
        Assert.Equal(AssetSourcePlan.DeclaredOrderPolicy, fallout3Next);
        Assert.Equal(-1, fallout3.AsSpan().IndexOf("starfield-layer-stack/"u8));
        Assert.Equal(-1, fallout3.AsSpan().IndexOf(Encoding.UTF8.GetBytes(StarfieldBlenderParameterMap.OwnerAnswerRevision)));

        // Fallout 4 never takes the Starfield marker either.
        var fallout4 = GameIdentity(BethesdaGame.Fallout4);
        Assert.Equal(-1, fallout4.AsSpan().IndexOf("starfield-layer-stack/"u8));
        Assert.Equal(-1, fallout4.AsSpan().IndexOf(Encoding.UTF8.GetBytes(StarfieldBlenderParameterMap.OwnerAnswerRevision)));

        // The marker is written once: one length byte (94 < 128) plus its 94 bytes.
        Assert.Equal(fallout3.Length + 1 + expected.Length, starfield.Length);
        Assert.DoesNotContain("bmt-nif-tile/v7", Encoding.UTF8.GetString(starfield), StringComparison.Ordinal);
    }

    /// <summary>Rejects old opaque Starfield pixels even while their missing-read receipts still match.</summary>
    [Fact]
    public void StarfieldOpacityBindingRevisionRejectsOldPixelsAndRoundTripsCurrentPixels()
    {
        var textureDirectory = Directory.CreateDirectory(Path.Combine(Low, "Textures", "plants")).FullName;
        File.WriteAllBytes(Path.Combine(textureDirectory, "leaves.dds"), new byte[] { 1, 2, 3, 4 });
        var current = GameIdentity(BethesdaGame.Starfield);
        var old = current.ToArray();
        var markerOffset = old.AsSpan().IndexOf("starfield-layer-stack/v3"u8);
        Assert.True(markerOffset >= 0);
        // v2 and v3 have the same encoded string length; preserve every other identity byte.
        "starfield-layer-stack/v2"u8.CopyTo(old.AsSpan(markerOffset));
        var opaque = new DecodedImage(1, 1, new byte[] { 30, 60, 90, 255 });
        using (var source = new AssetSelectionSession(Plan, Token))
        {
            var oldRead = source.Read(@"Data\Textures\plants\leaves.dds", cancellationToken: Token).Receipt;
            Assert.Equal(AssetSelectionStatus.Missing, oldRead.Status);
            Assert.True(Store().TryStore(old, PrimaryHash, [oldRead], true, opaque, Token));
        }

        Assert.Equal(opaque.Pixels.ToArray(), Store().TryLoad(old, PrimaryHash, Plan, 1, Token)!.Pixels.ToArray());
        Assert.Null(Store().TryLoad(current, PrimaryHash, Plan, 1, Token));
        var cutout = new DecodedImage(1, 1, new byte[] { 30, 60, 90, 0 });
        using (var source = new AssetSelectionSession(Plan, Token))
        {
            var currentRead = source.Read(@"Textures\plants\leaves.dds", cancellationToken: Token).Receipt;
            Assert.Equal(AssetSelectionStatus.Selected, currentRead.Status);
            Assert.True(Store().TryStore(current, PrimaryHash, [currentRead], true, cutout, Token));
        }

        Assert.Equal(cutout.Pixels.ToArray(), Store().TryLoad(current, PrimaryHash, Plan, 1, Token)!.Pixels.ToArray());
        Assert.Equal(opaque.Pixels.ToArray(), Store().TryLoad(old, PrimaryHash, Plan, 1, Token)!.Pixels.ToArray());
    }

    /// <summary>
    ///     FO4-MESHLOD (design 6.1 test 14): Fallout 4 tiles draw every mesh detail step, so a Fallout 4 identity alone
    ///     takes the marker <c>fallout4-mesh-lod-level3/v1</c>, written once right after the game. Near miss: a further
    ///     global rule bump (<c>bmt-nif-tile/v7</c>; v6 was the plain clamp of December 17, 2026, v5 MODEL-PREVIEWS'
    ///     light and saved embedded clip) would
    ///     change every game's identity, and a marker written for every game
    ///     would change Fallout 3's; <see cref="OtherGames_KeepTheirIdentityByteForByte" /> pins those unchanged.
    /// </summary>
    [Fact]
    public void Fallout4TilesAloneTakeMeshLodAndDefaultDiffuseMarkers()
    {
        const string marker = "fallout4-mesh-lod-level3/v1;fallout4-default-diffuse/v1";
        Assert.Equal("fallout4-mesh-lod-level3/v1", AssetModelThumbnailPersistence.Fallout4MeshLodTileRule);
        Assert.Equal("fallout4-default-diffuse/v1", AssetModelThumbnailPersistence.Fallout4DefaultDiffuseTileRule);
        var fallout4 = GameIdentity(BethesdaGame.Fallout4);
        var fallout3 = GameIdentity(BethesdaGame.Fallout3);

        var (fallout4Rule, fallout4Game, fallout4Next) = ReadThroughGame(fallout4);
        Assert.Equal(TileRuleV6, fallout4Rule);
        Assert.Equal((int)BethesdaGame.Fallout4, fallout4Game);
        Assert.Equal(marker, fallout4Next);
        Assert.Equal(-1, fallout4.AsSpan().IndexOf("starfield-layer-stack/"u8));

        // Fallout 3 holds no marker; Fallout 4 adds one combined per-game marker, whose UTF-8 length fits a single length byte.
        Assert.Equal(-1, fallout3.AsSpan().IndexOf("fallout4-mesh-lod"u8));
        Assert.Equal(-1, fallout3.AsSpan().IndexOf("fallout4-default-diffuse"u8));
        Assert.Equal(fallout3.Length + 1 + marker.Length, fallout4.Length);
        Assert.DoesNotContain("bmt-nif-tile/v7", Encoding.UTF8.GetString(fallout4), StringComparison.Ordinal);
    }

    /// <summary>
    ///     FO4-MESHLOD (design 6.1 test 14): every game but Fallout 4 and Starfield keeps, byte for byte, the identity the
    ///     rule wrote before the marker, built here field by field in the order the rule writes them. Near miss: a marker
    ///     written for every game, or a rule bump, changes these bytes and makes every stored tile miss.
    /// </summary>
    /// <param name="game">A game other than Fallout 4 and Starfield.</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Fallout76)]
    public void OtherGames_KeepTheirIdentityByteForByte(BethesdaGame game)
    {
        Assert.Equal(IdentityBeforeMeshLod(game), GameIdentity(game));
    }

    /// <summary>
    ///     HAIRLINE: a scene holding a FO3/FNV hair-program part that blends drew it with alpha to coverage (or, with no
    ///     hair hint in its names, as a sorted blend) before the engine's blend, so its identity alone takes the marker <c>fallout-hair-engine-blend/v1</c>, written
    ///     once right after the game: stored hair tiles miss once. Near miss: the same part without blending, or under
    ///     BS version 11 (outside the hair programs' 27 to 34, so no hair program), keeps the identity byte for byte.
    /// </summary>
    /// <param name="game">A game whose hair draws the FO3/FNV hair programs.</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void BlendedFalloutHairScenesAloneTakeTheEngineBlendMarker(BethesdaGame game)
    {
        const string marker = "fallout-hair-engine-blend/v1";
        Assert.Equal(marker, AssetModelThumbnailPersistence.FalloutHairEngineBlendTileRule);
        var blended = HairIdentity(game, blend: true, bsVersion: 34);

        var (rule, writtenGame, next) = ReadThroughGame(blended);
        Assert.Equal(TileRuleV6, rule);
        Assert.Equal((int)game, writtenGame);
        Assert.Equal(marker, next);
        // One length byte (28 < 128) plus the marker's 28 bytes.
        Assert.Equal(IdentityBeforeMeshLod(game).Length + 1 + marker.Length, blended.Length);

        Assert.Equal(IdentityBeforeMeshLod(game), HairIdentity(game, blend: false, bsVersion: 34));
        Assert.Equal(IdentityBeforeMeshLod(game), HairIdentity(game, blend: true, bsVersion: 11));
    }

    /// <summary>
    ///     MODEL-PREVIEWS (design 6.2): a tile drawn over the stated backdrop is stored under its own identity, the
    ///     transparent identity plus one trailing marker, and comes back from <c>TryLoadAny</c> with its mode; a
    ///     transparent tile comes back as transparent. Near miss: a backdrop flag that does not enter the key would
    ///     serve the backdrop picture under the transparent identity and lose its label.
    /// </summary>
    [Fact]
    public void StatedBackdropTilesKeepTheirMode()
    {
        var plain = Identity();
        var backdrop = AssetModelThumbnailPersistence.Identity(Prepared(), "archive.bsa", "model.nif",
            PrimaryHash, 1, 1, Code, statedBackdrop: true)!;
        // The marker is written once, last: one length byte (41 < 128) plus its 41 bytes.
        Assert.Equal(41, AssetModelThumbnailPersistence.StatedBackdropTileRule.Length);
        Assert.Equal(plain.Length + 1 + 41, backdrop.Length);
        Assert.Equal(plain, backdrop[..plain.Length]);
        Assert.Null(Store().TryLoadAny(plain, backdrop, PrimaryHash, Plan, 1, Token));

        Assert.True(Store().TryStore(backdrop, PrimaryHash, [], true, Image, Token));
        Assert.Null(Store().TryLoad(plain, PrimaryHash, Plan, 1, Token));
        var backdropHit = Store().TryLoadAny(plain, backdrop, PrimaryHash, Plan, 1, Token);
        Assert.True(backdropHit.HasValue);
        Assert.True(backdropHit.Value.StatedBackdrop);
        Assert.Equal(Image.Pixels.ToArray(), backdropHit.Value.Image.Pixels.ToArray());

        var transparent = new DecodedImage(1, 1, new byte[] { 90, 60, 30, 100 });
        Assert.True(Store().TryStore(plain, PrimaryHash, [], true, transparent, Token));
        var transparentHit = Store().TryLoadAny(plain, backdrop, PrimaryHash, Plan, 1, Token);
        Assert.True(transparentHit.HasValue);
        Assert.False(transparentHit.Value.StatedBackdrop);
        Assert.Equal(transparent.Pixels.ToArray(), transparentHit.Value.Image.Pixels.ToArray());
    }

    /// <summary>
    ///     MODEL-PREVIEWS fix pass (B6): a transparent identity that fits while its backdrop twin passes the identity
    ///     limit keeps its own lookup: <c>Identity</c> returns the plain bytes and null for the backdrop, and
    ///     <c>TryLoadAny</c> with no backdrop identity serves the transparent tile and misses only when nothing is
    ///     stored. Near miss: gating persistence on both identities would drop the transparent lookup there.
    /// </summary>
    [Fact]
    public void TransparentLookupNeedsNoBackdropIdentity()
    {
        // A 20,000- and a 65,000-character path both take a three-byte length prefix, so the length moves 1 for 1.
        var probe = AssetModelThumbnailPersistence.Identity(PreparedWithSource(new string('a', 20_000)),
            "archive.bsa", "model.nif", PrimaryHash, 1, 1, Code)!;
        var padded = PreparedWithSource(new string('a', 20_000 + ThumbnailCacheKey.MaximumIdentityBytes - 10 -
            probe.Length));
        var atLimit = AssetModelThumbnailPersistence.Identity(padded, "archive.bsa", "model.nif", PrimaryHash, 1, 1,
            Code);
        Assert.NotNull(atLimit);
        Assert.Equal(ThumbnailCacheKey.MaximumIdentityBytes - 10, atLimit.Length);
        Assert.Null(AssetModelThumbnailPersistence.Identity(padded, "archive.bsa", "model.nif", PrimaryHash, 1, 1,
            Code, statedBackdrop: true));

        var plain = Identity();
        Assert.Null(Store().TryLoadAny(plain, null, PrimaryHash, Plan, 1, Token));
        Assert.True(Store().TryStore(plain, PrimaryHash, [], true, Image, Token));
        var hit = Store().TryLoadAny(plain, null, PrimaryHash, Plan, 1, Token);
        Assert.True(hit.HasValue);
        Assert.False(hit.Value.StatedBackdrop);
        Assert.Equal(Image.Pixels.ToArray(), hit.Value.Image.Pixels.ToArray());
    }

    /// <summary>
    ///     MODEL-PREVIEWS (design 6.2): a tile stored under the v4 rule (the earlier light, embedded clips unsaved) is
    ///     a miss under today's identity of the same model. Near miss: forgetting the bump would serve the old dark
    ///     tiles.
    /// </summary>
    [Fact]
    public void V4TilesMissAfterTheBump()
    {
        var old = IdentityBeforeMeshLod(BethesdaGame.Fallout3, TileRuleV4);
        Assert.True(Store().TryStore(old, PrimaryHash, [], true, Image, Token));
        Assert.NotNull(Store().TryLoad(old, PrimaryHash, Plan, 1, Token));
        Assert.Null(Store().TryLoad(GameIdentity(BethesdaGame.Fallout3), PrimaryHash, Plan, 1, Token));
        Assert.Equal(211, TileRuleV5.Length);
    }

    /// <summary>
    ///     A tile stored under the v5 rule (drawn through GammaAces) is a miss under today's identity of the same model:
    ///     every model tile ends with the plain clamp since the owner ruling of December 17, 2026. Near miss: forgetting
    ///     the bump would serve tiles drawn in the removed transform.
    /// </summary>
    [Fact]
    public void V5TilesMissAfterTheBump()
    {
        var old = IdentityBeforeMeshLod(BethesdaGame.Fallout3, TileRuleV5);
        Assert.True(Store().TryStore(old, PrimaryHash, [], true, Image, Token));
        Assert.NotNull(Store().TryLoad(old, PrimaryHash, Plan, 1, Token));
        Assert.Null(Store().TryLoad(GameIdentity(BethesdaGame.Fallout3), PrimaryHash, Plan, 1, Token));
        Assert.Equal(IdentityBeforeMeshLod(BethesdaGame.Fallout3), GameIdentity(BethesdaGame.Fallout3));
        Assert.Equal(207, TileRuleV6.Length);
    }

    private const string TileRuleV4 =
        "bmt-nif-tile/v4;initial-pose-time-zero;fallout-linear-skin;fallout4-lighting-read;iso-front-lower-left;msaa4;hdr-gamma-aces;rgba8";

    private const string TileRuleV5 =
        "bmt-nif-tile/v5;initial-pose-time-zero;embedded-clip0-display-time-zero;fallout-linear-skin;" +
        "fallout4-lighting-read;iso-front-lower-left;preview-light/v2:key(-0.35,0.6,1)x0.6+ambient0.7;" +
        "msaa4;hdr-gamma-aces;rgba8";

    private const string TileRuleV6 =
        "bmt-nif-tile/v6;initial-pose-time-zero;embedded-clip0-display-time-zero;fallout-linear-skin;" +
        "fallout4-lighting-read;iso-front-lower-left;preview-light/v3:key(-0.35,0.6,1)x0.7+ambient0.84;" +
        "msaa4;hdr-clamp;rgba8";

    /// <summary>
    ///     The identity <see cref="GameIdentity" />'s inputs had before FO4-MESHLOD, under today's v6 rule unless
    ///     <paramref name="rule" /> names another: the rule, the code, the source, the path, the primary and
    ///     preparation hashes (both <see cref="PrimaryHash" />), extent 1, scale 1, the game, the source policy and the
    ///     two texture source paths, with no marker.
    /// </summary>
    private byte[] IdentityBeforeMeshLod(BethesdaGame game, string rule = TileRuleV6)
    {
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, new UTF8Encoding(false, true), leaveOpen: true))
        {
            writer.Write(rule);
            writer.Write(Code.ToByteArray());
            writer.Write("archive.bsa");
            writer.Write("model.nif");
            writer.Write(Convert.FromHexString(PrimaryHash));
            writer.Write(Convert.FromHexString(PrimaryHash));
            writer.Write(1);
            writer.Write(1d);
            writer.Write((int)game);
            writer.Write(AssetSourcePlan.DeclaredOrderPolicy);
            writer.Write(2);
            writer.Write(High);
            writer.Write(Low);
        }

        return buffer.ToArray();
    }

    private NifBrowserViewerSceneBuildResult PreparedFor(BethesdaGame game) => new(new BethesdaViewerScene("model.nif",
        BethesdaViewerScenePurpose.RawNif, game: game, textureSourcePaths: [High, Low]), new([], []))
        { PreparationSha256 = PrimaryHash };

    private byte[] GameIdentity(BethesdaGame game) => AssetModelThumbnailPersistence.Identity(PreparedFor(game),
        "archive.bsa", "model.nif", PrimaryHash, 1, 1, Code)!;

    /// <summary>The identity of <see cref="PreparedFor" />'s scene holding one eyebrow part under the given header.</summary>
    private byte[] HairIdentity(BethesdaGame game, bool blend, uint bsVersion)
    {
        var prepared = PreparedFor(game);
        var eyebrow = FalloutHairTestData.Eyebrow(bsVersion: bsVersion);
        eyebrow.HasAlphaBlend = blend;
        prepared.Scene!.MeshParts.Add(new BethesdaViewerMeshPart { Name = "Eyebrow:0", Submesh = eyebrow });
        return AssetModelThumbnailPersistence.Identity(prepared, "archive.bsa", "model.nif", PrimaryHash, 1, 1, Code)!;
    }

    /// <summary>Reads the identity's fields in the order Identity writes them, through the game and one string more.</summary>
    private static (string Rule, int Game, string Next) ReadThroughGame(byte[] identity)
    {
        using var reader = new BinaryReader(new MemoryStream(identity), new UTF8Encoding(false, true));
        var rule = reader.ReadString();
        Assert.Equal(16, reader.ReadBytes(16).Length); // code
        Assert.Equal("archive.bsa", reader.ReadString());
        Assert.Equal("model.nif", reader.ReadString());
        Assert.Equal(32, reader.ReadBytes(32).Length); // primary content
        Assert.Equal(32, reader.ReadBytes(32).Length); // preparation
        Assert.Equal(1, reader.ReadInt32()); // extent
        Assert.Equal(1d, reader.ReadDouble()); // scale
        var game = reader.ReadInt32();
        return (rule, game, reader.ReadString());
    }

    private AssetModelThumbnailPersistence Store() => new(new ApplicationThumbnailCache("ModelTests", Path.Combine(_root, "pixels")),
        new ActorTileManifestStore(Path.Combine(_root, "manifests")));

    private byte[] Identity() => AssetModelThumbnailPersistence.Identity(Prepared(), "archive.bsa", "model.nif",
        PrimaryHash, 1, 1, Code)!;

    private NifBrowserViewerSceneBuildResult PreparedWithSource(string extraSource) => new(new BethesdaViewerScene(
        "model.nif", BethesdaViewerScenePurpose.RawNif, textureSourcePaths: [High, Low, extraSource]), new([], []))
    { PreparationSha256 = PrimaryHash };

    private NifBrowserViewerSceneBuildResult Prepared() => new(new BethesdaViewerScene("model.nif",
        BethesdaViewerScenePurpose.RawNif, textureSourcePaths: [High, Low]), new([], []))
        { PreparationSha256 = PrimaryHash };
}
