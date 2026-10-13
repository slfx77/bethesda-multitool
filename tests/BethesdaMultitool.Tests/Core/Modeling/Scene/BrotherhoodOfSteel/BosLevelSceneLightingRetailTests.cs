using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the S11 world vertex lighting on the retail discs. Every figure was measured
///     beforehand by the S11 package's scripts (TestOutput/bos-s11-lighting-20261013 scratch/scripts: census_s11.py, a
///     Python mirror of the rule written from the V-LIGHT reports; pins_s11.py; bake_sizes.py), whose PS2 light set and
///     lit counts equal the V-LIGHT verifier's census on 53 of 54 levels (DOCKS_1 differs by its start-up light, which the
///     verifier recorded but did not measure), and whose pinned elements equal the verifier's shipped-code emulation
///     (out/emu_pins.json, VU1 programs 70 and 72 and the builder 0x00170290 run instruction by instruction) on every pool
///     vertex. Nothing is read back from the code under test.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneLightingRetailTests
{
    private const string Bar = "DATA/C1/BAR/BAR.DDF";

    /// <summary>
    ///     The PS2 census per level directory: kept lights, pool vertices, lit pool vertices (not the unlit color) and
    ///     elements of one color (census_s11.py, the EE half toward zero).
    /// </summary>
    private static readonly Dictionary<string, (int Kept, long Pool, long Lit, int Constant)> Ps2Census =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["BAR"] = (3, 99941, 3939, 384),
            ["BRDG_1"] = (16, 230730, 28837, 512),
            ["BRDG_2"] = (66, 400500, 112911, 666),
            ["CRB_1A"] = (0, 297996, 0, 1505),
            ["CRB_1B"] = (19, 316739, 35296, 1288),
            ["CRB_2"] = (12, 365852, 19411, 1572),
            ["CRB_3"] = (22, 310784, 40594, 1194),
            ["CRB_4"] = (20, 433468, 48259, 1449),
            ["CRB_5"] = (0, 477362, 0, 2062),
            ["CRB_6"] = (0, 541148, 0, 2210),
            ["CRTR_1"] = (13, 500898, 14190, 1861),
            ["CRTR_2"] = (1, 276342, 4426, 1621),
            ["CRTR_B"] = (5, 32941, 7163, 238),
            ["DCKS_1"] = (47, 449114, 80109, 1688),
            ["DCKS_2"] = (32, 396132, 46570, 1508),
            ["DCKS_3"] = (44, 440995, 88552, 1532),
            ["DCKS_B"] = (30, 293969, 54075, 895),
            ["FACL_1"] = (22, 363066, 17580, 1727),
            ["FACL_2"] = (27, 367602, 24480, 1818),
            ["FACL_3"] = (19, 380615, 17373, 1766),
            ["FACL_B"] = (4, 126854, 8506, 702),
            ["GARDEN"] = (49, 415669, 18096, 1846),
            ["LAB_1"] = (33, 487422, 33089, 2341),
            ["LAB_1B"] = (41, 401256, 51701, 1854),
            ["LAB_2A"] = (35, 433339, 45810, 1925),
            ["LAB_2B"] = (0, 714349, 0, 3257),
            ["LAB_3A"] = (66, 506969, 120546, 1864),
            ["LAB_3B"] = (31, 265063, 82605, 751),
            ["LAB_4"] = (9, 99064, 20589, 331),
            ["LAB_BA"] = (46, 167921, 51802, 911),
            ["LAB_BB"] = (12, 167434, 43190, 819),
            ["MILL_1"] = (2, 230893, 1840, 488),
            ["MILL_2"] = (15, 347110, 6620, 1365),
            ["MILL_3"] = (26, 514996, 41556, 2900),
            ["MILL_4"] = (15, 277919, 19573, 1093),
            ["MILL_B"] = (12, 103186, 18779, 346),
            ["PIT"] = (8, 115971, 21790, 289),
            ["RESD_1"] = (6, 497789, 7144, 1953),
            ["RESD_2"] = (2, 169612, 4570, 811),
            ["RESD_3"] = (9, 427873, 7703, 1655),
            ["RESD_B"] = (8, 177906, 12105, 714),
            ["RINS_1"] = (1, 431085, 377, 2235),
            ["RINS_2"] = (33, 474901, 40017, 1882),
            ["RINS_3"] = (31, 324093, 20449, 2690),
            ["RINS_B"] = (8, 70676, 9317, 655),
            ["TUTOR"] = (0, 403701, 0, 1424),
            ["T_GAZ"] = (0, 40366, 0, 185),
            ["VTWR_1"] = (15, 228442, 17587, 994),
            ["VTWR_2"] = (7, 305038, 10173, 1473),
            ["VTWR_B"] = (8, 128940, 6594, 488),
            ["WARE_1"] = (15, 265746, 10006, 986),
            ["WARE_2"] = (15, 229393, 16989, 919),
            ["WARE_3"] = (14, 196276, 8493, 896),
            ["WARE_B"] = (3, 75995, 554, 434)
        };

    /// <summary>The Xbox census per level directory, under the PS2 rule (census_s11.py; the disc ships no LAB_2b world).</summary>
    private static readonly Dictionary<string, (int Kept, long Pool, long Lit, int Constant)> XboxCensus =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["BAR"] = (3, 99622, 4123, 471),
            ["BRDG_1"] = (16, 231650, 29235, 508),
            ["BRDG_2"] = (66, 395676, 111106, 665),
            ["CRB_1a"] = (0, 286972, 0, 1505),
            ["CRB_1b"] = (19, 305366, 35663, 1288),
            ["CRB_2"] = (12, 348887, 19072, 1572),
            ["CRB_3"] = (22, 298446, 40067, 1194),
            ["CRB_4"] = (20, 402200, 45425, 1449),
            ["CRB_5"] = (0, 451022, 0, 2063),
            ["CRB_6"] = (0, 529333, 0, 2210),
            ["CRTR_1"] = (13, 428543, 13437, 1861),
            ["CRTR_2"] = (1, 235026, 3827, 1621),
            ["CRTR_B"] = (5, 29860, 6365, 238),
            ["DCKS_1"] = (47, 428392, 75614, 1688),
            ["DCKS_2"] = (32, 395394, 47020, 1508),
            ["DCKS_3"] = (44, 437891, 87370, 1532),
            ["DCKS_B"] = (30, 283137, 52865, 895),
            ["FACL_1"] = (22, 349871, 16197, 1727),
            ["FACL_2"] = (27, 348838, 22266, 1821),
            ["FACL_3"] = (19, 363079, 15758, 1769),
            ["FACL_B"] = (4, 120552, 7782, 702),
            ["GARDEN"] = (49, 422281, 19522, 1846),
            ["LAB_1"] = (33, 463238, 32130, 2342),
            ["LAB_1b"] = (41, 380790, 48615, 1854),
            ["LAB_2a"] = (35, 418812, 43106, 1926),
            ["LAB_3a"] = (66, 480940, 115751, 1864),
            ["LAB_3b"] = (31, 246870, 76964, 751),
            ["LAB_4"] = (9, 93237, 20329, 331),
            ["LAB_Ba"] = (46, 160215, 50757, 911),
            ["LAB_Bb"] = (12, 159848, 42064, 819),
            ["MILL_1"] = (2, 226419, 1776, 487),
            ["MILL_2"] = (15, 355354, 6249, 1365),
            ["MILL_3"] = (26, 489136, 42227, 2900),
            ["MILL_4"] = (15, 270035, 18378, 1093),
            ["MILL_B"] = (12, 95180, 17386, 346),
            ["PIT"] = (8, 112391, 20048, 289),
            ["RESD_1"] = (6, 485099, 7025, 1953),
            ["RESD_2"] = (2, 165429, 4292, 811),
            ["RESD_3"] = (9, 421606, 7472, 1655),
            ["RESD_B"] = (8, 171296, 9535, 714),
            ["RINS_1"] = (1, 414365, 329, 2235),
            ["RINS_2"] = (33, 447366, 31205, 1882),
            ["RINS_3"] = (31, 280736, 16553, 2690),
            ["RINS_B"] = (8, 61909, 7474, 655),
            ["TUTOR"] = (0, 405977, 0, 1424),
            ["t_gaz"] = (0, 39546, 0, 229),
            ["VTWR_1"] = (15, 229609, 17766, 994),
            ["VTWR_2"] = (7, 304766, 10248, 1473),
            ["VTWR_B"] = (8, 128510, 6861, 488),
            ["WARE_1"] = (15, 260344, 10209, 986),
            ["WARE_2"] = (15, 220409, 16728, 919),
            ["WARE_3"] = (14, 188541, 8506, 896),
            ["WARE_B"] = (3, 75829, 519, 434)
        };

    /// <summary>
    ///     The pinned elements: level directory, element, and the SHA-256 of every pool vertex's R, G, B, A in batch order as
    ///     the shipped-code emulation wrote them (out/emu_pins.json via pins_s11.py).
    /// </summary>
    private static readonly (string Code, int Element, string Emulator)[] Pins =
    [
        ("RESD_3", 20, "0541c5f01df4397c040a13873a7c9a0216ea370d59fe8435656f78f177b03437"),
        ("RESD_3", 25, "066d8096a26ecff6dfc9f15bb84f6e448937b9db38762fcc823fb76a254fc913"),
        ("MILL_2", 104, "42dbbfc29cef5b41f3616ae4182cabc58a40724993d5669ef66a1ca54f49edf3"),
        ("MILL_2", 1142, "04d8c0d499e6183203994d4170f9c98b4a387d31172e7bb2f4637d15c2b236ab"),
        ("DCKS_3", 92, "ccf76599e2bde376a6c72fcc06a856c3b735e30fe638e3a2af0368a5fe9f8c85"),
        ("DCKS_3", 240, "e79d5eb7bb74c9d84e94e88ba0cd31d94e200a7641863dc651905d87decfac5d"),
        ("FACL_2", 123, "30e546fe190e2a25c14b558f8552f032e6385cb58b775f920a66ae4d47a6638e"),
        ("LAB_3A", 1081, "318a592db040aa9e9ba04839d03cdd66b10103065051e1ab58a87cdce9f0131d"),
        ("LAB_4", 21, "93e9ed28c295df4a249b01d3c4e7fc8d6d8609c4754101f2900f5cdd1900e5b6"),
        ("CRB_1A", 10, "9601294dd8cb54b1210f9e68994ff6e850eee0bb3678b2d125cd45fe92ecee74")
    ];

    /// <summary>RESD_3 element 20 toward zero: the emulation's colors but one vertex (batch 4, pool 14) a unit lower in B.</summary>
    private const string Residence3TowardZero = "ffd20a3a2fa63d9e124ae37e0eac9ff84f3d27a76cdf6e175bc87f0888f0156e";

    private static readonly int[] DocksStartCandidates = [5, 46];

    private static readonly string[] HiddenCallNames = ["eLight1", "eLight2", "eLight3", "eLight4"];

    private static readonly int[] DocksControlCandidates = [5];

    /// <summary>
    ///     ⚑ Every PS2 level lights as the census: per level the kept lights, pool vertices, lit pool vertices and elements
    ///     of one color; in all 80,213 drawn elements (S4's 81,291 less 1,078 water quads), 16,799,441 pool vertices,
    ///     1,401,935 lit (8.35%) in 9,270 elements, 3,064,653 above 0x80 on a channel, 3,704 whose alpha a light raises,
    ///     70,972 elements of one color, 12,275 listing a light, 3 listing more than three; 986 lights constructed, 977 kept,
    ///     3 expiring (BRDG_2), 2 outside the grid (LAB_2a), 4 hidden at start (LAB_4); the bake: 9,238 lit textured elements
    ///     bake truecolor, 764 untextured carry vertex colors, the rest bake their palettes.
    ///     ⛔ Control: every level is held to its own line, so a level read otherwise fails by name (the start-up entries
    ///     alone move LAB_4 by 3,401 lit vertices and DOCKS_1 by 3,210, see their tests). These counts cannot tell the EE
    ///     roundings apart (to nearest moves 60 pool vertices by a unit and no count); the pinned elements can.
    /// </summary>
    [Fact]
    public async Task EveryPs2Level_LightsAsTheCensus()
    {
        var build = RequirePs2Build();
        var census = new Census();
        foreach (var level in new BosLevelLocator(build).Levels)
        {
            await WithWorldAsync(build, level.DataFilePath, (inputs, world) =>
            {
                census.Add(level.Code, inputs, world, Ps2Census);
                return true;
            });
        }

        Assert.Equal(54, census.Levels);
        Assert.Empty(census.Mismatches);
        Assert.Equal((80213, 16799441L, 1401935L, 9270), (census.Elements, census.Pool, census.Lit, census.LitElements));
        Assert.Equal((3064653L, 3704L, 70972, 12275, 3), (census.AboveUnit, census.Alpha, census.Constant,
            census.CandidateElements, census.MoreThanThree));
        Assert.Equal((986, 977), (census.Lights, census.Kept));
        Assert.Equal("Expiring 3, HiddenAtStart 4, Kept 977, OutsideGrid 2", census.DispositionText());
        Assert.Equal((9238, 764, 80213 - 9238 - 764), (census.Texels, census.VertexColors, census.Palette));
        Assert.Equal(0, census.Unlightable);
    }

    /// <summary>
    ///     ⚑ LAB_4's start-up script hides eLight1..4 (callStart at its run counter 10, V-LIGHT verifier): 13 lights
    ///     constructed, the 4 placed under those call names HiddenAtStart, 9 kept; 20,589 pool vertices lit; element 320,
    ///     which only a hidden light reaches, lists none and keeps the unlit color on all 575 pool vertices.
    ///     ⛔ Control: without the start-up entries all 13 are kept, 23,990 pool vertices are lit, and element 320 lists a
    ///     light and is lit on all 575 (pins_s11.py).
    /// </summary>
    [Fact]
    public async Task Lab4_HidesItsStartUpLights()
    {
        var build = RequirePs2Build();
        var path = LevelPath(build, "LAB_4");

        var (scene, control) = await WithWorldAsync(build, path, (inputs, world) =>
        {
            var hidden = world.Lighting.Set;
            Assert.Equal((13, 9), (hidden.Lights.Count, hidden.Kept.Count));
            Assert.Equal(HiddenCallNames,
                hidden.Lights.Where(static light => light.Disposition == BosWorldLightDisposition.HiddenAtStart)
                    .Select(static light => light.Origin.CallName!).Order(StringComparer.Ordinal).ToArray());
            Assert.Equal(20589L, world.Lighting.LitVertices);
            var element = Assert.IsType<BosLevelSceneElementLight>(world.Elements[320].Light);
            Assert.Equal((0, 575), (element.Lit, element.Colors.Length));
            Assert.Empty(element.Candidates);

            var relit = Relight(inputs, world, BosGroundArithmetic.TowardZero, false);
            var controlElement = relit.Lighting.Light(inputs.Level.World.Elements[320], world.Elements[320].Packet,
                world.Elements[320].MeshRecord);
            return ((hidden.Kept.Count, world.Lighting.LitVertices),
                (relit.Lighting.Set.Kept.Count, relit.Lit, controlElement.Lit, controlElement.Candidates.Count));
        });

        Assert.Equal((9, 20589L), scene);

        // ⛔ Control: the start-up hide left out.
        Assert.Equal((13, 23990L, 575, 1), control);
    }

    /// <summary>
    ///     ⚑ DOCKS_1's start-up script creates LIGHT_orange_large at (2343, 1254) and the ground there + 20 (initLights,
    ///     createObjectParam 0x00123E38; the ground query answers 0 there, so z is 20): 47 kept, the start light last (grid
    ///     index 46); 80,109 pool vertices lit; element 101 lists lights 5 and 46 and is lit on all 1,468 pool vertices.
    ///     ⛔ Control: without the start-up entries 46 are kept, 76,899 pool vertices are lit and element 101 lists only light
    ///     5, lit on 335 (pins_s11.py).
    /// </summary>
    [Fact]
    public async Task Docks1_AddsItsStartUpLight()
    {
        var build = RequirePs2Build();
        var path = LevelPath(build, "DCKS_1");

        var control = await WithWorldAsync(build, path, (inputs, world) =>
        {
            var set = world.Lighting.Set;
            Assert.Equal(47, set.Kept.Count);
            var start = set.Kept[^1];
            Assert.True(start.Origin.StartScript);
            Assert.Equal((2343f, 1254f, 20f), (start.X, start.Y, start.Z));
            Assert.Equal<float?>(0f, set.StartGround);
            Assert.Equal("LIGHT_orange_large", set.StartLight!.RecordName);
            Assert.Equal(80109L, world.Lighting.LitVertices);
            var element = Assert.IsType<BosLevelSceneElementLight>(world.Elements[101].Light);
            Assert.Equal(DocksStartCandidates, element.Candidates);
            Assert.Equal((1468, 1468), (element.Lit, element.Colors.Length));

            var relit = Relight(inputs, world, BosGroundArithmetic.TowardZero, false);
            var controlElement = relit.Lighting.Light(inputs.Level.World.Elements[101], world.Elements[101].Packet,
                world.Elements[101].MeshRecord);
            Assert.Equal(DocksControlCandidates, controlElement.Candidates);
            return (relit.Lighting.Set.Kept.Count, relit.Lit, controlElement.Lit);
        });

        // ⛔ Control: the start-up light left out.
        Assert.Equal((46, 76899L, 335), control);
    }

    /// <summary>
    ///     ⚑ Ten elements equal the shipped-code emulation on every pool vertex (6,483 in all): candidates from none (CARB_1a
    ///     element 10, whose (120, 120, 100, 128) is B (100, 100, 90) + A (20, 20, 10)) to four (LAB_3a element 1081), over
    ///     six levels, with the EE half toward zero on nine and to nearest on all ten; DOCKS_3 element 92's batch 3 pool 7
    ///     is (149, 207, 189, 128), where the float64 world formula gives (148, 207, 188).
    ///     ⛔ Control: toward zero, RESD_3 element 20 differs from the emulation on exactly one vertex (batch 4, pool 14: B
    ///     57 against 58), so the hash can see a single unit; the boot ambient (32, 32, 32) as A would make CARB_1a's
    ///     (132, 132, 122).
    /// </summary>
    [Fact]
    public async Task PinnedElements_MatchTheShippedCodeEmulation()
    {
        var build = RequirePs2Build();
        foreach (var group in Pins.GroupBy(static pin => pin.Code))
        {
            await WithWorldAsync(build, LevelPath(build, group.Key), (inputs, world) =>
            {
                var nearest = BosLevelSceneLighting.Build(inputs, world.Textures.Ambient, BosGroundArithmetic.ToNearest);
                foreach (var (code, index, emulator) in group)
                {
                    var outcome = world.Elements[index];
                    var light = Assert.IsType<BosLevelSceneElementLight>(outcome.Light);
                    var towardZero = Hash(light.Colors);
                    var toNearest = Hash(nearest.Light(inputs.Level.World.Elements[index], outcome.Packet,
                        outcome.MeshRecord).Colors);
                    Assert.Equal(emulator, toNearest);
                    if (code == "RESD_3" && index == 20)
                    {
                        Assert.Equal(Residence3TowardZero, towardZero);
                        Assert.Equal(new BosWorldVertexColor(35, 55, 57, 100), light.Colors[light.BatchStarts[4] + 14]);
                    }
                    else
                    {
                        Assert.Equal(emulator, towardZero);
                    }

                    if (code == "DCKS_3" && index == 92)
                    {
                        Assert.Equal(new BosWorldVertexColor(149, 207, 189, 128), light.Colors[light.BatchStarts[3] + 7]);
                    }

                    if (code == "CRB_1A")
                    {
                        Assert.All(light.Colors, static color => Assert.Equal(new BosWorldVertexColor(120, 120, 100, 128),
                            color));
                    }
                }

                return true;
            });
        }

        // ⛔ Control: the one vertex the roundings split, and the boot ambient.
        Assert.NotEqual(Residence3TowardZero, Pins[0].Emulator);
        Assert.NotEqual(new BosWorldVertexColor(120, 120, 100, 128),
            BosWorldLighting.Unlit((32, 32, 32), new BosWorldVertexColor(100, 100, 90, 128)));
    }

    /// <summary>
    ///     ⚑ A conversion read of BAR (B = A' = 0x80 neutral, A = 0, 3 lights): 41 lit textured elements bake truecolor
    ///     images at texel centers and 16 of them, flag-0x10 elements with darkening batches, bake their darkening image
    ///     too: 57 truecolor PNGs (IHDR color type 2 or 6), each one an image whose details name the texel bake; the other
    ///     384 drawn elements bake indexed PNGs (color type 3); every truecolor texel is counted once as inside a triangle,
    ///     extended from one, or unreached. The lighting rows and diagnostics name the rules and the census.
    ///     ⛔ Control: an inspection read of the same level binds the same images without a payload.
    /// </summary>
    [Fact]
    public async Task Bar_BakesItsLitElementsIntoTruecolorImages()
    {
        var build = RequirePs2Build();
        var document = await ReadDocumentAsync(build, Bar, ModelReadPurpose.Conversion);

        var row = Rows(document, BosLevelSceneLightingNativeState.LightingKind).Single();
        var census = row["census"]!;
        Assert.Equal((425, 99941L, 3939L, 384), (census["elements"]!.GetValue<int>(),
            census["poolVertices"]!.GetValue<long>(), census["litVertices"]!.GetValue<long>(),
            census["constantElements"]!.GetValue<int>()));
        Assert.Equal(3, row["dispositions"]!["Kept"]!.GetValue<int>());
        var bake = row["bake"]!;
        Assert.Equal((384, 41, 0, 57), (bake["Palette"]!.GetValue<int>(), bake["Texels"]!.GetValue<int>(),
            bake["VertexColors"]!.GetValue<int>(), bake["texelImages"]!.GetValue<int>()));
        var images = document.Images.Select(static image => image.Source)
            .Where(static source => source?.Derivation?.Recipe == BosLevelSceneTextures.DecodeRecipe)
            .Select(static source => source!).ToList();
        var truecolor = images.Where(static source => ColorType(source) is 2 or 6).ToList();
        Assert.Equal(57, truecolor.Count);
        Assert.All(truecolor, static source => Assert.Contains("\"lightBake\":\"texels\"",
            source.Derivation!.DetailsJson, StringComparison.Ordinal));
        Assert.All(images.Except(truecolor), static source => Assert.Equal(3, ColorType(source)));
        var texels = truecolor.Sum(static source =>
            (long)Assert.NotNull(source.Descriptor.Width) * Assert.NotNull(source.Descriptor.Height));
        Assert.Equal(texels, bake["inside"]!.GetValue<long>() + bake["extended"]!.GetValue<long>() +
                             bake["unreached"]!.GetValue<long>());
        Assert.InRange(bake["conflicting"]!.GetValue<long>(), 0, bake["inside"]!.GetValue<long>());
        Assert.StartsWith("Vertex lighting (" + BosLevelSceneFormat.VertexLightRuleId + ")",
            Message(document, BosLevelSceneDiagnostics.Lighting), StringComparison.Ordinal);
        Assert.StartsWith("384 textured element(s) of one vertex color bake it into their palettes, exact; 41 lit",
            Message(document, BosLevelSceneDiagnostics.LightBake), StringComparison.Ordinal);

        // ⛔ Control: the inspection read.
        var inspection = await ReadDocumentAsync(build, Bar, ModelReadPurpose.Inspection);
        Assert.Equal(document.Images.Count, inspection.Images.Count);
        Assert.All(inspection.Images.Select(static image => image.Source)
                .Where(static source => source?.Derivation?.Recipe == BosLevelSceneTextures.DecodeRecipe),
            static source => Assert.Null(source!.Derivation!.Payload));
    }

    /// <summary>
    ///     ⚑ Every Xbox level lights by the PS2 rule (Assumed, the Xbox lighting rule) as the census: per level the kept
    ///     lights, pool vertices (the mesh records' SHORT3 positions), lit pool vertices and elements of one color; in all
    ///     77,106 drawn elements, 15,445,840 pool vertices, 1,343,216 lit, 67,849 of one color; the same 986 lights and 977
    ///     kept as the PS2 (the records and the placements are the PS2's); the lighting row names the Xbox rule.
    ///     ⛔ Control: the PS2 disc's per-level figures differ on every level with a light (other meshes, other pools).
    /// </summary>
    [Fact]
    public async Task EveryXboxLevel_LightsByThePs2Rule()
    {
        var root = RequireXboxTree();
        var census = new Census();
        foreach (var level in new BosLevelLocator(root).Levels)
        {
            if (level.Code.Equals("LAB_2b", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            await WithWorldAsync(root, level.DataFilePath, (inputs, world) =>
            {
                census.Add(level.Code, inputs, world, XboxCensus);
                Assert.Equal(BosPlatform.Xbox, inputs.Level.Platform);
                return true;
            });
        }

        Assert.Equal(53, census.Levels);
        Assert.Empty(census.Mismatches);
        Assert.Equal((77106, 15445840L, 1343216L, 67849), (census.Elements, census.Pool, census.Lit, census.Constant));
        Assert.Equal((986, 977), (census.Lights, census.Kept));
        var document = await ReadDocumentAsync(root, "resx/c2/DCKS_3/DCKS_3.ddf", ModelReadPurpose.Inspection);
        var rules = Rows(document, BosLevelSceneLightingNativeState.LightingKind).Single()["rules"]!.AsArray();
        Assert.Contains(rules, static rule => rule!["id"]!.GetValue<string>() == BosLevelSceneFormat.XboxLightingRuleId);

        // ⛔ Control: the PS2 figures.
        Assert.All(XboxCensus.Where(static pair => pair.Value.Kept > 0),
            static pair => Assert.NotEqual(Ps2Census[pair.Key], pair.Value));
    }

    /// <summary>A level's lighting rebuilt and every drawable element relit (the census controls).</summary>
    private static (BosLevelSceneLighting Lighting, long Lit) Relight(BosLevelSceneInputs inputs,
        BosLevelSceneWorldResult world, BosGroundArithmetic arithmetic, bool startScripts)
    {
        var lighting = BosLevelSceneLighting.Build(inputs, world.Textures.Ambient, arithmetic, startScripts);
        var elements = inputs.Level.World.Elements;
        for (var i = 0; i < elements.Count; i++)
        {
            var outcome = world.Elements[i];
            if (outcome.Light is not null)
            {
                lighting.Light(elements[i], outcome.Packet, outcome.MeshRecord);
            }
        }

        return (lighting, lighting.LitVertices);
    }

    private static string Hash(BosWorldVertexColor[] colors)
    {
        var bytes = new byte[4 * colors.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            (bytes[4 * i], bytes[4 * i + 1], bytes[4 * i + 2], bytes[4 * i + 3]) =
                (colors[i].Red, colors[i].Green, colors[i].Blue, colors[i].Alpha);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The PNG payload's IHDR color type (byte 25).</summary>
    private static int ColorType(SceneImageSource source)
    {
        var payload = source.Derivation!.Payload!;
        return payload.Content[25];
    }

    private static string LevelPath(string root, string code)
    {
        return new BosLevelLocator(root).Levels
            .Single(level => level.Code.Equals(code, StringComparison.OrdinalIgnoreCase)).DataFilePath;
    }

    /// <summary>Loads a level and builds its world document by inspection (no pixel), then hands both to <paramref name="use" />.</summary>
    private static async Task<T> WithWorldAsync<T>(string root, string path,
        Func<BosLevelSceneInputs, BosLevelSceneWorldResult, T> use)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = new FolderAssetSource(root);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var item = Item(source, root, path);
        await using var stream = await item.OpenReadAsync(token);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                companionResolver: levels.ResolveAsync, purpose: ModelReadPurpose.Inspection);
            var bytes = await File.ReadAllBytesAsync(FullPath(root, path), token);
            var inputs = BosLevelSceneLoad.Load(item, context, bytes, token);
            var world = BosLevelSceneWorld.Build(inputs, ModelReadPurpose.Inspection, BosLevelSceneTextureCodec.Instance,
                token);
            return use(inputs, world);
        }
        finally
        {
            await cache.DisposeAsync();
        }
    }

    private static async Task<ModelDocument> ReadDocumentAsync(string root, string path, ModelReadPurpose purpose)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = new FolderAssetSource(root);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var item = Item(source, root, path);
        await using var stream = await item.OpenReadAsync(token);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                companionResolver: levels.ResolveAsync, purpose: purpose);
            var result = new BosLevelSceneModelReader().Read(item, context, token);
            SceneValidation.ValidateStructure(result.Document, token);
            return result.Document;
        }
        finally
        {
            await cache.DisposeAsync();
        }
    }

    private static ModelSourceItem Item(FolderAssetSource source, string root, string path)
    {
        var full = FullPath(root, path);
        return new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, path), new FileInfo(full).Length, Provenance: full));
    }

    private static string FullPath(string root, string path)
    {
        return Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
    }

    private static List<JsonObject> Rows(ModelDocument document, string kind)
    {
        return
        [
            .. document.NativeStates.Where(row => row.Kind == kind)
                .Select(static row => JsonNode.Parse(row.PayloadJson)!.AsObject())
        ];
    }

    private static string Message(ModelDocument document, string code)
    {
        var diagnostic = Assert.Single(document.Diagnostics, row => row.Code == code);
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(build, "DATA")),
            RealAssetPaths.SkipMessage("the PS2 build's DATA tree"));
        return build;
    }

    private static string RequireXboxTree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(extracted, "resx")),
            RealAssetPaths.SkipMessage("the Xbox disc's resx tree"));
        return extracted;
    }

    /// <summary>The lighting sums over the levels, and each level checked against its census line.</summary>
    private sealed class Census
    {
        private readonly SortedDictionary<string, int> _dispositions = new(StringComparer.Ordinal);

        public int Levels { get; private set; }

        public List<string> Mismatches { get; } = [];

        public int Elements { get; private set; }

        public long Pool { get; private set; }

        public long Lit { get; private set; }

        public int LitElements { get; private set; }

        public long AboveUnit { get; private set; }

        public long Alpha { get; private set; }

        public int Constant { get; private set; }

        public int CandidateElements { get; private set; }

        public int MoreThanThree { get; private set; }

        public int Unlightable { get; private set; }

        public int Lights { get; private set; }

        public int Kept { get; private set; }

        public int Palette { get; private set; }

        public int Texels { get; private set; }

        public int VertexColors { get; private set; }

        public void Add(string code, BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
            Dictionary<string, (int Kept, long Pool, long Lit, int Constant)> expected)
        {
            Levels++;
            var lighting = world.Lighting;
            var actual = (lighting.Set.Kept.Count, lighting.PoolVertices, lighting.LitVertices, lighting.ConstantElements);
            if (!expected.TryGetValue(code, out var line) || line != actual)
            {
                Mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"{code} ({inputs.Level.LongName}): {actual}"));
            }

            Elements += lighting.Elements;
            Pool += lighting.PoolVertices;
            Lit += lighting.LitVertices;
            LitElements += lighting.LitElements;
            AboveUnit += lighting.AboveUnitVertices;
            Alpha += lighting.AlphaVertices;
            Constant += lighting.ConstantElements;
            CandidateElements += lighting.CandidateElements;
            MoreThanThree += lighting.MoreThanThree;
            Unlightable += lighting.Unlightable;
            Lights += lighting.Set.Lights.Count;
            Kept += lighting.Set.Kept.Count;
            foreach (var light in lighting.Set.Lights)
            {
                var name = light.Disposition.ToString();
                _dispositions[name] = _dispositions.GetValueOrDefault(name) + 1;
            }

            foreach (var outcome in world.Elements.Where(static outcome => outcome.IsDrawn && outcome.Light is not null))
            {
                switch (outcome.LightBake)
                {
                    case BosLevelSceneLightBakeKind.Palette:
                        Palette++;
                        break;
                    case BosLevelSceneLightBakeKind.Texels:
                        Texels++;
                        break;
                    case BosLevelSceneLightBakeKind.VertexColors:
                        VertexColors++;
                        break;
                }
            }
        }

        public string DispositionText()
        {
            return string.Join(", ", _dispositions.Select(static pair =>
                string.Create(CultureInfo.InvariantCulture, $"{pair.Key} {pair.Value}")));
        }
    }
}
