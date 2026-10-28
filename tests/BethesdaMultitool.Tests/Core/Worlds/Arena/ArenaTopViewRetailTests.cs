using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in pins (<c>RUN_BUCKET_B=1</c>) of the Arena top view (<see cref="ArenaTopView" />) on the retail install
///     against V1, the independent reference render (textured 2D maps design, section 15.5, slice A1b): every level of
///     V1's unchanged interior pins, rendered at every ladder level from 128 down to 1 pixel a voxel, hash as V1 hashes them;
///     outdoor pins retain V1's census and input checks while checking the owner's black roof policy against raw planes;
///     composition, thin walls and three discriminating near misses equal V1's; <c>classic map export</c> of START.MIF
///     with <c>--thin-walls off</c> decodes to V1's pixels; the census of every shipped level and chunk, read at the voxel
///     centers through <see cref="TopDownSurfaceSet.TopAt" />, equals V1's census (design section 13); START.MIF's scene
///     still declares its interior ceiling in <c>scene.ceilings</c> (moved here from the averages' retail test, which A2
///     or A3 deletes); and a generated city's top view is deterministic.
/// </summary>
/// <remarks>
///     <para>
///         <b>The reference.</b> Every pinned figure comes from
///         <c>TestOutput/textured-maps-v1-reference-20261014/receipts/</c> (<c>pins.json</c>, <c>census.json</c>,
///         <c>rmd_population.json</c>, <c>heights.json</c>), written by a read-only Python pass over the install from the
///         RE docs and the file formats alone, blind to BMT's code: per voxel the top surface of design sections 2.2 and
///         2.3, the floor texel (col, row) = (py, 63 - px) and the cap texel (63 - py, 63 - px) at 64 pixels a voxel, water
///         and lava from rows 36 to 72 of frame 0 world-mapped at map (x, y) with mirrored repeat, the dry fill PAL.COL
///         0x70, and each coarser level the 2 x 2 reduction (a + b + c + d + 2) &gt;&gt; 2.
///     </para>
///     <para>
///         <b>Hash convention</b> (V1's): SHA-256 over the RGBA rows, row 0 the north edge, 4 bytes a pixel, the background
///         (0, 0, 0, 0), no strokes. Every Arena top is opaque, so the premultiplied tiles the rasterizer returns are those
///         bytes exactly; each render is checked to hold only alpha 255 or the empty background.
///     </para>
///     <para>
///         <b>Population.</b> The .MIF levels are read as the game reads them, loose files first and GLOBAL.BSA second
///         (550 files, 726 levels). The .RMD chunks are the 70 SHIPPED ones, read from GLOBAL.BSA directly: the game
///         writes WILD001..004.RMD loose when the player leaves a city, and on a played install those copies shadow the
///         archived chunks (V1 measured both populations; the design's loose-first chunk row, 4,799 MAP2 caps and 61,434
///         MAP2 words in all, holds only for the install it was measured on). The archived population is 4,559 MAP2 caps,
///         61,194 MAP2 words in all.
///     </para>
///     <para>
///         <b>Inputs.</b> Each test first checks that the install holds the files V1 read: GLOBAL.BSA and the six loose
///         inputs by SHA-256, and, per pinned level, the residency of its map, its .INF and every texture its .INF lists.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaTopViewRetailTests
{
    /// <summary>The SHA-256 of the GLOBAL.BSA V1 read (16,802,136 bytes).</summary>
    private const string GlobalArchiveSha256 = "345385c1565d9ca73e2d59d71a422498135485e2d01d4df66355ed804209042d";

    /// <summary>START.MIF's top view at 64 pixels a voxel (3,200 x 3,200), V1's primary START.MIF render.</summary>
    private const string StartSha256 = "56996990247f8295373ed85295041df9985b472c98650f21b1f1ff52400747b0";

    private const string StartFileName = "START.MIF";
    private const string BlankFileName = "BLANK.MIF";
    private const string MifExtension = ".MIF";
    private const string RmdExtension = ".RMD";

    /// <summary>START.MIF's voxels that are not solid walls: the cells its interior ceiling covers.</summary>
    private const int StartNonWallVoxels = 869;

    /// <summary>The rows a hashed render takes at a time (whole voxel rows).</summary>
    private const int StripPixelRows = 512;

    /// <summary>The generated city the determinism pin opens: CITYDATA province 0, local 3.</summary>
    private const int CityProvince = 0;

    private const int CityLocal = 3;

    /// <summary>The loose inputs V1 read, with their SHA-256 (V1 pins.json, "inputs").</summary>
    private static readonly (string Name, string Sha256)[] LooseInputs =
    [
        ("PAL.COL", "e2ac903f3580024ed5a50b03066786a52d48558f2a326d898693803c9044641a"),
        ("WATERANI.RCI", "0a2552ad3ef2a24b90e988eef02537d2f9629774e9d8e279c3e7b20475e6fdf8"),
        ("LAVAANI.RCI", "38a73f359e581d78b8a5d5a348b490489c31256bcacb943770896ef60f1b4133"),
        (StartFileName, "16b4b200c0845c6aeab9af22cdf7b7655422dcaad73b5a639c1be0308389c7ee"),
        ("40370128.MIF", "759f3de8c50fa9872ddbcedf96356804ab2b6b5384d441cc7986b17ea1ad8408"),
        ("42026882.MIF", "f6fbce67a9fa7a82b5ffddbbc68ba402ff74d517a5bcd062dcc0b557098a74e2")
    ];

    /// <summary>The extensions whose residency the input check reads.</summary>
    private static readonly string[] ResidencyExtensions = [".INF", ".IMG", ".SET", MifExtension, RmdExtension];

    /// <summary>
    ///     V1's pin table (pins.json): the design's three A1b levels and V1's two extras, a dungeon whose open chasms are
    ///     water, lava and dry (40370128.MIF level 2, AGTEMPL.INF) and DAGOTH1.INF, whose first texture lines precede any
    ///     section header (42026882.MIF level 0; a header-gated .INF reader differs there on 3,160 voxels, V1
    ///     gate_nearmiss.json).
    /// </summary>
    private static readonly Dictionary<string, ReferencePin> Pins = new(StringComparer.Ordinal)
    {
        ["START.MIF L0"] = new ReferencePin
        {
            FileName = StartFileName,
            MapResidency = ArenaDataFileResidency.Loose,
            Kind = ArenaMapKind.Interior,
            InfName = "START.INF",
            PixelsPerVoxel = 64,
            AlsoByReduction = true,
            Composition = new TopComposition
            {
                Background = 1495, Floors = 700, PlatformTops = 41, Water = 128, PassageWater = 136
            },
            Ladder =
            [
                "344bc3c354b4c2699c73701e678d5540ab77adde738cc44371b4aa4eb7475d47",
                StartSha256,
                "1f7fb842e0f3d8bac016b55c882e43cfd7f862fe045dd90206f73c1fbe3b6f77",
                "af55bf0c9797a62b4bf866a916a7d546a57cbbbb5fd38521f1e9007eb37c5d78",
                "4deaa9f7f548e40335cd1fdebeadde00328a2d9943582c82ed6a22f087fd5e97",
                "39bd3d855b43cf8d9c4883b241385cd0d4d201f1335d149bc8f96a9ce5a3d71e",
                "51cfde8b8893ee6d1ee9262e952e9e0f9769c82a40b0b2e7f9abb008e9ef6c46",
                "be198be016c2fa2d74b4a8a6ffbaa4182658de936b192da5dc4dd412652b34fd"
            ],
            NearMisses = new NearMissCounts(700, 41, 1342),
            ThinWalls = new ThinWallCounts((28, 28), (0, 0), (0, 0), (65, 42))
        },
        ["IMPERIAL.MIF L0"] = new ReferencePin
        {
            FileName = "IMPERIAL.MIF",
            MapResidency = ArenaDataFileResidency.Archive,
            Kind = ArenaMapKind.City,
            InfName = ArenaLevelLibrary.DefaultCityInf,
            PixelsPerVoxel = 16,
            Composition = new TopComposition { Floors = 11458, Water = 396, CityWallCaps = 1092, StoryCaps = 3438 },
            Ladder =
            [
                "3e8c90673d41cfdac427bb2f77191dcec4af09fa0b60eeaf35f17cc54dac16c5",
                "a895875e15e57d5cd21e1e7d31e195bfaced79ebd63fb2c24e3023a5868fe438",
                "b3c243d2f30545baf34f9358168b3111282e58bc895c9da35f2d2a650d357b1c",
                "1201009a2209c4b9021c9720dcace8fb76dcb2c51a95ecd337cb82d1a717cab3",
                "78b9a50bfc955031b5bf4efc04035d0b9bc85efb2f9a445b9f0aceb341f43725",
                "433c1253a71d770844fb9c61bd50e65821a81c25447679b818cd5b3b2e3a62aa",
                "30b2b18c79f5cef830d7657d12f709dd40f6b7757fd23662382c21b94f18acbc",
                "9ef19b311965a9448a0b882e08e57473b66ff440eb0a60bc3d79e2acbd36076c"
            ],
            NearMisses = new NearMissCounts(11458, 4530, 7740),
            ThinWalls = new ThinWallCounts((0, 0), (244, 89), (43, 43), (0, 0))
        },
        ["WILD015.RMD"] = new ReferencePin
        {
            FileName = "WILD015.RMD",
            MapResidency = ArenaDataFileResidency.Archive,
            Kind = ArenaMapKind.Wilderness,
            InfName = ArenaLevelLibrary.DefaultWildernessInf,
            PixelsPerVoxel = 64,
            Composition = new TopComposition { Floors = 4029, WildernessWallCaps = 35, StoryCaps = 32 },
            Ladder =
            [
                "a692c9ee07181cb6985376eb42abf4753a7292815174b99df96775068f3f084d",
                "ff6b1ef4f79cc9e1741ce5abce86332e995d0b11ec296a00988777b648f9b26e",
                "1534142f9c822f7c690a721b11bc5e721d013f73902acaca40c23e339ac9823b",
                "b19e8984ee47486833756c6880c0b23d8f7a914405d9c2e9502958bac56e5950",
                "073515a622c45c56764398778f4f7463b27fbedabe671075b319a6f98dde24c9",
                "a8314e8e7223d38d498d3cf8ec5556704fe5ecea17e8a44cea104c40cbc48b39",
                "0fc059f3b79bc859ca156900790915702e0c7bf75c12ecc43b978974f9a4b132",
                "32a71f7d5e9c576308a3ba017fe45197fe3b28d49c94aec87552cb93ab6a990b"
            ],
            NearMisses = new NearMissCounts(4029, 67, 1354),
            ThinWalls = new ThinWallCounts((0, 0), (3023, 775), (99, 12), (0, 0))
        },
        ["40370128.MIF L2"] = new ReferencePin
        {
            FileName = "40370128.MIF",
            LevelIndex = 2,
            MapResidency = ArenaDataFileResidency.Loose,
            Kind = ArenaMapKind.Interior,
            InfName = "AGTEMPL.INF",
            PixelsPerVoxel = 64,
            AlsoByReduction = true,
            Composition = new TopComposition
            {
                Background = 1343, Floors = 681, PlatformTops = 225, Water = 46, Lava = 24, DryFills = 78,
                PassageWater = 103
            },
            Ladder =
            [
                "3578538f34dcc84c25f2811ebc4e7a50005dc16aac600b1b1d8100f0986e7b42",
                "fc18988811e1008aedf204487549ca890fafa15eb83626616c440f587d34376b",
                "5ef40c277b7d4c41375c7307f4514ffe334fe3f83eaa6093d106ebbec33626d2",
                "dbaf8eb11ce87cf2c8c0665bc5a4dfa27f511ab606959c2cab5071ec665334e1",
                "b23ec7b7141b4c964d17561afefa75c3e75278f931fedb2b503e7a57c89d40b0",
                "0a5c2566a3cd7468619e21fc9a5e72fcb37a2c0b945f9b7d7847563137d1eb5a",
                "f840d405bfe55d14b09dfe5e2a8ad8af1456875a75a7c5971046e11c6b9ecbeb",
                "ddedc141be62172b7643958336217b27233bd9579721b16be22593abe8a6c199"
            ],
            NearMisses = new NearMissCounts(681, 225, 1406),
            ThinWalls = new ThinWallCounts((38, 38), (0, 0), (0, 0), (28, 20))
        },
        ["42026882.MIF L0"] = new ReferencePin
        {
            FileName = "42026882.MIF",
            MapResidency = ArenaDataFileResidency.Loose,
            Kind = ArenaMapKind.Interior,
            InfName = "DAGOTH1.INF",
            PixelsPerVoxel = 64,
            Composition = new TopComposition
            {
                Background = 6123, Floors = 2555, PlatformTops = 605, Water = 5, Lava = 357, DryFills = 183,
                PassageLava = 16, PassageDry = 156
            },
            Ladder =
            [
                "f290be84f83b84a98372d06ea701d90af27cc465492fecbe43340d35e8ef2016",
                "3dec0b87ee54a02c6e1a712384aa075d41c806dbaaf63dc55765273418073364",
                "4122872c99999dad36e24455cf9269dccbaa9d76e443d5daa384b27239820691",
                "c0644b5ecfa1483348f38da111e76175cf07902819ecc0205afff5856899c33b",
                "f868a37ff1af474b03edcb64d577f4afd8353dfaf7cd8092c4370528e1a6c974",
                "2d74463215ae8223b3400a353b854d3fbbf7a4237243dd0b7c7abb02fa7c6051",
                "38dc0fdca7f2ab5700ce7ee645ab8f86fd50c51c1c3d5e78b887f65345072738",
                "fa1a6a698801a0f865defcf85ebac4c4d55e90ead4c99007c23aad305663750b"
            ],
            NearMisses = new NearMissCounts(2555, 605, 5290),
            ThinWalls = new ThinWallCounts((72, 72), (0, 0), (113, 105), (73, 32))
        }
    };

    /// <summary>V1's interior composition (census.json, composition_interior): 271 levels, 520,721 voxels.</summary>
    private static readonly TopComposition ShippedInteriors = new()
    {
        Background = 249867, Floors = 207698, PlatformTops = 32400, Water = 12558, Lava = 5218, DryFills = 6000,
        PassageWater = 3266, PassageLava = 384, PassageDry = 2772, FogInteriorWallCaps = 558
    };

    /// <summary>
    ///     V1's city-kind composition (census.json, composition_city): 455 levels, 517,389 voxels; the 10,384 platform tops
    ///     are BLANK.MIF's 0x0080 words, which the assembler reads as raised platforms.
    /// </summary>
    private static readonly TopComposition ShippedCities = new()
    {
        Floors = 401303, PlatformTops = 10384, Water = 15888, CityWallCaps = 33179, StoryCaps = 56635
    };

    /// <summary>
    ///     V1's composition of the 70 chunks GLOBAL.BSA holds (rmd_population.json, archive_only_totals): 286,720
    ///     voxels.
    /// </summary>
    private static readonly TopComposition ShippedChunks = new()
    {
        Floors = 247273, PlatformTops = 1073, Water = 31972, WildernessWallCaps = 1843, StoryCaps = 4559
    };

    /// <summary>V1's thin walls of the .MIF levels but BLANK.MIF (census.json, thin_walls_mif_without_blank).</summary>
    private static readonly ThinWallCounts ShippedMifThinWalls = new((4619, 4374), (23727, 6486), (2199, 1947),
        (3790, 1306));

    /// <summary>V1's thin walls of the 70 chunks (census.json, thin_walls_chunks; both chunk populations).</summary>
    private static readonly ThinWallCounts ShippedChunkThinWalls = new((0, 0), (3518, 925), (4059, 1030), (0, 0));

    private readonly ITestOutputHelper _output;

    /// <summary>Creates the tests.</summary>
    /// <param name="output">Where the measured values are written before they are asserted.</param>
    public ArenaTopViewRetailTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>
    ///     One level of V1's pin table: its map, .INF and textures are the files V1 read; its top view (the Preview
    ///     document through <see cref="ArenaTopView.BuildAsync" />) holds its direct path and classifies at the voxel
    ///     centers into V1's composition; its thin walls chain into V1's segments and shapes per style; it renders at every
    ///     ladder level from 128 down to 1 pixel a voxel to V1's SHA-256 (and, for the two 50 x 50 dungeons, the finest
    ///     level and the 64-pixel level by the general reduction path to the same hashes); and at V1's primary scale its
    ///     three near misses, derived from the render itself, change exactly V1's voxel counts: the floors transposed (each
    ///     floor block against its reflection about the anti-diagonal: no retail floor texture is symmetric that way, V1
    ///     floor_textures_symmetric_under_transpose), the caps laid as floors (each cap block flipped north to south) and
    ///     the map mirrored east to west (each block against the one its column would take, voxel c on map block c).
    /// </summary>
    /// <param name="label">The pin, as V1's pins.txt labels it.</param>
    [Theory]
    [InlineData("START.MIF L0")]
    [InlineData("40370128.MIF L2")]
    [InlineData("42026882.MIF L0")]
    public Task Level_MatchesTheIndependentReference(string label) => VerifyLevelAsync(label, blackRoofs: false);

    /// <summary>
    ///     The owner's black roof substitute changes the old outdoor hashes, not the original voxel footprint, heights,
    ///     floor orientation or thin walls. Every expected roof pixel is opaque black at every ladder level; historical
    ///     V1 hashes remain reference data and are not replaced with hashes of the new implementation's own output.
    /// </summary>
    /// <param name="label">The unchanged V1 outdoor input and census pin.</param>
    [Theory]
    [InlineData("IMPERIAL.MIF L0")]
    [InlineData("WILD015.RMD")]
    public Task OutdoorLevel_BlackRoofsPreserveSourceFootprint(string label) => VerifyLevelAsync(label, blackRoofs: true);

    /// <summary>Shares original-input and census checks while keeping the two pixel acceptance policies explicit.</summary>
    /// <param name="label">The original reference input.</param>
    /// <param name="blackRoofs">Checks outdoor black roof pixels instead of the obsolete textured-roof hashes.</param>
    private async Task VerifyLevelAsync(string label, bool blackRoofs)
    {
        var root = RequireInstall();
        var token = TestContext.Current.CancellationToken;
        await RequireReferenceInputsAsync(root, token);
        var pin = Pins[label];
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        await using var companions = OpenCompanions(root);

        var read = await ReadAsync(library, companions, pin.FileName, pin.LevelIndex, token);
        var level = read.Levels[0];
        RequireReferenceResidency(library, pin, level);
        Assert.Equal((pin.Kind, pin.InfName, false),
            (level.Level.Kind, level.Inf.RequestedName, level.Inf.Textures.Ceiling.FogInterior));
        var planes = level.Level.Planes;
        var documentId = pin.FileName.EndsWith(RmdExtension, StringComparison.OrdinalIgnoreCase)
            ? ArenaWorldIds.Rmd(pin.FileName)
            : ArenaWorldIds.MifLevel(pin.FileName, pin.LevelIndex);
        var set = await ArenaTopView.BuildAsync(read.Document, documentId, planes.Width, planes.Depth, token);

        var composition = TopComposition.Of(ArenaTopView.Classify(set, planes, level.Level.Kind));
        var walls = ThinWallCounts.Of(ArenaThinWalls.Build(planes, level.Level.Kind,
            level.Inf.Textures.Ceiling.FogInterior));
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{label}: {composition}; {walls}"));
        Assert.Equal(planes.Width * planes.Depth, pin.Composition.Voxels);
        Assert.Equal(pin.Composition, composition);
        Assert.Equal(pin.ThinWalls, walls);
        Assert.True(set.HasDirectPath, set.Census.DirectPathReason);
        Assert.Equal(pin.Ladder.Count, set.Ladder.LevelCount);

        if (blackRoofs)
        {
            Assert.NotEqual(ArenaMapKind.Interior, pin.Kind);
            Assert.Equal(0, pin.Composition.PlatformTops);
        }
        var probe = new NearMissProbe(set, planes, pin.PixelsPerVoxel, blackRoofs);
        var ladder = new List<string>();
        for (var pixelsPerVoxel = ArenaTopView.FinestPixelsPerVoxel; pixelsPerVoxel >= 1; pixelsPerVoxel /= 2)
        {
            var visitor = pixelsPerVoxel == pin.PixelsPerVoxel ? probe
                : blackRoofs ? new NearMissProbe(set, planes, pixelsPerVoxel,
                    verifyBlackRoofs: true, countNearMisses: false) : null;
            ladder.Add(LevelSha256(set, pixelsPerVoxel, false, visitor, token));
        }

        _output.WriteLine(string.Join(Environment.NewLine, ladder));
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"near misses {probe.Counts}; {probe.FloorVoxels} floor and {probe.CapVoxels} cap voxel(s)"));
        Assert.Equal(pin.Composition.Floors, probe.FloorVoxels);
        Assert.Equal(pin.Composition.Caps, probe.CapVoxels);
        if (blackRoofs)
        {
            Assert.Equal(pin.Composition.Caps, probe.BlackRoofVoxels);
            Assert.Equal(pin.NearMisses.FloorsTransposed, probe.Counts.FloorsTransposed);
            Assert.Equal(0, probe.Counts.CapsLaidAsFloors); // Solid black has no texture orientation.
            Assert.True(probe.Counts.MapMirrored > 0); // The raw-plane footprint check also detects a mirrored roof map.
        }
        else
        {
            Assert.Equal(pin.NearMisses, probe.Counts);
            Assert.Equal(string.Join('\n', pin.Ladder), string.Join('\n', ladder));
        }

        if (pin.AlsoByReduction)
        {
            // The general path: the finest level rasterized triangle by triangle, the 64-pixel level as its reduction.
            Assert.Equal(pin.Ladder[0], LevelSha256(set, ArenaTopView.FinestPixelsPerVoxel, true, null, token));
            Assert.Equal(pin.Ladder[1], LevelSha256(set, ArenaTopView.FinestPixelsPerVoxel / 2, true, null, token));
        }
    }

    /// <summary>
    ///     <c>classic map export START.MIF --thin-walls off</c>, through the renderer the command calls with the map's own
    ///     bytes and the data root it finds (the option mapping itself is pinned by the synthetic
    ///     <c>ClassicMapExportCommandTests</c>): START_top.png at the automatic 64 pixels a voxel, 3,200 x 3,200, decodes to
    ///     V1's render, and the report line counts V1's 1,495 background and 136 passage voxels.
    /// </summary>
    [Fact]
    public async Task ClassicMapExport_StartMifWithoutThinWalls_DecodesToTheReference()
    {
        var root = RequireInstall();
        var token = TestContext.Current.CancellationToken;
        await RequireReferenceInputsAsync(root, token);
        var path = Path.Combine(root, StartFileName);
        var dataRoot = ArenaLevelLibrary.FindDataRoot(path);
        Assert.NotNull(dataRoot);
        Assert.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)),
            Path.TrimEndingDirectorySeparator(dataRoot), ignoreCase: true);
        var output = Directory.CreateTempSubdirectory("bmt-arena-top-view-retail-").FullName;
        try
        {
            var bytes = await File.ReadAllBytesAsync(path, token);
            var layer = Assert.Single(ArenaMapRenderer.RenderMifTopView(bytes, StartFileName, dataRoot, output, null,
                false, token));
            _output.WriteLine(layer.Report ?? "no report");
            Assert.Equal(Path.Combine(output, "START_top.png"), layer.Path);
            Assert.Equal((3200, 3200), (layer.Width, layer.Height));
            Assert.NotNull(layer.Report);
            Assert.StartsWith("64 px a voxel (automatic); ", layer.Report, StringComparison.Ordinal);
            Assert.Contains("; 1,495 background, 136 passage voxel(s), 0 stand-in cap(s); ", layer.Report,
                StringComparison.Ordinal);
            Assert.Contains("; thin walls off", layer.Report, StringComparison.Ordinal);

            var image = PngImageDecoder.Decode(await File.ReadAllBytesAsync(layer.Path, token));
            Assert.Equal((3200, 3200), (image.Width, image.Height));
            Assert.Equal(StartSha256, Convert.ToHexStringLower(SHA256.HashData(image.Pixels)));
        }
        finally
        {
            try
            {
                Directory.Delete(output, true);
            }
            catch (IOException)
            {
                // A leftover temporary directory is harmless; the test result stands.
            }
        }
    }

    /// <summary>
    ///     START.MIF opened through the world source still declares its interior ceiling (moved unchanged from
    ///     <c>ArenaMapTextureColorsRetailTests</c>, whose averages A3 deleted, `574d24793`): the scene's model lists one ceiling
    ///     node in the default-on <c>scene.ceilings</c> set, the level node's last child, holding one quad under each of the
    ///     869 voxels that are not solid walls, all at the wall height 100. The top view hides that set (design F6).
    /// </summary>
    [Fact]
    public async Task StartMif_SceneDeclaresItsCeiling()
    {
        var root = RequireInstall();
        var token = TestContext.Current.CancellationToken;
        await using var source = ArenaWorldSource.Open(root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.Mif(StartFileName), out var entry));

        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var model = await source.Content.LoadModelAsync(Assert.Single(scene.Instances).ModelKey, token);
        Assert.NotNull(model);
        var ceilings = Assert.Single(model.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings));
        Assert.True(ceilings.DefaultOn);
        var ceilingNode = Assert.Single(ceilings.Members);
        var levelNode = model.Nodes[Assert.Single(Assert.Single(model.Scenes).RootNodeIndices)];
        Assert.Equal(ceilingNode, levelNode.Children[^1]);
        var mesh = model.Meshes[Assert.NotNull(model.Nodes[ceilingNode].MeshIndex)];
        Assert.Equal(StartNonWallVoxels * 2, mesh.Primitives.Sum(static primitive => primitive.Indices.Count / 3));
        Assert.All(mesh.Primitives.SelectMany(static primitive => primitive.Vertices),
            static vertex => Assert.Equal(100f, vertex.Position.Y));
    }

    /// <summary>
    ///     The census of every shipped level (design section 13, V1 census.json and rmd_population.json): 550 .MIF files,
    ///     726 levels (455 city-kind, 271 interiors, 2 of them fog interiors) and the 70 chunks GLOBAL.BSA holds, each read
    ///     as the 3D view reads it and classified at its voxel centers (<see cref="ArenaTopView.Classify" />). The
    ///     interior, city-kind and chunk compositions equal V1's; the 6,422 passages lie in 55 non-fog interior levels,
    ///     each level's count equal to its planes' (a solid wall over a chasm), 6,421 of them reaching an open chasm cell
    ///     through 4-connected chasm cells and 1 sealed; MAP2 holds 56,635 + 4,559 non-zero words, none with a zero
    ///     texture, over a non-wall or in an interior, and the lowest story cap the top view shows is at 198; the 9,097 dry
    ///     cells all lie in non-fog interiors; FLOR ids run to 14 with no word carrying bit 15 (FR6, inside width x depth,
    ///     where the reader stops); every outdoor level has wall height 100; and the thin walls equal V1's per style, with
    ///     the worst level and chunk V1 names.
    /// </summary>
    [Fact]
    public async Task Census_OfEveryShippedLevel_EqualsTheIndependentCensus()
    {
        var root = RequireInstall();
        var token = TestContext.Current.CancellationToken;
        await RequireReferenceInputsAsync(root, token);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        await using var companions = OpenCompanions(root);
        var census = new ShippedCensus();

        var maps = library.ListFiles(MifExtension);
        foreach (var file in maps)
        {
            var bytes = library.ReadFile(file.Name, out _) ??
                        throw new FileNotFoundException("The Arena install no longer holds " + file.Name + ".");
            var name = file.Name.ToUpperInvariant();
            var levels = ArenaMifSceneSource.Read(bytes, file.Name, token).Map.Levels.Count;
            for (var index = 0; index < levels; index++)
            {
                var read = await ArenaSceneDocuments.ReadMifLevelAsync(companions, Occurrence(file.Name, bytes),
                    file.Name, bytes, index, token);
                var level = read.Levels[0];
                var set = await ArenaTopView.BuildAsync(read.Document, ArenaWorldIds.MifLevel(file.Name, index),
                    level.Level.Planes.Width, level.Level.Planes.Depth, token);
                census.Add(string.Create(CultureInfo.InvariantCulture, $"{name} L{index}"), level, set, false,
                    !string.Equals(name, BlankFileName, StringComparison.Ordinal));
            }
        }

        using var archive = ArchiveReader.Open(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName));
        var chunks = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.ListFiles().Where(static candidate =>
                     candidate.Name.EndsWith(RmdExtension, StringComparison.OrdinalIgnoreCase)))
        {
            chunks.TryAdd(entry.Name, entry.FullPath);
        }

        foreach (var (name, fullPath) in chunks)
        {
            var bytes = archive.ReadFile(fullPath) ??
                        throw new InvalidDataException("GLOBAL.BSA would not read " + name + ".");
            var read = await ArenaSceneDocuments.ReadRmdChunkAsync(companions, Occurrence(name, bytes), name, bytes,
                token);
            var level = read.Levels[0];
            Assert.Equal(ArenaMapKind.Wilderness, level.Level.Kind);
            var set = await ArenaTopView.BuildAsync(read.Document, ArenaWorldIds.Rmd(name), level.Level.Planes.Width,
                level.Level.Planes.Depth, token);
            census.Add(name.ToUpperInvariant(), level, set, true, true);
        }

        _output.WriteLine(census.Describe());
        Assert.Equal((550, 726, 455, 271, 2, 70),
            (maps.Count, census.MifLevels, census.CityLevels, census.InteriorLevels, census.FogInteriorLevels,
                census.Chunks));
        Assert.Equal(ShippedInteriors, census.Interiors);
        Assert.Equal(520721, census.Interiors.Voxels);
        Assert.Equal(ShippedCities, census.Cities);
        Assert.Equal(517389, census.Cities.Voxels);
        Assert.Equal(ShippedChunks, census.Wilderness);
        Assert.Equal(286720, census.Wilderness.Voxels);
        Assert.Equal((55, 6421, 1, 0),
            (census.PassageLevels, census.PassagesConnected, census.PassagesSealed,
                census.PassagesOutsideNonFogInteriors));
        Assert.Equal((56635, 4559, 0, 0, 0),
            (census.Map2Mif, census.Map2Chunks, census.Map2ZeroTexture, census.Map2OverNonWall,
                census.Map2InInteriors));
        Assert.Equal(198d, census.LowestStoryCap, 1e-6);
        Assert.Equal((9097, 0), (census.DryCells, census.DryCellsOutsideNonFogInteriors));
        Assert.Equal((14, 0), (census.LargestFloorId, census.FloorWordsWithBit15));
        Assert.Equal((525, 525), (census.OutdoorLevels, census.OutdoorLevelsAtWallHeight100));

        Assert.Equal(ShippedMifThinWalls, census.MifThinWalls.Counts);
        Assert.Equal((34335, 14113, 12807),
            (census.MifThinWalls.Counts.Segments, census.MifThinWalls.Counts.Shapes,
                census.MifThinWalls.Counts.Shapes - census.MifThinWalls.Counts.Outlines.Shapes));
        Assert.Equal(("40852494.MIF L0", 1479, 5619),
            (census.MifThinWalls.WorstLevel, census.MifThinWalls.WorstShapes, census.MifThinWalls.WorstSegments));
        Assert.Equal(ShippedChunkThinWalls, census.ChunkThinWalls.Counts);
        Assert.Equal((7577, 1955), (census.ChunkThinWalls.Counts.Segments, census.ChunkThinWalls.Counts.Shapes));
        Assert.Equal(("WILD015.RMD", 787, 3122),
            (census.ChunkThinWalls.WorstLevel, census.ChunkThinWalls.WorstShapes, census.ChunkThinWalls.WorstSegments));
    }

    /// <summary>
    ///     A REGRESSION pin, not an independent one (V1 reads files only; generated levels are not in it): city 0:3,
    ///     generated by two independently opened world sources, has byte-identical planes and an identical top view at the
    ///     interim scale, composition included, and its voxels are all classified. The SHA-256 values are written to the
    ///     test output; recording them as constants is owed to the first Bucket-B run (see the package NOTES).
    /// </summary>
    [Fact]
    public async Task GeneratedCity_TopViewIsDeterministic()
    {
        var root = RequireInstall();
        var token = TestContext.Current.CancellationToken;

        var first = await GeneratedCityAsync(root, token);
        var second = await GeneratedCityAsync(root, token);

        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"city {CityProvince}:{CityLocal}: {first.Width} x {first.Depth} voxels, planes SHA-256 {first.PlanesSha256}, " +
            $"top view at {first.PixelsPerVoxel} px a voxel SHA-256 {first.TopViewSha256}; {first.Composition}"));
        Assert.Equal(first.PlanesSha256, second.PlanesSha256);
        Assert.Equal(first.TopViewSha256, second.TopViewSha256);
        Assert.Equal(first.Composition, second.Composition);
        Assert.Equal(first.Width * first.Depth, first.Composition.Voxels);
    }

    /// <summary>Skips unless Bucket-B runs and the Arena install with GLOBAL.BSA is present.</summary>
    private static string RequireInstall()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        return root;
    }

    /// <summary>The install holds the bytes V1 read: GLOBAL.BSA and the loose inputs, by SHA-256.</summary>
    private static async Task RequireReferenceInputsAsync(string root, CancellationToken token)
    {
        foreach (var (name, expected) in LooseInputs.Prepend((ArenaLevelLibrary.GlobalArchiveName, GlobalArchiveSha256)))
        {
            var path = Path.Combine(root, name);
            Assert.True(File.Exists(path), "V1 read " + name + " loose; the install holds none.");
            await using var stream = File.OpenRead(path);
            var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token));
            Assert.Equal((name, expected), (name, actual));
        }
    }

    /// <summary>
    ///     The pinned level's files reside where V1 read them: its map loose or archived as recorded, its .INF and every
    ///     texture file its .INF lists only in GLOBAL.BSA (no loose file shadows them).
    /// </summary>
    private static void RequireReferenceResidency(ArenaLevelLibrary library, ReferencePin pin,
        ArenaSceneLevelResult level)
    {
        var residency = new Dictionary<string, ArenaDataFileResidency>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in ResidencyExtensions.SelectMany(extension => library.ListFiles(extension)))
        {
            residency[file.Name] = file.Residency;
        }

        Assert.Equal((pin.FileName, (ArenaDataFileResidency?)pin.MapResidency),
            (pin.FileName, ResidencyOf(residency, pin.FileName)));
        var notArchived = level.Inf.Textures.Slots.Select(static slot => slot.FileName)
            .Append(level.Inf.RequestedName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => ResidencyOf(residency, name) != ArenaDataFileResidency.Archive)
            .ToList();
        Assert.Empty(notArchived);
    }

    private static ArenaDataFileResidency? ResidencyOf(Dictionary<string, ArenaDataFileResidency> residency,
        string name)
    {
        return residency.TryGetValue(name, out var found) ? found : null;
    }

    /// <summary>The classic companions over the data root, bounded as the world source bounds them.</summary>
    private static ClassicModelCompanions OpenCompanions(string root)
    {
        return ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);
    }

    /// <summary>The Preview scene read of a map level or a chunk over the bytes the library reads (loose first).</summary>
    private static Task<ArenaSceneRead> ReadAsync(ArenaLevelLibrary library, ClassicModelCompanions companions,
        string fileName, int levelIndex, CancellationToken token)
    {
        var bytes = library.ReadFile(fileName, out _) ??
                    throw new FileNotFoundException("The Arena install holds no " + fileName + ".");
        return fileName.EndsWith(RmdExtension, StringComparison.OrdinalIgnoreCase)
            ? ArenaSceneDocuments.ReadRmdChunkAsync(companions, Occurrence(fileName, bytes), fileName, bytes, token)
            : ArenaSceneDocuments.ReadMifLevelAsync(companions, Occurrence(fileName, bytes), fileName, bytes,
                levelIndex, token);
    }

    /// <summary>The one-entry occurrence a scene read names over bytes the test holds.</summary>
    private static ModelSourceItem Occurrence(string path, byte[] bytes)
    {
        var asset = new ArenaWorldAssetSource(path, bytes);
        return new ModelSourceItem(asset, asset.Entry);
    }

    /// <summary>
    ///     The SHA-256 of a whole level's render in V1's convention, rendered in strips of whole voxel rows (by the direct
    ///     path, or by the general reduction path), each strip checked to hold only alpha 255 or the empty background and
    ///     handed to the near-miss probe first.
    /// </summary>
    private static string LevelSha256(TopDownSurfaceSet set, int pixelsPerVoxel, bool byReduction,
        NearMissProbe? probe, CancellationToken token)
    {
        var level = ArenaTopView.LevelOf(pixelsPerVoxel);
        var width = set.Ladder.PixelWidth(level);
        var height = set.Ladder.PixelHeight(level);
        var stripRows = pixelsPerVoxel * Math.Max(1, StripPixelRows / pixelsPerVoxel);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var stray = 0L;
        for (var first = 0; first < height; first += stripRows)
        {
            var rows = Math.Min(stripRows, height - first);
            var pixels = byReduction
                ? TopDownRasterizer.RenderByReduction(set, level, 0, first, width, rows, token)
                : TopDownRasterizer.Render(set, level, 0, first, width, rows, token);
            stray += StrayPixels(pixels);
            probe?.Visit(pixels, width, first / pixelsPerVoxel, rows / pixelsPerVoxel);
            hash.AppendData(pixels);
        }

        Assert.Equal(0L, stray);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Pixels that are neither opaque nor the empty background (0, 0, 0, 0).</summary>
    private static long StrayPixels(byte[] pixels)
    {
        var stray = 0L;
        for (var offset = 0; offset + 3 < pixels.Length; offset += 4)
        {
            var alpha = pixels[offset + 3];
            if (alpha == 255)
            {
                continue;
            }

            if (alpha != 0 || pixels[offset] != 0 || pixels[offset + 1] != 0 || pixels[offset + 2] != 0)
            {
                stray++;
            }
        }

        return stray;
    }

    /// <summary>City 0:3 through its own world source: planes, top view at the interim scale and composition.</summary>
    private static async Task<GeneratedView> GeneratedCityAsync(string root, CancellationToken token)
    {
        await using var source = ArenaWorldSource.Open(root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.NotEmpty(catalog.Entries);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        var documentId = ArenaWorldIds.City(CityProvince, CityLocal);
        var level = await source.LoadLevelAsync(documentId, token);
        Assert.NotNull(level);
        var model = await source.LoadModelAsync(documentId, token);
        Assert.NotNull(model);
        var planes = level.Planes;
        var set = await ArenaTopView.BuildAsync(model, documentId, planes.Width, planes.Depth, token);
        var pixelsPerVoxel = HistoricalReferenceScale(planes.Width, planes.Depth);
        return new GeneratedView(planes.Width, planes.Depth,
            Convert.ToHexStringLower(SHA256.HashData(ArenaSceneDocuments.PlaneBytes(planes))), pixelsPerVoxel,
            LevelSha256(set, pixelsPerVoxel, false, null, token),
            TopComposition.Of(ArenaTopView.Classify(set, planes, level.Kind)));
    }

    /// <summary>One level of V1's pin table.</summary>
    private sealed class ReferencePin
    {
        /// <summary>The map or chunk file.</summary>
        public required string FileName { get; init; }

        /// <summary>The level in its map (0 for a chunk).</summary>
        public int LevelIndex { get; init; }

        /// <summary>Where V1 read the map: loose, or from GLOBAL.BSA.</summary>
        public required ArenaDataFileResidency MapResidency { get; init; }

        /// <summary>The level's world kind.</summary>
        public required ArenaMapKind Kind { get; init; }

        /// <summary>The .INF the level resolves its textures through.</summary>
        public required string InfName { get; init; }

        /// <summary>V1's primary scale, where the near misses are counted.</summary>
        public required int PixelsPerVoxel { get; init; }

        /// <summary>Whether the finest and 64-pixel levels are also hashed by the general reduction path.</summary>
        public bool AlsoByReduction { get; init; }

        /// <summary>V1's composition at the voxel centers.</summary>
        public required TopComposition Composition { get; init; }

        /// <summary>V1's SHA-256 at 128, 64, 32, 16, 8, 4, 2 and 1 pixels a voxel.</summary>
        public required IReadOnlyList<string> Ladder { get; init; }

        /// <summary>V1's differing voxels for its three derivable near misses.</summary>
        public required NearMissCounts NearMisses { get; init; }

        /// <summary>V1's thin walls per style.</summary>
        public required ThinWallCounts ThinWalls { get; init; }
    }

    /// <summary>What the voxels of levels show at their centers, as <see cref="ArenaTopViewCensus" /> counts it.</summary>
    private sealed record TopComposition
    {
        public int Background { get; init; }

        public int Floors { get; init; }

        public int PlatformTops { get; init; }

        public int Water { get; init; }

        public int Lava { get; init; }

        public int DryFills { get; init; }

        public int PassageWater { get; init; }

        public int PassageLava { get; init; }

        public int PassageDry { get; init; }

        public int CityWallCaps { get; init; }

        public int FogInteriorWallCaps { get; init; }

        public int WildernessWallCaps { get; init; }

        public int StoryCaps { get; init; }

        /// <summary>The voxels whose top is laid in the cap orientation: platform tops, wall caps and story caps.</summary>
        public int Caps => PlatformTops + CityWallCaps + FogInteriorWallCaps + WildernessWallCaps + StoryCaps;

        /// <summary>The passages, every chasm kind together.</summary>
        public int Passages => PassageWater + PassageLava + PassageDry;

        /// <summary>Every voxel counted.</summary>
        public int Voxels => Background + Floors + Water + Lava + DryFills + Passages + Caps;

        public static TopComposition Of(ArenaTopViewCensus census)
        {
            return new TopComposition
            {
                Background = census.Background,
                Floors = census.Floors,
                PlatformTops = census.PlatformTops,
                Water = census.Water,
                Lava = census.Lava,
                DryFills = census.DryFills,
                PassageWater = census.PassageWater,
                PassageLava = census.PassageLava,
                PassageDry = census.PassageDry,
                CityWallCaps = census.CityWallCaps,
                FogInteriorWallCaps = census.FogInteriorWallCaps,
                WildernessWallCaps = census.WildernessWallCaps,
                StoryCaps = census.StoryCaps
            };
        }

        public TopComposition Plus(TopComposition other)
        {
            return new TopComposition
            {
                Background = Background + other.Background,
                Floors = Floors + other.Floors,
                PlatformTops = PlatformTops + other.PlatformTops,
                Water = Water + other.Water,
                Lava = Lava + other.Lava,
                DryFills = DryFills + other.DryFills,
                PassageWater = PassageWater + other.PassageWater,
                PassageLava = PassageLava + other.PassageLava,
                PassageDry = PassageDry + other.PassageDry,
                CityWallCaps = CityWallCaps + other.CityWallCaps,
                FogInteriorWallCaps = FogInteriorWallCaps + other.FogInteriorWallCaps,
                WildernessWallCaps = WildernessWallCaps + other.WildernessWallCaps,
                StoryCaps = StoryCaps + other.StoryCaps
            };
        }
    }

    /// <summary>Differing voxels of the three near misses derivable from a render (V1 pins.json, near_misses).</summary>
    /// <param name="FloorsTransposed">Floor blocks that differ from their reflection about the anti-diagonal.</param>
    /// <param name="CapsLaidAsFloors">Cap blocks that differ from themselves flipped north to south.</param>
    /// <param name="MapMirrored">Map blocks that differ from the block at their east-west mirror position.</param>
    private readonly record struct NearMissCounts(int FloorsTransposed, int CapsLaidAsFloors, int MapMirrored);

    /// <summary>Distinct segments and chained shapes per thin-wall style (<see cref="ArenaThinWalls" />).</summary>
    /// <param name="Doors">Doors.</param>
    /// <param name="SeeThrough">See-through walls.</param>
    /// <param name="EdgesAndDiagonals">Edge plates and diagonals.</param>
    /// <param name="Outlines">Walls over passages.</param>
    private readonly record struct ThinWallCounts(
        (int Segments, int Shapes) Doors,
        (int Segments, int Shapes) SeeThrough,
        (int Segments, int Shapes) EdgesAndDiagonals,
        (int Segments, int Shapes) Outlines)
    {
        public int Segments => Doors.Segments + SeeThrough.Segments + EdgesAndDiagonals.Segments + Outlines.Segments;

        public int Shapes => Doors.Shapes + SeeThrough.Shapes + EdgesAndDiagonals.Shapes + Outlines.Shapes;

        public static ThinWallCounts Of(ArenaThinWallSet walls)
        {
            return new ThinWallCounts(Tally(walls, ArenaThinWallStyle.Door), Tally(walls, ArenaThinWallStyle.SeeThrough),
                Tally(walls, ArenaThinWallStyle.EdgeOrDiagonal), Tally(walls, ArenaThinWallStyle.PassageOutline));
        }

        public ThinWallCounts Plus(ThinWallCounts other)
        {
            return new ThinWallCounts(Sum(Doors, other.Doors), Sum(SeeThrough, other.SeeThrough),
                Sum(EdgesAndDiagonals, other.EdgesAndDiagonals), Sum(Outlines, other.Outlines));
        }

        private static (int Segments, int Shapes) Tally(ArenaThinWallSet walls, ArenaThinWallStyle style)
        {
            return (walls.Segments.Count(segment => segment.Style == style),
                ArenaThinWalls.Shapes(walls.Segments, style).Count);
        }

        private static (int Segments, int Shapes) Sum((int Segments, int Shapes) a, (int Segments, int Shapes) b)
        {
            return (a.Segments + b.Segments, a.Shapes + b.Shapes);
        }
    }

    /// <summary>One population's thin walls: the totals per style and the level with the most shapes.</summary>
    private sealed class ThinWallTally
    {
        public ThinWallCounts Counts { get; private set; }

        public string WorstLevel { get; private set; } = string.Empty;

        public int WorstShapes { get; private set; } = -1;

        public int WorstSegments { get; private set; }

        public void Add(string label, ArenaThinWallSet walls)
        {
            Counts = Counts.Plus(ThinWallCounts.Of(walls));
            var shapes = walls.ThinWalls.Count + walls.Outlines.Count;
            if (shapes > WorstShapes)
            {
                WorstShapes = shapes;
                WorstSegments = walls.Segments.Count;
                WorstLevel = label;
            }
        }
    }

    /// <summary>A generated city's top view, as the determinism pin compares it.</summary>
    /// <param name="Width">The city's width in voxels.</param>
    /// <param name="Depth">Its depth in voxels.</param>
    /// <param name="PlanesSha256">The SHA-256 of its planes (FLOR, MAP1 and MAP2 as little-endian words).</param>
    /// <param name="PixelsPerVoxel">The interim scale it was rendered at.</param>
    /// <param name="TopViewSha256">The SHA-256 of that render.</param>
    /// <param name="Composition">Its composition at the voxel centers.</param>
    private sealed record GeneratedView(
        int Width,
        int Depth,
        string PlanesSha256,
        int PixelsPerVoxel,
        string TopViewSha256,
        TopComposition Composition);

    /// <summary>
    ///     The near misses V1 counts, derived from the game render's own blocks at the primary scale: the floor rule
    ///     transposed shows each floor block reflected about its anti-diagonal (pixel (x, y) reads (p - 1 - y, p - 1 - x)),
    ///     the cap rule replaced by the floor rule shows each cap block flipped north to south, and the map mirrored east to
    ///     west shows at map block X the block of map block W - 1 - X. A voxel counts when its block changes.
    /// </summary>
    private sealed class NearMissProbe
    {
        private const byte OtherTop = 0;
        private const byte FloorTop = 1;
        private const byte CapTop = 2;

        private readonly int _pixels;
        private readonly byte[] _tops;
        private readonly int _width;
        private readonly bool[]? _blackRoofs;
        private readonly bool _countNearMisses;

        public NearMissProbe(TopDownSurfaceSet set, ArenaLevelPlanes planes, int pixelsPerVoxel,
            bool verifyBlackRoofs = false, bool countNearMisses = true)
        {
            _width = planes.Width;
            _pixels = pixelsPerVoxel;
            _tops = new byte[planes.Width * planes.Depth];
            _blackRoofs = verifyBlackRoofs ? new bool[_tops.Length] : null;
            _countNearMisses = countNearMisses;
            for (var row = 0; row < planes.Depth; row++)
            {
                for (var column = 0; column < planes.Width; column++)
                {
                    var hit = set.TopAt(ArenaWorldFrame.VoxelCenter(planes.Width, column, row));
                    var index = row * planes.Width + column;
                    _tops[index] = TopKind(hit);
                    if (_blackRoofs is not null)
                    {
                        // Read the authored words directly, independently of the assembler's classification/material.
                        var map1 = ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row);
                        var map2 = ArenaLevelPlanes.At(planes.Map2, planes.Width, planes.Depth, column, row);
                        var story = map2 != 0 && (map2 & 0x3F) != 0;
                        var wall = map1 != 0 && (map1 & 0x8000) == 0 && (map1 & 0xFF) == map1 >> 8;
                        var roof = story || (map2 == 0 && wall);
                        _blackRoofs[index] = roof;
                        Assert.Equal(roof, hit?.Material == ArenaSceneTextures.UndefinedRoofMaterialName);
                        if (roof)
                        {
                            var expectedHeight = story
                                ? 99 * (2 + ((map2 & 0x80) != 0 ? 1 : 0) + ((map2 & 0x8000) != 0 ? 2 : 0))
                                : 100;
                            Assert.Equal(expectedHeight, Assert.NotNull(hit).Height, 1e-3);
                        }
                    }
                }
            }
        }

        /// <summary>The independently located outdoor cap cells whose rendered pixels must be black.</summary>
        public int BlackRoofVoxels => _blackRoofs?.Count(static roof => roof) ?? 0;

        public int FloorVoxels => _tops.Count(static top => top == FloorTop);

        public int CapVoxels => _tops.Count(static top => top == CapTop);

        public NearMissCounts Counts { get; private set; }

        /// <summary>Counts the near misses of whole voxel rows of a render.</summary>
        public void Visit(byte[] strip, int stripWidth, int firstRow, int rows)
        {
            var floors = 0;
            var caps = 0;
            var mirrored = 0;
            for (var voxelRow = 0; voxelRow < rows; voxelRow++)
            {
                var y0 = voxelRow * _pixels;
                for (var block = 0; block < _width; block++)
                {
                    var column = _width - 1 - block;
                    var x0 = block * _pixels;
                    var top = _tops[(firstRow + voxelRow) * _width + column];
                    if (_blackRoofs?[(firstRow + voxelRow) * _width + column] == true)
                    {
                        AssertBlackBlock(strip, stripWidth, x0, y0);
                    }
                    if (!_countNearMisses)
                    {
                        continue;
                    }
                    if (top == FloorTop && !EqualsAntiTransposed(strip, stripWidth, x0, y0))
                    {
                        floors++;
                    }

                    if (top == CapTop && !EqualsFlipped(strip, stripWidth, x0, y0))
                    {
                        caps++;
                    }

                    if (!BlocksEqual(strip, stripWidth, x0, (_width - 1 - block) * _pixels, y0))
                    {
                        mirrored++;
                    }
                }
            }

            Counts = new NearMissCounts(Counts.FloorsTransposed + floors, Counts.CapsLaidAsFloors + caps,
                Counts.MapMirrored + mirrored);
        }

        /// <summary>Rejects wall-color leakage and transparent holes without accepting a newly generated golden hash.</summary>
        private void AssertBlackBlock(byte[] strip, int stripWidth, int x0, int y0)
        {
            for (var y = 0; y < _pixels; y++)
            {
                for (var x = 0; x < _pixels; x++)
                {
                    var offset = ((y0 + y) * stripWidth + x0 + x) * 4;
                    if (strip[offset] != 0 || strip[offset + 1] != 0 || strip[offset + 2] != 0 || strip[offset + 3] != 255)
                    {
                        Assert.Fail("An authored undefined-roof cell is not opaque black at " +
                            _pixels.ToString(CultureInfo.InvariantCulture) + " pixels per voxel.");
                    }
                }
            }
        }

        private static byte TopKind(TopDownHit? hit)
        {
            if (hit is not { } top)
            {
                return OtherTop;
            }

            if (top.TiePriority > 0)
            {
                return CapTop;
            }

            return top.Material is ArenaSceneTextures.WaterMaterialName or ArenaSceneTextures.LavaMaterialName
                or ArenaSceneTextures.DryFillMaterialName
                ? OtherTop
                : FloorTop;
        }

        private static uint Pixel(byte[] strip, int stripWidth, int x, int y)
        {
            return BitConverter.ToUInt32(strip, (y * stripWidth + x) * 4);
        }

        private bool EqualsAntiTransposed(byte[] strip, int stripWidth, int x0, int y0)
        {
            var last = _pixels - 1;
            for (var y = 0; y < _pixels; y++)
            {
                for (var x = 0; x < _pixels; x++)
                {
                    if (Pixel(strip, stripWidth, x0 + x, y0 + y) !=
                        Pixel(strip, stripWidth, x0 + last - y, y0 + last - x))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private bool EqualsFlipped(byte[] strip, int stripWidth, int x0, int y0)
        {
            var last = _pixels - 1;
            for (var y = 0; y < _pixels; y++)
            {
                for (var x = 0; x < _pixels; x++)
                {
                    if (Pixel(strip, stripWidth, x0 + x, y0 + y) != Pixel(strip, stripWidth, x0 + x, y0 + last - y))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private bool BlocksEqual(byte[] strip, int stripWidth, int x0, int x1, int y0)
        {
            for (var y = 0; y < _pixels; y++)
            {
                for (var x = 0; x < _pixels; x++)
                {
                    if (Pixel(strip, stripWidth, x0 + x, y0 + y) != Pixel(strip, stripWidth, x1 + x, y0 + y))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }

    /// <summary>
    ///     The census of every shipped level and chunk
    ///     (<see cref="Census_OfEveryShippedLevel_EqualsTheIndependentCensus" />).
    /// </summary>
    private sealed class ShippedCensus
    {
        /// <summary>
        ///     Whether each of a level's passages (a solid wall over a chasm in a non-fog interior) reaches, through 4-connected
        ///     chasm cells, a chasm cell that is not under a solid wall (V1 census.py, passages_connectivity).
        /// </summary>
        private static (int Connected, int Sealed) PassageReach(ArenaLevelPlanes planes)
        {
            var width = planes.Width;
            var depth = planes.Depth;
            var count = width * depth;
            var chasm = new bool[count];
            var solid = new bool[count];
            for (var cell = 0; cell < count; cell++)
            {
                var column = cell % width;
                var row = cell / width;
                chasm[cell] = ArenaSceneAssembler.IsChasm(ArenaSceneAssembler.FloorTextureId(
                    ArenaLevelPlanes.At(planes.Floor, width, depth, column, row)));
                solid[cell] = ArenaSceneAssembler.Classify(ArenaLevelPlanes.At(planes.Map1, width, depth, column, row)) ==
                              ArenaVoxelKind.Wall;
            }

            var component = new int[count];
            Array.Fill(component, -1);
            var open = new List<bool>();
            for (var start = 0; start < count; start++)
            {
                if (chasm[start] && component[start] < 0)
                {
                    open.Add(Flood(start, open.Count, chasm, solid, component, width, depth));
                }
            }

            var connected = 0;
            var enclosed = 0;
            for (var cell = 0; cell < count; cell++)
            {
                if (!chasm[cell] || !solid[cell])
                {
                    continue;
                }

                if (open[component[cell]])
                {
                    connected++;
                }
                else
                {
                    enclosed++;
                }
            }

            return (connected, enclosed);
        }

        /// <summary>Labels one component of 4-connected chasm cells; true when it holds a cell not under a solid wall.</summary>
        private static bool Flood(int start, int id, bool[] chasm, bool[] solid, int[] component, int width, int depth)
        {
            var reachesOpen = false;
            var stack = new Stack<int>();
            component[start] = id;
            stack.Push(start);
            while (stack.Count > 0)
            {
                var cell = stack.Pop();
                reachesOpen |= !solid[cell];
                foreach (var neighbor in Neighbors(cell, width, depth).Where(other => chasm[other] && component[other] < 0))
                {
                    component[neighbor] = id;
                    stack.Push(neighbor);
                }
            }

            return reachesOpen;
        }

        /// <summary>The cells beside one, inside the level.</summary>
        private static List<int> Neighbors(int cell, int width, int depth)
        {
            var column = cell % width;
            var row = cell / width;
            var neighbors = new List<int>(4);
            if (column > 0)
            {
                neighbors.Add(cell - 1);
            }

            if (column < width - 1)
            {
                neighbors.Add(cell + 1);
            }

            if (row > 0)
            {
                neighbors.Add(cell - width);
            }

            if (row < depth - 1)
            {
                neighbors.Add(cell + width);
            }

            return neighbors;
        }

        public int MifLevels { get; private set; }

        public int CityLevels { get; private set; }

        public int InteriorLevels { get; private set; }

        public int FogInteriorLevels { get; private set; }

        public int Chunks { get; private set; }

        public TopComposition Interiors { get; private set; } = new();

        public TopComposition Cities { get; private set; } = new();

        public TopComposition Wilderness { get; private set; } = new();

        public int PassageLevels { get; private set; }

        public int PassagesConnected { get; private set; }

        public int PassagesSealed { get; private set; }

        public int PassagesOutsideNonFogInteriors { get; private set; }

        public int Map2Mif { get; private set; }

        public int Map2Chunks { get; private set; }

        public int Map2ZeroTexture { get; private set; }

        public int Map2OverNonWall { get; private set; }

        public int Map2InInteriors { get; private set; }

        public double LowestStoryCap { get; private set; } = double.PositiveInfinity;

        public int DryCells { get; private set; }

        public int DryCellsOutsideNonFogInteriors { get; private set; }

        public int LargestFloorId { get; private set; } = -1;

        public int FloorWordsWithBit15 { get; private set; }

        public int OutdoorLevels { get; private set; }

        public int OutdoorLevelsAtWallHeight100 { get; private set; }

        public ThinWallTally MifThinWalls { get; } = new();

        public ThinWallTally ChunkThinWalls { get; } = new();

        /// <summary>Adds one level: its composition, passages, words, story caps, wall height and thin walls.</summary>
        public void Add(string label, ArenaSceneLevelResult level, TopDownSurfaceSet set, bool chunk, bool thinWalls)
        {
            var planes = level.Level.Planes;
            var kind = level.Level.Kind;
            var ceiling = level.Inf.Textures.Ceiling;
            var nonFogInterior = kind == ArenaMapKind.Interior && !ceiling.FogInterior;
            var shown = TopComposition.Of(ArenaTopView.Classify(set, planes, kind));
            Assert.Equal((label, planes.Width * planes.Depth), (label, shown.Voxels));
            if (chunk)
            {
                Chunks++;
                Wilderness = Wilderness.Plus(shown);
            }
            else
            {
                AddMifLevel(kind, ceiling.FogInterior, shown);
            }

            if (kind != ArenaMapKind.Interior)
            {
                OutdoorLevels++;
                OutdoorLevelsAtWallHeight100 += ceiling.Height == 100 ? 1 : 0;
            }

            AddPassages(label, planes, shown, nonFogInterior);
            AddWords(planes, kind, nonFogInterior, chunk);
            AddStoryCaps(set, planes, kind);
            if (thinWalls)
            {
                (chunk ? ChunkThinWalls : MifThinWalls).Add(label,
                    ArenaThinWalls.Build(planes, kind, ceiling.FogInterior));
            }
        }

        /// <summary>The figures, one line, for the test output.</summary>
        public string Describe()
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{MifLevels} .MIF level(s) ({CityLevels} city-kind, {InteriorLevels} interior, {FogInteriorLevels} fog), " +
                $"{Chunks} chunk(s); interiors {Interiors}; cities {Cities}; chunks {Wilderness}; passages in " +
                $"{PassageLevels} level(s), {PassagesConnected} connected, {PassagesSealed} sealed, " +
                $"{PassagesOutsideNonFogInteriors} outside non-fog interiors; MAP2 {Map2Mif} + {Map2Chunks}, " +
                $"{Map2ZeroTexture} zero texture, {Map2OverNonWall} over a non-wall, {Map2InInteriors} in interiors; " +
                $"lowest story cap {LowestStoryCap}; dry {DryCells} ({DryCellsOutsideNonFogInteriors} outside non-fog " +
                $"interiors); FLOR ids to {LargestFloorId}, {FloorWordsWithBit15} with bit 15; outdoor wall height 100 in " +
                $"{OutdoorLevelsAtWallHeight100} of {OutdoorLevels}; .MIF thin walls {MifThinWalls.Counts}, worst " +
                $"{MifThinWalls.WorstLevel} {MifThinWalls.WorstShapes}/{MifThinWalls.WorstSegments}; chunk thin walls " +
                $"{ChunkThinWalls.Counts}, worst {ChunkThinWalls.WorstLevel} {ChunkThinWalls.WorstShapes}/" +
                $"{ChunkThinWalls.WorstSegments}");
        }

        private void AddMifLevel(ArenaMapKind kind, bool fogInterior, TopComposition shown)
        {
            MifLevels++;
            if (kind == ArenaMapKind.Interior)
            {
                InteriorLevels++;
                FogInteriorLevels += fogInterior ? 1 : 0;
                Interiors = Interiors.Plus(shown);
            }
            else
            {
                CityLevels++;
                Cities = Cities.Plus(shown);
            }
        }

        /// <summary>
        ///     A non-fog interior's passages: the top view's count equals its planes' (a solid wall over a chasm), and each
        ///     either reaches an open chasm cell or is sealed. Anywhere else no passage shows.
        /// </summary>
        private void AddPassages(string label, ArenaLevelPlanes planes, TopComposition shown, bool nonFogInterior)
        {
            if (!nonFogInterior)
            {
                PassagesOutsideNonFogInteriors += shown.Passages;
                return;
            }

            var (connected, enclosed) = PassageReach(planes);
            Assert.Equal((label, connected + enclosed), (label, shown.Passages));
            if (shown.Passages > 0)
            {
                PassageLevels++;
                PassagesConnected += connected;
                PassagesSealed += enclosed;
            }
        }

        private void AddWords(ArenaLevelPlanes planes, ArenaMapKind kind, bool nonFogInterior, bool chunk)
        {
            for (var row = 0; row < planes.Depth; row++)
            {
                for (var column = 0; column < planes.Width; column++)
                {
                    AddVoxel(ArenaLevelPlanes.At(planes.Floor, planes.Width, planes.Depth, column, row),
                        ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row),
                        ArenaLevelPlanes.At(planes.Map2, planes.Width, planes.Depth, column, row), kind, nonFogInterior,
                        chunk);
                }
            }
        }

        private void AddVoxel(ushort floor, ushort map1, ushort map2, ArenaMapKind kind, bool nonFogInterior,
            bool chunk)
        {
            var floorId = ArenaSceneAssembler.FloorTextureId(floor);
            LargestFloorId = Math.Max(LargestFloorId, floorId);
            FloorWordsWithBit15 += (floor & 0x8000) != 0 ? 1 : 0;
            if (floorId == ArenaSceneAssembler.DryChasmId)
            {
                DryCells++;
                DryCellsOutsideNonFogInteriors += nonFogInterior ? 0 : 1;
            }

            if (map2 == 0)
            {
                return;
            }

            if (chunk)
            {
                Map2Chunks++;
            }
            else
            {
                Map2Mif++;
            }

            Map2ZeroTexture += ArenaSceneAssembler.Map2TextureId(map2) < 0 ? 1 : 0;
            Map2OverNonWall += ArenaSceneAssembler.Classify(map1) == ArenaVoxelKind.Wall ? 0 : 1;
            Map2InInteriors += kind == ArenaMapKind.Interior ? 1 : 0;
        }

        /// <summary>The lowest story cap the top view shows: its top at each voxel a MAP2 storey covers.</summary>
        private void AddStoryCaps(TopDownSurfaceSet set, ArenaLevelPlanes planes, ArenaMapKind kind)
        {
            for (var row = 0; row < planes.Depth; row++)
            {
                for (var column = 0; column < planes.Width; column++)
                {
                    var map2 = ArenaLevelPlanes.At(planes.Map2, planes.Width, planes.Depth, column, row);
                    if (ArenaSceneAssembler.Map2Span(map2, kind) is not null &&
                        set.TopAt(ArenaWorldFrame.VoxelCenter(planes.Width, column, row)) is { } top)
                    {
                        LowestStoryCap = Math.Min(LowestStoryCap, top.Height);
                    }
                }
            }
        }
    }
    /// <summary>The saved A1/A2 comparison image format, not a production map rendering policy.</summary>
    private static int HistoricalReferenceScale(int width, int depth)
    {
        var scale = 64;
        while (Math.Max(width, depth) * scale > 2048 && scale > 1)
        {
            scale /= 2;
        }

        return scale;
    }

}
