using System.Collections.Immutable;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of <see cref="TravelsObjectGenerator" /> and
///     <see cref="TravelsWorldObjects" /> on the retail JARs, their three tables read by BMT's parse, against known
///     answers.
/// </summary>
/// <remarks>
///     <para>
///         <b>Provenance.</b> MOD: the Dawnstar mirror of S3-objects-dawnstar, whose 540 monster records, 180 chest
///         records, grid digests, next draws and counters equal the game's own generator run, made with a stand-in for
///         its one-line random helper (TRAVELS-3D/spec/README.md lines 24, 30). MOS: the Stormhold mirror of
///         S3-objects-stormhold; only its 48 item draws of chests 1 to 4 (12 maps) and map 2's chest cells (14, 27) and
///         (24, 29) equal the running game (README line 37; emulator/COMPARE-MAP.md sections 1, 2); its monster bytes,
///         chest 0, lock bytes, serials and grid digests are the mirror's, a known answer of the specification, not of
///         the game. TRAVELS-3D/mirror/out-objects-dawnstar.raw.txt (MOD) and out-objects-stormhold.raw.txt (MOS),
///         2026-11-15.
///     </para>
///     <para>
///         <b>Marks.</b> Each assertion is marked [game] or [spec]: every Dawnstar value is [game] (with the stand-in
///         limit); of Stormhold's, the 48 values and the two chest cells (14, 27) and (24, 29) are [game], everything
///         else [spec].
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsObjectRetailTests
{
    /// <summary>
    ///     The SHA-256 of every Dawnstar record, maps 2 to 37 in id order, per map its monster records sorted by x then
    ///     y, then its chest records sorted by x then y. Filled by the main session's script from MOD (see PACKAGE.md
    ///     section 5, "Values the main session filled by script").
    /// </summary>
    /// <remarks>
    ///     Recipe: take every line of out-objects-dawnstar.raw.txt that starts with "monster key=" or "chest key=", in
    ///     file order; from each, the text after "bytes=" to the end of the line with its spaces removed, decoded as
    ///     hex (28 or 8 bytes); concatenate all of them; SHA-256; 64 lower-case hex characters.
    /// </remarks>
    private const string DawnstarRecordDigest = "5cca4803c5aabe0d798c0fda2a5c8390103a9fb453263f2bd27fb87d60ce50d8";

    /// <summary>
    ///     The SHA-256 of every Stormhold group-0 record, maps in the population order 2, 3, 4, 11, 12, 13, 20, 21, 22,
    ///     29, 30, 31, per map its monster records in creation order, then its chest records in creation order. Filled
    ///     by the main session's script from MOS (see PACKAGE.md section 5).
    /// </summary>
    /// <remarks>
    ///     Recipe: take every line of out-objects-stormhold.raw.txt that starts with "monster key=" or "chest key=", in
    ///     file order; from each, the hex digits after "bytes=" up to the next space or the end of the line, decoded
    ///     (28 or 8 bytes); concatenate all of them; SHA-256; 64 lower-case hex characters.
    /// </remarks>
    private const string StormholdRecordDigest = "e471cbd9c86d6c766fc24df6ae2577fdbceeb61bc253d5ebcdf473cffa61fc11";

    /// <summary>
    ///     Dawnstar's grid digests with the object bits, maps 2 to 37: the <c>grid_sha256=</c> lines of MOD, lines 2 +
    ///     25 x (id - 2) (2, 27, 52, ..., 877).
    /// </summary>
    private static readonly IReadOnlyList<string> DawnstarGridDigests =
    [
        "58b5f70301484b63d45170878a01496495d6602451d6263f9f6387cf5f27c283",
        "ecb369a69f2efd169cbf4c4f9e27a6595df2ac04247adf3019ac7ced44ef152b",
        "f214234a50dbc6c03aa84ebcd274072da13026d42ced6d0d5655a2b1f212130a",
        "0da8834e1aa28c8650df972039da11d70c8d12aa0990d1540654ae208a3d4bdc",
        "1e4c96573b6e9bb629655523c05fbe477c4044b98441abbf8e8e5b4c2cd5f988",
        "2efc6da3bb6dde2ee96607213b65ef8da3fc943d0368335dad1eb9adc3d75cdb",
        "a428f5e5cee6a59c47c02cdd6d152baf5af0c368dfd98a25bbd36f26aa962d72",
        "8cd349c5e80c82aab764a34806b67b4ed02daa5cbb3dcada4d67eb49369d4f9e",
        "a4cfaf680360282dd3d60d26ec4594607b6bdcf67aecf4d1e65bb809ea4c01d9",
        "d8e8324a592f15cce285e65983d4029eeefaf19d12549885282d97d7d0a7e0a3",
        "b7996e126b92e719c3157bbc0df8f666be6a8723889b4e66b0cd6a71efeca1c8",
        "bbbc11f9838adbf097a7fb17cd82ff74867cf5c970766616301e8d18fbb39fe2",
        "5f23f5caa4b8e00d55ba64043bd81fd510d25720088636578f74af038b73b29c",
        "d9381a49b7f7efac68178465450d601f7ac74752378f55eb2eed01491a7765b5",
        "203a8831351e1425bdb667d79a9661f52e6cbd27fd129d275881ec23ed8d432d",
        "7e729ab8c071e41d72195481e8a9357e1597bbbd7db86ac7ee723703984453ef",
        "5604237df0a3db06aab63f7540a0cb5ca4072fa9129195e2d6f1798eabf381c4",
        "838c5105261dc48c4376d3f6ff09386699cf28b85dcad12c5b36e277ab261d72",
        "46d91ebb1097cb8388037dd28d4e28fa4ec145e10250fb265030fa85cd946e20",
        "3debc29ecfbc8726ff29bac218af1662f36eb3c829c88c0fc59239b47668f78c",
        "35399fa2892cb87cfd23150562cfa8f20af47dd29e8a8435daae739fe9ac120c",
        "97fd36562171f21db3ff6cf2653df29815a79ecbb12c1ddd877d56d29926c3a4",
        "a3bf1e9ca4f56b7a2e70f0c3ea3b042418e8800db50b3d12ba47d7f280a8c405",
        "19354fe2f24d01e0a500e47f1f650264afe8701c6861e8e070ee077cfd37b136",
        "8f4e8b272e00f498e2ee496cba205e414e979e6a4b7ab8b31fc8fa875af2b5f1",
        "fa41057b4c6760fdabb51eb90922c28bddd1ab843a61f38c1acaa7521ab10583",
        "46d477a86c4858bd84e9a510b36cf4cca9ef637e8c32e1bb7b77a083aa17c67b",
        "16041af9ef2196c6b7cc274dafae30a1649a98e3485f626b1211eb98c5f815aa",
        "b5b8f978901fbaaefc130b2702df590d6938bb8ba405e0d704eeb7ab1c5e81e2",
        "13a68781ded65b9e8db5dce9ef03bde4f997ad05fe7d986ad82b84b2719f0bfc",
        "c7cc69a60f3f69a78530a1749d09ec3e2298da553553a77f5247d8cf792d9486",
        "92ce0f66ad51e3f902e9c2d90877aa9cbde0e9184ce65644658ce2e51b893e3d",
        "79a372d4ed9239a72c9841a7c95c828af747fa32d24246ee9a22a33f3f637393",
        "c2228e6e403186ab8ee327640a3a8a18a9548559431daac9d2666a42916cd1c1",
        "db4bdffe1e916744717d4d7aa3e47332abeca833bb51c3ec93f010402401c6c1",
        "f8b27eb42d0477ed53ef6bbbf7f98c7596373c1a8443d85626d9375693d1e8f8"
    ];

    /// <summary>Stormhold's group 0 in its population order (S3-objects-stormhold 1.4 table <c>x</c>, group 0).</summary>
    private static readonly int[] StormholdGroupZero = [2, 3, 4, 11, 12, 13, 20, 21, 22, 29, 30, 31];

    /// <summary>
    ///     Stormhold's grid digests with the object bits, group 0 in population order: the <c>grid_sha256=</c> lines of
    ///     MOS, lines 4, 34, 64, 94, 124, 154, 184, 214, 244, 274, 304, 334.
    /// </summary>
    private static readonly IReadOnlyList<string> StormholdGridDigests =
    [
        "b78dff925b2291a38b5cc6632fd7df595f2914fa89a24c5d6b9d539d925ac286",
        "fd94d42426af383feb0044c0bf8a6967322690bbbba667f4df5db9dfad5e76c1",
        "e8e5ed7cd6d75bcec7125bec3c7f0cd1434d1b3bdb4b3fec5480294f05eed4d2",
        "e3b4c0c75ad0245e37bad992c936b1e1fad840edb61b60155c904bf93320724b",
        "31a5eec6d677d4b4023965e2c33d34ac5cc7cfba74c2e41012d282611e1266c0",
        "e86ea46ceee0a0427d9eb269da97178a3a8779174bbe75fcacedf098d83a6381",
        "951b3a3714804d47de518ead4e5c750e912e0cdcdfc893c268eaabf73ae200ff",
        "75279ddcd1b52adc6e60a960baa607945181d148fbb5258dbd6167c72cd80a57",
        "4274d7be7007b887c4290e322ab6af56a9adfb998228c2709a6136946c945783",
        "4c87a282bbfc97fed116002c7b7c5dfb7b125c4e1ea989f332db18f880007519",
        "0f37cb815b0e2e1843acf15cca89d17a27796b326e10bc96d8b6c4824250ff29",
        "fc839651bd4c7d35229fc23053fc2ec8e200635a8baa4280ec80b2ff9c686724"
    ];

    /// <summary>
    ///     The 48 item draws Stormhold prints in a new game, chests 1 to 4 of the 12 group-0 maps in population order:
    ///     emulator/COMPARE-MAP.md lines 40-41, equal to the RES-SEQUENCE line of MOS, line 364.
    /// </summary>
    private static readonly int[] StormholdItemDraws =
    [
        90, 47, 97, 598, 89, 42, 87, 89, 98, 97, 97, 3, 32, 88, 22, 96, 88, 97, 96, 96, 91, 23, 42, 3158, 97, 97, 12,
        96, 42, 88, 47, 33, 1110, 23, 33, 97, 91, 97, 37, 2902, 38, 89, 43, 87, 5462, 8, 8, 23
    ];

    /// <summary>
    ///     Dawnstar's map 2, its walls generated from the JAR's own row and its Random continued into the objects: the
    ///     grid with the object bits, a monster, two chests, 58 draws and the next two draws equal MOD. [game]
    ///     Control: the objects started from a fresh Random(id x 8,000) instead of the one continued after the walls
    ///     give other records and another grid digest.
    /// </summary>
    [Fact]
    public void Dawnstar_Map2_EqualsTheGeneratorRun()
    {
        var (data, tables) = Read(true);
        var (objects, random) = PlaceMap2(TravelsWorldGame.Dawnstar, data, tables);

        // [game] MOD line 2.
        Assert.NotNull(objects.Grid);
        Assert.Equal("58b5f70301484b63d45170878a01496495d6602451d6263f9f6387cf5f27c283", objects.Grid.Sha256);

        // [game] MOD line 4.
        Assert.Equal(
            Hex("00 0f 02 23 04 1d 00 02 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00"),
            RecordAt(objects.Monsters.Select(static monster => (monster.X, monster.Y, monster.Bytes())), 4, 29));

        // [game] MOD lines 22 and 21.
        var chests = objects.Chests.Select(static chest => (chest.X, chest.Y, chest.Bytes())).ToList();
        Assert.Equal(Hex("11 18 00 81 25 00 04 00"), RecordAt(chests, 17, 24));
        Assert.Equal(Hex("0f 13 00 01 37 00 01 00"), RecordAt(chests, 15, 19));
        Assert.Equal(15, objects.Monsters.Length);
        Assert.Equal(5, objects.Chests.Length);
        Assert.Equal(58, objects.Provenance.DrawCount);

        // [game] MOD line 25: next_draws=-1696688389,-1452587644.
        Assert.Equal(-1696688389, random.NextInt());
        Assert.Equal(-1452587644, random.NextInt());
    }

    /// <summary>
    ///     Dawnstar's whole world: every map's grid with the object bits (MOD), 15 monsters, 5 chests and 58 draws; the
    ///     counters after map 37 (MOD lines 901, 902); the champions' cells (MOD lines 903 to 910); every record (the
    ///     record digest, filled from MOD); the walls equal <see cref="TravelsWallGeneratorRetailTests" />'s digests.
    ///     [game]
    /// </summary>
    [Fact]
    public void Dawnstar_EveryMap_EqualsTheGeneratorRun()
    {
        var token = TestContext.Current.CancellationToken;
        var (data, tables) = Read(true);
        Assert.NotNull(data.Graph);
        var interiors = TravelsWorldInteriors.Build(TravelsWorldGame.Dawnstar, data.Graph, token);
        var world = TravelsWorldObjects.Build(TravelsWorldGame.Dawnstar, data.Graph, interiors, tables, token);

        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var id = 2; id <= 37; id++)
        {
            Assert.NotNull(interiors.Map(id).Grid);
            Assert.Equal(TravelsWallGeneratorRetailTests.DawnstarDigests[id - 2], interiors.Map(id).Grid!.Sha256);
            var map = world.Map(id);
            Assert.True(map.IsPlaced, map.Provenance.Refusal);
            Assert.Equal(15, map.Monsters.Length);
            Assert.Equal(5, map.Chests.Length);
            Assert.Equal(58, map.Provenance.DrawCount);
            Assert.NotNull(map.Grid);
            Assert.Equal(DawnstarGridDigests[id - 2], map.Grid.Sha256);
            foreach (var monster in map.Monsters.OrderBy(static m => m.X).ThenBy(static m => m.Y))
            {
                digest.AppendData(Known(monster.Bytes()));
            }

            foreach (var chest in map.Chests.OrderBy(static c => c.X).ThenBy(static c => c.Y))
            {
                digest.AppendData(Known(chest.Bytes()));
            }
        }

        // [game] MOD lines 901, 902: monster_serial=540, item_serial=180.
        Assert.Equal(540, world.Maps.Skip(1).SelectMany(static map => map.Monsters).Max(static m => m.Serial ?? 0));
        Assert.Equal(180, world.Maps.Skip(1).SelectMany(static map => map.Chests).Max(static c => c.Serial ?? 0));
        Assert.Contains(world.Map(37).Monsters, static monster => monster.Serial == 540);

        // [game] MOD lines 903 to 910: k_f_5=24, k_e_5=19, k_f_6=17, k_e_6=23, k_f_7=26, k_e_7=15, k_f_8=16, k_e_8=6.
        AssertChampion(world, 3, "Alhavara", 24, 19);
        AssertChampion(world, 12, "Beatrice", 17, 23);
        AssertChampion(world, 21, "Chung", 26, 15);
        AssertChampion(world, 30, "Delacroix", 16, 6);

        // [game] Every record of MOD.
        Assert.Equal(DawnstarRecordDigest, Convert.ToHexStringLower(digest.GetHashAndReset()));
    }

    /// <summary>
    ///     Stormhold's map 2: the grid with the object bits [spec], monster serial 1 [spec], the five chests in position
    ///     order (cells (24, 29) and (14, 27) [game], every byte [spec]), 58 draws and 5 cell attempts and the next two
    ///     draws [spec], equal MOS. Control: Dawnstar's chest retry rule (no redraw on bit 8) would change a map whose
    ///     chest draws the special cell; map 2 has none (5 attempts), so the rule is not tested here.
    /// </summary>
    [Fact]
    public void Stormhold_Map2_EqualsTheMirror()
    {
        var (data, tables) = Read(false);
        var (objects, random) = PlaceMap2(TravelsWorldGame.Stormhold, data, tables);

        // [spec] MOS line 4.
        Assert.NotNull(objects.Grid);
        Assert.Equal("b78dff925b2291a38b5cc6632fd7df595f2914fa89a24c5d6b9d539d925ac286", objects.Grid.Sha256);

        // [spec] MOS line 6.
        Assert.Equal((short)1, objects.Monsters[0].Serial);
        Assert.Equal(Hex("0001011e100500020000000000000000000000000000000000000000"),
            Known(objects.Monsters[0].Bytes()));

        // [game] the cells of MOS lines 22 and 24 (COMPARE-MAP.md section 1); [spec] every byte of lines 22 to 30.
        Assert.Equal((24, 29), (objects.Chests[0].X, objects.Chests[0].Y));
        Assert.Equal((14, 27), (objects.Chests[1].X, objects.Chests[1].Y));
        Assert.Equal(Hex("181d00413c000100"), Known(objects.Chests[0].Bytes()));
        Assert.Equal(Hex("0e1b00015a000200"), Known(objects.Chests[1].Bytes()));
        Assert.Equal(Hex("0a1200012f000300"), Known(objects.Chests[2].Bytes()));
        Assert.Equal(Hex("130a008161000400"), Known(objects.Chests[3].Bytes()));
        Assert.Equal(Hex("1b15004156000502"), Known(objects.Chests[4].Bytes()));

        // [spec] MOS line 31: object_draws=58 cell_attempts=5.
        Assert.Equal(58, objects.Provenance.DrawCount);
        Assert.Equal(5, objects.Provenance.CellAttempts);

        // [spec] MOS line 32: next_draws=1291464626,-928912709.
        Assert.Equal(1291464626, random.NextInt());
        Assert.Equal(-928912709, random.NextInt());
    }

    /// <summary>
    ///     Stormhold's group 0 in a new game: the contents of chests 1 to 4 of the 12 maps in population order equal
    ///     the 48 values the running game prints [game]; every map's grid with the object bits, the serials 1 to 180 and
    ///     1 to 60, and every record (the record digest, filled from MOS) [spec]; the walls equal
    ///     <see cref="TravelsWallGeneratorRetailTests" />'s digests; every dungeon 15 monsters and 5 chests. Control: id
    ///     order 2 to 37 for the population gives other serials from map 11 on and other values from the fourth map on
    ///     (S3-objects-stormhold 9, mutation 11).
    /// </summary>
    [Fact]
    public void Stormhold_GroupZero_ItemDrawsEqualTheRunningGame()
    {
        var token = TestContext.Current.CancellationToken;
        var (data, tables) = Read(false);
        Assert.NotNull(data.Graph);
        var interiors = TravelsWorldInteriors.Build(TravelsWorldGame.Stormhold, data.Graph, token);
        var world = TravelsWorldObjects.Build(TravelsWorldGame.Stormhold, data.Graph, interiors, tables, token);

        var draws = new List<int>();
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var index = 0; index < StormholdGroupZero.Length; index++)
        {
            var map = world.Map(StormholdGroupZero[index]);
            Assert.True(map.IsPlaced, map.Provenance.Refusal);
            Assert.Equal(TravelsObjectState.NewGame, map.State);
            Assert.NotNull(map.Grid);
            Assert.Equal(StormholdGridDigests[index], map.Grid.Sha256);
            Assert.Equal((short)(15 * index + 1), map.Monsters[0].Serial);
            Assert.Equal((short)(5 * index + 1), map.Chests[0].Serial);
            draws.AddRange(map.Chests.Skip(1).Select(static chest => chest.Contents));
            foreach (var monster in map.Monsters)
            {
                digest.AppendData(Known(monster.Bytes()));
            }

            foreach (var chest in map.Chests)
            {
                digest.AppendData(Known(chest.Bytes()));
            }
        }

        // [game] COMPARE-MAP.md lines 40-41.
        Assert.Equal(StormholdItemDraws, draws.ToArray());

        // [spec] Every group-0 record of MOS.
        Assert.Equal(StormholdRecordDigest, Convert.ToHexStringLower(digest.GetHashAndReset()));

        for (var id = 2; id <= 37; id++)
        {
            Assert.Equal(TravelsWallGeneratorRetailTests.StormholdDigests[id - 2], interiors.Map(id).Grid!.Sha256);
            var map = world.Map(id);
            Assert.True(map.IsPlaced, map.Provenance.Refusal);
            Assert.Equal(15, map.Monsters.Length);
            Assert.Equal(5, map.Chests.Length);
        }

        Assert.Equal(TravelsObjectRules.FixedLastType, world.Map(37).Monsters[14].Type);
    }

    /// <summary>The retail install's map and object tables, which must read.</summary>
    private static (TravelsWorldData Data, TravelsObjectTables Tables) Read(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = dawnstar ? RealAssetPaths.Travels.DawnstarJar() : RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null,
            RealAssetPaths.SkipMessage(dawnstar ? "TES Travels: Dawnstar" : "TES Travels: Stormhold"));
        var data = TravelsWorldInstall.Read(dawnstar ? TravelsWorldGame.Dawnstar : TravelsWorldGame.Stormhold, jar,
            TestContext.Current.CancellationToken);
        Assert.Null(data.Refusal);
        Assert.NotNull(data.ObjectTables);
        Assert.True(data.ObjectTables.IsRead, data.ObjectTables.Refusal);
        return (data, data.ObjectTables);
    }

    /// <summary>Map 2's walls from the JAR's row, then its objects from the same Random, counters from 0.</summary>
    private static (TravelsMapObjects Objects, JavaRandom Random) PlaceMap2(TravelsWorldGame game,
        TravelsWorldData data, TravelsObjectTables tables)
    {
        Assert.NotNull(data.Graph);
        var row = data.Graph.Dungeons[1];
        var random = new JavaRandom(game.Generator.Seed(2));
        var walls = TravelsWallGenerator.Generate(game.Generator, 2, row.ExitDirection, row.ReturnDirection,
            random.NextInt, TravelsWallGenerator.AttemptCap);
        var objects = TravelsObjectGenerator.Place(TravelsObjectRules.For(game.Game), walls, random.NextInt, tables,
            new TravelsObjectCounters(0, 0), TravelsObjectState.NewGame);
        return (objects, random);
    }

    /// <summary>A Dawnstar champion's one record in its map.</summary>
    private static void AssertChampion(TravelsWorldObjects world, int mapId, string name, int x, int y)
    {
        var people = world.Map(mapId).People;
        Assert.Single(people);
        Assert.Equal(name, people[0].Name);
        Assert.Equal((x, y), (people[0].X, people[0].Y));
    }

    /// <summary>The bytes of the one record on a cell.</summary>
    private static byte[] RecordAt(IEnumerable<(int X, int Y, ImmutableArray<byte>? Bytes)> records, int x, int y)
    {
        var matching = records.Where(candidate => candidate.X == x && candidate.Y == y).ToList();
        Assert.Single(matching);
        return Known(matching[0].Bytes);
    }

    /// <summary>A record's bytes, which must be known.</summary>
    private static byte[] Known(ImmutableArray<byte>? bytes)
    {
        Assert.True(bytes.HasValue);
        return bytes.Value.ToArray();
    }

    /// <summary>Hex digits, spaces allowed, as bytes.</summary>
    private static byte[] Hex(string text)
    {
        return Convert.FromHexString(text.Replace(" ", string.Empty, StringComparison.Ordinal));
    }
}
