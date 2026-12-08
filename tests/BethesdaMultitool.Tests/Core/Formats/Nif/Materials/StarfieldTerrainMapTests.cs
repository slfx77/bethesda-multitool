using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Materials.StarfieldCdbFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

public sealed class StarfieldTerrainMapTests
{
    private const string Terrain = "BSMaterial::TerrainSettingsComponent";
    private const string Path = @"materials\terrain\asymmetric.mat";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MaterialDistanceAndRotationReachWrappedWorldCoordinates(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(Path, 1);
        fixture.Add(new Component(root, 0, Terrain,
            Concat([1], Str("Planar"), F32(90), F32(0.1f), F32(4), F32(0), F32(0.5f)),
            Concat(U16(4), F32(4), U16(2), F32(90), U16(0xffff))));
        var db = Assert.IsType<StarfieldMaterialDatabase>(StarfieldMaterialDatabase.Parse(fixture.Build(diff)));
        var uv = Assert.IsType<StarfieldTerrainUv>(db.ResolveTerrainUv(Path));
        var sample = Assert.IsType<Vector2>(uv.Map(-2f, 1f));
        Assert.Equal(0.25f, uv.Scale);
        Assert.Equal(0.25f, sample.X, 5);
        Assert.Equal(0.5f, sample.Y, 5);
    }

    [Fact]
    public void SparseChildInheritsAngleAndZeroDistanceUsesNativeFallback()
    {
        var fixture = new StarfieldCdbFixture();
        var parent = fixture.AddRoot(@"materials\terrain\parent.mat", 1);
        var child = fixture.Object(parent, Path);
        fixture.Add(new Component(parent, 0, Terrain, [], Concat(U16(4), F32(2), U16(2), F32(90), U16(0xffff))));
        fixture.Add(new Component(child, 0, Terrain, [], Concat(U16(4), F32(0), U16(0xffff))));
        var db = Assert.IsType<StarfieldMaterialDatabase>(StarfieldMaterialDatabase.Parse(fixture.Build(true)));
        var uv = Assert.IsType<StarfieldTerrainUv>(db.ResolveTerrainUv(Path));
        Assert.Equal(0.2f, uv.Scale);
        var point = Assert.IsType<Vector2>(uv.Map(1f, -2f));
        Assert.Equal(0.6f, point.X, 5);
        Assert.Equal(0.2f, point.Y, 5);
        Assert.Null(db.ResolveTerrainUv(@"materials\terrain\missing.mat"));
    }

    [Fact]
    public void TruncatedChildCannotRevealParentSettings()
    {
        var fixture = new StarfieldCdbFixture();
        var parent = fixture.AddRoot(@"materials\terrain\parent.mat", 1);
        var child = fixture.Object(parent, Path);
        fixture.Add(new Component(parent, 0, Terrain, [], Concat(U16(4), F32(2), U16(0xffff))));
        fixture.Add(new Component(child, 0, Terrain, [], Concat(U16(2), [0, 0])));
        var db = Assert.IsType<StarfieldMaterialDatabase>(StarfieldMaterialDatabase.Parse(fixture.Build(true)));
        Assert.Null(db.ResolveTerrainUv(Path));
    }

    [Fact]
    public void SelectedLandPaletteResolvesTwoMaterialsSharingOneDdsAndSamplesEachTransform()
    {
        const string other = @"materials\terrain\second.mat";
        var root = Directory.CreateTempSubdirectory("bmt-starfield-land-").FullName;
        var world = new WorldViewData
        {
            Game = BethesdaGame.Starfield,
            SourceFilePath = System.IO.Path.Combine(root, "selected.esm"),
            Worldspaces = [], InteriorCells = [], BoundsIndex = [], CategoryIndex = [],
            Resolver = FormIdResolver.Empty, MapMarkers = [], MarkersByWorldspace = [],
            AllCells = [], CellByFormId = [], PlacedRefs = PlacedRefIndex.Empty,
            UnlinkedExteriorCells = [], UnlinkedMapMarkers = [],
            LandTexturesByFormId = new Dictionary<uint, LandscapeTextureRecord>
            {
                [1] = new() { FormId = 1, MaterialPath = Path },
                [2] = new() { FormId = 2, MaterialPath = other }
            }
        };
        try
        {
            var fixture = new StarfieldCdbFixture();
            var first = fixture.AddRoot(Path, 1);
            fixture.AddRoot(other, 1); // Native 5-metre default and zero angle.
            fixture.Add(new Component(first, 0, Terrain, [], Concat(U16(2), F32(90), U16(4), F32(4), U16(0xffff))));
            var materials = Directory.CreateDirectory(System.IO.Path.Combine(root, "materials")).FullName;
            File.WriteAllBytes(System.IO.Path.Combine(materials, "materialsbeta.cdb"), fixture.Build(true));
            var textures = Directory.CreateDirectory(System.IO.Path.Combine(root, "textures", "test")).FullName;
            File.WriteAllBytes(System.IO.Path.Combine(textures, "l0_color.dds"), CoordinatesDds());

            world.AssetDataDirectories = [root];
            var palette = Assert.IsType<LandscapeTexturePalette>(LandscapeTexturePalette.GetOrCreate(world));
            Assert.Equal(((byte)64, (byte)128, (byte)0), palette.SampleStarfieldGround(1, -2, 1, 0.001f));
            Assert.Equal(((byte)153, (byte)204, (byte)0), palette.SampleStarfieldGround(2, -2, 1, 0.001f));
            Assert.Null(palette.SampleStarfieldGround(3, -2, 1, 0.001f));
        }
        finally
        {
            LandscapeTexturePalette.Release(world);
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void NonFiniteProjectedCoordinatesAreUnresolved()
    {
        Assert.Null(StarfieldTerrainUv.FromSettings(float.Epsilon, 0).Map(1, 1));
    }

    [Fact]
    public void TexturedMapUsesEachStarfieldLayerAtItsWorldPositionAndSubpixelFootprint()
    {
        var blitter = SourceContract.ReadAppSource("WorldMapTextureBlitter.cs");
        SourceContract.AssertOrderIgnoringWhitespace(blitter,
            "if (game == BethesdaGame.Starfield)",
            "surface.CellWorldSize / pixelsPerCell / DrawnGroundSampling.SamplesPerSide(surface.Edge, pixelsPerCell)",
            "StarfieldGrid = (originX, originY, subpixel)",
            "DrawnGroundSampling.Fill(",
            "StarfieldGrid is { } grid && entry.FormId != CellLayerWeightTable.EngineDefaultSentinelFormId",
            "_palette.SampleStarfieldGround(entry.FormId, grid.OriginX + localX, grid.OriginY + localY, grid.UnitsPerSample)");
    }

    private static byte[] CoordinatesDds()
    {
        const int edge = 256;
        var bytes = new byte[128 + edge * edge * 4];
        "DDS "u8.CopyTo(bytes);
        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value);
        Word(4, 124); Word(8, 0x100f); Word(12, edge); Word(16, edge); Word(20, edge * 4); Word(28, 1);
        Word(76, 32); Word(80, 0x41); Word(88, 32); Word(92, 0xff); Word(96, 0xff00);
        Word(100, 0xff0000); Word(104, 0xff000000); Word(108, 0x1000);
        for (var y = 0; y < edge; y++)
        for (var x = 0; x < edge; x++)
        {
            var offset = 128 + 4 * (y * edge + x);
            bytes[offset] = (byte)x;
            bytes[offset + 1] = (byte)y;
            bytes[offset + 3] = 255;
        }
        return bytes;
    }
}
