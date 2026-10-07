using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     Level assembly on a synthetic level: the placement transform's units, axes, sign and
///     composition order, and how unresolved mesh names are reported.
///     <para>
///         ⚑ The rotation expectations are GAME.EXE's own output: <c>sub_89004</c> emulated with unicorn on the
///         shipped V1.5 bytes (RE-27; single axes in
///         <c>TestOutput/game-exe-chirality-re-20261006/receipts/probe_math.json</c>, the multi-axis triples in
///         <c>TestOutput/xngine-chirality-legacy-20261006/receipts/bs_rotations_emulated.json</c>). It builds
///         <c>Rz(C) Rx(A) Ry(-B)</c>: the yaw is negated, the pitch and the roll are not. None of these values comes
///         from the assembler or from <c>System.Numerics</c>.
///     </para>
/// </summary>
public class Bs6SceneAssemblerTests
{
    private const float Tolerance = 1e-3f;

    private static byte[] Chunk(string tag, params byte[] payload)
    {
        var header = new byte[8];
        Encoding.ASCII.GetBytes(tag.PadRight(4)).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)payload.Length);
        return [.. header, .. payload];
    }

    private static byte[] Int32(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Vector(int x, int y, int z)
    {
        return [.. Int32(x), .. Int32(y), .. Int32(z)];
    }

    private static byte[] Object(int id, int meshIndex, byte[] position, byte[] angles)
    {
        return Chunk("OBJD", [
            .. Chunk("IDNB", Int32(id)),
            .. Chunk("IDFI", Int32(meshIndex)),
            .. Chunk("POSI", position),
            .. Chunk("ANGS", angles),
            .. Chunk("SELE", Int32(0))
        ]);
    }

    private static Bs6File Level(params byte[][] objects)
    {
        var names = new byte[2 * Bs6File.NameLength];
        Encoding.ASCII.GetBytes("7volc4").CopyTo(names, 0);
        Encoding.ASCII.GetBytes("missing").CopyTo(names, Bs6File.NameLength);

        byte[] group = [.. Chunk("LFIL", names), .. objects.SelectMany(o => o)];
        return Bs6File.Parse(Chunk("GNRL", Chunk("OBJS", group)), "L8.BS6");
    }

    /// <summary>A one-triangle mesh whose vertices are the caller's, so transforms are checkable.</summary>
    private static XnGineTriangleMesh Mesh(params Vector3[] positions)
    {
        var vertices = positions.Select(p => new XnGineVertex(p, Vector3.UnitY, Vector2.Zero)).ToList();
        return new XnGineTriangleMesh(0, 1f, Vector3.One,
            [new XnGineSubMesh(0, 0, vertices, [.. Enumerable.Range(0, positions.Length)])]);
    }

    private static Vector3 Place(Vector3 point, Bs6Vector position, Bs6Vector angles)
    {
        return Vector3.Transform(point, Bs6SceneAssembler.Placement(position, angles));
    }

    [Fact]
    public void Placement_TranslatesInWorldUnits()
    {
        // POSI is in the same world units a mesh's points reach after the 1/256 divisor, so it is
        // added as-is rather than scaled.
        var placed = Place(new Vector3(1, 2, 3), new Bs6Vector(608, -2576, -4480), new Bs6Vector(0, 0, 0));

        Assert.Equal(new Vector3(609, -2574, -4477), placed, new Vector3Comparer(Tolerance));
    }

    [Fact]
    public void Placement_ReadsComponentZeroAsThePitchThatStandsFlatGeometryUp()
    {
        // The retail mechanism: 7volc4 is 0 units thick in Y and 5,120 long in Z, and is placed at
        // ANGS (512, 0, 0). GAME.EXE's (512, 0, 0) matrix sends native +Z to (0, -1, 0): the panel's long axis
        // stands UP (native -Y).
        var stoodUp = Place(new Vector3(0, 0, 5120), new Bs6Vector(0, 0, 0), new Bs6Vector(512, 0, 0));

        Assert.Equal(-5120f, stoodUp.Y, 2);
        Assert.Equal(0f, stoodUp.Z, 2);
    }

    [Fact]
    public void Placement_ReadsComponentOneAsTheYaw()
    {
        // GAME.EXE's (0, 512, 0) matrix sends native +X to +Z and leaves Y alone, so (100, 7, 0) lands at
        // (0, 7, 100). The unnegated yaw gives (0, 7, -100).
        var yawed = Place(new Vector3(100, 7, 0), new Bs6Vector(0, 0, 0), new Bs6Vector(0, 512, 0));

        Assert.Equal(7f, yawed.Y, 2);
        Assert.Equal(0f, yawed.X, 2);
        Assert.Equal(100f, yawed.Z, 2);
    }

    [Fact]
    public void Placement_UsesTwoThousandFortyEightUnitsPerTurn()
    {
        Assert.Equal(2048f, Bs6SceneAssembler.AngleUnitsPerTurn);

        // A full turn is the identity; a half turn negates the axes it acts on.
        var full = Place(new Vector3(10, 20, 30), new Bs6Vector(0, 0, 0), new Bs6Vector(0, 2048, 0));
        Assert.Equal(new Vector3(10, 20, 30), full, new Vector3Comparer(1e-2f));

        var half = Place(new Vector3(10, 20, 30), new Bs6Vector(0, 0, 0), new Bs6Vector(0, 1024, 0));
        Assert.Equal(new Vector3(-10, 20, -30), half, new Vector3Comparer(1e-2f));
    }

    [Theory]
    [InlineData(0, 512, 0, 0f, 0f, 1f, 0f, 1f, 0f, -1f, 0f, 0f)]
    [InlineData(512, 0, 0, 1f, 0f, 0f, 0f, 0f, 1f, 0f, -1f, 0f)]
    [InlineData(0, 0, 512, 0f, 1f, 0f, -1f, 0f, 0f, 0f, 0f, 1f)]
    public void Placement_NegatesTheYawAndNothingElse(int a, int b, int c,
        float xx, float xy, float xz, float yx, float yy, float yz, float zx, float zy, float zz)
    {
        // The images of native +X, +Y and +Z under GAME.EXE's single-axis matrices (probe_math.json, part C, the
        // columns of the row-major output). The yaw row is the one the sign decides: +X goes to native +Z. The
        // former reading (every angle unnegated, "fixed" on L8's ring, whose panels carry no yaw) sent it to -Z.
        var angles = new Bs6Vector(a, b, c);
        var origin = new Bs6Vector(0, 0, 0);
        var comparer = new Vector3Comparer(Tolerance);

        Assert.Equal(new Vector3(xx, xy, xz), Place(Vector3.UnitX, origin, angles), comparer);
        Assert.Equal(new Vector3(yx, yy, yz), Place(Vector3.UnitY, origin, angles), comparer);
        Assert.Equal(new Vector3(zx, zy, zz), Place(Vector3.UnitZ, origin, angles), comparer);
    }

    [Fact]
    public void Placement_AppliesYawFirstThenPitchThenRoll()
    {
        // Order is observable only when two components are set, which 32% of retail placements do. GAME.EXE's
        // (512, 512, 0) matrix, emulated: +X goes to (0, -1, 0), +Y to (0, 0, 1) and +Z to (-1, 0, 0). The reversed
        // order sends +Z to (0, -1, 0) and the unnegated yaw sends +X to (0, 1, 0).
        var origin = new Bs6Vector(0, 0, 0);
        var angles = new Bs6Vector(512, 512, 0);
        var comparer = new Vector3Comparer(Tolerance);

        Assert.Equal(new Vector3(0, -1, 0), Place(Vector3.UnitX, origin, angles), comparer);
        Assert.Equal(new Vector3(0, 0, 1), Place(Vector3.UnitY, origin, angles), comparer);
        Assert.Equal(new Vector3(-1, 0, 0), Place(Vector3.UnitZ, origin, angles), comparer);
    }

    [Theory]
    [InlineData(300, 700, 1100,
        0.3764318f, 0.7750401f, 0.5075543f,
        0.1399081f, -0.5891259f, 0.7958368f,
        0.9158189f, -0.2285673f, -0.3302002f)]
    [InlineData(1551, 1517, 1558,
        -0.998903f, -0.0091319f, -0.0459249f,
        0.0458983f, 0.0031026f, -0.9989413f,
        0.0092647f, -0.9999534f, -0.0026801f)]
    public void Placement_MatchesGameExeOnThreeAxisAngles(int a, int b, int c,
        float xx, float xy, float xz, float yx, float yy, float yz, float zx, float zy, float zz)
    {
        // The images of the native unit axes under sub_89004 emulated on the shipped bytes
        // (bs_rotations_emulated.json). (1551, 1517, 1558) is the retail FIXIT.BS6 l6war17 placement the RE
        // found worst under the unnegated yaw. Closed forms the emulation rejects on (300, 700, 1100): the
        // unnegated yaw (1.63 off), the reversed order (1.42), the transpose (1.02) and the roll negated (0.39).
        var origin = new Bs6Vector(0, 0, 0);
        var angles = new Bs6Vector(a, b, c);
        var comparer = new Vector3Comparer(1e-4f);

        Assert.Equal(new Vector3(xx, xy, xz), Place(Vector3.UnitX, origin, angles), comparer);
        Assert.Equal(new Vector3(yx, yy, yz), Place(Vector3.UnitY, origin, angles), comparer);
        Assert.Equal(new Vector3(zx, zy, zz), Place(Vector3.UnitZ, origin, angles), comparer);
    }

    [Fact]
    public void Placement_IsProperWithoutAnyReflection()
    {
        // The transform stays in the native frame and the exporter maps it once by the proper half turn, so a
        // placement must never carry a reflection of its own: determinant +1 on the multi-axis retail angles.
        var transform = Bs6SceneAssembler.Placement(new Bs6Vector(796, -56, 1091), new Bs6Vector(1551, 1517, 1558));

        Assert.Equal(1f, transform.GetDeterminant(), 4);
    }

    [Fact]
    public void Assemble_PlacesEveryResolvedObjectAndNamesIt()
    {
        var level = Level(
            Object(11, 0, Vector(100, 0, 0), Vector(0, 0, 0)),
            Object(12, 0, Vector(0, 0, 200), Vector(0, 512, 0)));
        var mesh = Mesh(Vector3.Zero, Vector3.UnitX, Vector3.UnitZ);

        var assembly = Bs6SceneAssembler.Assemble(level, _ => mesh);

        Assert.Equal(2, assembly.Placed);
        Assert.Equal(2, assembly.Resolved);
        Assert.Equal(0, assembly.Missing);
        Assert.Empty(assembly.MissingNames);
        Assert.Equal(["7volc4_11", "7volc4_12"], assembly.Instances.Select(i => i.Name));

        // One shared mesh instanced twice: the transform carries the difference. The yawed copy turns native +X
        // onto +Z (GAME.EXE's negated yaw).
        Assert.All(assembly.Instances, i => Assert.Same(mesh, i.Mesh));
        Assert.Equal(new Vector3(0, 0, 201), Vector3.Transform(Vector3.UnitX, assembly.Instances[1].Transform),
            new Vector3Comparer(Tolerance));
        Assert.Equal(new Vector3(100, 0, 0), assembly.Instances[0].Transform.Translation,
            new Vector3Comparer(Tolerance));
        Assert.Equal(new Vector3(0, 0, 200), assembly.Instances[1].Transform.Translation,
            new Vector3Comparer(Tolerance));
    }

    [Fact]
    public void Assemble_ReportsUnresolvedNamesOnceEach()
    {
        var level = Level(
            Object(1, 1, Vector(0, 0, 0), Vector(0, 0, 0)),
            Object(2, 1, Vector(1, 1, 1), Vector(0, 0, 0)),
            Object(3, 0, Vector(2, 2, 2), Vector(0, 0, 0)));

        var assembly = Bs6SceneAssembler.Assemble(
            level, name => name == "7volc4" ? Mesh(Vector3.Zero, Vector3.UnitX, Vector3.UnitY) : null);

        Assert.Equal(3, assembly.Placed);
        Assert.Equal(1, assembly.Resolved);
        Assert.Equal(2, assembly.Missing);
        Assert.Equal(["missing"], assembly.MissingNames);
    }

    [Fact]
    public void Assemble_SkipsPlacementsThatIndexPastTheMeshList()
    {
        var level = Level(
            Object(1, 9, Vector(0, 0, 0), Vector(0, 0, 0)),
            Object(2, 0, Vector(0, 0, 0), Vector(0, 0, 0)));

        var assembly = Bs6SceneAssembler.Assemble(level, _ => Mesh(Vector3.Zero, Vector3.UnitX, Vector3.UnitY));

        // The dangling placement is not counted as placed, so "missing" stays about mesh lookup.
        Assert.Equal(1, assembly.Placed);
        Assert.Equal(1, assembly.Resolved);
        Assert.Empty(assembly.MissingNames);
    }

    private sealed class Vector3Comparer(float tolerance) : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 x, Vector3 y)
        {
            return MathF.Abs(x.X - y.X) <= tolerance
                   && MathF.Abs(x.Y - y.Y) <= tolerance
                   && MathF.Abs(x.Z - y.Z) <= tolerance;
        }

        public int GetHashCode(Vector3 obj)
        {
            return obj.GetHashCode();
        }
    }
}