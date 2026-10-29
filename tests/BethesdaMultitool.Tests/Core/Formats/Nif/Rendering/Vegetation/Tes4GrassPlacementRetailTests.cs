using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Vegetation;

/// <summary>
///     Oblivion's grass on retail Tamriel against the executable's own instance lists (OB-GRASS;
///     docs/formats/oblivion-grass-creategrass-20261028.md). The verifier ran Oblivion.exe 1.2.0416's grass code
///     (0x004C0640, 0x004EB3F0, CreateGrass 0x004EA8A0, AddGrass 0x007C4F50 and the land queries) in a unicorn rig over
///     Oblivion.esm's LAND, at x87 control word 0x027F, with the stream at 0x12345678 when a cell's build starts,
///     every eval cell built and water 0.0 (TestOutput/re-wave-20261028/OB-GRASS/verify/emu_list_*.json). Each pin
///     is a SHA-256 over every instance in emission order of the five little-endian float32 values (packed x, packed
///     y, packed z, W, CreateGrass's dimmer), 20 bytes an instance (design/pins.py). The investigator's model matched
///     those lists on every row but one, instance 1169 of (-41, -7), which the K1 lattice rule decides; the package's
///     Python mirror of this C# reproduces all 10,592 rows (package/evidence/port_check.py).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class Tes4GrassPlacementRetailTests(ITestOutputHelper output)
{
    private const uint TamrielFormId = 0x0000003C;

    /// <summary>The Oblivion.esm the lists were emulated over: the 2022-6-18 Steam build's, the same file installed.</summary>
    private const string MasterSha256 = "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70";

    private static string? _verifiedMasterPath;

    public static TheoryData<int, int, int, int, int, int, int, int, string> BinaryLists => new()
    {
        // grid, instances, params, all-zero params, rand calls, slope rejections, outside own land, SHA-256
        { 0, 0, 3396, 505, 351, 17826, 160, 84, "865043a86da703f8a6dc25046752285786fbad665be4e23f88880666c96d413e" },
        { 16, -17, 3793, 543, 392, 19929, 213, 66, "eb937841bb8852a49ae98272a8821ed9b788fba8a410e74f23321069069d05e2" },
        { -41, -7, 3403, 549, 362, 17372, 0, 70, "8d8aa08e761aa9c7ba79e5daa584904d364ede61ef62f7115f6006e2a49e1038" }
    };

    [Theory]
    [MemberData(nameof(BinaryLists))]
    public async Task TamrielCells_ReproduceTheBinarysInstanceLists(
        int gridX,
        int gridY,
        int instances,
        int parameters,
        int allZeroParameters,
        int randCalls,
        int slopeRejections,
        int outsideOwnLand,
        string sha256)
    {
        var tamriel = await LoadTamrielAsync();
        var result = Run(tamriel, gridX, gridY, Profile());

        output.WriteLine($"({gridX}, {gridY}): {result.Instances.Count} instances, {result.Statistics}");
        if (result.Instances.Count > 0)
        {
            output.WriteLine($"first {Describe(result.Instances[0])}");
            output.WriteLine($"last {Describe(result.Instances[^1])}");
        }

        Assert.Equal(instances, result.Instances.Count);
        Assert.Equal(parameters, result.Statistics.Params);
        Assert.Equal(allZeroParameters, result.Statistics.AllZeroParams);
        Assert.Equal(randCalls, result.Statistics.RandCalls);
        Assert.Equal(slopeRejections, result.Statistics.SlopeRejected);
        Assert.Equal(0, result.Statistics.NeighborMissing);
        Assert.Equal(outsideOwnLand, result.Instances.Count(static instance => instance.OutsideOwnLand));
        Assert.Equal(sha256, Digest(result.Instances));
    }

    [Fact]
    public async Task TamrielCells_FirstAndLastInstancesAreTheBinarys()
    {
        var tamriel = await LoadTamrielAsync();
        var origin = Run(tamriel, 0, 0, Profile());
        AssertInstance(origin.Instances[0], 0x000262E9, 34.4722519f, 15.6744223f, 3972.96777f, 20.2715359f, 0.386196077f);
        AssertInstance(origin.Instances[^1], 0x000C8B9F, 4090.47241f, 3519.61841f, 2851.96997f, 16.5877666f,
            0.964745104f);
        var east = Run(tamriel, 16, -17, Profile());
        AssertInstance(east.Instances[0], 0x0003CEC6, 65553.7422f, -69112.2734f, 6287.87256f, 9.43015957f, 0.760784328f);
        var west = Run(tamriel, -41, -7, Profile());
        AssertInstance(west.Instances[0], 0x0003ABE6, -167906.578f, -28573.4883f, 4329.97021f, 11.6665316f,
            0.921686292f);
        AssertInstance(west.Instances[^1], 0x000C8B9F, -163977.734f, -24610.5391f, 5429.93604f, -23.3938999f,
            0.996078432f);
    }

    [Fact]
    public async Task TamrielCells_CreepRaisesASecondBuild()
    {
        // A second build over the same parameters (the stream restarted) places more: CreateGrass rescales the
        // densities in place (VERDICT C4, the binary: 3,484 / 3,978 / 3,467 against 3,396 / 3,793 / 3,403).
        var tamriel = await LoadTamrielAsync();
        Assert.Equal(3484, Run(tamriel, 0, 0, Profile(), builds: 2).Instances.Count);
        Assert.Equal(3978, Run(tamriel, 16, -17, Profile(), builds: 2).Instances.Count);
        Assert.Equal(3467, Run(tamriel, -41, -7, Profile(), builds: 2).Instances.Count);
    }

    [Fact]
    public async Task TamrielCells_ThresholdZeroIsTheNearMiss()
    {
        // BMT's former threshold 0 more than doubles the grass and clears almost no grid. These are the figures the
        // implemented rule gives (the investigator's model and this package's mirror agree, and so did the design
        // review at 53-bit and 64-bit sums); the verifier's rig reported 9,686 / 6,981 instances and 26 all-zero
        // parameters on the last two cells, a gap whose source is Open (OB-GRASS O-9). The 0.3 pins above are the
        // binary's.
        var tamriel = await LoadTamrielAsync();
        var threshold0 = Profile() with { TexturePercentageThreshold = 0f };
        var origin = Run(tamriel, 0, 0, threshold0);
        var east = Run(tamriel, 16, -17, threshold0);
        var west = Run(tamriel, -41, -7, threshold0);

        Assert.Equal((7717, 29), (origin.Instances.Count, origin.Statistics.AllZeroParams));
        Assert.Equal((9694, 20), (east.Instances.Count, east.Statistics.AllZeroParams));
        Assert.Equal((6958, 36), (west.Instances.Count, west.Statistics.AllZeroParams));
    }

    [Fact]
    public async Task OblivionEsm_LandInputsAreExact()
    {
        // The loader rounds the VHGT running sum before scaling it by 8; BMT's heights are 8 x that sum, so they are
        // the engine's z exactly when every record's VHGT offset is integral (X1; 0 of 30,789 VHGT offsets in
        // Oblivion.esm are not). A failure names the cell.
        var records = await LoadRecordsAsync();
        var cells = new HashSet<CellRecord>(ReferenceEqualityComparer.Instance);
        foreach (var world in records.Worldspaces)
        {
            cells.UnionWith(world.Cells);
        }

        cells.UnionWith(records.Cells);
        var checkedCount = 0;
        foreach (var cell in cells)
        {
            if (cell.Heightmap is not { Origin: LandHeightmapOrigin.Record } heightmap)
            {
                continue;
            }

            checkedCount++;
            Assert.True(heightmap.HeightOffset == MathF.Round(heightmap.HeightOffset),
                $"CELL 0x{cell.FormId:X8} ({cell.GridX}, {cell.GridY}) has VHGT offset {heightmap.HeightOffset}");
        }

        output.WriteLine($"{checkedCount:N0} record heightmaps checked");
        Assert.True(checkedCount > 30_000, $"only {checkedCount} record heightmaps were read");
    }

    private static GrassScatterProfile Profile()
    {
        return GrassScatterProfile.ForGame(BethesdaGame.Oblivion);
    }

    private static Tes4GrassBuildResult Run(Tamriel tamriel, int gridX, int gridY, GrassScatterProfile profile,
        int builds = 1)
    {
        if (!tamriel.Cells.TryGetValue((TamrielFormId, gridX, gridY), out var cell))
        {
            Assert.Fail($"Tamriel has no exterior cell at ({gridX}, {gridY})");
        }

        var land = Land(cell, tamriel.LandTextures);
        Assert.NotNull(land);
        return Tes4GrassPlacementRules.Run(
            land,
            tamriel.LandTextures,
            tamriel.Grasses,
            (x, y) => tamriel.Cells.TryGetValue((TamrielFormId, x, y), out var neighbor)
                ? Land(neighbor, tamriel.LandTextures)
                : null,
            0f,
            profile,
            builds);
    }

    private static Tes4GrassLand? Land(CellRecord cell, IReadOnlyDictionary<uint, LandscapeTextureRecord> textures)
    {
        var terrain = DecodedTerrainCell.Decode(cell);
        return terrain.HasTerrain ? Tes4GrassLand.TryCreate(cell, terrain.Heights, textures) : null;
    }

    private static string Digest(IReadOnlyList<Tes4GrassInstance> instances)
    {
        var bytes = new byte[instances.Count * 20];
        for (var i = 0; i < instances.Count; i++)
        {
            var row = bytes.AsSpan(i * 20, 20);
            var instance = instances[i];
            BinaryPrimitives.WriteSingleLittleEndian(row, instance.Packed.X);
            BinaryPrimitives.WriteSingleLittleEndian(row[4..], instance.Packed.Y);
            BinaryPrimitives.WriteSingleLittleEndian(row[8..], instance.Packed.Z);
            BinaryPrimitives.WriteSingleLittleEndian(row[12..], instance.W);
            BinaryPrimitives.WriteSingleLittleEndian(row[16..], instance.Dimmer);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static void AssertInstance(Tes4GrassInstance instance, uint grass, float x, float y, float z, float w,
        float dimmer)
    {
        Assert.Equal(grass, instance.GrassFormId);
        Assert.Equal((x, y, z, w, dimmer), (instance.Packed.X, instance.Packed.Y, instance.Packed.Z, instance.W,
            instance.Dimmer));
    }

    private static string Describe(Tes4GrassInstance instance)
    {
        return $"GRAS 0x{instance.GrassFormId:X8} P ({instance.Packed.X:R}, {instance.Packed.Y:R}, " +
               $"{instance.Packed.Z:R}) W {instance.W:R} dimmer {instance.Dimmer:R}";
    }

    private static async Task<RecordCollection> LoadRecordsAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        if (!string.Equals(_verifiedMasterPath, path, StringComparison.Ordinal))
        {
            await using (var stream = File.OpenRead(path))
            {
                var hash = Convert.ToHexStringLower(
                    await SHA256.HashDataAsync(stream, TestContext.Current.CancellationToken));
                Assert.SkipWhen(hash != MasterSha256,
                    $"Oblivion.esm at {path} is not the master the lists were emulated over (SHA-256 {hash}).");
            }

            _verifiedMasterPath = path;
        }

        return (await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken)).Records;
    }

    private static async Task<Tamriel> LoadTamrielAsync()
    {
        var records = await LoadRecordsAsync();
        var tamriel = Assert.Single(records.Worldspaces, static world => world.FormId == TamrielFormId);
        var landTextures = records.LandTextures
            .GroupBy(static texture => texture.FormId)
            .ToDictionary(static group => group.Key, static group => group.Last());
        var grasses = records.Grasses
            .GroupBy(static grass => grass.FormId)
            .ToDictionary(static group => group.Key, static group => group.Last());
        return new Tamriel(WorldRenderCache.BuildExteriorCellIndex([tamriel]), landTextures, grasses);
    }

    private sealed record Tamriel(
        IReadOnlyDictionary<(uint World, int X, int Y), CellRecord> Cells,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> LandTextures,
        IReadOnlyDictionary<uint, GrassRecord> Grasses);
}
