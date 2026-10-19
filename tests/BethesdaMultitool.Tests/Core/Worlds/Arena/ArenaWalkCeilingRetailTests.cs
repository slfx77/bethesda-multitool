using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of B7b's <c>*CEILING</c> state and walk rule on the retail install, against
///     figures measured outside BMT: the verifier's emulation of ACD.EXE's <c>*CEILING</c> handler on all 93 .INF files
///     (<c>TestOutput/arena-light-walk-re-20261010-verify/receipts/v_ceiling_emulated.json</c>) and its platform census C8
///     (<c>receipts/v_c8_census.json</c>: a walker on the floor, eye 60, by the step test 0000:FB81 with each .INF's final
///     ceiling and scaled words), and a read-only Python pass of the B7b package over the same files
///     (<c>TestOutput/arena-walk-ceiling-20261010/receipts/</c>: which .INF files change, RANDOM1.MIF's platforms).
/// </summary>
/// <remarks>
///     The Arena install is not moddable the way the Fallout ones are, so the counts are pinned (the convention
///     <c>ArenaSceneRetailTests</c> states). Every census reads each file once, a loose file shadowing the archived one,
///     the game's precedence (<see cref="ArenaLevelLibrary" />).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaWalkCeilingRetailTests
{
    /// <summary>
    ///     RD1.INF and RD2.INF each follow a numeric <c>*CEILING</c> with a bare one, and the level loads with both: the
    ///     wall height back at 100 and the first line's scale kept (282, 308); RD2's interior ceiling draws with r2floord.set,
    ///     the texture loaded after its second line. BMT's former reading, the first @FLOORS entry's directive, gave RD1 no
    ///     scale and RD2 a wall of 120.
    /// </summary>
    [Fact]
    public void Rd1AndRd2_EndAt100_KeepingTheirScales()
    {
        using var library = OpenLibrary();
        var rd1 = library.ResolveInf("RD1.INF");
        var rd2 = library.ResolveInf("RD2.INF");
        Assert.NotNull(rd1);
        Assert.NotNull(rd2);

        var first = ArenaInfVoxelTextures.FromInf(rd1);
        var second = ArenaInfVoxelTextures.FromInf(rd2);

        Assert.Equal([(110, 282), (0, 0)], rd1.Ceilings.Select(static c => (c.Height, c.BoxScale)));
        Assert.Equal(100, first.Ceiling.Height);
        Assert.Equal([282], first.Ceiling.BoxScales);
        Assert.False(first.Ceiling.FogInterior);
        Assert.Equal(0, first.Ceiling.TextureIndex);
        Assert.Equal((100, 0), FormerReading(rd1));

        Assert.Equal([(120, 308), (0, 0)], rd2.Ceilings.Select(static c => (c.Height, c.BoxScale)));
        Assert.Equal(100, second.Ceiling.Height);
        Assert.Equal([308], second.Ceiling.BoxScales);
        Assert.Equal(9, second.Ceiling.TextureIndex);
        Assert.Equal(new ArenaVoxelTextureSlot("R2FLOORD.SET", 0), second.Slots[9]);
        Assert.Equal((120, 308), FormerReading(rd2));
    }

    /// <summary>
    ///     Of the 93 retail .INF files only RD1.INF and RD2.INF load differently from BMT's former reading (the first @FLOORS
    ///     entry's directive): 77 declare a <c>*CEILING</c>, 75 of them once; the fog-interior flag is set in ELDEN1.INF and
    ///     MURK1.INF alone.
    /// </summary>
    [Fact]
    public void EveryOtherRetailInf_LoadsWhatBmtReadBefore()
    {
        using var library = OpenLibrary();
        var changed = new List<string>();
        var fog = new List<string>();
        var declaring = 0;
        var once = 0;
        var files = library.ListFiles(".INF");
        foreach (var file in files)
        {
            var inf = library.ResolveInf(file.Name);
            Assert.NotNull(inf);
            var ceiling = ArenaInfVoxelTextures.FromInf(inf).Ceiling;
            var scale = ceiling.BoxScales.Count == 0 ? 0 : Assert.Single(ceiling.BoxScales);
            if ((ceiling.Height, scale) != FormerReading(inf))
            {
                changed.Add(file.Name.ToUpperInvariant());
            }

            if (ceiling.FogInterior)
            {
                fog.Add(file.Name.ToUpperInvariant());
            }

            declaring += inf.Ceilings.Count > 0 ? 1 : 0;
            once += inf.Ceilings.Count == 1 ? 1 : 0;
        }

        Assert.Equal(93, files.Count);
        Assert.Equal(["RD1.INF", "RD2.INF"], changed);
        Assert.Equal(["ELDEN1.INF", "MURK1.INF"], fog);
        Assert.Equal(77, declaring);
        Assert.Equal(75, once);
    }

    /// <summary>
    ///     The verifier's C8, through the step rule and each level's final <c>*CEILING</c> state: a walker on the floor (eye
    ///     60) reaching every raised platform of the 271 map levels with an INFO chunk (interiors) and of the 70 wilderness
    ///     chunks. Interiors: 29,553 blocked, 2,748 stepped onto (945 of them blocked by BMT's former step of 32), 99 walked
    ///     under, 32,400 in all; the wilderness: 829 stepped onto (389 formerly blocked), 244 walked under, 1,073 in all. The
    ///     former rule's column (passable when the top is at most 32 or the bottom at or above 60) is computed here, not
    ///     taken from the collision.
    /// </summary>
    [Fact]
    public void PlatformCensus_FromTheFloor_IsTheVerifiers()
    {
        using var library = OpenLibrary();
        var interiors = new Dictionary<(ArenaPlatformPassage Game, bool Former), int>();
        var wilderness = new Dictionary<(ArenaPlatformPassage Game, bool Former), int>();
        var levels = 0;
        foreach (var file in library.ListFiles(".MIF"))
        {
            var map = ArenaMifFile.Parse(library.ReadFile(file.Name, out _)!, file.Name);
            foreach (var level in map.Levels.Where(static level => !string.IsNullOrWhiteSpace(level.InfoFile)))
            {
                var kind = ArenaLevelLibrary.KindOf(level);
                Assert.Equal(ArenaMapKind.Interior, kind);
                var textures = library.ResolveTextures(level.InfoFile, kind, null, out _);
                Assert.NotNull(textures);
                Count(interiors, level.Map1, kind, textures);
                levels++;
            }
        }

        var chunks = 0;
        var wildTextures = library.ResolveTextures(null, ArenaMapKind.Wilderness, null, out _);
        Assert.NotNull(wildTextures);
        foreach (var file in library.ListFiles(".RMD"))
        {
            var chunk = ArenaRmdFile.Parse(library.ReadFile(file.Name, out _)!, file.Name);
            Count(wilderness, chunk.Map1, ArenaMapKind.Wilderness, wildTextures);
            chunks++;
        }

        Assert.Equal(271, levels);
        Assert.Equal(70, chunks);
        Assert.Equal(4, interiors.Count);
        Assert.Equal(29_553, interiors[(ArenaPlatformPassage.Blocked, false)]);
        Assert.Equal(945, interiors[(ArenaPlatformPassage.StepOnto, false)]);
        Assert.Equal(1_803, interiors[(ArenaPlatformPassage.StepOnto, true)]);
        Assert.Equal(99, interiors[(ArenaPlatformPassage.Under, true)]);
        Assert.Equal(32_400, interiors.Values.Sum());
        Assert.Equal(3, wilderness.Count);
        Assert.Equal(389, wilderness[(ArenaPlatformPassage.StepOnto, false)]);
        Assert.Equal(440, wilderness[(ArenaPlatformPassage.StepOnto, true)]);
        Assert.Equal(244, wilderness[(ArenaPlatformPassage.Under, true)]);
        Assert.Equal(1_073, wilderness.Values.Sum());
    }

    /// <summary>
    ///     RANDOM1.MIF names RD1.INF on all 32 levels, and five of them (0, 8, 16, 26, 29) carry its 132 raised platforms,
    ///     each of which the 282 scale moves: level 0's block of six at columns 1..3, rows 13..14 stands 0..27 and, in the
    ///     middle of row 13, 0..41 (unscaled 0..25 and 0..38); the walker stands on the low ones and the 41 stops it, its top
    ///     + 60 reaching the ceiling of 100. Level 1 carries no platform, so its geometry is what it was: the wall height 100
    ///     both readings give, and nothing the scale could move.
    /// </summary>
    [Fact]
    public void Random1_PlatformsTakeRd1sScale_AndALevelWithoutPlatformsIsUnchanged()
    {
        using var library = OpenLibrary();
        var map = ArenaMifFile.Parse(library.ReadFile("RANDOM1.MIF", out _)!, "RANDOM1.MIF");
        var textures = library.ResolveTextures(map.Levels[0].InfoFile, ArenaMapKind.Interior, null, out var infName);
        Assert.NotNull(textures);
        Assert.Equal("RD1.INF", infName);
        var withPlatforms = new List<int>();
        var platforms = 0;
        var moved = 0;
        for (var index = 0; index < map.Levels.Count; index++)
        {
            var level = map.Levels[index];
            Assert.Equal("RD1.INF", ArenaLevelLibrary.InfFileName(level.InfoFile, ArenaMapKind.Interior, null));
            var words = level.Map1.Where(static word =>
                ArenaSceneAssembler.Classify(word) == ArenaVoxelKind.RaisedPlatform).ToList();
            if (words.Count > 0)
            {
                withPlatforms.Add(index);
            }

            platforms += words.Count;
            moved += words.Count(word => MathF.Abs(Top(word, textures.Ceiling.BoxScales) - Top(word, [])) > 1e-3f);
        }

        Assert.Equal(32, map.Levels.Count);
        Assert.Equal([0, 8, 16, 26, 29], withPlatforms);
        Assert.Equal(132, platforms);
        Assert.Equal(132, moved);

        var planes = ArenaLevelPlanes.FromMifLevel(map.Levels[0]);
        Assert.Equal((ushort)0x1820, ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, 1, 13));
        Assert.Equal((ushort)0x2820, ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, 2, 13));
        Assert.Equal(27f, Top(0x1820, textures.Ceiling.BoxScales));
        Assert.Equal(41f, Top(0x2820, textures.Ceiling.BoxScales));
        Assert.Equal(25f, Top(0x1820, []));
        Assert.Equal(38f, Top(0x2820, []));
        var collision = new ArenaVoxelCollision(planes, ArenaMapKind.Interior, textures,
            waterLines: library.WaterLinesFor(textures));
        Assert.Equal(100f, collision.WallHeight);
        Assert.Equal(27f, collision.Ground(128 * (32 - 1 - 0.5f), 128 * 13.5f, 60));
        Assert.Equal(ArenaPlatformPassage.Blocked, ArenaVoxelCollision.ClassifyPlatform(0, 41, 60, 100, false));
        Assert.Equal(6, ArenaSceneAssembler.Assemble(planes, textures, ArenaMapKind.Interior, "RANDOM1_L00").Census
            .RaisedPlatforms);

        var unchanged = ArenaSceneAssembler.Assemble(ArenaLevelPlanes.FromMifLevel(map.Levels[1]), textures,
            ArenaMapKind.Interior, "RANDOM1_L01");
        Assert.Equal(0, unchanged.Census.RaisedPlatforms);
        Assert.Equal(100, textures.Ceiling.Height);
        Assert.Equal(100, FormerReading(library.ResolveInf("RD1.INF")!).Height);
    }

    /// <summary>
    ///     BMT's former reading: the first @FLOORS entry's directive, its height (100 when it gave none) and its scale (0
    ///     below 32).
    /// </summary>
    private static (int Height, int Scale) FormerReading(ArenaInfFile inf)
    {
        var directive = inf.Floors.Select(static floor => floor.Ceiling).OfType<ArenaInfCeiling>().FirstOrDefault();
        if (directive is null)
        {
            return (100, 0);
        }

        return (directive.Height == 0 ? 100 : directive.Height, directive.BoxScale >= 32 ? directive.BoxScale : 0);
    }

    /// <summary>A platform word's top in native units, interior row, under some box scales.</summary>
    private static float Top(ushort word, IReadOnlyList<int> scales)
    {
        var (offset, thickness) = ArenaSceneAssembler.RaisedPlatform(word, ArenaMapKind.Interior, scales,
            ArenaRaisedPlatformTable.Retail);
        return (offset + thickness) * 128f;
    }

    /// <summary>Classifies every raised platform of a MAP1 plane for a walker on the floor, by game and former rule.</summary>
    private static void Count(Dictionary<(ArenaPlatformPassage Game, bool Former), int> census, ushort[] map1,
        ArenaMapKind kind, ArenaInfVoxelTextures textures)
    {
        foreach (var word in map1)
        {
            if (ArenaSceneAssembler.Classify(word) != ArenaVoxelKind.RaisedPlatform)
            {
                continue;
            }

            var (offset, thickness) = ArenaSceneAssembler.RaisedPlatform(word, kind, textures.Ceiling.BoxScales,
                ArenaRaisedPlatformTable.Retail);
            var bottom = offset * 128f;
            var top = (offset + thickness) * 128f;
            var game = ArenaVoxelCollision.ClassifyPlatform(bottom, top, ArenaVoxelCollision.EyeHeight,
                textures.Ceiling.Height, kind == ArenaMapKind.Wilderness);
            var former = top <= 32 || bottom >= 60;
            census[(game, former)] = census.GetValueOrDefault((game, former)) + 1;
        }
    }

    private static ArenaLevelLibrary OpenLibrary()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        return ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
    }
}
