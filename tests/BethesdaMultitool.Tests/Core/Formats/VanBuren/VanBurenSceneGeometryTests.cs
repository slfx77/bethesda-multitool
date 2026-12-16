using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.VanBuren;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     What <see cref="VanBurenSceneGeometry" /> reads inside an <c>8TRE</c> scene's chunks, on scenes written by
///     <see cref="VanBurenTestScene" />, each rule with its near miss.
/// </summary>
public sealed class VanBurenSceneGeometryTests
{
    private static VanBurenTestScene.Corner Corner(float x, float y, float z, uint color = 0xFF10_2030)
    {
        return new VanBurenTestScene.Corner(new Vector3(x, y, z), color, new Vector2(x / 4, z / 4));
    }

    /// <summary>Two leaves: three runs in the first, the middle one of odd length, and one in the second.</summary>
    private static VanBurenTestScene TwoLeaves(int flagWidth = 1, int extraBytes = 0)
    {
        var scene = new VanBurenTestScene
        {
            FlagWidth = flagWidth,
            ExtraBytes = extraBytes,
            Box = (new Vector3(-1, 0, -2), new Vector3(3, 4, 6))
        };
        scene.Textures.AddRange(["Floor.tga", "Wall.tga"]);
        scene.LightMaps.AddRange(["Level_1.ctx", "Level_0.ctx"]);
        var floor = scene.AddMaterial("SK_BASE_LM_2X", flags: 0x22);
        var wall = scene.AddMaterial("BASE_VERTEX_ALPHA_2X", "ALPHABLEND", 0x08);
        scene.AddTriangle(floor, 1, 1, 0x1F2, Corner(0, 0, 0), Corner(0, 0, 1), Corner(1, 0, 1));
        scene.AddTriangle(floor, 2, 1, 0x010, Corner(1, 0, 0), Corner(1, 0, 1), Corner(2, 0, 1));
        scene.AddTriangle(wall, 0, 2, 0x008, Corner(2, 0, 0), Corner(2, 1, 0), Corner(3, 1, 0, 0x8040_5060));
        scene.NextLeaf();
        scene.AddTriangle(wall, 0, 0, 0x004, Corner(0, 2, 0), Corner(0, 2, 1), Corner(1, 2, 1));
        return scene;
    }

    /// <summary>
    ///     A file stores one byte or four a triangle and never says which; the tree ends on the last byte with one of
    ///     the two only. The high bits of a wide word survive (bits 5 to 8 number the building).
    /// </summary>
    [Theory]
    [InlineData(1, 0xF2u, 7)]
    [InlineData(4, 0x1F2u, 15)]
    public void Parse_ReadsTheSurfaceWordsOfEitherWidth(int width, uint word, int building)
    {
        var geometry = VanBurenSceneGeometry.Parse(TwoLeaves(width).Build(), "level");

        Assert.Equal(width, geometry.FlagWidth);
        Assert.Equal(4, geometry.TriangleCount);
        Assert.Equal(3, geometry.NodeCount);
        Assert.Equal([word, 0x010u, 0x008u], geometry.Leaves[0].Flags);
        Assert.Equal(building, new VanBurenSurfaceFlags(geometry.Leaves[0].Flags[0]).Building);
        Assert.Equal((new Vector3(-1, 0, -2), new Vector3(3, 4, 6)), (geometry.Minimum, geometry.Maximum));
    }

    /// <summary>
    ///     Index words nest material, light map and texture, and an odd index count is padded by one word. ⚠ Near
    ///     miss: a reader without the padding reads the pad (<c>0xABAB</c>) as the next group's mark.
    /// </summary>
    [Fact]
    public void Parse_NestsTheRunsAndSkipsTheirPadding()
    {
        var geometry = VanBurenSceneGeometry.Parse(TwoLeaves().Build(), "level");

        Assert.Equal(
            [
                new VanBurenSceneRun(0, 1, 1, 0, 3), new VanBurenSceneRun(0, 2, 1, 3, 3),
                new VanBurenSceneRun(1, 0, 2, 6, 3)
            ],
            geometry.Leaves[0].Runs);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8], geometry.Leaves[0].Indices.Select(static index => (int)index));
        Assert.Equal([new VanBurenSceneRun(1, 0, 0, 0, 3)], geometry.Leaves[1].Runs);
        Assert.Equal((0, 1), (geometry.Leaves[0].Buffer, geometry.Leaves[1].Buffer));
        var vertex = geometry.Buffers[0][8];
        Assert.Equal(new Vector3(3, 1, 0), vertex.Position);
        Assert.Equal(0x8040_5060u, vertex.Color);
        Assert.Equal(new Vector2(0.75f, 0), vertex.Texture);
        Assert.Equal(new Vector2(0.75f, 0), vertex.Light);
        Assert.Equal(Vector3.UnitY, vertex.Normal);
    }

    /// <summary>The light maps have their own numbers, counted in the list's order, not by a name's digits.</summary>
    [Fact]
    public void Names_CountTheLightMapsAfterTheTextures()
    {
        var geometry = VanBurenSceneGeometry.Parse(TwoLeaves().Build(), "level");

        Assert.Equal(2, geometry.TextureCount);
        Assert.Equal(["Floor.tga", "Wall.tga", "Level_1.ctx", "Level_0.ctx"], geometry.TextureNames);
        Assert.Equal(["Level_1.ctx", "Level_0.ctx", null], geometry.Leaves[0].Runs.Select(geometry.LightMapName));
        Assert.Equal(["Floor.tga", "Floor.tga", "Wall.tga"], geometry.Leaves[0].Runs.Select(geometry.TextureName));
        Assert.Null(geometry.TextureName(geometry.Leaves[1].Runs[0]));
    }

    /// <summary>A material's record: its shader, how it blends, its footstep surface and its surface word.</summary>
    [Fact]
    public void Materials_CarryShaderBlendSurfaceAndWord()
    {
        var materials = VanBurenSceneGeometry.Parse(TwoLeaves().Build(), "level").Materials;

        Assert.Equal(new VanBurenSceneMaterial(7, "SK_BASE_LM_2X", "OPAQUE", "CONCRETE", 0x22), materials[0]);
        Assert.False(materials[0].Blended);
        Assert.True(materials[1].Blended);
    }

    /// <summary>The lights are read where the scene has them.</summary>
    [Fact]
    public void Lights_CarryKindColorAndPlace()
    {
        var scene = TwoLeaves();
        Assert.Empty(VanBurenSceneGeometry.Parse(scene.Build(), "level").Lights);
        var stored = new VanBurenSceneLight(true, VanBurenLightFalloff.Inverse, new Vector3(1, 0.5f, 0.25f),
            new Vector3(3, 2, 1), new Vector3(0, -1, 0.5f), 1.5f, 20, 0.25f, 0.75f);
        scene.Lights.Add(stored);

        var light = Assert.Single(VanBurenSceneGeometry.Parse(scene.Build(), "level").Lights);

        Assert.Equal(stored, light);
    }

    /// <summary>
    ///     Each bit of a surface word answers one question. ⚠ Near misses: 0x04 is the cutaway and 0x08 the wall, and
    ///     bit 0 answers nothing.
    /// </summary>
    [Theory]
    [InlineData(0x00u, false, false, false, false, 0)]
    [InlineData(0x01u, false, false, false, false, 0)]
    [InlineData(0x02u, true, false, false, false, 0)]
    [InlineData(0x04u, false, true, false, false, 0)]
    [InlineData(0x08u, false, false, true, false, 0)]
    [InlineData(0x10u, false, false, false, true, 0)]
    [InlineData(0x70u, false, false, false, true, 3)]
    [InlineData(0x1E0u, false, false, false, false, 15)]
    [InlineData(0x200u, false, false, false, false, 0)]
    public void SurfaceFlags_ReadTheirBits(uint word, bool twoSided, bool cutaway, bool wall, bool roof, int building)
    {
        var flags = new VanBurenSurfaceFlags(word);

        Assert.Equal((twoSided, cutaway, wall, roof, building),
            (flags.TwoSided, flags.Cutaway, flags.Wall, flags.Roof, flags.Building));
    }

    /// <summary>
    ///     A run may name any of the listed pictures, the ones after the texture mark too (<c>CanyonWater01</c> does);
    ///     one past the whole list, a light map past the pages and a missing material are refused.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 4, null)]
    [InlineData(0, 0, 5, "texture 5")]
    [InlineData(0, 2, 1, null)]
    [InlineData(0, 3, 1, "light map 3")]
    [InlineData(1, 0, 1, null)]
    [InlineData(2, 0, 1, "material 2")]
    public void Parse_RefusesARunThatNamesWhatTheSceneLacks(int material, int light, int texture, string? refusal)
    {
        var scene = TwoLeaves();
        scene.AddTriangle(material, light, texture, 0, Corner(0, 0, 0), Corner(0, 0, 1), Corner(1, 0, 1));

        var read = VanBurenSceneGeometry.TryParse(scene.Build(), "level", out var geometry, out var error);

        Assert.Equal(refusal is null, read);
        if (refusal is null)
        {
            Assert.Equal(5, geometry.TriangleCount);
            Assert.Empty(error);
        }
        else
        {
            Assert.StartsWith("level: ", error, StringComparison.Ordinal);
            Assert.Contains(refusal, error, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     A scene must read to its last byte, every column must hold a value a vertex, and the box must have an area.
    ///     Each change of the valid file is refused with its own reason, never read as a smaller scene.
    /// </summary>
    [Fact]
    public void Parse_RefusesAScene_ThatDoesNotReadToItsEnd()
    {
        Assert.Contains("octree", Refusal(TwoLeaves(extraBytes: 1).Build()), StringComparison.Ordinal);
        Assert.Contains("octree", Refusal(TwoLeaves(4).Build()[..^1]), StringComparison.Ordinal);
        Assert.Contains("content length", Refusal(TwoLeaves().Build()[..^1]), StringComparison.Ordinal);

        var shortColumn = TwoLeaves().Build();
        shortColumn[Find(shortColumn, "TXUV") + 4]--;
        Assert.Contains("TXUV column", Refusal(shortColumn), StringComparison.Ordinal);

        var vertexPastTheBuffer = TwoLeaves().Build();
        vertexPastTheBuffer[Find(vertexPastTheBuffer, "IDXS") + 8 + 12] = 99;
        Assert.Contains("vertex past the 9", Refusal(vertexPastTheBuffer), StringComparison.Ordinal);

        var flat = new VanBurenTestScene { Box = (Vector3.Zero, new Vector3(4, 4, 0)) };
        flat.AddTriangle(flat.AddMaterial("BASE_2X"), 0, 0, 0, Corner(0, 0, 0), Corner(0, 0, 1), Corner(1, 0, 1));
        Assert.Contains("box", Refusal(flat.Build()), StringComparison.Ordinal);

        Assert.Throws<InvalidDataException>(() => VanBurenSceneGeometry.Parse("8TRE\0\0\0\0"u8.ToArray(), "empty"));
        Assert.Throws<InvalidDataException>(() => VanBurenSceneGeometry.Parse([], "nothing"));
    }

    private static string Refusal(byte[] bytes)
    {
        Assert.False(VanBurenSceneGeometry.TryParse(bytes, "level", out _, out var error));
        return error;
    }

    private static int Find(byte[] bytes, string tag)
    {
        var at = bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes(tag));
        Assert.True(at >= 0, tag + " is not in the scene");
        return at;
    }
}
