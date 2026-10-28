using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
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
///         <c>TestOutput/daggerfall-rmb-re31-20261008/receipts/re31_census.json</c>), so at the default moment (month 0,
///         which sub_88A68 draws as winter for class 5: owner decision O-W4) its blocks are keyed <c>231-winter</c>.
///     </para>
///     <para>
///         The north-row stamp (RE-31, sub_88551's (Z0 &amp; 0x7FFF) == 1 branch): this package's census
///         (<c>TestOutput/daggerfall-rmb-northrow-20261008/measure/northrow_vector.json</c> and
///         <c>northrow_content.json</c>, the same MAPS.BSA and BLOCKS.BSA) finds the test true on exactly the northmost row of
///         the 47 locations with 8 block rows, 288 slots, all WALLAA00, 01, 04 or 08. Daggerfall's north row, west to east
///         WALLAA00, WALLAA04, WALLAA08, WALLAA04 four times and WALLAA01, is checked against the runtime capture of the city
///         (DOSBox-X, 2026-10-08, <c>TestOutput/dosbox-pilot-20261008/analysis-city</c>, run05 slot 12 and run06 slot 21,
///         identical): <see cref="DaggerfallNorthRowCapture" /> holds the resident tile map's bytes ([0xC28C4]) at map rows
///         13, 14 and 15 of each north-row block, read by <c>measure/northrow_rows.py</c> at the engine's own index
///         ((Ztop - z) &gt;&gt; 8 &amp; 0xFF, x &gt;&gt; 8 &amp; 0xFF); every tile any of the three readings below draws lies in those
///         rows. The stamped rule draws 95 tiles, all equal; the unshifted reading 195 with 103 equal; a shift to the north
///         195 with 36 equal (the receipt's full-window scores, 9,889 of 9,889 tiles over the whole city).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallExteriorRetailTests
{
    private const string NamesDigest = "cbe2bb81ac1c42c8aa0d299af1840564ae091e8d1b1bedf9e53d1a5d2866a070";
    private const string DaggerfallExterior = "daggerfall/location/17/1231/exterior";

    /// <summary>The first map row <see cref="DaggerfallNorthRowCapture" /> holds.</summary>
    private const int CapturedFirstRow = 13;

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

    /// <summary>Daggerfall's northern row (row 7), west to east.</summary>
    private static readonly string[] DaggerfallNorthRow =
    [
        "WALLAA00.RMB", "WALLAA04.RMB", "WALLAA08.RMB", "WALLAA04.RMB", "WALLAA04.RMB", "WALLAA04.RMB", "WALLAA04.RMB",
        "WALLAA01.RMB"
    ];

    /// <summary>Every block the north-row stamp moves on retail, in name order.</summary>
    private static readonly string[] NorthRowBlocks = ["WALLAA00.RMB", "WALLAA01.RMB", "WALLAA04.RMB", "WALLAA08.RMB"];

    /// <summary>
    ///     The capture's tile bytes under Daggerfall's north row (see the remarks): per block, west to east, map rows 13, 14
    ///     and 15 of its 16 x 16 window, 16 bytes each, row 0 north.
    /// </summary>
    private static readonly string[] DaggerfallNorthRowCapture =
    [
        "5a590101997434741901d919d9199959da190109d919d9190101995a5901d919019959995a59010109999b031a010101",
        "010127a7019959010101019974345901995a743467ad1a010101019a5b9b1a9901010101010101010101010101db0101",
        "01d9dada19999b0303030351915b5901590101019974db1bdadadadadada190101010101010101010101010101010101",
        "27270101d9da190101019a1ad9da3459ca0a9959010101010101d9345901d93401010101010101010101010101990101",
        "d93459276ae7599974190101d9db1a9a5a7419cacb2d5b9b5b599959019a1ad901010101010101010101010101740101",
        "03031b1909019a03108f910303031ad9db031a01019974da6767db0303035b5901010101010101010101010101da0101",
        "da345a74da199a1bda1927d11b19d91901d9da190101d919010127915b59995901010101010101010101010101340101",
        "d9190199599a031a0199741901d9db03995a599a5b9b035b59d9345901019a03010119d9dadb116d1999741901019a03"
    ];

    /// <summary>
    ///     Every retail slot resolves by the game's rule (45,425 of 45,425 over 15,251 locations), the names hash to the
    ///     receipts' digest, and the census figures of the remarks hold.
    /// </summary>
    [Fact]
    public void EveryRetailSlot_ResolvesByTheGamesRule()
    {
        var arena2 = Arena2();
        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, Path.Combine(arena2, "MAPS.BSA"));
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
        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, Path.Combine(arena2, "MAPS.BSA"));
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
        Assert.Equal("Daggerfall: 8 x 8 RMB blocks, 45 distinct", entry.Detail);

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var layers = map.Document.Layers;
        var blocks = Layer(layers, DaggerfallExteriorMapBuilder.BlocksLayerId);
        var buildings = Layer(layers, DaggerfallExteriorMapBuilder.BuildingsLayerId);
        Assert.Equal(64, blocks.Markers.Count);
        Assert.Equal(647, buildings.Markers.Count);
        var automap = Assert.Single(Layer(layers, DaggerfallExteriorMapBuilder.AutomapLayerId).Rasters);
        Assert.Equal((512, 512), (automap.Image.Width, automap.Image.Height));
        Assert.Equal((156, 84, 242), Pixel(automap, 200, 100));
        Assert.Equal((242, 204, 84), Pixel(automap, 260, 300));
        Assert.Equal((242, 84, 190), Pixel(automap, 256, 256));
        Assert.Equal((16, 16, 16), Pixel(automap, 0, 0));
        var bookseller = Assert.Single(buildings.Markers, static marker =>
            marker.Id == DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Shop, 9, 0));
        Assert.Equal(new MapPoint(7552, -512), bookseller.Position);
        Assert.Equal("Bookseller, quality 10", bookseller.Label);
        var market = Assert.Single(buildings.Markers, static marker =>
            DaggerfallExteriorLegend.TryDecode(marker.Id, out _, out var slot, out var ordinal) && slot == 36 &&
            ordinal == 0);
        Assert.Equal(new MapPoint(19712, -13824), market.Position);

        var document = scene.Document;
        Assert.True(document.Coordinates.HasSameFrame(map.Document.Coordinates));
        Assert.Equal(64, document.Instances.Count);
        Assert.Equal(new Vector3(4_186_112, 16_384, -3_153_920), document.StartPose?.Position);
        var instance = Assert.Single(document.Instances, static candidate =>
            candidate.Id == DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, 36, 0));
        Assert.Equal("daggerfall/rmb/231-winter/MARKAA00.RMB", instance.ModelKey);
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

    /// <summary>
    ///     FALL.EXE's north-row stamp test (Z0 &amp; 0x7FFF) == 1 on each slot's far edge fires on 288 slots of 47 locations,
    ///     exactly the slots in row 7 of the 47 locations whose grid has 8 rows (no disagreement either way), and every one
    ///     of them names WALLAA00, 01, 04 or 08 (the census of the remarks).
    /// </summary>
    [Fact]
    public void NorthRowStamp_FiresOnTheNorthRowOfTheEightRowLocations_Only()
    {
        var arena2 = Arena2();
        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, Path.Combine(arena2, "MAPS.BSA"));
        var directory = DaggerfallRmbBlockDirectory.Open(Path.Combine(arena2, DaggerfallBlocksFile.FileName));
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        int slots = 0, locations = 0, eightRows = 0, disagreements = 0;
        foreach (var location in maps.Locations)
        {
            var layout = DaggerfallExteriorLayout.Create(location, directory);
            eightRows += layout.Height == 8 ? 1 : 0;
            var shiftedHere = 0;
            foreach (var slot in layout.Slots)
            {
                var shifted = DaggerfallExteriorSceneBuilder.GroundShifted(layout, slot);
                disagreements += shifted == (layout.Height == 8 && slot.Row == 7) ? 0 : 1;
                if (shifted)
                {
                    shiftedHere++;
                    names.Add(slot.EntryName!);
                }
            }

            slots += shiftedHere;
            locations += shiftedHere > 0 ? 1 : 0;
        }

        Assert.Equal((288, 47, 47, 0), (slots, locations, eightRows, disagreements));
        Assert.Equal(NorthRowBlocks, names);
    }

    /// <summary>
    ///     Daggerfall's north row through the world source: its eight slots (and no other) are keyed
    ///     <c>ground-shifted</c>; the stamped window the scene draws matches the capture's bytes on 95 of 95 tiles, where the
    ///     unshifted reading matches 103 of 195 and a shift to the north 36 of 195; and the WALLAA04 block document the
    ///     second slot's key loads draws exactly those tiles, 15 of them on map row 15 with the capture's records (its RMB
    ///     row 14), none on map row 0 and nothing of its RMB row 15.
    /// </summary>
    [Fact]
    public async Task DaggerfallNorthRow_StampsItsGroundOneRowSouth_AsTheCaptureShows()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(DaggerfallExterior, out var entry));
        var scene = await source.LoadExteriorSceneAsync(entry, token);
        Assert.NotNull(scene);
        var north = scene.Level.Blocks.Where(static block => block.Slot.Row == 7)
            .OrderBy(static block => block.Slot.Column).ToList();
        Assert.Equal(DaggerfallNorthRow, north.Select(static block => block.Slot.EntryName));
        var segment = "/" + DaggerfallWorldIds.GroundShiftedSegment + "/";
        Assert.Equal(north.Select(static block => BlockElement(block.Slot.Slot)),
            scene.Document.Instances.Where(instance => instance.ModelKey.Contains(segment, StringComparison.Ordinal))
                .Select(static instance => instance.Id));

        var blocks = north.Select(static block => block.Block!.Block).ToList();
        var capture = DaggerfallNorthRowCapture.Select(Convert.FromHexString).ToList();
        Assert.Equal((95, 95), Score(blocks, capture, static vertex => DaggerfallRmbSceneGround.StampedCell(vertex, true)));
        Assert.Equal((195, 103),
            Score(blocks, capture, static vertex => DaggerfallRmbSceneGround.StampedCell(vertex, false)));
        Assert.Equal((195, 36), Score(blocks, capture, static vertex => vertex < 240 ? vertex + 16 : -1));

        var wall = Assert.Single(scene.Document.Instances,
            instance => instance.Id == BlockElement(north[1].Slot.Slot));
        Assert.Equal("daggerfall/rmb/231-winter/ground-shifted/WALLAA04.RMB", wall.ModelKey);
        var model = await scene.Document.Content!.LoadModelAsync(wall.ModelKey, token);
        Assert.NotNull(model);
        var expected = new List<(int Row, int Column, int Record)>();
        for (var vertex = 0; vertex < DaggerfallRmbSceneGround.Cells; vertex++)
        {
            var cell = DaggerfallRmbSceneGround.StampedCell(vertex, true);
            if (cell >= 0 && DaggerfallRmbSceneGround.IsDrawn(blocks[1].GroundTiles[cell].Raw))
            {
                var row = vertex / DaggerfallRmbBlock.TilesPerSide;
                var column = vertex % DaggerfallRmbBlock.TilesPerSide;
                expected.Add((row, column,
                    capture[1][(row - CapturedFirstRow) * DaggerfallRmbBlock.TilesPerSide + column] & 0x3F));
            }
        }

        Assert.Equal(15, expected.Count);
        Assert.All(expected, static tile => Assert.Equal(15, tile.Row));
        Assert.Equal(expected, GroundTiles(model));
    }

    /// <summary>The element identity of a slot's block marker and scene instance.</summary>
    private static ulong BlockElement(int slot)
    {
        return DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, slot, 0);
    }

    /// <summary>
    ///     Scores a reading of the stamp (the RMB cell each map vertex of a block shows, or -1) over Daggerfall's north row
    ///     against <see cref="DaggerfallNorthRowCapture" />: the tiles it draws and how many equal the engine's byte. Every
    ///     drawn tile must lie in the captured rows.
    /// </summary>
    private static (int Drawn, int Equal) Score(List<DaggerfallRmbBlock> blocks, List<byte[]> capture,
        Func<int, int> cellOf)
    {
        int drawn = 0, equal = 0;
        for (var column = 0; column < blocks.Count; column++)
        {
            for (var vertex = 0; vertex < DaggerfallRmbSceneGround.Cells; vertex++)
            {
                var cell = cellOf(vertex);
                if (cell < 0)
                {
                    continue;
                }

                var tile = blocks[column].GroundTiles[cell].Raw;
                if (!DaggerfallRmbSceneGround.IsDrawn(tile))
                {
                    continue;
                }

                var row = vertex / DaggerfallRmbBlock.TilesPerSide;
                Assert.InRange(row, CapturedFirstRow, DaggerfallRmbBlock.TilesPerSide - 1);
                drawn++;
                var captured = capture[column][(row - CapturedFirstRow) * DaggerfallRmbBlock.TilesPerSide +
                                               vertex % DaggerfallRmbBlock.TilesPerSide];
                equal += captured == tile ? 1 : 0;
            }
        }

        return (drawn, equal);
    }

    /// <summary>
    ///     The (row, column, record) of every quad of a block document's ground mesh, in order: the row and column off the
    ///     quad's north-west corner (its first vertex, document (65,536 column, 0, 256 + 65,536 row)), the record off its
    ///     primitive's name (<c>TEXTURE.nnn#record</c>).
    /// </summary>
    private static List<(int Row, int Column, int Record)> GroundTiles(ModelDocument model)
    {
        var root = Assert.Single(model.Nodes,
            static node => node.Name == DaggerfallRmbSceneGround.PlacementIdentity);
        var node = model.Nodes[Assert.Single(root.Children)];
        Assert.Equal(DaggerfallRmbSceneGround.NodeSuffix, node.Name);
        var tiles = new List<(int Row, int Column, int Record)>();
        foreach (var primitive in model.Meshes[node.MeshIndex!.Value].Primitives)
        {
            var record = int.Parse(primitive.Name.AsSpan(primitive.Name.IndexOf('#', StringComparison.Ordinal) + 1),
                CultureInfo.InvariantCulture);
            for (var index = 0; index < primitive.Vertices.Count; index += 4)
            {
                var corner = primitive.Vertices[index].Position;
                tiles.Add(((int)((corner.Z - 256) / 65536), (int)(corner.X / 65536), record));
            }
        }

        tiles.Sort();
        return tiles;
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

    /// <summary>
    ///     A map layer by identity: the game automap layer (<see cref="DaggerfallExteriorAutomapRetailTests" />) sits between
    ///     the diagnostic automap and the blocks when PAL.RAW is read, so positions are not fixed.
    /// </summary>
    private static MapLayer Layer(IReadOnlyList<MapLayer> layers, string id)
    {
        return Assert.Single(layers, candidate => candidate.Id == id);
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
