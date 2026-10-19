using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in census (<c>RUN_BUCKET_B=1</c>) of the walk-masks shapes on the retail install, through the collision itself
///     (<see cref="ArenaVoxelCollision.ShapeAt" />), against the counts the walk-masks verifier measured with its own readers
///     (<c>TestOutput/arena-walk-masks-re-verify-20261013/out/vw_census.json</c> and <c>vw_census_k.json</c>; the investigator's
///     <c>wm_census.json</c> agrees).
/// </summary>
/// <remarks>
///     Populations: I, the 271 map levels with an INFO chunk, each through the .INF it names; K, the 455 map levels without
///     one less BLANK.MIF (a 128 x 128 test map of 251 doors and 237 diagonals), 454 city blocks through the city default
///     TCN.INF; W, the 70 WILD###.RMD chunks through the wilderness default TWN.INF. The verifier read K through MCN.INF and W
///     through MWN.INF; the collider counts are the same through TCN.INF, MCN.INF and DCN.INF (5,196, measured 2026-10-13 with
///     the verifier's readers) and the collider indices the same in MWN, DWN, TWN, MWS and MWR (verifier). The Arena install
///     is not moddable the way the Fallout ones are, so the counts are pinned; every file is read once, a loose file shadowing
///     the archived one (<see cref="ArenaLevelLibrary" />).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaWalkMasksRetailTests
{
    /// <summary>The swimming eye the swim census tests at (an interior pool's, 0000:FA06).</summary>
    private const float Swimmer = -25f;

    /// <summary>
    ///     The verifier's census, shape by shape at an eye of 60. I: transparent walls 2,939 blocking and 140 passable (bit
    ///     0x100), edge plates none blocking and 20 passable, 2,243 doors all stored closed and all passable here (the stated
    ///     choice; the game blocks them), diagonals 650 BandMain and 797 BandAnti, 2,225 collider flats; and 6,422 pool cells
    ///     under walls, every one Full at 60 and open water to a swimmer. K: transparent 4,867 / 306, edge plates 46 blocking
    ///     and 686 passable, 5,196 collider flats, no door or diagonal. W: transparent 1,211 blocking, edge plates 4,059
    ///     passable, 18,701 collider flats. A diamond stands only on a MAP1 flat.
    /// </summary>
    [Fact]
    public void ShapeCensus_IsTheVerifiers()
    {
        using var library = OpenLibrary();
        var interiors = new Census();
        var cities = new Census();
        foreach (var file in library.ListFiles(".MIF"))
        {
            var map = ArenaMifFile.Parse(library.ReadFile(file.Name, out _)!, file.Name);
            foreach (var level in map.Levels)
            {
                var kind = ArenaLevelLibrary.KindOf(level);
                if (kind == ArenaMapKind.City && string.Equals(file.Name, "BLANK.MIF", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var inf = library.ResolveInf(ArenaLevelLibrary.InfFileName(level.InfoFile, kind, null));
                Assert.NotNull(inf);
                var planes = ArenaLevelPlanes.FromMifLevel(level);
                var collision = new ArenaVoxelCollision(planes, kind, ArenaInfVoxelTextures.FromInf(inf), inf: inf,
                    map2Chunk: level.Map2.Length > 0);
                (kind == ArenaMapKind.Interior ? interiors : cities).Add(planes, collision);
            }
        }

        var wilderness = new Census();
        var wildInf = library.ResolveInf(ArenaLevelLibrary.InfFileName(null, ArenaMapKind.Wilderness, null));
        Assert.NotNull(wildInf);
        var wildTextures = ArenaInfVoxelTextures.FromInf(wildInf);
        foreach (var file in library.ListFiles(".RMD"))
        {
            var planes = ArenaLevelPlanes.FromRmd(ArenaRmdFile.Parse(library.ReadFile(file.Name, out _)!, file.Name));
            wilderness.Add(planes,
                new ArenaVoxelCollision(planes, ArenaMapKind.Wilderness, wildTextures, inf: wildInf));
        }

        Assert.Equal(271, interiors.Levels);
        Assert.Equal(2_939, interiors.TransparentBlocking);
        Assert.Equal(140, interiors.TransparentPassable);
        Assert.Equal(0, interiors.EdgeBlocking);
        Assert.Equal(20, interiors.EdgePassable);
        Assert.Equal(2_243, interiors.Doors);
        Assert.Equal(2_243, interiors.ClosedDoors);
        Assert.Equal(0, interiors.DoorsBlocking);
        Assert.Equal(650, interiors.BandMain);
        Assert.Equal(797, interiors.BandAnti);
        Assert.Equal(2_225, interiors.Diamonds);
        Assert.Equal(6_422, interiors.PoolsUnderWalls);
        Assert.Equal(6_422, interiors.SwimmableUnderWalls);
        Assert.Equal(6_422, interiors.FullUnderWallsAtSixty);

        Assert.Equal(454, cities.Levels);
        Assert.Equal(4_867, cities.TransparentBlocking);
        Assert.Equal(306, cities.TransparentPassable);
        Assert.Equal(46, cities.EdgeBlocking);
        Assert.Equal(686, cities.EdgePassable);
        Assert.Equal(0, cities.Doors);
        Assert.Equal(0, cities.BandMain + cities.BandAnti);
        Assert.Equal(5_196, cities.Diamonds);

        Assert.Equal(70, wilderness.Levels);
        Assert.Equal(1_211, wilderness.TransparentBlocking);
        Assert.Equal(0, wilderness.TransparentPassable);
        Assert.Equal(0, wilderness.EdgeBlocking);
        Assert.Equal(4_059, wilderness.EdgePassable);
        Assert.Equal(18_701, wilderness.Diamonds);

        Assert.Equal(0, interiors.DiamondsOffFlats + cities.DiamondsOffFlats + wilderness.DiamondsOffFlats);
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

    /// <summary>One population's shape counts, voxel by voxel through the collision.</summary>
    private sealed class Census
    {
        public int Levels { get; private set; }

        public int TransparentBlocking { get; private set; }

        public int TransparentPassable { get; private set; }

        public int EdgeBlocking { get; private set; }

        public int EdgePassable { get; private set; }

        public int Doors { get; private set; }

        public int ClosedDoors { get; private set; }

        public int DoorsBlocking { get; private set; }

        public int BandMain { get; private set; }

        public int BandAnti { get; private set; }

        public int Diamonds { get; private set; }

        public int DiamondsOffFlats { get; private set; }

        public int PoolsUnderWalls { get; private set; }

        public int SwimmableUnderWalls { get; private set; }

        public int FullUnderWallsAtSixty { get; private set; }

        /// <summary>Counts one level's voxels.</summary>
        public void Add(ArenaLevelPlanes planes, ArenaVoxelCollision collision)
        {
            Levels++;
            for (var row = 0; row < planes.Depth; row++)
            {
                for (var column = 0; column < planes.Width; column++)
                {
                    var word = ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row);
                    var kind = ArenaSceneAssembler.Classify(word);
                    var shape = collision.ShapeAt(column, row, ArenaVoxelCollision.EyeHeight);
                    Count(kind, word, shape);
                    var floor = ArenaLevelPlanes.At(planes.Floor, planes.Width, planes.Depth, column, row);
                    if (kind == ArenaVoxelKind.Wall && ArenaSceneAssembler.IsChasm(ArenaSceneAssembler.FloorTextureId(floor)))
                    {
                        PoolsUnderWalls++;
                        SwimmableUnderWalls += collision.ShapeAt(column, row, Swimmer) == ArenaWalkShape.None ? 1 : 0;
                        FullUnderWallsAtSixty += shape == ArenaWalkShape.Full ? 1 : 0;
                    }
                }
            }
        }

        private void Count(ArenaVoxelKind kind, ushort word, ArenaWalkShape shape)
        {
            var blocking = shape != ArenaWalkShape.None;
            if (kind == ArenaVoxelKind.TransparentWall)
            {
                TransparentBlocking += blocking ? 1 : 0;
                TransparentPassable += blocking ? 0 : 1;
            }
            else if (kind == ArenaVoxelKind.Edge)
            {
                EdgeBlocking += blocking ? 1 : 0;
                EdgePassable += blocking ? 0 : 1;
            }
            else if (kind == ArenaVoxelKind.Door)
            {
                Doors++;
                ClosedDoors += (word & 0x0F00) == 0 ? 1 : 0;
                DoorsBlocking += blocking ? 1 : 0;
            }

            BandMain += shape == ArenaWalkShape.BandMain ? 1 : 0;
            BandAnti += shape == ArenaWalkShape.BandAnti ? 1 : 0;
            if (shape == ArenaWalkShape.Diamond)
            {
                Diamonds++;
                DiamondsOffFlats += kind == ArenaVoxelKind.Flat ? 0 : 1;
            }
        }
    }
}
