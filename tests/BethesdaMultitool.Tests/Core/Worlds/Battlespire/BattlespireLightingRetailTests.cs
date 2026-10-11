using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Opt-in check (<c>RUN_BUCKET_B=1</c>) of the lit world view (plan slice B10) on the retail Steam install's first
///     level, against a census this test measures itself from the BS6 and .3D bytes and against figures an independent
///     Python walk measured on 2026-10-10 (<c>TestOutput/battlespire-lit-world-20261010/scripts/bslight_measure.py</c>,
///     <c>b10_l1_pairs.py</c> and, with the point lights, <c>b10_lights_measure.py</c>, written from the lighting doc and
///     GAME.EXE's disassembly, sharing no code with BMT).
/// </summary>
/// <remarks>
///     <para>
///         L1 (LEVELS.TXT line 1, Lv1 The Weir Gate, ambient 1,024): 458 placements of resolving meshes draw 14,760 planes
///         (no plane is omitted by the reference triangulation, so the walk below counts every plane). Without its point
///         lights (the near miss) they take rows 2 (9,960), 5 (1,254), 9 (2,193), 12 (41), 17 (88), 22 (744), 24 (34),
///         27 (19), 29 (419) and 31 (8). With its 103 LITD lights 444 placements list a light, 7,660 faces register 1 to
///         5 of them (6,581 / 861 / 176 / 25 / 17; 7,092 none; the 8 faces of byte 60 and 61 are already at 0x3F00) and
///         6,669 planes draw a brighter row: row 2 keeps 5,240 and row 31 gains 2,451. 119 planes are on solid colour
///         keys. The 6 drawn flats (CLARENTV and FLMW00) take rows 28 (1) and 30 (5) instead of row 2. The read makes
///         1,469 variants (219 without the lights). METL01 carries no HTBL and is first used after TUREYE (56 planes).
///     </para>
///     <para>
///         The faces' light is sampled once, at their centroid (the stated approximation; GAME.EXE samples every 8 pixels),
///         and the Python walk samples it the same way, so the pins test the rule as BMT applies it.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespireLightingRetailTests
{
    private const int L1Ambient = 1024;

    /// <summary>L1's planes per row without point lights, measured by the independent Python walk.</summary>
    private static readonly (int Row, int Planes)[] L1RowsWithoutLights =
        [(2, 9960), (5, 1254), (9, 2193), (12, 41), (17, 88), (22, 744), (24, 34), (27, 19), (29, 419), (31, 8)];

    /// <summary>L1's planes per row with its LITD point lights, measured by the independent Python walk.</summary>
    private static readonly (int Row, int Planes)[] L1Rows =
    [
        (2, 5240), (3, 140), (4, 157), (5, 1038), (6, 159), (7, 132), (8, 140), (9, 1458), (10, 175), (11, 231),
        (12, 183), (13, 151), (14, 131), (15, 148), (16, 157), (17, 181), (18, 166), (19, 147), (20, 122), (21, 124),
        (22, 504), (23, 192), (24, 167), (25, 127), (26, 127), (27, 114), (28, 171), (29, 341), (30, 186), (31, 2451)
    ];

    /// <summary>L1's faces below 0x3F00 by how many point lights they register (0..5), from the Python walk.</summary>
    private static readonly (int Row, int Planes)[] L1FacesByRegisteredLights =
        [(0, 7092), (1, 6581), (2, 861), (3, 176), (4, 25), (5, 17)];

    /// <summary>
    ///     The ambient-only census the lighting row reports equals the one this test measures from the bytes, which equals
    ///     the Python figures (the near miss); the census with the point lights equals the Python figures and differs from
    ///     it (the lights moved rows); the registered-light counts, the variants, the flats and the inherited ramp match;
    ///     the notes state the point lights' approximations.
    /// </summary>
    [Fact]
    public async Task L1_IsLitByItsAmbientAndPointLights_AsAnIndependentCensusCountsIt()
    {
        var gameData = GameData();
        var census = IndependentCensus(gameData, "L1.BS6", L1Ambient);
        Assert.Equal(L1RowsWithoutLights, census.Select(static pair => (pair.Key, pair.Value)));
        Assert.Equal(14_760, census.Values.Sum());

        var model = await LoadL1Async(gameData);

        using var row = JsonDocument.Parse(Assert.Single(model.NativeStates,
            static state => state.Kind == Bs6SceneNativeState.LightingKind).PayloadJson);
        var root = row.RootElement;
        Assert.Equal(L1Ambient, root.GetProperty("a").GetInt32());
        Assert.Equal(1, root.GetProperty("line").GetInt32());
        Assert.Equal(458, root.GetProperty("placements").GetInt32());
        var without = Rows(root.GetProperty("planesByRowWithoutLights"));
        var lit = Rows(root.GetProperty("planesByRow"));
        Assert.Equal(census.Select(static pair => (pair.Key, pair.Value)), without);
        Assert.Equal(L1Rows, lit);
        Assert.NotEqual(without, lit);
        Assert.Equal(14_760, lit.Sum(static pair => pair.Item2));

        var lights = root.GetProperty("pointLights");
        Assert.Equal((103, 103, 0), (lights.GetProperty("litd").GetInt32(), lights.GetProperty("used").GetInt32(),
            lights.GetProperty("rejected").GetInt32()));
        Assert.Equal(L1FacesByRegisteredLights, Rows(lights.GetProperty("facesByRegisteredLights")));
        Assert.Equal((8, 6_669, 444), (lights.GetProperty("facesAtFullLight").GetInt32(),
            lights.GetProperty("planesMoved").GetInt32(), lights.GetProperty("placementsReached").GetInt32()));
        Assert.Equal((14_641, 119, 0, 0, 0), (root.GetProperty("litPlanes").GetInt32(),
            root.GetProperty("solidPlanes").GetInt32(), root.GetProperty("unboundPlanes").GetInt32(),
            root.GetProperty("noRampPlanes").GetInt32(), root.GetProperty("unlitPlanes").GetInt32()));
        Assert.Equal(6, root.GetProperty("flats").GetInt32());
        Assert.Equal(new[] { (28, 1), (30, 5) }, Rows(root.GetProperty("flatsByRow")));
        Assert.Equal(new[] { (2, 6) }, Rows(root.GetProperty("flatsByRowWithoutLights")));
        var variants = root.GetProperty("variants");
        Assert.Equal(1_469, variants.GetProperty("distinct").GetInt32());
        Assert.Equal(1_469, variants.GetProperty("boundImages").GetInt32());
        var inherited = Assert.Single(root.GetProperty("inherited").EnumerateArray());
        Assert.Equal(("metl01", "tureye", 56), (inherited.GetProperty("texture").GetString(),
            inherited.GetProperty("rampSource").GetString(), inherited.GetProperty("planes").GetInt32()));

        var note = Message(model, Bs6SceneDiagnostics.Lighting);
        Assert.Contains("player light", note, StringComparison.Ordinal);
        Assert.Contains("haze", note, StringComparison.Ordinal);
        var points = Message(model, Bs6SceneDiagnostics.LightPointLights);
        Assert.Contains("centroid", points, StringComparison.Ordinal);
        Assert.Contains("Assumed", points, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A face at row 31 draws exactly the read image: every row-31 variant of L1 through its own ramp equals its input
    ///     image byte for byte; at least one exists; and a row-2 variant differs from its input (the control). Every lit
    ///     material is unlit.
    /// </summary>
    [Fact]
    public async Task L1_FullLightVariants_AreTheReadImages()
    {
        var model = await LoadL1Async(GameData());

        var fullLight = 0;
        var rowTwoDiffers = false;
        foreach (var image in model.Images.Where(static image => image.Source?.Origin == SceneImageOrigin.Derived))
        {
            var derivation = Assert.IsType<SceneImageDerivation>(image.Source!.Derivation);
            Assert.NotNull(derivation.DetailsJson);
            using var details = JsonDocument.Parse(derivation.DetailsJson);
            var rowOfImage = details.RootElement.GetProperty("row").GetInt32();
            var input = model.Images[Assert.Single(derivation.InputImageIndices)];
            var variantPng = Assert.IsType<SceneImagePayload>(derivation.Payload).CopyContent();
            var inputSource = Assert.IsType<SceneImageSource>(input.Source);
            var inputPng = Assert.IsType<SceneImagePayload>(inputSource.StandardPayload?.Payload ??
                                                            inputSource.Derivation?.Payload).CopyContent();
            if (rowOfImage == 31 && details.RootElement.GetProperty("ramp").GetString() == "own")
            {
                Assert.Equal(inputPng, variantPng);
                fullLight++;
            }
            else if (rowOfImage == 2)
            {
                rowTwoDiffers |= !inputPng.AsSpan().SequenceEqual(variantPng);
            }
        }

        Assert.True(fullLight > 0, "L1 has row-31 faces (its point lights and plane bytes 60 and 61)");
        Assert.True(rowTwoDiffers, "the control: a row-2 variant must differ from its read image");
        Assert.All(model.Materials.Where(static material => material.Name.Contains(Bs6SceneLighting.RowSuffix,
            StringComparison.Ordinal)), static material => Assert.True(material.Unlit, material.Name));
    }

    private static string GameData()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        Assert.SkipWhen(!File.Exists(Path.Combine(gameData, "BS6.BSA")), RealAssetPaths.SkipMessage("BS6.BSA"));
        return gameData;
    }

    /// <summary>L1's model as the world view loads it: the level's identity, lit by its first LEVELS.TXT line.</summary>
    private static async Task<ModelDocument> LoadL1Async(string gameData)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = BattlespireWorldSource.Open(gameData);
        await source.LoadCatalogAsync(token);
        return Assert.IsType<ModelDocument>(await source.Content.LoadModelAsync("battlespire/level/L1", token));
    }

    private static string Message(ModelDocument model, string code)
    {
        return Assert.Single(model.Diagnostics, diagnostic => diagnostic.Code == code).Message
            .Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static List<(int Row, int Planes)> Rows(JsonElement rows)
    {
        return rows.EnumerateObject()
            .Select(static property => (int.Parse(property.Name, CultureInfo.InvariantCulture), property.Value.GetInt32()))
            .OrderBy(static pair => pair.Item1).ToList();
    }

    /// <summary>
    ///     Planes per row WITHOUT point lights over a level's placements, measured here from the bytes: OBJD through
    ///     <see cref="Bs6File" />, each placed mesh found as <c>NAME.3D</c> in 3D.BSA, then 3D.BS6, then loose in GAMEDATA,
    ///     and its plane list walked from the header (count at +8, list at +60; a plane is a 10-byte header, corner count
    ///     at +0 and the light byte at +1, then 8 bytes per corner), the row min((b &lt;&lt; 8) + A, 0x3F00) &gt;&gt; 9 written
    ///     out here.
    /// </summary>
    private static SortedDictionary<int, int> IndependentCensus(string gameData, string levelName, int ambient)
    {
        using var levels = ArchiveReader.Open(Path.Combine(gameData, "BS6.BSA"));
        var levelEntry = Assert.Single(levels.ListFiles(),
            entry => string.Equals(entry.Name, levelName, StringComparison.OrdinalIgnoreCase));
        var level = Bs6File.Parse(levels.Extract(levelEntry), levelName);
        using var main = ArchiveReader.Open(Path.Combine(gameData, "3D.BSA"));
        using var second = ArchiveReader.Open(Path.Combine(gameData, "3D.BS6"));
        var records = new Dictionary<string, byte[]?>(StringComparer.OrdinalIgnoreCase);
        var census = new SortedDictionary<int, int>();
        foreach (var placed in level.Objects)
        {
            if (placed.MeshIndex < 0 || placed.MeshIndex >= level.MeshNames.Count)
            {
                continue;
            }

            var name = level.MeshNames[placed.MeshIndex];
            var file = name.EndsWith(".3D", StringComparison.OrdinalIgnoreCase) ? name : name + ".3D";
            if (!records.TryGetValue(file, out var record))
            {
                record = Find(main, file) ?? Find(second, file) ?? Loose(gameData, file);
                records[file] = record;
            }

            if (record is not null)
            {
                CountPlanes(record, ambient, census);
            }
        }

        return census;
    }

    private static void CountPlanes(byte[] record, int ambient, SortedDictionary<int, int> census)
    {
        var planes = BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(8));
        var position = BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(60));
        for (var k = 0; k < planes; k++)
        {
            var row = Math.Min((record[position + 1] << 8) + ambient, 0x3F00) >> 9;
            census[row] = census.GetValueOrDefault(row) + 1;
            position += 10 + 8 * record[position];
        }
    }

    private static byte[]? Find(ArchiveReader archive, string file)
    {
        var entry = archive.ListFiles()
            .FirstOrDefault(candidate => string.Equals(candidate.Name, file, StringComparison.OrdinalIgnoreCase));
        return entry is null ? null : archive.Extract(entry);
    }

    private static byte[]? Loose(string gameData, string file)
    {
        var path = Path.Combine(gameData, file);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}
