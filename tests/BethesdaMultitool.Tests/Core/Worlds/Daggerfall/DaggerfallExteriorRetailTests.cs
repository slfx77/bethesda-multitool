using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Daggerfall exterior naming rule, layout and world viewer wiring on the
///     retail Steam install, against figures measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         Sources: RE-30's census and the independent verifier's (<c>TestOutput/fall-exe-rmb-names-re-20261008/</c> and
///         <c>-verify/</c>), and this package's own independent Python census
///         (<c>TestOutput/daggerfall-exterior-wiring-20261008/receipts/exterior_census.json</c>; MAPS.BSA sha256
///         <c>32741901...5a86</c>, BLOCKS.BSA <c>e6b81659...0557</c>): 15,251 locations, 45,425 slots, every one resolving;
///         the two taverns 36:61 and 37:270 with a header width of 0; 3,210 bit-4 slots, 2,917 temple slots, 657 distinct
///         blocks referenced; 11,805 1 x 1 grids and 3 of 8 x 8; and the SHA-256 of every slot's name followed by a line feed,
///         in region, location and slot order, <c>cbe2bb81...a070</c>, the digest the investigator's emulation of the shipped
///         namer, the verifier and the census all reproduce.
///     </para>
///     <para>
///         Daggerfall (17:1231): 8 x 8, letter I, origin (6,782,976, 9,371,649); 45 distinct blocks; 647 sub-blocks over
///         its slots; slot 9 (BOOKAL02) sub-block 0 at map (7,552, -512), a Bookseller of quality 10; slot 36 (MARKAA00)
///         sub-block 0 at map (19,712, -13,824); composed automap codes 19 at image (200, 100), 251 at (260, 300), 16 at
///         (256, 256) and 0 at (0, 0); the start at the open pixel (255, 255), map (16,352, -12,320); CLIMATE.PAK reads 231
///         at its origin's cell (column 208, row 213; receipt
///         <c>TestOutput/daggerfall-rmb-re31-20261008/receipts/re31_census.json</c>), so its blocks are keyed <c>231-dry</c>.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallExteriorRetailTests
{
    private const string NamesDigest = "cbe2bb81ac1c42c8aa0d299af1840564ae091e8d1b1bedf9e53d1a5d2866a070";
    private const string DaggerfallExterior = "daggerfall/location/17/1231/exterior";

    /// <summary>The locations whose header grid is empty, in catalog order.</summary>
    private static readonly string[] EmptyGrids = ["The Unfortunate Porcupine Hostel", "The Feather and Barbarian Tavern"];

    /// <summary>Daggerfall's southern row, west to east.</summary>
    private static readonly string[] DaggerfallSouthRow =
    [
        "WALLAA02.RMB", "WALLAA06.RMB", "WALLAA10.RMB", "WALLAA06.RMB", "WALLAA06.RMB", "WALLAA06.RMB", "WALLAA06.RMB",
        "WALLAA03.RMB"
    ];

    /// <summary>Sentinel's slots 9 to 14 (row 1, columns 1 to 6), its bit-4 letter G.</summary>
    private static readonly string[] SentinelRowOne =
        ["CUSTGA00.RMB", "CUSTGA01.RMB", "CUSTGA02.RMB", "CUSTGA03.RMB", "CUSTGA04.RMB", "CUSTGA05.RMB"];

    /// <summary>
    ///     Every retail slot resolves by the game's rule (45,425 of 45,425 over 15,251 locations), the names hash to the
    ///     receipts' digest, and the census figures of the remarks hold.
    /// </summary>
    [Fact]
    public void EveryRetailSlot_ResolvesByTheGamesRule()
    {
        var arena2 = Arena2();
        var maps = DaggerfallMapsFile.Open(Path.Combine(arena2, "MAPS.BSA"));
        var directory = DaggerfallRmbBlockDirectory.Open(Path.Combine(arena2, DaggerfallBlocksFile.FileName));
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var empty = new List<string>();
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int locations = 0, slots = 0, resolved = 0, bitFour = 0, temples = 0, single = 0, largest = 0;
        foreach (var location in maps.Locations)
        {
            locations++;
            var layout = DaggerfallExteriorLayout.Create(location, directory);
            if (layout.EmptyReason is not null)
            {
                empty.Add(location.Name);
                continue;
            }

            single += layout.Slots.Count == 1 ? 1 : 0;
            largest += layout.Slots.Count == 64 ? 1 : 0;
            foreach (var slot in layout.Slots)
            {
                slots++;
                digest.AppendData(Encoding.ASCII.GetBytes(slot.Name + "\n"));
                bitFour += (slot.BlockCharacter & DaggerfallRmbBlockName.LetterBit) != 0 ? 1 : 0;
                temples += DaggerfallRmbBlockName.IsTemple(slot.BlockIndex) ? 1 : 0;
                if (slot.EntryName is { } entry)
                {
                    resolved++;
                    referenced.Add(entry);
                }
            }
        }

        Assert.Equal(15_251, locations);
        Assert.Equal(45_425, slots);
        Assert.Equal(45_425, resolved);
        Assert.Equal(EmptyGrids, empty);
        Assert.Equal(3_210, bitFour);
        Assert.Equal(2_917, temples);
        Assert.Equal(657, referenced.Count);
        Assert.Equal(11_805, single);
        Assert.Equal(3, largest);
        Assert.Equal(NamesDigest, Convert.ToHexStringLower(digest.GetHashAndReset()));
    }

    /// <summary>
    ///     The capitals and two special sites lay out as the receipts say: Daggerfall's grid, letter, origin, southern row,
    ///     temple and market; Wayrest's letter, origin and temple; Sentinel's bit-4 row; Privateer's Hold's one block; the
    ///     two taverns' empty header grids beside their 1 x 1 exterior data.
    /// </summary>
    [Fact]
    public void Capitals_LayOutAsTheReceiptsSay()
    {
        var arena2 = Arena2();
        var maps = DaggerfallMapsFile.Open(Path.Combine(arena2, "MAPS.BSA"));
        var directory = DaggerfallRmbBlockDirectory.Open(Path.Combine(arena2, DaggerfallBlocksFile.FileName));

        var daggerfall = Layout(maps, directory, 17, 1231, "Daggerfall");
        Assert.Equal((8, 8), (daggerfall.Width, daggerfall.Height));
        Assert.Equal((byte)'I', daggerfall.Letter);
        Assert.Equal((6_782_976, 9_371_649), (daggerfall.OriginX, daggerfall.OriginZ));
        Assert.Equal(DaggerfallSouthRow, daggerfall.Slots.Take(8).Select(static slot => slot.EntryName));
        Assert.Equal("TEMPAAH0.RMB", daggerfall.SlotAt(3, 4).EntryName);
        Assert.Equal("MARKAA00.RMB", daggerfall.SlotAt(4, 4).EntryName);
        Assert.Equal("WALLAA00.RMB", daggerfall.SlotAt(0, 7).EntryName);
        Assert.Equal(45, daggerfall.DistinctEntries);

        var wayrest = Layout(maps, directory, 23, 601, "Wayrest");
        Assert.Equal((byte)'A', wayrest.Letter);
        Assert.Equal((28_147_712, 8_355_841), (wayrest.OriginX, wayrest.OriginZ));
        Assert.Equal("TEMPAAD0.RMB", wayrest.SlotAt(5, 3).EntryName);
        Assert.Equal("CUSTAA43.RMB", wayrest.SlotAt(4, 3).EntryName);

        var sentinel = Layout(maps, directory, 20, 6, "Sentinel");
        Assert.Equal((byte)'G', sentinel.Letter);
        Assert.Equal(SentinelRowOne, sentinel.Slots.Skip(9).Take(6).Select(static slot => slot.EntryName));

        var hold = Layout(maps, directory, 17, 179, "Privateer's Hold");
        Assert.Equal("CUSTAA30.RMB", Assert.Single(hold.Slots).EntryName);
        Assert.Equal(4, maps.Regions[17].Locations[179].HeaderByte105);

        var porcupine = maps.Regions[36].Locations[61];
        Assert.Equal(0, porcupine.GridWidth);
        Assert.Equal(1, porcupine.GridHeight);
        Assert.Equal(1, porcupine.BlocksWide);
        Assert.Equal(1, porcupine.BlocksHigh);
        Assert.Empty(Layout(maps, directory, 37, 270, "The Feather and Barbarian Tavern").Slots);
    }

    /// <summary>
    ///     Daggerfall's exterior through Explore's registry: its entry, its map (64 blocks, 647 buildings, the composed
    ///     automap's codes in the census's places, the Bookseller and the market's first building where the census puts
    ///     them) and its scene (64 instances in the map's frame, the start at the census's open pixel); and the market block's
    ///     model, read by the RMB scene reader, keeps every sub-block model inside that block's map square.
    /// </summary>
    [Fact]
    public async Task DaggerfallCity_MapAndScene_ThroughTheRegistry()
    {
        var arena2 = Arena2();
        var root = Path.GetDirectoryName(Path.GetFullPath(arena2).TrimEnd(Path.DirectorySeparatorChar))!;
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Daggerfall, session.Profile?.Game);
        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(DaggerfallExterior, out var entry));
        Assert.Equal("8 x 8 RMB blocks, 45 distinct", entry.Detail);

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var layers = map.Document.Layers;
        Assert.Equal(64, layers[1].Markers.Count);
        Assert.Equal(647, layers[2].Markers.Count);
        var automap = Assert.Single(layers[0].Rasters);
        Assert.Equal((512, 512), (automap.Image.Width, automap.Image.Height));
        Assert.Equal((156, 84, 242), Pixel(automap, 200, 100));
        Assert.Equal((242, 204, 84), Pixel(automap, 260, 300));
        Assert.Equal((242, 84, 190), Pixel(automap, 256, 256));
        Assert.Equal((16, 16, 16), Pixel(automap, 0, 0));
        var bookseller = Assert.Single(layers[2].Markers, static marker =>
            marker.Id == DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Shop, 9, 0));
        Assert.Equal(new MapPoint(7552, -512), bookseller.Position);
        Assert.Equal("Bookseller, quality 10", bookseller.Label);
        var market = Assert.Single(layers[2].Markers, static marker =>
            DaggerfallExteriorLegend.TryDecode(marker.Id, out _, out var slot, out var ordinal) && slot == 36 &&
            ordinal == 0);
        Assert.Equal(new MapPoint(19712, -13824), market.Position);

        var document = scene.Document;
        Assert.True(document.Coordinates.HasSameFrame(map.Document.Coordinates));
        Assert.Equal(64, document.Instances.Count);
        Assert.Equal(new Vector3(4_186_112, 16_384, -3_153_920), document.StartPose?.Position);
        var instance = Assert.Single(document.Instances, static candidate =>
            candidate.Id == DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, 36, 0));
        Assert.Equal("daggerfall/rmb/231-dry/MARKAA00.RMB", instance.ModelKey);
        var model = await document.Content!.LoadModelAsync(instance.ModelKey, token);
        Assert.NotNull(model);
        var square = DaggerfallExteriorFrame.BlockBounds(4, 4);
        var placed = model.Nodes.Where(static node => IsSubBlockModel(node.Name)).ToList();
        Assert.NotEmpty(placed);
        Assert.All(placed, node =>
        {
            Assert.True(document.Coordinates.TryFromWorld(
                Vector3.Transform(node.LocalTransform.Translation, instance.Transform), out var point));
            Assert.True(square.Contains(point), node.Name);
        });
    }

    /// <summary>Whether a node name is a sub-block model's placement root, <c>sub:i/model:k</c>.</summary>
    private static bool IsSubBlockModel(string name)
    {
        return name.StartsWith("sub:", StringComparison.Ordinal) && name.Contains("/model:", StringComparison.Ordinal) &&
               name.IndexOf('/', StringComparison.Ordinal) == name.LastIndexOf('/');
    }

    private static DaggerfallExteriorLayout Layout(DaggerfallMapsFile maps, DaggerfallRmbBlockDirectory directory,
        int region, int index, string name)
    {
        var location = maps.Regions[region].Locations[index];
        Assert.Equal(name, location.Name);
        return DaggerfallExteriorLayout.Create(location, directory);
    }

    private static (int R, int G, int B) Pixel(MapRaster raster, int x, int y)
    {
        var offset = (y * raster.Image.Width + x) * 4;
        var pixels = raster.Image.Pixels.Span;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2]);
    }

    private static string Arena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, "MAPS.BSA")), RealAssetPaths.SkipMessage("MAPS.BSA"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, DaggerfallBlocksFile.FileName)),
            RealAssetPaths.SkipMessage(DaggerfallBlocksFile.FileName));
        return arena2;
    }
}
