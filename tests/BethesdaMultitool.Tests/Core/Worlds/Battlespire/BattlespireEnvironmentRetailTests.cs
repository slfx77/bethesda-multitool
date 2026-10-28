using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.Battlespire.BattlespireEnvironmentTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Battlespire environment (the sky sheet, the water plane and the
///     under-water state of docs/formats/battlespire-game-exe-sky-water-20261027.md) on the retail Steam install, against
///     values measured outside BMT's C#.
/// </summary>
/// <remarks>
///     <para>
///         The oracles (TestOutput/battlespire-sky-water-20261026; none shares code with BMT): the design's asset pins
///         (<c>design/out/d01_asset_pins.json</c>: its own BSA, LZSS and BSI readers over BSI.BSA, BS6.BSA and the tables),
///         its Python reference of the rules over those images and tables (<c>d03_center_pixels.json</c>,
///         <c>d04_underwater_pixels.json</c>), the design review's own reader for the yawed poses and their near misses
///         (<c>review/design/out/rv01_center_pixels.json</c>, <c>rv04_water_yaw_controls.json</c>), the investigator's
///         census of the levels and their door zone records (<c>re/out/r09_census.json</c>), and the start drops
///         <see cref="BattlespireStartDropRetailTests" /> pins. The staging receipt
///         (<c>stage/receipts/p01_csharp_pin_mimic.json</c>) followed the C# float path for all 14 pixel pins: every pinned
///         texel lies at least 4/256 of a texel from its neighbor's boundary.
///     </para>
///     <para>
///         Every pixel pin is an <c>Assert.Equal</c> on a literal from those receipts; the near-miss values beside them name
///         what a rival reading draws (the unhazed sky, the mirrored texture map, the inverted depth test) and restate it for
///         the reader.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespireEnvironmentRetailTests
{
    private const string LevelsTxtSha256 = "8c237b7bbfeba4f7b6afc30d2b010e0d8620d722637c18f5cd53b95f7bebe930";

    /// <summary>The 641 x 481 view of the pixel pins: its center pixel's ray is the forward vector.</summary>
    private const int ViewWidth = 641;

    private const int ViewHeight = 481;

    /// <summary>The four color tables and their SHA-256 (d01).</summary>
    private static readonly (string Name, string Sha256)[] Tables =
    [
        ("HAZE.444", "0d6816469e1ed2e0257a81201ea3723cf5df0538cc8ed175600fc83355ef3a70"),
        ("HAZE.555", "81e1c080167f6db98aa7c925b09703fe63554b9c140eaf42880eb92c92a0986b"),
        ("HAZE.666", "aad4e6ef5a4c0caf4f08c7d1fda2f3582a897173d3760ec982bdc6030be98b65"),
        ("WATER.001", "8077b253c2bb0bef4483c68d269f4f9f509e386cf5e058fe2acf2961aa688e36")
    ];

    /// <summary>
    ///     Each sky: its stem, the BSI.BSA entry findfirst takes and its directory index, the SHA-256 of its texels and of
    ///     its HTBL row 31, its distinct texels and the distinct row-31 colors they draw (d01).
    /// </summary>
    private static readonly (string Stem, string Entry, int Index, string Texels, string Row31, int Distinct, int Colors)[]
        Skies =
        [
            ("sky1", "SKY1.BSI", 895, "521a7312d82befad521dfb52e9266bec3e60b7bc968ce22a08a8042f8da0c3dc",
                "348fff01ee17546ee2e5f5329df6c559f42e319a498f35102afc2b84c2b604fb", 42, 42),
            ("l2sky", "L2SKY.BSI", 27, "0b411b9fd4698101f8e1cd98f4516617041bca3137353f3538a0954fef84ad78",
                "64970fa0f3bc2591889d42f4e1bb4d35745fc1cf4c8d04bdcd21375b118d62e2", 40, 40),
            ("l5sky", "L5SKY.BSI", 1875, "bc7ff465b5204ad36cf7a54de1b9b8e2e8756b6bab6ef8786d1781e873476d4a",
                "232ecb286bec72e475dfa23bdacce7005fc3895f693aa3e6aa4c3f575052deb3", 34, 30),
            ("l6sky", "L6SKY.BSI", 177, "c863a1b167e962fc82506f67071885c5702c2420aaa05aeb542f92e257c1cc79",
                "ed655bbe036b407412c4932eaaf3d0f0efd07234cdb3136d3ca443c45ab95497", 43, 43)
        ];

    /// <summary>WATER2.BSI's eight decoded frames' SHA-256 (d01; its compression-6 decode matched GAME.EXE's).</summary>
    private static readonly string[] WaterFrames =
    [
        "976aaef2c9aac377b972ef9662190bdbd3dbb8a9eace0c5b86296c5aa3109aa9",
        "346feb8f5b7799bc4d39d5377dab2d82557ced5aa1af4b6c5badb68b7286dda3",
        "08c484301b1b6829931d59e7614c679b9a70eafec3922347a9fed6fd19c52ce9",
        "36c63aa2968f36a8b7da71e0c4cfb32ae5ab0820ba5808cb2e20b30554ed58e8",
        "e8b2b82ecc8833b48007c11f028bdb38b7cd52bc3c58676891404afea7d5e712",
        "d0aeaf6dc0251bab83f1e6d92639e5ed919367970f868d6905c781b78bc5d7b0",
        "e113b30d6e6b95cb5cab5dab171e422c6ccde8db3c4ad009e5f83d896253364d",
        "63198f81bf44b5c6f9b14bde981615c1ee712595e31ebceb38b49710352b5730"
    ];

    /// <summary>
    ///     The pixel pins: line, yaw and pitch (degrees, the capture command's convention), the eye's world y (x = z = 0),
    ///     whether the eye is under water, the center pixel's x555 word and a rival reading's word (0 for none named).
    /// </summary>
    private static readonly (int Line, double Yaw, double Pitch, double EyeY, bool Under, ushort Word, ushort NearMiss,
        string Reading)[] Pins =
        [
            (2, 0, 80, -72, false, 0x1905, 0, "SKY1 at 328 above the eye, z 333.06 before the start 512: unhazed"),
            (3, 0, 80, -72, false, 0x10C8, 0, "L2SKY, texel 2, unhazed"),
            (5, 0, 80, -72, false, 0x6316, 0x6B58, "L5SKY at HAZE.444 level 23; unhazed it would be 0x6B58"),
            (6, 0, 80, -72, false, 0x4674, 0, "L6SKY, texel 42, unhazed"),
            (7, 0, 80, -72, false, 0x14E5, 0x10C4, "SKY1 at HAZE.444 level 26; unhazed it would be 0x10C4"),
            (3, 0, -80, -21, false, 0x0001, 0, "water at 303: texel 22, tint level 11 of the clear (8, 8, 8)"),
            (5, 0, -80, -32, false, 0x042E, 0x000E, "water at 91: tint level 10 of 0x3DEF, then HAZE.444 level 29"),
            (6, 0, -80, -107, false, 0x0001, 0, "water at 354: texel 22, tint level 11"),
            (3, 30, 80, -72, false, 0x0885, 0x192B,
                "yaw 30: u 151, v 128; mirrored x or u and v swapped 0x192B (v's sign swapped 0x0CA6)"),
            (7, 30, 80, -72, false, 0x1505, 0x1D26, "yaw 30: u 5, v 238; mirrored x 0x1D26"),
            (5, 30, -80, -32, false, 0x042F, 0x042C, "yaw 30 water: u 87, v 81; mirrored x 0x042C"),
            (4, 0, 80, 50, true, 0x001A, 0, "under water y 0: the clear 0x109A tinted at level 11"),
            (3, 0, 80, 400, true, 0x0002, 0x10D0, "under water: the sky beyond the surface, tinted; untinted 0x10D0"),
            (3, 0, 80, 900, true, 0x10D0, 0, "under water: the sky nearer than the surface, HAZE.666 level 15 only")
        ];

    /// <summary>L5's 20 door zone records in file order: sub-level, ambient code, water (r09_census.json).</summary>
    private static readonly (string Name, int Code, int Water)[] L5Zones =
    [
        ("mtemple", 4, 5000), ("tavrn2", 4, 5000), ("inhous3", 4, 5000), ("ininn", 4, 5000), ("blksmin", 4, 10_000),
        ("", 4, 5000), ("barckin", 4, 5000), ("barckin", 4, 5000), ("yaga", 4, 5000), ("bellin", 4, 5000),
        ("intomb", 6, 5000), ("inlust", 4, -1100), ("intemp5", 4, 5000), ("intemp3", 4, 5000), ("inship", 4, 10_000),
        ("barnin", 4, 10_000), ("catcom", 4, 10_000), ("inshop", 4, 10_000), ("inmans", 4, 5000), ("inmntn", 5, 443)
    ];

    /// <summary>
    ///     ⚑ LEVELS.TXT and the four color tables are the files the oracles read; each table's level-0 entries are d01's
    ///     (HAZE.555 red 0 then 1; HAZE.444 red 15, 16 at input 16, then 17; HAZE.666 red 4 to input 4, 5, then 6 and blue
    ///     24 to input 24, 25, then 26; WATER.001 red 0 and blue rising 5 to 14), each HAZE table is the identity at levels
    ///     30 and 31 and WATER.001 at neither. ⛔ Near misses: a level stride of 32 bytes (level 0 input 4 would read level
    ///     1's), the channel blocks in another order (HAZE.666 red and blue swapped), the high half kept.
    /// </summary>
    [Fact]
    public async Task Tables_AreTheMeasuredFiles()
    {
        var gameData = GameData();
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(LevelsTxtSha256,
            Convert.ToHexStringLower(SHA256.HashData(
                await File.ReadAllBytesAsync(Path.Combine(gameData, BattlespireLevelTable.FileName), token))));

        var tables = new Dictionary<string, BattlespireColorTables>(StringComparer.Ordinal);
        foreach (var (name, sha256) in Tables)
        {
            var bytes = await File.ReadAllBytesAsync(Loose(gameData, name), token);
            Assert.Equal(BattlespireColorTables.Length, bytes.Length);
            var table = BattlespireColorTables.TryRead(bytes);
            Assert.NotNull(table);
            Assert.Equal(sha256, table.Sha256);
            tables[name] = table;
        }

        Assert.Equal(PerInput(static input => input == 0 ? 0 : 1), RedAtLevelZero(tables["HAZE.555"]));
        Assert.Equal(PerInput(static input => input switch { < 16 => 15, 16 => 16, _ => 17 }),
            RedAtLevelZero(tables["HAZE.444"]));
        Assert.Equal(PerInput(static input => input switch { < 5 => 4, 5 => 5, _ => 6 }),
            RedAtLevelZero(tables["HAZE.666"]));
        Assert.Equal(PerInput(static input => input switch { < 25 => 24, 25 => 25, _ => 26 }),
            BlueAtLevelZero(tables["HAZE.666"]));
        Assert.Equal(PerInput(static _ => 0), RedAtLevelZero(tables["WATER.001"]));
        Assert.Equal(new[] { 5, 5, 5, 5, 6, 6, 6, 7, 7, 7, 8, 8, 8, 9, 9, 9, 10, 10, 10, 10, 11, 11, 11, 12, 12, 12, 13, 13, 13,
            14, 14, 14 }, BlueAtLevelZero(tables["WATER.001"]));
        foreach (var name in new[] { "HAZE.444", "HAZE.555", "HAZE.666" })
        {
            Assert.True(IsIdentity(tables[name], 30), name + " level 30");
            Assert.True(IsIdentity(tables[name], 31), name + " level 31");
            Assert.False(IsIdentity(tables[name], 0), name + " level 0");
        }

        Assert.False(IsIdentity(tables["WATER.001"], 30));
        Assert.False(IsIdentity(tables["WATER.001"], 31));
    }

    /// <summary>
    ///     ⚑ BSI.BSA holds 2,599 entries; GAME.EXE's findfirst takes SKY1.BSI (#895), L2SKY.BSI (#27), L5SKY.BSI (#1875),
    ///     L6SKY.BSI (#177) and WATER2.BSI (#788), and BMT's texture rules read from them the bytes the design's own
    ///     readers measured: one 256 x 256 frame of period 71 per sky, its texels and HTBL row 31 by SHA-256, 42 / 40 / 34
    ///     / 43 distinct texels (all even) drawing 42 / 40 / 30 / 43 colors; WATER2 eight 128 x 128 frames of period 142,
    ///     tint slot 1, the texels 2 to 24 even, 22 on 65.89% of them. At haze level 0 every sky color the line draws is
    ///     the line's clear on HAZE.555 and within 1 (SKY1) or 2 (L5SKY) steps of 0x3DEF on HAZE.444, so the sky fades into
    ///     the clear at the far distance. ⛔ Near miss: the exact name rule finds the same five here, so the indices are
    ///     what the pin adds; the synthetic loader test separates the two rules.
    /// </summary>
    [Fact]
    public async Task SkyAndWaterImages_AreTheMeasuredBytes()
    {
        var gameData = GameData();
        var token = TestContext.Current.CancellationToken;
        using var archive = ArchiveReader.Open(Path.Combine(gameData, "BSI.BSA"));
        var entries = archive.ListFiles();
        var names = entries.Select(static entry => entry.Name).ToList();
        Assert.Equal(2_599, names.Count);
        var haze555 = BattlespireColorTables.TryRead(await File.ReadAllBytesAsync(Loose(gameData, "HAZE.555"), token))!;
        var haze444 = BattlespireColorTables.TryRead(await File.ReadAllBytesAsync(Loose(gameData, "HAZE.444"), token))!;

        var skies = new Dictionary<string, BattlespireSkyTexture>(StringComparer.Ordinal);
        foreach (var (stem, entryName, index, texels, row31, distinct, colors) in Skies)
        {
            Assert.Equal(index, BattlespireBsiLookup.FindFirst(names, BattlespireBsiLookup.PatternFor(stem)));
            Assert.Equal(entryName, names[index], ignoreCase: true);
            var (sky, reason) = BattlespireSkyTexture.From(BsiFile.Parse(archive.Extract(entries[index]), entryName),
                entryName);
            Assert.True(sky is not null, reason);
            Assert.Equal((256, 256, 1, 71), (sky.Width, sky.Height, sky.Frames.Count, sky.Period));
            Assert.Equal(texels, Sha256(sky.Frames[0]));
            Assert.Equal(row31, Sha256(sky.Row31));
            Assert.Equal(distinct, sky.Frames[0].Distinct().Count());
            Assert.DoesNotContain(sky.Frames[0], static texel => (texel & 1) != 0);
            Assert.Equal(colors, UsedColors(sky).Count);
            skies[stem] = sky;
        }

        Assert.Equal(0, StepsFrom(skies["sky1"], haze555, 0x0421));
        Assert.Equal(1, StepsFrom(skies["sky1"], haze444, 0x3DEF));
        Assert.Equal(0, StepsFrom(skies["l2sky"], haze555, 0x0421));
        Assert.Equal(2, StepsFrom(skies["l5sky"], haze444, 0x3DEF));
        Assert.Equal(0, StepsFrom(skies["l6sky"], haze555, 0x0421));

        var waterIndex = BattlespireBsiLookup.FindFirst(names, BattlespireBsiLookup.PatternFor("water2"));
        Assert.Equal(788, waterIndex);
        var (water, waterReason) = BattlespireWaterTexture.From(
            BsiFile.Parse(archive.Extract(entries[waterIndex]), "WATER2.BSI"), "WATER2.BSI");
        Assert.True(water is not null, waterReason);
        Assert.Equal((142, 1), (water.Period, water.TintIndex));
        Assert.Equal(WaterFrames, water.Frames.Select(static frame => Sha256(frame)));
        Assert.All(water.Frames, static frame => Assert.Equal(128 * 128, frame.Length));
        var all = water.Frames.SelectMany(static frame => frame).ToArray();
        Assert.Equal(Enumerable.Range(1, 12).Select(static k => (byte)(2 * k)), all.Distinct().Order());
        Assert.Equal(0.6589, Math.Round(all.Count(static texel => texel == 22) / (double)all.Length, 4));
    }

    /// <summary>
    ///     ⚑ The center pixel of a 641 x 481 view at frame 1 (50 ms) for every pin of the table above: the five skies at
    ///     pitch +80 (yaw 0), the three water lines at pitch -80 from their start heights, the yawed controls (R-2 of the
    ///     design review: at yaw 0 the center ray has u = v, so a mirrored map draws the same pixel there), and the three
    ///     under-water states (the eye below y 0 on line 4; below y 303 on line 3, once with the sky beyond the surface and
    ///     once nearer). The renderers are built by the world's loader from the retail files, as the scene builds them.
    /// </summary>
    [Fact]
    public async Task CenterPixels_AreTheReferences()
    {
        var gameData = GameData();
        var renderers = await RenderersAsync(gameData, TestContext.Current.CancellationToken);

        var mismatches = new List<string>();
        foreach (var (line, yaw, pitch, eyeY, under, word, nearMiss, reading) in Pins)
        {
            var renderer = renderers[line];
            var image = renderer.Describe(ViewWidth, ViewHeight,
                Camera(0, eyeY, 0, yaw, pitch, ViewWidth, ViewHeight), 1);
            var actual = renderer.Pixel(image, ViewWidth / 2, ViewHeight / 2);
            if (actual != word || image.UnderWater != under)
            {
                mismatches.Add(FormattableString.Invariant(
                    $"line {line} yaw {yaw} pitch {pitch} eye y {eyeY}: 0x{actual:X4} (under water {image.UnderWater}), expected 0x{word:X4} ({reading})"));
            }

            if (nearMiss != 0)
            {
                Assert.NotEqual(nearMiss, actual);
            }
        }

        Assert.True(mismatches.Count == 0, string.Join(Environment.NewLine, mismatches));
    }

    /// <summary>
    ///     ⚑ Lines 2 to 7 declare the environment (20 frames a second from frame 1, every input read): the skies SKY1.BSI 400
    ///     above the feet on line 2 and 600 above them on lines 3, 5, 6 and 7, over +-50 x the line's far; the water at
    ///     303, 0, 91 and 354 on lines 3 to 6 and none on 2 and 7; the clears (8, 8, 8) and, on the haze-444 lines 5 and 7,
    ///     (123, 123, 123). Line 1, a deathmatch line (8, L9) and DMKK's two lines keep their solid clears, with no reason.
    ///     Each water line's scene opens above its water: the eye at y -21 (L2), -232 (L4), -32 (L5) and -107 (L6), within
    ///     one unit (BMT truncates the exact drop). L5's Background line names its inputs and its Zones line its 20 door zone
    ///     records; L6's names INKEEP's water at 235.
    /// </summary>
    [Fact]
    public async Task Scenes_DeclareTheEnvironment_AboveTheirWater()
    {
        var gameData = GameData();
        var token = TestContext.Current.CancellationToken;
        await using var source = BattlespireWorldSource.Open(gameData);
        var catalog = await source.LoadCatalogAsync(token);

        foreach (var id in new[] { "battlespire/level/L1", "battlespire/level/L9", "battlespire/levels-txt/12",
                     "battlespire/levels-txt/13" })
        {
            var (_, plain) = await SceneAsync(source, catalog, id);
            Assert.IsType<ClassicSolidScreenBackground>(plain.Document.ScreenBackground);
            Assert.Null(plain.Environment);
            Assert.Null(plain.EnvironmentReason);
        }

        var expected = new (string Level, int Line, string? Sky, int Offset, double Size, int Water, byte Clear,
            double? Eye)[]
        {
            ("L3", 2, "SKY1.BSI", -400, 51_200, BattlespireWaterPlane.NoWater, 8, null),
            ("L2", 3, "L2SKY.BSI", -600, 66_800, 303, 8, -21),
            ("L4", 4, null, 0, 0, 0, 8, -232),
            ("L5", 5, "L5SKY.BSI", -600, 100_000, 91, 123, -32),
            ("L6", 6, "L6SKY.BSI", -600, 66_800, 354, 8, -107),
            ("L8", 7, "SKY1.BSI", -600, 175_000, BattlespireWaterPlane.NoWater, 123, null)
        };
        foreach (var (level, line, sky, offset, size, water, clear, eye) in expected)
        {
            var (entry, scene) = await SceneAsync(source, catalog, "battlespire/level/" + level);
            var background = Assert.IsType<BattlespireEnvironmentBackground>(scene.Document.ScreenBackground);
            ScreenBackgroundClock.Validate(background);
            var renderer = background.Renderer;
            Assert.Equal(line, renderer.Settings.Line);
            Assert.Equal((20d, 1L), (background.FramesPerSecond, background.FirstFrame));
            Assert.Empty(renderer.Reasons);
            Assert.True(renderer.ModelsUnderWater, level);
            Assert.Equal((clear, clear, clear), renderer.ClearColor);
            Assert.Equal(sky, renderer.Sky?.EntryName);
            if (sky is not null)
            {
                var sheet = renderer.Settings.Sky;
                Assert.NotNull(sheet);
                Assert.Equal(offset, sheet.PlaneOffset);
                Assert.Equal(size, sheet.Size);
            }

            Assert.Equal(water, renderer.Settings.WaterLevel);
            Assert.Equal(water != BattlespireWaterPlane.NoWater, renderer.DrawsWater);
            var pose = scene.Document.StartPose;
            Assert.NotNull(pose);
            var eyeY = -(double)pose.Position.Y / 256;
            Assert.False(renderer.IsUnderWater(eyeY), level + " opens under water at y " + eyeY);
            if (eye is { } pinned)
            {
                Assert.InRange(eyeY - pinned, -1, 1);
            }

            var details = BattlespireWorldInspection.DescribeSceneElement(entry, scene,
                BattlespireWorldLegend.GeometryElement);
            Assert.NotNull(details);
            var properties = details.Properties.ToDictionary(static pair => pair.Key, static pair => pair.Value);
            Assert.Equal(renderer.Summary(), properties["Background"]);
            if (level == "L5")
            {
                var text = properties["Background"];
                Assert.StartsWith("(123, 123, 123), GAME.EXE's frame clear 0x3DEF of LEVELS.TXT line 5 (Lv5, haze 444)",
                    text, StringComparison.Ordinal);
                Assert.Contains("; the sky sheet L5SKY.BSI (the first BSI.BSA entry GAME.EXE's findfirst L5SKY*.BSI " +
                                "matches; 256 x 256, full bright at HTBL row 31) 528 above the eye (600 above the feet)",
                    text, StringComparison.Ordinal);
                Assert.Contains("hazed one level a row by HAZE.444 (far 2000, start 8)", text, StringComparison.Ordinal);
                Assert.Contains("; the water plane WATER2.BSI at y 91 (8 frames of 142 ms, +-100,000 world units)",
                    text, StringComparison.Ordinal);
                Assert.StartsWith("20 door zone records (a door state", properties["Zones"], StringComparison.Ordinal);
            }
            else if (level == "L6")
            {
                Assert.StartsWith("1 door zone record (a door state", properties["Zones"], StringComparison.Ordinal);
                Assert.Contains("inkeep (OBJD ", properties["Zones"], StringComparison.Ordinal);
                Assert.Contains("): ambient 1024, water 235; this view shows", properties["Zones"],
                    StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    ///     ⚑ The door zone records of every BS6.BSA level that reads (the entry C, truncated, does not): 55 records in 27
    ///     files, every one with haze flag 0; L5's 20 in file order (their sub-levels, ambient codes and water, among them
    ///     INTOMB's code 6, INLUST's -1100, INMNTN's code 5 and 443, and one empty name), L6's one (inkeep, water 235) and
    ///     L8's one (indagon, no water). ⛔ Near miss: reading FLAD STRUs too (the census finds every one under an OBJD,
    ///     30 bytes long, so a FLAD walk adds none here; the synthetic test separates them).
    /// </summary>
    [Fact]
    public void ZoneRecords_AreTheCensus()
    {
        var gameData = GameData();
        using var levels = ArchiveReader.Open(Path.Combine(gameData, "BS6.BSA"));
        var unreadable = new List<string>();
        var records = new Dictionary<string, IReadOnlyList<Bs6ZoneRecord>>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in levels.ListFiles())
        {
            var bytes = levels.Extract(entry);
            if (bytes.Length < 4 || bytes[0] != (byte)'G' || bytes[1] != (byte)'N' || bytes[2] != (byte)'R' ||
                bytes[3] != (byte)'L')
            {
                continue;
            }

            try
            {
                var found = Bs6ZoneRecord.Find(Bs6File.Parse(bytes, entry.Name));
                if (found.Count > 0)
                {
                    records[entry.Name] = found;
                }
            }
            catch (InvalidDataException)
            {
                unreadable.Add(entry.Name);
            }
        }

        Assert.Equal(new[] { "C" }, unreadable);
        Assert.Equal(27, records.Count);
        Assert.Equal(55, records.Values.Sum(static found => found.Count));
        Assert.All(records.Values.SelectMany(static found => found), static zone =>
        {
            Assert.Equal(0, zone.HazeFlag);
            Assert.Equal(Bs6ZoneRecord.PayloadBytes, zone.PayloadLength);
        });
        Assert.Equal(L5Zones, records["L5.BS6"].Select(static zone => (zone.SubLevel, zone.AmbientCode, zone.WaterLevel)));
        Assert.Equal(new[] { ("inkeep", 4, 235) },
            records["L6.BS6"].Select(static zone => (zone.SubLevel, zone.AmbientCode, zone.WaterLevel)));
        Assert.Equal(new[] { ("indagon", 4, Bs6ZoneRecord.NoWater) },
            records["L8.BS6"].Select(static zone => (zone.SubLevel, zone.AmbientCode, zone.WaterLevel)));
    }

    /// <summary>
    ///     ⚑ A sub-level names the reached levels' door zone records that lead to it (the census of r09_census.json and the
    ///     verifier's v14): INTOMB L5's one (line 5, Lv5, ambient code 6 so 1536, water 5000), BARCKIN L5's two (ambient
    ///     1024, water 5000), INKEEP L6's one (water 235); L5, which a line reaches, gets none, and INTOMB's own Inspection
    ///     line names L5's record. ⛔ Near miss: counting every level's records, which would give INTOMB a second one, the
    ///     sub-level CATCOM's (ambient 1024, no water).
    /// </summary>
    [Fact]
    public async Task SubLevels_NameTheReachedRecordsThatLeadToThem()
    {
        var gameData = GameData();
        var token = TestContext.Current.CancellationToken;
        await using var source = BattlespireWorldSource.Open(gameData);
        var catalog = await source.LoadCatalogAsync(token);

        var (tombEntry, tomb) = await SceneAsync(source, catalog, "battlespire/level/INTOMB");
        var reference = Assert.Single(tomb.ZoneReferences);
        Assert.Equal((5, "Lv5", "L5", "intomb", 1536, 5000), (reference.Line, reference.Code, reference.LevelStem,
            reference.Record.SubLevel, reference.Record.Ambient, reference.Record.WaterLevel));
        var details = BattlespireWorldInspection.DescribeSceneElement(tombEntry, tomb,
            BattlespireWorldLegend.GeometryElement);
        Assert.NotNull(details);
        var named = Assert.Single(details.Properties,
            static property => property.Key == BattlespireWorldInspection.ZoneReferencesProperty).Value;
        Assert.Contains("L5 (LEVELS.TXT line 5, Lv5), OBJD ", named, StringComparison.Ordinal);
        Assert.Contains(": ambient 1536, water 5000; this view shows the level as loaded alone", named,
            StringComparison.Ordinal);
        Assert.DoesNotContain("CATCOM", named, StringComparison.OrdinalIgnoreCase);

        var (_, barracks) = await SceneAsync(source, catalog, "battlespire/level/BARCKIN");
        Assert.Equal(2, barracks.ZoneReferences.Count);
        Assert.All(barracks.ZoneReferences, static found =>
            Assert.Equal(("L5", 1024, 5000), (found.LevelStem, found.Record.Ambient, found.Record.WaterLevel)));
        var (_, keep) = await SceneAsync(source, catalog, "battlespire/level/INKEEP");
        var keepReference = Assert.Single(keep.ZoneReferences);
        Assert.Equal(("L6", 6, 235), (keepReference.LevelStem, keepReference.Line, keepReference.Record.WaterLevel));
        var (_, five) = await SceneAsync(source, catalog, "battlespire/level/L5");
        Assert.Empty(five.ZoneReferences);
    }

    /// <summary>The retail GAMEDATA, or a skip.</summary>
    private static string GameData()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        Assert.SkipWhen(!File.Exists(Path.Combine(gameData, "BS6.BSA")), RealAssetPaths.SkipMessage("BS6.BSA"));
        Assert.SkipWhen(!File.Exists(Path.Combine(gameData, "BSI.BSA")), RealAssetPaths.SkipMessage("BSI.BSA"));
        return gameData;
    }

    /// <summary>A loose GAMEDATA file by name without regard to case.</summary>
    private static string Loose(string gameData, string name)
    {
        var path = Directory.EnumerateFiles(gameData).FirstOrDefault(candidate =>
            string.Equals(Path.GetFileName(candidate), name, StringComparison.OrdinalIgnoreCase));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(name));
        return path;
    }

    /// <summary>The renderers of lines 2 to 7, built by the world's loader from the retail files.</summary>
    private static async Task<Dictionary<int, BattlespireEnvironmentRenderer>> RenderersAsync(string gameData,
        CancellationToken token)
    {
        var table = BattlespireLevelTable.Parse(
            await File.ReadAllBytesAsync(Path.Combine(gameData, BattlespireLevelTable.FileName), token));
        using var levels = ArchiveReader.Open(Path.Combine(gameData, "BS6.BSA"));
        using var files = new RetailFiles(gameData);
        var environment = new BattlespireWorldEnvironment();
        var renderers = new Dictionary<int, BattlespireEnvironmentRenderer>();
        for (var line = 2; line <= 7; line++)
        {
            var row = table.Rows.Single(candidate => candidate.Line == line);
            var entry = levels.ListFiles().Single(candidate =>
                string.Equals(candidate.Name, row.FileName, StringComparison.OrdinalIgnoreCase));
            var settings = BattlespireEnvironmentSettings.From(row, Bs6File.Parse(levels.Extract(entry), entry.Name));
            var (background, reason) = await environment.LoadAsync(settings, files.ReadAsync, token);
            Assert.True(background is not null, "line " + line + ": " + reason);
            Assert.Empty(background.Renderer.Reasons);
            renderers[line] = background.Renderer;
        }

        return renderers;
    }

    private static async Task<(WorldEntry Entry, BattlespireWorldSceneResult Scene)> SceneAsync(
        BattlespireWorldSource source, WorldCatalog catalog, string entryId)
    {
        Assert.True(catalog.TryGetEntry(entryId, out var entry), "the catalog lists " + entryId);
        var scene = await source.LoadSceneAsync(entry, TestContext.Current.CancellationToken);
        Assert.NotNull(scene);
        return (entry, scene);
    }

    /// <summary>A value for each of the 32 inputs.</summary>
    private static int[] PerInput(Func<int, int> value)
    {
        return [.. Enumerable.Range(0, BattlespireColorTables.Inputs).Select(value)];
    }

    private static int[] RedAtLevelZero(BattlespireColorTables table)
    {
        return [.. Enumerable.Range(0, BattlespireColorTables.Inputs)
            .Select(input => table.Entry(BattlespireColorTables.Red, 0, input) >> 10)];
    }

    private static int[] BlueAtLevelZero(BattlespireColorTables table)
    {
        return [.. Enumerable.Range(0, BattlespireColorTables.Inputs)
            .Select(input => (int)table.Entry(BattlespireColorTables.Blue, 0, input))];
    }

    /// <summary>Whether every color comes back unchanged at a level (every channel's every input).</summary>
    private static bool IsIdentity(BattlespireColorTables table, int level)
    {
        for (var input = 0; input < BattlespireColorTables.Inputs; input++)
        {
            if (table.Entry(BattlespireColorTables.Red, level, input) != input << 10 ||
                table.Entry(BattlespireColorTables.Green, level, input) != input << 5 ||
                table.Entry(BattlespireColorTables.Blue, level, input) != input)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The row-31 colors a sky's texels draw (texel t draws word t / 2).</summary>
    private static HashSet<ushort> UsedColors(BattlespireSkyTexture sky)
    {
        return [.. sky.Frames[0].Select(texel => sky.Row31[texel >> 1])];
    }

    /// <summary>The largest channel step between a sky color at haze level 0 and the clear, over the colors it draws.</summary>
    private static int StepsFrom(BattlespireSkyTexture sky, BattlespireColorTables table, ushort clear)
    {
        var worst = 0;
        foreach (var color in UsedColors(sky))
        {
            var hazed = table.Lookup(0, color);
            for (var shift = 0; shift <= 10; shift += 5)
            {
                worst = Math.Max(worst, Math.Abs(((hazed >> shift) & 31) - ((clear >> shift) & 31)));
            }
        }

        return worst;
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The SHA-256 of a row of x555 words as stored (little-endian).</summary>
    private static string Sha256(IReadOnlyList<ushort> words)
    {
        var bytes = new byte[words.Count * 2];
        for (var k = 0; k < words.Count; k++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(k * 2), words[k]);
        }

        return Sha256(bytes);
    }

    /// <summary>
    ///     The retail files as the classic companions answer them: a findfirst pattern by the first BSI.BSA entry in
    ///     directory order it matches, a table from GAMEDATA without regard to case.
    /// </summary>
    private sealed class RetailFiles : IDisposable
    {
        private readonly ArchiveHandle _archive;
        private readonly IReadOnlyList<ArchiveEntry> _entries;
        private readonly string _gameData;

        public RetailFiles(string gameData)
        {
            _gameData = gameData;
            _archive = ArchiveReader.Open(Path.Combine(gameData, "BSI.BSA"));
            _entries = _archive.ListFiles();
        }

        public ValueTask<(byte[]? Bytes, string? Name, string? Reason)> ReadAsync(string request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (BattlespireBsiLookup.IsPattern(request))
            {
                foreach (var entry in _entries)
                {
                    if (BattlespireBsiLookup.Matches(request, entry.Name))
                    {
                        return ValueTask.FromResult<(byte[]?, string?, string?)>(
                            (_archive.Extract(entry), entry.Name, null));
                    }
                }

                return ValueTask.FromResult<(byte[]?, string?, string?)>(
                    (null, null, "no BSI.BSA entry matches " + request));
            }

            var path = Directory.EnumerateFiles(_gameData).FirstOrDefault(candidate =>
                string.Equals(Path.GetFileName(candidate), request, StringComparison.OrdinalIgnoreCase));
            return ValueTask.FromResult<(byte[]?, string?, string?)>(path is null
                ? (null, null, "GAMEDATA holds no " + request)
                : (File.ReadAllBytes(path), Path.GetFileName(path), null));
        }

        public void Dispose()
        {
            _archive.Dispose();
        }
    }
}
