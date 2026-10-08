using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     Pins Battlespire flat billboards: the sizing rule (BHDR +22 / 256 world units per texel, traced
///     2026-10-07), the Y-down build direction, the centered anchor GAME.EXE draws (RE-28, 2026-10-07),
///     the reserved texture archive, and that a FLAD GAME.EXE turns into a marker gets no billboard.
/// </summary>
public sealed class Bs6FlatBillboardTests
{
    private static Bs6Flat Flat(string name, int x = 0, int y = 0, int z = 0, int scale = 0)
    {
        return new Bs6Flat(1, name, new Bs6Vector(x, y, z), scale);
    }

    [Fact]
    public void Build_MakesADoubleSidedQuadSoCullingCannotHideAFlat()
    {
        // A billboard faces the camera at runtime; a GLB is static. Emitting the quad once leaves
        // half the flats invisible depending on which way the viewer culls.
        var mesh = Bs6FlatBillboard.Build(0, 64, 128, 256);
        var sub = Assert.Single(mesh.SubMeshes);

        Assert.Equal(8, sub.Vertices.Count);
        Assert.Equal(12, sub.Indices.Count);
        Assert.Contains(sub.Vertices, v => v.Normal.Z < 0);
        Assert.Contains(sub.Vertices, v => v.Normal.Z > 0);
    }

    [Fact]
    public void Build_WindsEachCopyCounterClockwiseAboutItsOwnNormal()
    {
        // GAME.EXE displays the native frame right-handed and the GLB exporter maps it by a rotation that keeps the
        // winding, so each triangle's right-hand cross product must point along its vertices' normal. By hand on the
        // 64 x 128 quad (centered): the front copy's first triangle runs (-32, -64, 0), (32, 64, 0), (32, -64, 0),
        // whose cross product is (0, 0, -8192), along its normal -Z. The former order ran (-32, -64, 0),
        // (32, -64, 0), (32, 64, 0), whose cross product is (0, 0, +8192), against it, and fails here.
        var sub = Assert.Single(Bs6FlatBillboard.Build(0, 64, 128, 256).SubMeshes);

        for (var i = 0; i + 2 < sub.Indices.Count; i += 3)
        {
            var a = sub.Vertices[sub.Indices[i]];
            var b = sub.Vertices[sub.Indices[i + 1]];
            var c = sub.Vertices[sub.Indices[i + 2]];
            var facing = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            Assert.True(Vector3.Dot(facing, a.Normal) > 0, $"triangle {i / 3} winds against its normal");
        }

        Assert.Equal(new Vector3(32, 64, 0), sub.Vertices[sub.Indices[1]].Position);
    }

    [Fact]
    public void Build_CentersTheQuadOnItsPositionAsGameExeDoes()
    {
        // GAME.EXE draws every BS6 FLAT through its centered corner handler sub_8B840 (RE-28 B1, read, emulated and
        // verified; retail: the fire sprites stand on the meshes below them for 55 of 62 placements centered, 0 of 62
        // on their base). By hand for 64 x 128 at one world unit per pixel: y spans -64..64 in the game's Y-DOWN space,
        // where the former base anchor spanned -128..0. The texture origin is the top-left corner (-32, -64), u along
        // +X and v down, so the opposite corner (32, 64) carries texel (64, 128) and no corner on the right carries u 0.
        var sub = Assert.Single(Bs6FlatBillboard.Build(0, 64, 128, 256).SubMeshes);
        var ys = sub.Vertices.Select(v => v.Position.Y).ToList();

        Assert.Equal(64f, ys.Max(), 3);
        Assert.Equal(-64f, ys.Min(), 3);
        Assert.Contains(sub.Vertices, v => v.Position == new Vector3(-32, -64, 0) && v.TexelUv == Vector2.Zero);
        Assert.Contains(sub.Vertices, v => v.Position == new Vector3(32, 64, 0) && v.TexelUv == new Vector2(64, 128));
        Assert.DoesNotContain(sub.Vertices, v => v.Position.X > 0 && v.TexelUv.X < 1);
    }

    [Fact]
    public void Build_ScalesBothAxesByTheBhdrDrawScale()
    {
        // GAME.EXE draws a texel BHDR +22 / 256 world units across on both axes (0x8B747, 0x89DCA; traced and verified
        // 2026-10-07). By hand for 64 x 128 at a draw scale of 128: half a unit per texel, x -16..16 and y -32..32, the
        // UVs still in texels. The former one-unit-per-texel rule gives -32..32 and -64..64 and fails here; so does a
        // rule that scales one axis only.
        var sub = Assert.Single(Bs6FlatBillboard.Build(0, 64, 128, 128).SubMeshes);

        Assert.Equal(-16f, sub.Vertices.Min(v => v.Position.X), 3);
        Assert.Equal(16f, sub.Vertices.Max(v => v.Position.X), 3);
        Assert.Equal(-32f, sub.Vertices.Min(v => v.Position.Y), 3);
        Assert.Equal(32f, sub.Vertices.Max(v => v.Position.Y), 3);
        Assert.Contains(sub.Vertices, v => v.TexelUv == new Vector2(64, 128));

        // A retail character value: rishaal's 66 draws its 68 x 196 sprite 17.53 x 50.53 units (the emulated quad).
        var rishaal = Bs6FlatBillboard.Build(0, 68, 196, 66);
        Assert.Equal(17.53125f, rishaal.SubMeshes[0].Vertices.Max(v => v.Position.X) * 2, 4);
        Assert.Equal(50.53125f, rishaal.SubMeshes[0].Vertices.Max(v => v.Position.Y) * 2, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => Bs6FlatBillboard.Build(0, 8, 8, 0));
    }

    [Fact]
    public void Build_SizesFromThePixelDimensionsAndCentresHorizontally()
    {
        var mesh = Bs6FlatBillboard.Build(0, 64, 128, 256);
        var xs = mesh.SubMeshes[0].Vertices.Select(v => v.Position.X).ToList();

        Assert.Equal(-32f, xs.Min(), 3);
        Assert.Equal(32f, xs.Max(), 3);
    }

    [Fact]
    public void Build_KeepsUvsInTexelsNotNormalised()
    {
        // XnGineVertex.TexelUv is what the mesh decoder produces and what the exporter divides by
        // the texture size; normalising here would collapse every sprite to one texel.
        var mesh = Bs6FlatBillboard.Build(0, 64, 128, 256);
        var uvs = mesh.SubMeshes[0].Vertices.Select(v => v.TexelUv).ToList();

        Assert.Contains(new Vector2(64, 128), uvs);
        Assert.Contains(Vector2.Zero, uvs);
    }

    [Fact]
    public void Build_UsesTheReservedFlatArchiveSoItCannotCollideWithAMeshTexture()
    {
        // Meshes key materials by a real (archive, record); a flat keys by name via this sentinel.
        // Sharing a number would make a flat steal a mesh's texture in the same scene.
        // ⚠ Above 0xFFFF: a Battlespire mesh's archive number is the high word of its 32-bit
        // texture key, so any 16-bit value is a possible mesh material (0x7FFF was one).
        Assert.Equal(0x10000, Bs6FlatBillboard.FlatTextureArchive);
        Assert.True(Bs6FlatBillboard.FlatTextureArchive > ushort.MaxValue);
        Assert.Equal(Bs6FlatBillboard.FlatTextureArchive, Bs6FlatBillboard.Build(3, 8, 8, 256).SubMeshes[0].TextureArchive);
        Assert.Equal(3, Bs6FlatBillboard.Build(3, 8, 8, 256).SubMeshes[0].TextureRecord);
    }

    [Fact]
    public void AssembleFlats_PlacesEachNamedFlatAtItsPosition()
    {
        var result = Bs6SceneAssembler.AssembleFlats(
            [Flat("jaciel", 100, 200, 300), Flat("flmw00", -50, 0, 25)],
            _ => new Bs6FlatSpriteSize(32, 64, 256),
            _ => 0);

        Assert.Equal(2, result.Instances.Count);
        Assert.Equal(2, result.Placed);
        Assert.Empty(result.MissingSprites);
        Assert.Equal(new Vector3(100, 200, 300), result.Instances[0].Transform.Translation);
    }

    [Fact]
    public void AssembleFlats_ReportsEachMissingSpriteOnceAndKeepsGoing()
    {
        // ⚠ 47 of the 2,319 retail references name `structs`, which is not a sprite. A level must
        // still assemble the other 2,272.
        var result = Bs6SceneAssembler.AssembleFlats(
            [Flat("structs"), Flat("structs"), Flat("flmw00")],
            name => name == "flmw00" ? new Bs6FlatSpriteSize(32, 64, 256) : null,
            _ => 0);

        Assert.Single(result.Instances);
        Assert.Equal(3, result.Placed);
        Assert.Equal<string[]>(["structs"], [.. result.MissingSprites]);
    }

    [Fact]
    public void AssembleFlats_IgnoresScaleBecauseItIsZeroOnAlmostEveryRetailFlat()
    {
        // ⚠ SCAL is 0 on 2,262 of the 2,272 retail flats. Scaling by it makes them vanish, so the
        // size comes from the sprite's pixels and a non-zero SCAL changes nothing here.
        var zero = Bs6SceneAssembler.AssembleFlats([Flat("m", scale: 0)], _ => new Bs6FlatSpriteSize(10, 20, 256),
            _ => 0);
        var big = Bs6SceneAssembler.AssembleFlats([Flat("m", scale: 219)], _ => new Bs6FlatSpriteSize(10, 20, 256),
            _ => 0);

        Assert.Equal(
            zero.Instances[0].Mesh.SubMeshes[0].Vertices[0].Position,
            big.Instances[0].Mesh.SubMeshes[0].Vertices[0].Position);
    }

    [Fact]
    public void AssembleFlats_SizesEachBillboardByItsSpritesDrawScale()
    {
        // By hand: a 64 x 128 sprite at BHDR +22 = 128 is 32 x 64 world units, its neighbour at 256 is 64 x 128. The
        // former rule (one unit per texel) made both 64 x 128 and fails the first.
        var result = Bs6SceneAssembler.AssembleFlats(
            [Flat("jaciel"), Flat("flmw00")],
            name => name == "jaciel" ? new Bs6FlatSpriteSize(64, 128, 128) : new Bs6FlatSpriteSize(64, 128, 256),
            _ => 0);

        Assert.Equal(new Vector3(32, 64, 0), result.Instances[0].Mesh.Size);
        Assert.Equal(new Vector3(64, 128, 0), result.Instances[1].Mesh.Size);
    }

    [Fact]
    public void AssembleFlats_KeepsGameExeMarkersAsMarkers_AndNeverAsksForTheirSprites()
    {
        // GAME.EXE's BS6 loader makes a FLAD whose FILN matches one of nine tests object type 0x22, which it never draws
        // (0x256A0..0x2596F, 0x3D780 -> 0x3D79F; verified 2026-10-07): retail, 2,182 of the 2,272 FLADs. They keep their
        // kind and position and get no billboard; the sprite source is never asked for them. Before, all five drew.
        var asked = new List<string>();
        var result = Bs6SceneAssembler.AssembleFlats(
            [Flat("monster1", 1, 2, 3), Flat("STUFF"), Flat("restarted"), Flat("user"), Flat("flmw00", 4, 5, 6)],
            name =>
            {
                asked.Add(name);
                return new Bs6FlatSpriteSize(64, 64, 256);
            },
            _ => 0);

        var instance = Assert.Single(result.Instances);
        Assert.Equal(new Vector3(4, 5, 6), instance.Transform.Translation);
        Assert.Equal(5, result.Placed);
        Assert.Equal<string[]>(["flmw00"], [.. asked]);
        Assert.Equal<string[]>(["monster1", "stuff", "restart", "user"], [.. result.Markers.Select(m => m.Kind)]);
        Assert.Equal(new Bs6Vector(1, 2, 3), result.Markers[0].Flat.Position);
        Assert.Empty(result.MissingSprites);
    }
}