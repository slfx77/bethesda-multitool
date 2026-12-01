using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using T = BethesdaMultitool.Tests.Helpers.SyntheticOblivionXboxTexture;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>
///     Every place BMT shows a texture takes an Oblivion Xbox 360 XDDO or XDDC as the PC DDS it stands for: the CPU
///     texture loader (and through it the archive, directory and selected sources, the CPU resolver behind models,
///     actors and the world, and the world map's landscape palette), the GPU resolver behind the native viewer, the
///     world view and the Assets model preview, and the Assets tile and preview pane. A set's members answer to their
///     PC names (<see cref="OblivionXboxTextureNames" />): <c>x.dds</c> the base, <c>x_black.dds</c> a variant,
///     <c>x_n.dds</c> the normal map, <c>x_g.dds</c> the glow map. Containers are laid out by
///     <see cref="SyntheticOblivionXboxTexture" />; a file that is not a container takes its old route in every
///     control.
/// </summary>
public sealed class OblivionXboxTexturePathTests
{
    private static readonly byte[] NormalBlock = [200, 200, 0, 0, 0, 0, 0, 0, 60, 60, 0, 0, 0, 0, 0, 0];

    /// <summary>The composite normal map's first texel: X 200 in red, Y 60 in green, kind 6's 77 in alpha.</summary>
    private static readonly byte[] NormalTexel = [200, 60, 77];

    /// <summary>The glow map's first texel drawn as RGBA: gray 150, opaque.</summary>
    private static readonly byte[] GlowTexel = [150, 150, 150, 255];

    /// <summary>A fully qualified source root on either operating system, as the persistent key requires.</summary>
    private static string FixtureRoot => OperatingSystem.IsWindows() ? @"C:\fixture" : "/fixture";

    /// <summary>
    ///     The PC names a request tries, in order: a <c>_n</c> or <c>_g</c> stem's set and member first, then each
    ///     underscore from the last back as a variant split; a name with no underscore, or not a <c>.dds</c>, none.
    /// </summary>
    [Theory]
    [InlineData(@"textures\creatures\horse\horse_black.dds", @"textures\creatures\horse\horse.ddx|Diffuse|_black.dds")]
    [InlineData(@"textures\t\wall_n.dds", @"textures\t\wall.ddx|Normal|")]
    [InlineData(@"textures\t\wall_g.dds", @"textures\t\wall.ddx|Glow|")]
    [InlineData(@"textures\sky\secunda_half_wan.dds",
        @"textures\sky\secunda_half.ddx|Diffuse|_wan.dds;textures\sky\secunda.ddx|Diffuse|_half_wan.dds")]
    [InlineData(@"textures\oblivion\gate\refract_n_back.dds",
        @"textures\oblivion\gate\refract_n.ddx|Diffuse|_back.dds;" +
        @"textures\oblivion\gate\refract.ddx|Diffuse|_n_back.dds")]
    [InlineData(@"textures\t\wall.dds", "")]
    [InlineData(@"textures\t\wall_n.tga", "")]
    public void SetCandidates_MapPcNamesToSetsAndMembers(string request, string expected)
    {
        var candidates = OblivionXboxTextureNames.SetCandidates(request)
            .Select(static candidate =>
                candidate.ContainerPath + "|" + candidate.Member.Role + "|" + candidate.Member.Suffix);

        Assert.Equal(expected, string.Join(";", candidates));
    }

    /// <summary>A stem with more underscores than the bound tries only the last eight splits.</summary>
    [Fact]
    public void SetCandidates_AreBounded()
    {
        var candidates = OblivionXboxTextureNames.SetCandidates(@"textures\a_b_c_d_e_f_g_h_i_j_k.dds");

        Assert.Equal(OblivionXboxTextureNames.MaximumVariantSplits, candidates.Count);
        Assert.Equal(@"textures\a_b_c_d_e_f_g_h_i_j.ddx", candidates[0].ContainerPath);
        Assert.Equal(@"textures\a_b_c.ddx", candidates[^1].ContainerPath);
    }

    /// <summary>
    ///     The CPU loader decodes a set to its base's pixels and an XDDO to its texture's. Near miss: the DDS decoder
    ///     alone on the container's bytes, the route every Oblivion Xbox 360 texture took until now, decodes nothing.
    /// </summary>
    [Fact]
    public void CpuLoader_DecodesTheBaseOfASetAndAnXddo()
    {
        var set = Wall();
        var single = Plain();

        var fromSet = NifTextureLoader.DecodeTextureData(set);
        var fromSingle = NifTextureLoader.DecodeTextureData(single);

        Assert.Null(DdsTextureDecoder.Decode(set));
        Assert.NotNull(fromSet);
        Assert.Equal(Dxt1Pixels(BaseBlocks), fromSet.Pixels);
        Assert.NotNull(fromSingle);
        Assert.Equal(Dxt1Pixels(PlainBlocks), fromSingle.Pixels);
    }

    /// <summary>
    ///     The one check hands back the rebuilt base; a set whose names are all variants (14 in the build) keeps its
    ///     own bytes (the same array), as does a refused container, and a DDS passes through untouched.
    /// </summary>
    [Fact]
    public void ConvertDdxIfNeeded_RebuildsTheBaseOrKeepsTheBytes()
    {
        var variantsOnly = T.Xddc("textures\\t\\post", ["_Dark.dds"], [], [T.Texture(T.Dxt1, 64, 64, BaseBlocks)]);
        var refused = Plain()[..^1];
        var dds = SyntheticPs3Texture.FourCc("DXT1", 64, 64, 0, BaseBlocks);

        Assert.Equal(dds[128..], NifTextureLoader.ConvertDdxIfNeeded(Wall())[128..]);
        Assert.Same(variantsOnly, NifTextureLoader.ConvertDdxIfNeeded(variantsOnly));
        Assert.Same(refused, NifTextureLoader.ConvertDdxIfNeeded(refused));
        Assert.Same(dds, NifTextureLoader.ConvertDdxIfNeeded(dds));
    }

    /// <summary>
    ///     No Fallout Xbox 360 <c>_s</c> companion is loaded for a set read under a <c>_n.ddx</c> name: a set holds its
    ///     own normal map's alpha (kind 6), so the pair is reported single-source.
    /// </summary>
    [Fact]
    public void NormalPair_NeverLoadsAnUnderscoreSCompanion()
    {
        var loads = 0;
        var observations = new List<string>();

        NifTextureLoader.ConvertDdxNormalPairIfNeeded(Wall(), @"textures\t\wall_n.ddx", _ =>
        {
            loads++;
            return Wall();
        }, observations.Add);

        Assert.Equal(0, loads);
        Assert.Equal("single-source", Assert.Single(observations));
    }

    /// <summary>
    ///     The CPU resolver (models, actors, the world) finds each member of a loose set by its PC name, and an XDDO by
    ///     its own: the base, the variant, the normal map (X 200, Y 60, alpha 77 from kind 6) and the glow map (150),
    ///     none of which the folder holds under its name. Near misses: a variant the set does not hold, and the normal
    ///     map of an XDDO, draw nothing. That XDDO is read before any member, so a lookup that closed on a container
    ///     that is no set (<see cref="OblivionXboxTextureSetLookup" />) would lose the variant, normal and glow maps.
    /// </summary>
    [Fact]
    public void CpuResolver_FindsEveryMemberByItsPcName()
    {
        using var folder = new TempFolder();
        folder.Write(@"textures\t\wall.ddx", Wall());
        folder.Write(@"textures\t\plain.ddx", Plain());
        using var source = new NifTextureDirectorySource(folder.Root);
        using var resolver = new NifTextureResolver([source]);

        var baseTexture = resolver.GetTexture(@"textures\t\wall.dds");
        var plainNormal = resolver.GetTexture(@"textures\t\plain_n.dds");
        var black = resolver.GetTexture(@"textures\t\wall_black.dds");
        var normal = resolver.GetTexture(@"textures\t\wall_n.dds");
        var glow = resolver.GetTexture(@"textures\t\wall_g.dds");
        var plain = resolver.GetTexture(@"textures\t\plain.dds");

        Assert.NotNull(baseTexture);
        Assert.Equal(Dxt1Pixels(BaseBlocks), baseTexture.Pixels);
        Assert.NotNull(black);
        Assert.Equal(Dxt1Pixels(BlackBlocks), black.Pixels);
        Assert.NotNull(normal);
        Assert.Equal(NormalTexel, new[] { normal.Pixels[0], normal.Pixels[1], normal.Pixels[3] });
        Assert.NotNull(glow);
        Assert.Equal(GlowTexel, glow.Pixels[..4]);
        Assert.NotNull(plain);
        Assert.Equal(Dxt1Pixels(PlainBlocks), plain.Pixels);
        Assert.Null(resolver.GetTexture(@"textures\t\wall_red.dds"));
        Assert.Null(plainNormal);
    }

    /// <summary>
    ///     A candidate container that is no set is read as raw bytes, so its receipt is a stated read, never an
    ///     unavailable one (an unavailable receipt keeps a tile from being stored). Near miss: the same file read
    ///     through a decode, as the <c>.ddx</c> spelling of <c>fnv.dds</c> is, records the decode as unavailable.
    /// </summary>
    [Fact]
    public void SelectedSource_ReadsANonSetCandidateAsAStatedRead()
    {
        using var folder = new TempFolder();
        folder.Write(@"textures\t\fnv.ddx", [.. "JUNK"u8.ToArray(), .. new byte[60]]);
        using var resolver = new NifTextureResolver(AssetSourcePlan.FromPaths([folder.Root]));

        Assert.Null(resolver.GetTexture(@"textures\t\fnv_n.dds"));
        Assert.Null(resolver.GetTexture(@"textures\t\fnv.dds"));
        var member = resolver.ObservedReads(@"textures\t\fnv_n.dds");
        var spelling = resolver.ObservedReads(@"textures\t\fnv.dds");

        Assert.Contains(member, static receipt =>
            receipt.RequestedPath.EndsWith("fnv.ddx", StringComparison.OrdinalIgnoreCase) &&
            receipt.Status == AssetSelectionStatus.Selected);
        Assert.DoesNotContain(member, static receipt => receipt.Status == AssetSelectionStatus.Unavailable);
        Assert.Contains(spelling, static receipt =>
            receipt.RequestedPath.EndsWith("fnv.ddx", StringComparison.OrdinalIgnoreCase) &&
            receipt.Status == AssetSelectionStatus.Unavailable);
    }

    /// <summary>
    ///     The GPU resolver (the native viewer, the world view, the Assets model preview) uploads each member in its
    ///     own format: the base and the variant as their BC1 blocks, the normal map with kind 6 as RGBA (the
    ///     composite), a set's normal map without kind 6 as its BC5 blocks, the glow map as RGBA gray. Near miss: a
    ///     variant the set does not hold gives nothing.
    /// </summary>
    [Fact]
    public void GpuResolver_UploadsEveryMemberInItsOwnFormat()
    {
        using var folder = new TempFolder();
        folder.Write(@"textures\t\wall.ddx", Wall());
        folder.Write(@"textures\t\cloth.ddx", Cloth());
        using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([folder.Root]));

        var baseTexture = resolver.GetTexture(@"textures\t\wall.dds");
        var black = resolver.GetTexture(@"textures\t\wall_black.dds");
        var normal = resolver.GetTexture(@"textures\t\wall_n.dds");
        var clothNormal = resolver.GetTexture(@"textures\t\cloth_n.dds");
        var glow = resolver.GetTexture(@"textures\t\wall_g.dds");

        Assert.NotNull(baseTexture);
        Assert.Equal(GpuTexturePayloadFormat.BC1, baseTexture.Format);
        Assert.Equal(BaseBlocks, Assert.Single(baseTexture.MipLevels).Bytes.ToArray());
        Assert.NotNull(black);
        Assert.Equal(BlackBlocks, Assert.Single(black.MipLevels).Bytes.ToArray());
        Assert.NotNull(normal);
        Assert.Equal(GpuTexturePayloadFormat.Rgba8, normal.Format);
        Assert.Equal((64, 64), (normal.Width, normal.Height));
        Assert.NotNull(clothNormal);
        Assert.Equal(GpuTexturePayloadFormat.BC5, clothNormal.Format);
        Assert.Equal(T.Repeat(NormalBlock, 256), Assert.Single(clothNormal.MipLevels).Bytes.ToArray());
        Assert.NotNull(glow);
        Assert.Equal(GpuTexturePayloadFormat.Rgba8, glow.Format);
        Assert.Equal(GlowTexel, glow.MipLevels[0].Bytes[..4].ToArray());
        Assert.Contains(normal.AssetReadReceipts,
            static receipt => receipt.RequestedPath.EndsWith("wall.ddx", StringComparison.OrdinalIgnoreCase));
        Assert.Null(resolver.GetTexture(@"textures\t\wall_red.dds"));
    }

    /// <summary>
    ///     A name the sources of a game without texture sets do not hold costs what it cost before the set lookup:
    ///     under a selection each request records two receipts, the name and its <c>.ddx</c> spelling, on the GPU
    ///     resolver and the CPU one alike, request after request (a missing texture is looked up again on every
    ///     request). The two candidates are probed, which records nothing, and the folder (a PC layout, the base a
    ///     <c>.dds</c>) holds neither. Near miss: reading every candidate, as the lookup did before it probed, records
    ///     2 + 2 receipts a request, 8 for the GPU resolver's two requests.
    /// </summary>
    [Fact]
    public void MissOnAGameWithoutSets_RecordsOnlyItsOldReceipts()
    {
        const string request = @"textures\t\fnv_rust_n.dds";
        const string spelling = @"textures\t\fnv_rust_n.ddx";
        using var folder = new TempFolder();
        folder.Write(@"textures\t\fnv_rust.dds", SyntheticPs3Texture.FourCc("DXT1", 64, 64, 0, BaseBlocks));
        using var gpu = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([folder.Root]));
        using var cpu = new NifTextureResolver(AssetSourcePlan.FromPaths([folder.Root]));
        Assert.NotNull(gpu.AssetSelection);
        Assert.NotNull(cpu.AssetSelection);
        var gpuStart = gpu.AssetSelection.Sequence;
        var cpuStart = cpu.AssetSelection.Sequence;

        Assert.Null(gpu.GetTexture(request));
        Assert.Null(gpu.GetTexture(request));
        Assert.Null(cpu.GetTexture(request));

        Assert.Equal(2, OblivionXboxTextureNames.SetCandidates(request).Count);
        Assert.Equal(request + ";" + spelling + ";" + request + ";" + spelling,
            ReadsAfter(gpu.AssetSelection, gpuStart));
        Assert.Equal(request + ";" + spelling, ReadsAfter(cpu.AssetSelection, cpuStart));
    }

    /// <summary>
    ///     On a build whose <c>.ddx</c> files are another console's (a Fallout Xbox 360 DDX), the first candidate that
    ///     exists is read once, a stated read, and closes the lookup: a later name whose candidate exists too records
    ///     only its own two receipts, on both resolvers. Near miss: the probe selects that candidate, so only the
    ///     closed lookup keeps it from being read again (a third receipt for <c>fnv_black.dds</c>).
    /// </summary>
    [Fact]
    public void FalloutConsoleDdx_IsReadOnceThenTheLookupCloses()
    {
        const string container = @"textures\t\fnv.ddx";
        using var folder = new TempFolder();
        folder.Write(container, [.. "3XDO"u8.ToArray(), .. new byte[60]]);
        using var gpu = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([folder.Root]));
        using var cpu = new NifTextureResolver(AssetSourcePlan.FromPaths([folder.Root]));
        Assert.NotNull(gpu.AssetSelection);
        Assert.NotNull(cpu.AssetSelection);
        var gpuStart = gpu.AssetSelection.Sequence;
        var cpuStart = cpu.AssetSelection.Sequence;

        Assert.Null(gpu.GetTexture(@"textures\t\fnv_n.dds"));
        var gpuFirst = ReadsAfter(gpu.AssetSelection, gpuStart);
        var gpuMiddle = gpu.AssetSelection.Sequence;
        Assert.Null(gpu.GetTexture(@"textures\t\fnv_black.dds"));
        var gpuSecond = ReadsAfter(gpu.AssetSelection, gpuMiddle);
        Assert.Null(cpu.GetTexture(@"textures\t\fnv_n.dds"));
        var cpuFirst = ReadsAfter(cpu.AssetSelection, cpuStart);
        var cpuMiddle = cpu.AssetSelection.Sequence;
        Assert.Null(cpu.GetTexture(@"textures\t\fnv_black.dds"));
        var cpuSecond = ReadsAfter(cpu.AssetSelection, cpuMiddle);

        Assert.Equal(AssetSelectionStatus.Selected, gpu.AssetSelection.Probe(container).Status);
        Assert.Equal(@"textures\t\fnv_n.dds;textures\t\fnv_n.ddx;" + container, gpuFirst);
        Assert.Equal(@"textures\t\fnv_black.dds;textures\t\fnv_black.ddx", gpuSecond);
        Assert.Equal(gpuFirst, cpuFirst);
        Assert.Equal(gpuSecond, cpuSecond);
    }

    /// <summary>
    ///     The set lookup closes for good on another console's texture, a Fallout Xbox 360 DDX (<c>3XDO</c>,
    ///     <c>3XDR</c>) or a PlayStation 3 <c>3PZO</c>, and on nothing else: Oblivion's own XDDO and XDDC, a plain
    ///     DDS, junk, a mark stored backwards or one byte in, and fewer than four bytes leave it open, and an XDDC read
    ///     after a closing mark never reopens it. Near miss: a rule that closed on any container that is not a set
    ///     would close on the XDDO row.
    /// </summary>
    [Theory]
    [InlineData("3XDO", true)]
    [InlineData("3XDR", true)]
    [InlineData("3PZO", true)]
    [InlineData("XDDO", false)]
    [InlineData("XDDC", false)]
    [InlineData("DDS ", false)]
    [InlineData("JUNK", false)]
    [InlineData("\u00FF\u00D8\u00FF\u00E0", false)]
    [InlineData("ODX3", false)]
    [InlineData(" 3XDO", false)]
    [InlineData("3XD", false)]
    [InlineData("", false)]
    public void SetLookup_ClosesOnlyOnAnotherConsolesTexture(string head, bool closes)
    {
        var lookup = new OblivionXboxTextureSetLookup();

        lookup.Observe(Encoding.Latin1.GetBytes(head));
        var closedByHead = lookup.IsClosed;
        lookup.Observe("XDDC"u8);

        Assert.Equal(closes, closedByHead);
        Assert.Equal(closes, lookup.IsClosed);
    }

    /// <summary>
    ///     The 2D map's land palette finds a land texture's variant inside its base's set, the shape of the real
    ///     <c>terrainjmgrassdirt.ddx</c> (a base and <c>_Snow02.dds</c>): an LTEX naming
    ///     <c>terrainjmgrassdirt_snow02.dds</c> samples the variant's first texel, not the base's. Near miss: an LTEX
    ///     naming a variant the set does not hold (<c>_snow03</c>) draws nothing.
    /// </summary>
    [Fact]
    public void LandPalette_FindsALandVariantInItsSet()
    {
        using var world = new LandWorld();
        world.Write(@"textures\landscape\terrainjmgrassdirt.ddx", T.Xddc("textures\\landscape\\terrainjmgrassdirt",
            ["", "_Snow02.dds"], [], [T.Texture(T.Dxt1, 64, 64, BaseBlocks), T.Texture(T.Dxt1, 64, 64, BlackBlocks)]));
        var palette = world.Palette(@"textures\landscape\terrainjmgrassdirt_snow02.dds",
            @"textures\landscape\terrainjmgrassdirt_snow03.dds");

        var snow = palette.Sample(1, 0, 0, 0);
        var missing = palette.Sample(2, 0, 0, 0);

        Assert.Equal(FirstTexel(BlackBlocks), snow);
        Assert.NotEqual(FirstTexel(BaseBlocks), snow);
        Assert.Null(missing);
    }

    /// <summary>
    ///     The Assets tile and preview decode: exact (no label, no gate, not declined) for an XDDO and for a set (its
    ///     first stored texture; for a set with no base, its first variant), a stated refusal for a refused one. The
    ///     containers are texture containers of this decode and not Xbox 360 DDX.
    /// </summary>
    [Fact]
    public void AssetDecode_IsExactOrStatesWhy()
    {
        var variantsOnly = T.Xddc("textures\\t\\post", ["_Dark.dds", "_Grey.dds"], [],
            [T.Texture(T.Dxt1, 64, 64, BlackBlocks), T.Texture(T.Dxt1, 64, 64, BaseBlocks)]);
        var refused = Plain()[..^1];
        Assert.False(OblivionXboxTextureContainer.TryRebuild(refused, OblivionXboxTextureMember.First, out _,
            out var reason));

        var single = AssetTextureDecoding.Decode(Plain(), TestContext.Current.CancellationToken);
        var set = AssetTextureDecoding.Decode(Wall(), TestContext.Current.CancellationToken);
        var firstVariant = AssetTextureDecoding.Decode(variantsOnly, TestContext.Current.CancellationToken);
        var refusal = AssetTextureDecoding.Decode(refused, TestContext.Current.CancellationToken);

        Assert.True(AssetTextureDecoding.IsTextureContainer(Wall()));
        Assert.True(AssetTextureDecoding.IsOblivionXboxContainer(Plain()));
        Assert.False(AssetTextureDecoding.IsDdx(Wall()));
        Assert.NotNull(single.Texture);
        Assert.Equal(Dxt1Pixels(PlainBlocks), single.Texture.Pixels);
        Assert.Null(single.ApproximationReason);
        Assert.Null(single.Diagnostic);
        Assert.Null(single.Gate);
        Assert.False(single.Declined);
        Assert.NotNull(set.Texture);
        Assert.Equal(Dxt1Pixels(BaseBlocks), set.Texture.Pixels);
        Assert.NotNull(firstVariant.Texture);
        Assert.Equal(Dxt1Pixels(BlackBlocks), firstVariant.Texture.Pixels);
        Assert.Null(refusal.Texture);
        Assert.False(refusal.Declined);
        Assert.NotNull(refusal.Diagnostic);
        Assert.Equal(AssetTextureDecoding.OblivionXboxRefusedKey + "|" + reason,
            refusal.Diagnostic.Resolve(new KeyEchoCatalog()));
    }

    /// <summary>
    ///     The persistent tile of an XDDO is drawn, described from its fetch constant, stored under
    ///     <see cref="DdsThumbnailProducer.OblivionXboxRecipe" /> and served from it on the next render. Near miss: the
    ///     plain DDS recipe (nothing is found there).
    /// </summary>
    [Fact]
    public void Tile_IsStoredUnderItsOwnRecipe()
    {
        using var fixture = new TileFixture();
        fixture.Write("plain.ddx", Plain());
        using var session = fixture.Open();
        var node = Assert.Single(session.Root.Children, child => child.Name == "plain.ddx");
        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, int.MaxValue);
        Assert.NotNull(read);

        var first = fixture.Producer().Render(session, node, 8, 1, TestContext.Current.CancellationToken);
        var second = fixture.Producer().Render(session, node, 8, 1, TestContext.Current.CancellationToken);
        var storage = fixture.CacheOwner().TryOpen(TestContext.Current.CancellationToken);
        var ownKey = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.OblivionXboxRecipe, session.SourcePath,
            node.VirtualPath, read, 8, 1);
        var ddsKey = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, session.SourcePath,
            node.VirtualPath, read, 8, 1);

        Assert.NotNull(first.Thumbnail);
        Assert.False(first.CacheHit);
        Assert.Equal(AssetImageInfo.Single(64, 64), first.ImageInfo);
        Assert.True(second.CacheHit);
        Assert.NotNull(storage);
        Assert.NotNull(ownKey);
        Assert.NotNull(ddsKey);
        Assert.NotNull(storage.TryRead(ownKey, TestContext.Current.CancellationToken));
        Assert.Null(storage.TryRead(ddsKey, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A refused container's tile states the reason and stores nothing; it is a failure, not a decline.
    /// </summary>
    [Fact]
    public void RefusedTile_StatesWhyAndIsNeverStored()
    {
        using var fixture = new TileFixture();
        fixture.Write("plain.ddx", Plain()[..^1]);
        using var session = fixture.Open();
        var node = Assert.Single(session.Root.Children, child => child.Name == "plain.ddx");

        var tile = fixture.Producer().Render(session, node, 8, 1, TestContext.Current.CancellationToken);

        Assert.Null(tile.Thumbnail);
        Assert.False(tile.Declined);
        Assert.NotNull(tile.Diagnostic);
        Assert.StartsWith(AssetTextureDecoding.OblivionXboxRefusedKey + "|",
            tile.Diagnostic.Resolve(new KeyEchoCatalog()), StringComparison.Ordinal);
        Assert.Empty(fixture.StoredTiles());
    }

    /// <summary>
    ///     The recipe extends the plain one with the rebuild rule's version and gives the same bytes another key than
    ///     the DDS, DDX and PS3 recipes, which stay as they were.
    /// </summary>
    [Fact]
    public void Recipe_NamesTheRebuildRule()
    {
        var read = new GameFileReadResult(
            new GameFileEntry(@"textures\a.ddx", 4, Path.Combine(FixtureRoot, "textures.bsa")), [1, 2, 3, 4]);

        var own = Key(DdsThumbnailProducer.OblivionXboxRecipe, read);

        Assert.StartsWith(DdsThumbnailProducer.Recipe + ";", DdsThumbnailProducer.OblivionXboxRecipe,
            StringComparison.Ordinal);
        Assert.Contains(OblivionXboxTextureContainer.RebuildVersion, DdsThumbnailProducer.OblivionXboxRecipe,
            StringComparison.Ordinal);
        Assert.NotEqual(Key(DdsThumbnailProducer.Recipe, read), own);
        Assert.NotEqual(Key(DdsThumbnailProducer.DdxRecipe, read), own);
        Assert.NotEqual(Key(DdsThumbnailProducer.Ps3Recipe, read), own);
    }

    private static byte[] BaseBlocks => T.SolidBc1(256, 20);

    private static byte[] BlackBlocks => T.SolidBc1(256, 21);

    private static byte[] PlainBlocks => T.SolidBc1(256, 22);

    /// <summary>
    ///     A 64 x 64 set: base and <c>_Black.dds</c>, companions 6 (alpha 77), 1 (X 200, Y 60) and 5 (glow 150).
    /// </summary>
    private static byte[] Wall() => T.Xddc("textures\\t\\wall", ["", "_Black.dds"], [6, 1, 5],
    [
        T.Texture(T.Dxt1, 64, 64, BaseBlocks),
        T.Texture(T.Dxt1, 64, 64, BlackBlocks),
        T.Texture(T.Dxt5A, 64, 64, T.Repeat(T.SolidBc4(77), 256)),
        T.Texture(T.Dxn, 64, 64, T.Repeat(NormalBlock, 256)),
        T.Texture(T.K8, 32, 32, Enumerable.Repeat((byte)150, 32 * 32).ToArray())
    ]);

    /// <summary>A 64 x 64 set whose normal map has no kind 6.</summary>
    private static byte[] Cloth() => T.Xddc("textures\\t\\cloth", [""], [1],
        [T.Texture(T.Dxt1, 64, 64, BaseBlocks), T.Texture(T.Dxn, 64, 64, T.Repeat(NormalBlock, 256))]);

    /// <summary>A 64 x 64 DXT1 XDDO.</summary>
    private static byte[] Plain()
    {
        var (fetch, payload) = T.Texture(T.Dxt1, 64, 64, PlainBlocks);
        return T.Xddo("textures\\t\\plain", fetch, payload);
    }

    /// <summary>The pixels the DDS decoder draws for 64 x 64 DXT1 blocks in PC order.</summary>
    private static byte[] Dxt1Pixels(byte[] blocks)
    {
        var texture = DdsTextureDecoder.Decode(SyntheticPs3Texture.FourCc("DXT1", 64, 64, 0, blocks));
        Assert.NotNull(texture);
        return texture.Pixels;
    }

    /// <summary>The first texel's color the DDS decoder draws for 64 x 64 DXT1 blocks in PC order.</summary>
    private static (byte R, byte G, byte B) FirstTexel(byte[] blocks)
    {
        var pixels = Dxt1Pixels(blocks);
        return (pixels[0], pixels[1], pixels[2]);
    }

    /// <summary>The paths a selection's receipts name after <paramref name="sequence" />, in read order.</summary>
    private static string ReadsAfter(AssetSelectionSession selection, long sequence) =>
        string.Join(";", selection.Receipts(sequence).Select(static receipt => receipt.RequestedPath));

    private static ThumbnailCacheKey Key(string recipe, GameFileReadResult read)
    {
        var key = PersistentThumbnailKey.TryCreate(recipe, FixtureRoot, read.Entry.Path, read, 8, 1);
        Assert.NotNull(key);
        return key;
    }

    /// <summary>A temporary folder this test owns.</summary>
    private sealed class TempFolder : IDisposable
    {
        internal string Root { get; } = Directory.CreateTempSubdirectory("bmt-oblivion-xbox-").FullName;

        internal void Write(string relative, byte[] bytes)
        {
            var path = Path.Combine(Root, relative.Replace('\\', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        public void Dispose() => Directory.Delete(Root, true);
    }

    /// <summary>
    ///     A loose folder and a world whose LTEX 1 and 2 name a land texture each (through a TXST, as the land
    ///     palette resolves them); releases the palette it opened.
    /// </summary>
    private sealed class LandWorld : IDisposable
    {
        private readonly TempFolder _folder = new();
        private WorldViewData? _data;

        internal void Write(string relative, byte[] bytes) => _folder.Write(relative, bytes);

        internal LandscapeTexturePalette Palette(string first, string second)
        {
            _data = new WorldViewData
            {
                SourceFilePath = Path.Combine(_folder.Root, "selected.esm"),
                Worldspaces = [],
                InteriorCells = [],
                BoundsIndex = [],
                CategoryIndex = [],
                Resolver = FormIdResolver.Empty,
                MapMarkers = [],
                MarkersByWorldspace = [],
                AllCells = [],
                CellByFormId = [],
                PlacedRefs = PlacedRefIndex.Empty,
                UnlinkedExteriorCells = [],
                UnlinkedMapMarkers = [],
                LandTexturesByFormId = new Dictionary<uint, LandscapeTextureRecord>
                {
                    [1] = new() { FormId = 1, TextureSetFormId = 11 },
                    [2] = new() { FormId = 2, TextureSetFormId = 12 }
                },
                TextureSetsByFormId = new Dictionary<uint, TextureSetRecord>
                {
                    [11] = new() { FormId = 11, DiffuseTexture = first },
                    [12] = new() { FormId = 12, DiffuseTexture = second }
                }
            };
            var palette = LandscapeTexturePalette.GetOrCreate(_data);
            Assert.NotNull(palette);
            return palette;
        }

        public void Dispose()
        {
            if (_data is not null)
            {
                LandscapeTexturePalette.Release(_data);
            }

            _folder.Dispose();
        }
    }

    /// <summary>
    ///     A loose source and a dedicated cache directory, both in one temporary directory this test owns.
    /// </summary>
    private sealed class TileFixture : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("bmt-oblivion-xbox-tiles-").FullName;

        private string SourcePath => Path.Combine(_root, "source");

        private string CachePath => Path.Combine(_root, "cache");

        internal void Write(string name, byte[] bytes)
        {
            Directory.CreateDirectory(SourcePath);
            File.WriteAllBytes(Path.Combine(SourcePath, name), bytes);
        }

        internal ApplicationThumbnailCache CacheOwner() => new("BmtOblivionXboxTileTests", CachePath);

        internal DdsThumbnailProducer Producer() => new(CacheOwner());

        internal AssetBrowseSession Open()
        {
#pragma warning disable CA2000 // ownership passes to the returned session, which disposes it; the catch below
            var fileSystem = new LooseFileSystem(SourcePath);
#pragma warning restore CA2000
            try
            {
                var root = AssetTreeBuilder.Build(fileSystem, "source");
                return new AssetBrowseSession(fileSystem, "source", SourcePath, root);
            }
            catch
            {
                fileSystem.Dispose();
                throw;
            }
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
            key + "|" + string.Join("|",
                arguments.Select(argument => Convert.ToString(argument, CultureInfo.InvariantCulture)));
    }
}
