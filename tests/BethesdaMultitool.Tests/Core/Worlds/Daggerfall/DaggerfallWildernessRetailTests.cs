using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The Daggerfall wilderness against FALL.EXE on the retail install (Bucket B): every map row of the golden table
///     <c>Resources/Daggerfall/df-wilderness-golden-v1.tsv</c> (FALL.EXE 1.07's own terrain code under the verifier's
///     unicorn rig; the design's receipts d01, d06 and d07, copied verbatim since TestOutput is not durable), its height
///     queries, the MAPTABLE search, WOODS.WLD's threshold block and byte map, REGFLAT.BIN, the plateaus against the
///     locations' footprints, the quad-corner census of every location's content (review WR-08), Holham's whole wilderness
///     after the city stamp (review WR-10) and the world composition of the largest cases.
/// </summary>
/// <remarks>
///     <para>
///         The golden table is pinned by its rows, not its file hash (review WR-15: it is committed LF and may check out
///         CRLF): 20 map rows (16 retail, 4 synthetic), 50 query rows (36 retail) and the fixture row, whose digests are
///         the synthetic fixture's (<see cref="DaggerfallTerrainFixture" />). The P1_holham_region17 rows give slot 0's
///         sprites alone: their other sprite columns are empty.
///     </para>
///     <para>
///         Holham's stamp (package receipt <c>package-work/out/p01_stamp_and_quads.json</c>): sub_88551's arithmetic over
///         its 35 retail blocks on the d06 arrival state (the emulated state after the location pass) writes 4,359 tiles and
///         239 scenery bytes and clears 8,721, all into slot 0, none shifted; after it the heights (7413ed31...) and the wet
///         map are unchanged, the tiles are 031266bb..., the scenery 9e1c5c65..., and the drawn sprites per slot 3,114, 6,280,
///         6,305, 6,306 (22,005; slot 0 had 6,320 before the stamp). The stamp does not add to the pass's census: an RMB
///         scenery byte of 0xFF clears a vertex's sprite, a value below 33 replaces it.
///     </para>
///     <para>
///         The quad-corner census (receipt p01): FALL.EXE queries the height at a misc model's or flat's own position and
///         at a sub-block's slot (RE-31); over the 15,251 locations, 576,711 misc flats, 251,759 misc models and 444,250
///         sub-block slots (534,043 models and flats) lie on a quad whose four corners are plateau vertices, none in the
///         rectangle's last column or row and none outside it, so placing each block at the plateau's level is FALL.EXE's
///         height for all of them (A4).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallWildernessRetailTests
{
    private const string Holham = "daggerfall/location/17/684/wilderness";
    private const string DaggerfallCity = "daggerfall/location/17/1231/wilderness";

    /// <summary>
    ///     The golden table holds the design's rows: 20 map rows, 50 query rows, one fixture row whose digests and bytes are
    ///     the synthetic fixture's; the synthetic map rows carry the synthetic arrivals' FALL.EXE values, and the
    ///     P1_holham_region17 rows slot 0's sprites alone.
    /// </summary>
    [Fact]
    public void GoldenTable_HoldsTheDesignsRows()
    {
        var golden = Golden();

        Assert.Equal(20, golden.Maps.Count);
        Assert.Equal(16, golden.Maps.Count(static row => row.Set == "retail"));
        Assert.Equal(50, golden.Queries.Count);
        Assert.Equal(36, golden.Queries.Count(static row => row.Set == "retail"));
        Assert.Equal([DaggerfallTerrainFixture.WoodsSha256, DaggerfallTerrainFixture.RegFlatSha256,
            DaggerfallTerrainFixture.MapTableSha256, DaggerfallTerrainFixture.MapTableHex], golden.Fixture[3..7]);
        var synthetic = golden.Maps.Single(static row => row.Name == "S-B_arrive_SE_101_201" && row.Stage == "pass");
        Assert.Equal("352020f8f13cc2b1c8eec4c061470eb26654773102b32c76fea194e69c8ee1d4", synthetic.Scenery);
        Assert.Equal(new int?[] { 6299, 2920, 6283, 4118 }, synthetic.Sprites);
        Assert.Equal(new int?[] { 6320, null, null, null },
            golden.Maps.Single(static row => row.Name == "P1_holham_region17" && row.Stage == "pass").Sprites);
        Assert.Equal(new int?[] { 0, null, null, null },
            golden.Maps.Single(static row => row.Name == "P1_holham_region17" && row.Stage == "load").Sprites);
    }

    /// <summary>
    ///     ⚑ B-1 to B-4: every retail map row equals BMT's build: the four maps after the full reload and after the location
    ///     pass, the draws, the final generator state, the sprites per slot (none after the reload: the scenery pass places
    ///     them) and the climate's sets at the row's moment. The region table is empty ("none"), region 17's (Holham,
    ///     plateau slot 0 at column 14, row 30, 104 x 72, level 44) or region 0's ((613, 382): plateau slot 1 at column 54,
    ///     row 54, 24 x 24, level 46); the arrival at (127, 185) changes slot 0's tiles and scenery but not its heights (V-4:
    ///     5,855 tiles and 5,479 scenery bytes of 16,384 equal). B-5: the height query equals FALL.EXE's sub_14B45B at the 36
    ///     retail query rows (the P1_holham_flattened rows on Holham's arrival).
    /// </summary>
    [Fact]
    public void RetailRows_MatchFallExe()
    {
        var install = Install();
        var golden = Golden();
        var runs = new Dictionary<string, Run>(StringComparer.Ordinal);
        foreach (var group in golden.Maps.Where(static row => row.Set == "retail").GroupBy(static row => row.Name))
        {
            var load = group.Single(static row => row.Stage == "load");
            var pass = group.Single(static row => row.Stage == "pass");
            var climate = DaggerfallRmbClimate.AtMoment(load.Climate, load.Clock, load.Weather);
            Assert.Equal((load.Ground, load.Nature), (climate.GroundArchive, climate.NatureArchive));
            IReadOnlyList<DaggerfallLocation> table = load.MapTable == "none"
                ? []
                : install.Maps.Regions[int.Parse(load.MapTable, CultureInfo.InvariantCulture)].Locations;
            var run = Arrive(install.Woods, load.Column, load.Row, table,
                install.RegFlat.NatureTable(DaggerfallTextureVariants.ClimateIndex(load.Climate)));
            runs.Add(group.Key, run);

            Assert.Equal((load.Heights, load.Scenery, load.Tiles, load.Wet), run.Load);
            Assert.Equal((pass.Heights, pass.Scenery, pass.Tiles, pass.Wet),
                DaggerfallTerrainBuilderTests.Digests(run.Maps));
            Assert.Equal((load.LoadDraws, load.PassDraws, load.FinalState), (run.LoadDraws, run.PassDraws, run.FinalState));
            AssertSprites(group.Key + " load", load.Sprites, run.LoadSprites);
            AssertSprites(group.Key + " pass", pass.Sprites, DaggerfallTerrainBuilderTests.SpriteCells(run.Maps));
        }

        var holham = Assert.IsType<DaggerfallTerrainPlateau>(runs["P1_holham_region17"].Passes[0].Plateau);
        Assert.Equal((14, 30, 104, 72, 44), (holham.Column, holham.Row, holham.Width, holham.Height, holham.Level));
        var odd = Assert.Single(runs["L613_382_region0"].Passes, static pass => pass.Plateau is not null).Plateau!;
        Assert.Equal((1, 54, 54, 24, 24, 46), (odd.Slot, odd.Column, odd.Row, odd.Width, odd.Height, odd.Level));
        var nw = runs["P1_holham"].Maps;
        var se = runs["P1_block_arrive_127_185"].Maps;
        Assert.Equal((16_384, 5_855, 5_479), (EqualCells(nw, se, DaggerfallTerrainMaps.Heights),
            EqualCells(nw, se, DaggerfallTerrainMaps.Tiles), EqualCells(nw, se, DaggerfallTerrainMaps.Scenery)));

        var queries = 0;
        foreach (var query in golden.Queries.Where(static row => row.Set == "retail"))
        {
            var state = query.Name == "P1_holham_flattened" ? runs["P1_holham_region17"] : runs[query.Name];
            Assert.Equal(query.Y, DaggerfallTerrainQuery.EngineY(state.Maps, query.X, query.Z));
            queries++;
        }

        Assert.Equal(36, queries);
    }

    /// <summary>
    ///     B-6: the 62 region tables are strictly ascending by key and sub_8649F finds each of the 15,251 locations at its own
    ///     pixel without reading past its table.
    /// </summary>
    [Fact]
    public void MapTableSearch_FindsEveryLocation()
    {
        var maps = Install().Maps;
        var found = 0;
        foreach (var region in maps.Regions)
        {
            var table = region.Locations;
            for (var i = 1; i < table.Count; i++)
            {
                Assert.True((uint)table[i].WorldPixelId > (uint)table[i - 1].WorldPixelId, region.Name);
            }

            foreach (var location in table)
            {
                Assert.Same(location, DaggerfallTerrainLocations.Find(table, location.WorldPixelId, out var past));
                Assert.False(past);
                found++;
            }
        }

        Assert.Equal(15_251, found);
    }

    /// <summary>
    ///     B-7 and B-8: WOODS.WLD's threshold block at 2,000,144 (SHA-256 e0e8e88f...), sets 0 to 2, and its byte map equal
    ///     to each record's first grid byte on 499,999 pixels (all but (470, 355)); REGFLAT.BIN's nine nature archives and
    ///     densities, each archive the climate's dry nature set (<see cref="DaggerfallRmbClimate.NatureArchive" />).
    /// </summary>
    [Fact]
    public void WoodsAndRegFlat_AreTheRetailFiles()
    {
        var install = Install();
        var bytes = File.ReadAllBytes(Path.Combine(install.Arena2, "WOODS.WLD"));
        Assert.Equal("e0e8e88f469e23e5097bceae42cdf285b665b1f89276e8df7c610f778bc3e99f",
            DaggerfallTerrainFixture.Sha256(bytes.AsSpan(DaggerfallWoodsFile.RetailThresholdTableOffset, 0x400)));
        Assert.Equal(new DaggerfallTerrainThresholds(3, 15, 75, 110), install.Woods.ThresholdSet(0));
        Assert.Equal(new DaggerfallTerrainThresholds(3, 20, 90, 110), install.Woods.ThresholdSet(1));
        Assert.Equal(new DaggerfallTerrainThresholds(3, 10, 20, 60), install.Woods.ThresholdSet(2));
        var differing = new List<int>();
        var heightMap = install.Woods.HeightMap.Span;
        for (var pixel = 0; pixel < DaggerfallWoodsFile.RetailPixelCount; pixel++)
        {
            if (heightMap[pixel] != install.Woods.ReadRecord(pixel).Grid.Span[0])
            {
                differing.Add(pixel);
            }
        }

        Assert.Equal([DaggerfallWoodsFile.PixelIndex(470, 355)], differing);

        var regFlat = File.ReadAllBytes(Path.Combine(install.Arena2, DaggerfallRegFlatFile.FileName));
        Assert.Equal("181706bd510aee7b99494e8eda26fcaae74b45204e167f522ab9aeeccb4addaa",
            DaggerfallTerrainFixture.Sha256(regFlat));
        Assert.Equal([503, 503, 510, 500, 502, 501, 504, 504, 508],
            Enumerable.Range(0, 9).Select(index => (int)install.RegFlat.NatureArchive(index)));
        Assert.Equal([5, 5, 99, 70, 70, 40, 50, 50, 40],
            Enumerable.Range(0, 9).Select(index => (int)install.RegFlat.StoredDensity(index)));
        foreach (var climate in Enumerable.Range(224, 9))
        {
            Assert.Equal(new DaggerfallRmbClimate(climate, DaggerfallRmbGroundVariant.Dry).NatureArchive,
                install.RegFlat.NatureArchive(DaggerfallTextureVariants.ClimateIndex(climate)));
        }
    }

    /// <summary>
    ///     ⚑ B-9 (claim heights-17; the verifier's <c>verify/out/v21b_footprint.txt</c>): sub_88281's rectangle
    ///     (<see cref="DaggerfallTerrainLocations.Rectangle" />) against each location's block footprint (header X and Z,
    ///     grid bytes 103 and 104), the footprint's first row the tile boundary (128 - ((Z_n &amp; 0x7FFF) &gt;&gt; 8)) mod 128
    ///     of its north edge Z_n = Z + 4,096 h (the record's +1 in Z's low byte, as in sub_88281's own rows): every
    ///     non-city's plateau reaches (2, 2, 6, 6) tiles beyond its footprint (west, north, east, south; 14,841), every
    ///     city's lies inside it, (6, 6, 2, 2) on 310 and 4 more on the east or south on the 100 clamped (53, 44 and 3), so
    ///     672,708 of the 4,385,024 city footprint cells keep their generated heights (15.3%), and 5,742,272 non-city
    ///     plateau cells lie outside their footprints. ⚠ Near miss (the verifier's v21): the first row taken as
    ///     ((0x8000 - (Z_n &amp; 0x7FFF)) &amp; 0x7FFF) &gt;&gt; 8 carries the +1 into the subtraction and gives the
    ///     non-cities (2, 1, 6, 7) and 1,171,376 city cells outside (26.7%).
    /// </summary>
    [Fact]
    public void PlateauFootprints_FollowTheMapTable()
    {
        var maps = Install().Maps;
        var margins = new Dictionary<(bool City, int West, int North, int East, int South, bool Clamped), int>();
        long cityCells = 0, cityKept = 0, nonCityBeyond = 0, nearMissKept = 0;
        var nearMissNonCity = 0;
        foreach (var location in maps.Regions.SelectMany(static region => region.Locations))
        {
            var (variant, column, row, width, height) = DaggerfallTerrainLocations.Rectangle(location);
            var clamped = width < 16 * (location.MapTableWidthNibble - variant) + 8 ||
                          height < 16 * (location.MapTableHeightNibble - variant) + 8;
            var footColumn = (location.WorldX & 0x7FFF) >> 8;
            var north = location.WorldY + 4096 * location.GridHeight;
            var footRow = (128 - ((north & 0x7FFF) >> 8)) % 128;
            var nearMissRow = ((0x8000 - (north & 0x7FFF)) & 0x7FFF) >> 8;
            var footWidth = 16 * location.GridWidth;
            var footHeight = 16 * location.GridHeight;
            var city = location.LocationType == DaggerfallLocationType.TownCity;
            (bool City, int West, int North, int East, int South, bool Clamped) key = (city, footColumn - column,
                footRow - row, column + width - (footColumn + footWidth),
                row + height - (footRow + footHeight), clamped);
            margins[key] = margins.GetValueOrDefault(key) + 1;
            var inside = Overlap(column, row, width, height, footColumn, footRow, footWidth, footHeight);
            if (city)
            {
                cityCells += footWidth * footHeight;
                cityKept += footWidth * footHeight - inside;
                nearMissKept += footWidth * footHeight -
                                Overlap(column, row, width, height, footColumn, nearMissRow, footWidth, footHeight);
            }
            else
            {
                nonCityBeyond += width * height - inside;
                if ((footColumn - column, nearMissRow - row, column + width - (footColumn + footWidth),
                        row + height - (nearMissRow + footHeight)) == (2, 1, 6, 7))
                {
                    nearMissNonCity++;
                }
            }
        }

        Assert.Equal(5, margins.Count);
        Assert.Equal(14_841, margins[(false, 2, 2, 6, 6, false)]);
        Assert.Equal(310, margins[(true, -6, -6, -2, -2, false)]);
        Assert.Equal(53, margins[(true, -6, -6, -4, -2, true)]);
        Assert.Equal(44, margins[(true, -6, -6, -2, -4, true)]);
        Assert.Equal(3, margins[(true, -6, -6, -4, -4, true)]);
        Assert.Equal((4_385_024L, 672_708L, 5_742_272L), (cityCells, cityKept, nonCityBeyond));
        Assert.Equal((14_841, 1_171_376L), (nearMissNonCity, nearMissKept));
    }

    /// <summary>
    ///     ⚑ B-10 (review WR-08): every point FALL.EXE queries the height at for a location's content (a misc model's or
    ///     flat's position, a sub-block's slot) lies on a quad whose four corners are vertices of the location's flattened
    ///     rectangle: 576,711 misc flats, 251,759 misc models and 444,250 sub-block slots, none off it. ⚠ Near miss: the
    ///     rectangle alone (the RE-31 investigator's census) cannot see a point in its last column or row.
    /// </summary>
    [Fact]
    public void CityContent_StandsOnWholePlateauQuads()
    {
        var install = Install();
        var directory = DaggerfallRmbBlockDirectory.Open(install.Blocks);
        var blocks = DaggerfallBlocksFile.Open(install.Blocks);
        var parsed = new Dictionary<string, DaggerfallRmbBlock>(StringComparer.OrdinalIgnoreCase);
        long flats = 0, models = 0, slots = 0;
        var off = new List<string>();
        foreach (var location in install.Maps.Regions.SelectMany(static region => region.Locations))
        {
            var layout = DaggerfallExteriorLayout.Create(location, directory);
            var (variant, column, row, width, height) = DaggerfallTerrainLocations.Rectangle(location);
            var pixel = location.WorldPixelId;
            var plateau = new DaggerfallTerrainPlateau(DaggerfallTerrainMaps.SlotOf(pixel % 1000, pixel / 1000), location,
                variant, column, row, width, height, 1);
            foreach (var slot in layout.Slots.Where(static slot => slot.IsResolved))
            {
                if (!parsed.TryGetValue(slot.EntryName!, out var block))
                {
                    block = blocks.ParseRmb(blocks.IndexOf(slot.EntryName!));
                    parsed.Add(slot.EntryName!, block);
                }

                var (x0, z0) = layout.BlockOrigin(slot.Column, slot.Row);
                foreach (var sub in block.SubRecords.Where(static sub => sub.Exterior.Models.Count + sub.Exterior.Flats.Count > 0))
                {
                    slots++;
                    Check(plateau, x0 + sub.XPos, z0 - sub.ZPos, location, off);
                }

                foreach (var model in block.Misc3dObjects)
                {
                    models++;
                    Check(plateau, x0 + model.XPos, z0 + model.ZPos, location, off);
                }

                foreach (var flat in block.MiscFlats.Where(static flat => flat.TextureBits is not (0 or 0xFFFF)))
                {
                    flats++;
                    Check(plateau, x0 + flat.XPos, z0 + flat.ZPos, location, off);
                }
            }
        }

        Assert.Equal((576_711L, 251_759L, 444_250L), (flats, models, slots));
        Assert.Empty(off);
    }

    /// <summary>
    ///     ⚑ B-11 (review WR-10): Holham's wilderness as the world source builds it: the arrival state of d06 (region 17's
    ///     table, climate 231 at the default moment: winter, sets 303 / 505), then sub_88551's stamp of its 35 blocks, which
    ///     gives the receipt's maps and sprites; the scene places the ground, 16 chunks holding those 22,005 sprites, and
    ///     the 35 blocks at the plateau's 680 block units (256 x 680 up in the document); the start's feet on the height
    ///     query. Receipt p01 counts drawn scenery bytes (1 &lt;= s &gt;&gt; 2 &lt;= 33), so the chunks hold that count only when
    ///     every nature record resolves in TEXTURE.505: the test first asserts no sprite is unresolved (naming any that is),
    ///     then pins the resolved sprites and the chunk nodes (review PB-04). ⚠ Near miss: the pass's maps without the stamp
    ///     (scenery 52e525bd..., tiles 1a25b79d..., slot 0's sprites 6,320), or a stamp that adds its scenery to the pass's.
    /// </summary>
    [Fact]
    public async Task Holham_IsTheStampedArrival()
    {
        var install = Install();
        await using var source = DaggerfallWorldSource.Open(install.Arena2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var scene = await source.LoadWildernessSceneAsync(Assert.Single(catalog.Entries, static entry => entry.Id == Holham),
            token);

        Assert.NotNull(scene);
        var level = scene.Level;
        Assert.Equal("Holham", level.Location.Name);
        Assert.Equal("231-winter", level.Climate.Token);
        Assert.Equal((303, 505), (level.Climate.GroundArchive, level.Climate.NatureArchive));
        Assert.Equal(("7413ed3184a9d757b10dd1c8312c20853095da1653d9578ea6847f63eb18d611",
                "9e1c5c65f2c29e3f88e52770b354f449b59617797ad0f18cbf5c4a6b0e29a4f4",
                "031266bb9043c3d6d43b97b9cf45b40c0fd560f0897ad9d1763c400ede6236ac",
                "de2f256064a0af797747c2b97505dc0b9f3df0de4f489eac731c23ae9ca9cc31"),
            DaggerfallTerrainBuilderTests.Digests(level.Maps));
        var stamps = level.Arrival.StampCounts;
        Assert.Equal(35, stamps.Count);
        Assert.All(stamps, static stamp => Assert.Equal((0, false), (stamp.Slot, stamp.Shifted)));
        Assert.Equal((4_359, 239, 8_721), (stamps.Sum(static stamp => stamp.Tiles), stamps.Sum(static stamp => stamp.Scenery),
            stamps.Sum(static stamp => stamp.Cleared)));
        Assert.Equal([3114, 6280, 6305, 6306], DaggerfallTerrainBuilderTests.SpriteCells(level.Maps));
        var plateau = Assert.IsType<DaggerfallTerrainPlateau>(level.Plateau);
        Assert.Equal((44, 680), (plateau.Level, plateau.LevelUnits));
        Assert.Equal(35, level.CityBlocks.Count);
        Assert.All(level.CityBlocks, static block => Assert.Equal((680, true), (block.GroundUnits, block.OnPlateau)));
        Assert.All(level.CityBlocks, static block => Assert.Equal(680f * 256f, block.Transform.Translation.Y));
        Assert.Equal(1 + DaggerfallWildernessScenery.ChunkCount + 35, scene.Document.Instances.Count);
        Assert.Equal(level.HeightAt(level.Start.X, level.Start.Z), level.Start.Feet);

        var sprites = 0;
        foreach (var instance in scene.Document.Instances.Skip(1).Take(DaggerfallWildernessScenery.ChunkCount))
        {
            var chunk = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);
            Assert.NotNull(chunk);
            sprites += chunk.Nodes.Count - 1;
        }

        var scenery = Assert.IsType<DaggerfallWildernessSceneryResult>(level.Scenery);
        Assert.True(scenery.Unresolved.Count == 0,
            "unresolved nature sprites: " + string.Join("; ", scenery.Unresolved));
        Assert.Equal(22_005, scenery.SpritesPerChunk.Sum());
        Assert.Equal(22_005, sprites);
    }

    /// <summary>
    ///     ⚑ B-12 (design 3.7): the largest retail cases, Daggerfall city (64 blocks, the most of any location) and Holham
    ///     (a density-50 block: REGFLAT record 7's nature table), compose as the 3D view composes them (every model lowered
    ///     by the world view's policy, <see cref="WorldTopDown.Lower" />, the default layer sets turned off, then one
    ///     <see cref="ModelSceneComposer" /> composition of every instance at its transform): each scenery chunk holds fewer
    ///     than 4,096 nodes and the composition is admitted under the composer's 65,536 rows. ⚠ The near miss (the flats
    ///     composed one placement each, about four rows a flat) is the synthetic
    ///     <c>DaggerfallWildernessDocumentsTests.RowsStayUnderTheBudget</c>'s.
    /// </summary>
    /// <param name="entryId">The wilderness entry.</param>
    /// <param name="blocks">Its resolved city blocks.</param>
    [Theory]
    [InlineData(DaggerfallCity, 64)]
    [InlineData(Holham, 35)]
    public async Task Composition_StaysUnderTheBudgets(string entryId, int blocks)
    {
        var install = Install();
        await using var source = DaggerfallWorldSource.Open(install.Arena2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Assert.Single(catalog.Entries, candidate => candidate.Id == entryId);

        var scene = await source.LoadWildernessSceneAsync(entry, token);

        Assert.NotNull(scene);
        Assert.Equal(50, Math.Min(50, (int)scene.Level.StoredDensity));
        var document = scene.Document;
        Assert.Equal(1 + DaggerfallWildernessScenery.ChunkCount + blocks, document.Instances.Count);
        var hidden = new HashSet<string>(DaggerfallWorldDocumentSource.HiddenLayerSets, StringComparer.Ordinal);
        var lowered = new Dictionary<string, ModelDocument>(StringComparer.Ordinal);
        var placements = new List<ModelScenePlacement>(document.Instances.Count);
        for (var index = 0; index < document.Instances.Count; index++)
        {
            var instance = document.Instances[index];
            if (!lowered.TryGetValue(instance.ModelKey, out var model))
            {
                var loaded = await document.Content!.LoadModelAsync(instance.ModelKey, token);
                Assert.NotNull(loaded);
                if (index is > 0 and <= DaggerfallWildernessScenery.ChunkCount)
                {
                    Assert.InRange(loaded.Nodes.Count, 1, ModelSceneComposer.MaximumPlacements - 1);
                }

                model = WorldTopDown.Lower(loaded, instance.ModelKey, hidden, token);
                lowered.Add(instance.ModelKey, model);
            }

            placements.Add(new ModelScenePlacement(
                string.Create(CultureInfo.InvariantCulture, $"{instance.Id:X16}#{index}"), model, instance.Transform));
        }

        var composition = ModelSceneComposer.Compose(entry.Label, placements, document.Units, null, entry.Id, token);

        Assert.Equal(document.Instances.Count, composition.Placements.Count);
    }

    private static void AssertSprites(string row, int?[] expected, int[] actual)
    {
        Assert.Equal(DaggerfallTerrainMaps.Slots, expected.Length);
        for (var slot = 0; slot < expected.Length; slot++)
        {
            if (expected[slot] is { } count)
            {
                Assert.True(count == actual[slot],
                    string.Create(CultureInfo.InvariantCulture, $"{row} slot {slot}: FALL.EXE {count}, BMT {actual[slot]}"));
            }
        }
    }

    private static long Overlap(int column, int row, int width, int height, int otherColumn, int otherRow, int otherWidth,
        int otherHeight)
    {
        var columns = Math.Max(0, Math.Min(column + width, otherColumn + otherWidth) - Math.Max(column, otherColumn));
        var rows = Math.Max(0, Math.Min(row + height, otherRow + otherHeight) - Math.Max(row, otherRow));
        return (long)columns * rows;
    }

    private static void Check(DaggerfallTerrainPlateau plateau, long x, long z, DaggerfallLocation location,
        List<string> off)
    {
        var mapRow = (int)(((DaggerfallTerrainTables.Ztop - z) >> 8) & 0xFF);
        var mapColumn = (int)((x >> 8) & 0xFF);
        if (!plateau.HoldsQuad(mapRow, mapColumn) && off.Count < 20)
        {
            off.Add(string.Create(CultureInfo.InvariantCulture,
                $"{location.Name}: engine ({x}, {z}), cell ({mapRow}, {mapColumn})"));
        }
    }

    private static int EqualCells(DaggerfallTerrainMaps a, DaggerfallTerrainMaps b, int map)
    {
        var count = 0;
        for (var row = 0; row < DaggerfallTerrainMaps.QuadrantSide; row++)
        {
            for (var column = 0; column < DaggerfallTerrainMaps.QuadrantSide; column++)
            {
                var offset = map + (row << 8) + column;
                if (a.Memory[offset] == b.Memory[offset])
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static Run Arrive(DaggerfallWoodsFile woods, int column, int row, IReadOnlyList<DaggerfallLocation> table,
        byte[] nature)
    {
        var maps = DaggerfallTerrainMaps.Fresh();
        var random = new DaggerfallTerrainRandom(1);
        var order = DaggerfallTerrainBuilder.FullReload(maps, woods, column, row, random,
            TestContext.Current.CancellationToken);
        var load = DaggerfallTerrainBuilderTests.Digests(maps);
        var loadSprites = DaggerfallTerrainBuilderTests.SpriteCells(maps);
        var loadDraws = random.Calls;
        Array.Clear(maps.Marks);
        var passes = DaggerfallTerrainLocations.LocationPass(maps, table, nature,
            woods.ThresholdSet(order.Last.ThresholdSetIndex), random);
        return new Run(load, loadSprites, loadDraws, maps, random.Calls - loadDraws, random.State, passes);
    }

    private static RetailInstall Install()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        foreach (var name in new[] { "MAPS.BSA", "WOODS.WLD", DaggerfallRegFlatFile.FileName, DaggerfallBlocksFile.FileName })
        {
            Assert.SkipWhen(!File.Exists(Path.Combine(arena2, name)), RealAssetPaths.SkipMessage(name));
        }

        return new RetailInstall(arena2,
            DaggerfallMapsFile.Open(ArchiveReader.Opener, Path.Combine(arena2, "MAPS.BSA")),
            DaggerfallWoodsFile.Parse(File.ReadAllBytes(Path.Combine(arena2, "WOODS.WLD")), "WOODS.WLD"),
            DaggerfallRegFlatFile.Parse(File.ReadAllBytes(Path.Combine(arena2, DaggerfallRegFlatFile.FileName)),
                DaggerfallRegFlatFile.FileName),
            Path.Combine(arena2, DaggerfallBlocksFile.FileName));
    }

    private static GoldenTable Golden()
    {
        var path = Path.Combine(SourceContract.RepoRoot, "tests", "BethesdaMultitool.Tests", "Resources", "Daggerfall",
            "df-wilderness-golden-v1.tsv");
        Assert.True(File.Exists(path), $"the golden table is missing: {path}");
        var culture = CultureInfo.InvariantCulture;
        var maps = new List<MapRow>();
        var queries = new List<QueryRow>();
        string[]? fixture = null;
        foreach (var line in File.ReadLines(path))
        {
            var fields = line.Split('\t');
            switch (fields[0])
            {
                case "map":
                    Assert.Equal(23, fields.Length);
                    maps.Add(new MapRow(fields[1], fields[2], int.Parse(fields[3], culture), int.Parse(fields[4], culture),
                        fields[5], int.Parse(fields[6], culture), uint.Parse(fields[7], culture),
                        byte.Parse(fields[8], culture), int.Parse(fields[9], culture), int.Parse(fields[10], culture),
                        long.Parse(fields[11], culture), long.Parse(fields[12], culture), uint.Parse(fields[13], culture),
                        fields[14], fields[15], fields[16], fields[17], fields[18],
                        fields[19..23].Select(field => field.Length == 0 ? (int?)null : int.Parse(field, culture))
                            .ToArray()));
                    break;
                case "query":
                    Assert.Equal(6, fields.Length);
                    queries.Add(new QueryRow(fields[1], fields[2], int.Parse(fields[3], culture),
                        int.Parse(fields[4], culture), int.Parse(fields[5], culture)));
                    break;
                case "fixture":
                    fixture = fields;
                    break;
            }
        }

        Assert.NotNull(fixture);
        return new GoldenTable(maps, queries, fixture);
    }

    private sealed record Run(
        (string Heights, string Scenery, string Tiles, string Wet) Load,
        int[] LoadSprites,
        long LoadDraws,
        DaggerfallTerrainMaps Maps,
        long PassDraws,
        uint FinalState,
        IReadOnlyList<DaggerfallTerrainSlotPass> Passes);

    private sealed record RetailInstall(
        string Arena2,
        DaggerfallMapsFile Maps,
        DaggerfallWoodsFile Woods,
        DaggerfallRegFlatFile RegFlat,
        string Blocks);

    private sealed record GoldenTable(IReadOnlyList<MapRow> Maps, IReadOnlyList<QueryRow> Queries, string[] Fixture);

    private sealed record MapRow(
        string Name,
        string Set,
        int Column,
        int Row,
        string MapTable,
        int Climate,
        uint Clock,
        byte Weather,
        int Ground,
        int Nature,
        long LoadDraws,
        long PassDraws,
        uint FinalState,
        string Stage,
        string Heights,
        string Scenery,
        string Tiles,
        string Wet,
        int?[] Sprites);

    private sealed record QueryRow(string Name, string Set, int X, int Z, int Y);
}
