using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     An Xbox object mesh written through the model workflow (<c>mesh convert --entry</c>: the <c>.CLP</c> backend,
///     the <c>bmt.bos.mesh.xbox</c> reader and Shared's GLB writer), the one path left since the legacy
///     <c>BosXboxMeshGlbExporter</c> was retired (one decode path, as slice S8 proposed). The GLB must hold what that
///     exporter wrote, the triangles of the default draws with the stored normals and UVs, turned from the game's Z
///     up to glTF's Y up by the same quarter turn, (x, y, z) to (x, z, -y), with the positions in the world unit
///     (stored / 16) and in meters (one inch a unit, Assumed). Every expected value is written into the fixture by
///     hand.
/// </summary>
public sealed class BosXboxMeshConvertTests : IDisposable
{
    private const uint MeshTag = 0x2DB0C18B;

    /// <summary>Meters per stored integer: the world unit is stored / 16 (spec 15.4) and one inch (0.0254 m).</summary>
    private const float MetersPerStoredUnit = 0.0254f / 16f;

    private const float Tolerance = 1e-6f;

    /// <summary>
    ///     Nine vertices of the 16-byte world layout, three different non-zero components each, so a wrong axis, sign
    ///     or scale moves every corner; every three consecutive vertices make a triangle with area.
    /// </summary>
    private static readonly (short X, short Y, short Z)[] Positions =
    [
        (16, 32, 48), (160, 32, 64), (16, 320, 80),
        (32, 48, -16), (192, 48, -32), (32, 352, -48),
        (-16, -32, 96), (-176, -32, 112), (-16, -336, 128)
    ];

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "bmt-bos-xbox-convert-" + Guid.NewGuid().ToString("N"));

    public BosXboxMeshConvertTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    [Fact]
    public async Task MeshConvert_WritesTheExportersTrianglesTurnedYUpInMeters()
    {
        var token = TestContext.Current.CancellationToken;
        var section = Section();

        // The exporter's input, the default draws: batch 1's segment 0 (0, 1, 2) and batch 2's segment 0 (6, 7, 8).
        // Segment 1 (3, 4, 5) is hidden by default.
        Assert.Equal([0, 1, 2, 6, 7, 8], BosXboxMesh.Parse(section, "fixture").TriangleIndices);

        var clump = Path.Combine(_directory, "ARMOR.CLP");
        await File.WriteAllBytesAsync(clump, BosClumpFixture.Build(BosClumpFile.ResidentPageLength,
            [new BosClumpFixture.Entry(MeshTag, section)]), token);
        var converted = await BethesdaModelWorkflow.ConvertAsync(clump, "#2DB0C18B", Path.Combine(_directory, "out"),
            new ModelConvertOptions("glb"), null, null, null, BosMeshGlbReadBack.AmpleMemory(), token);
        var item = Assert.Single(converted.Items);
        Assert.Equal(ModelItemOutcome.Converted, item.Outcome);
        var glb = await File.ReadAllBytesAsync(Assert.IsType<string>(item.Item.OutputPath), token);
        var drawn = BosMeshGlbReadBack.Read(glb);

        Assert.True(Same(drawn.Triangles, Triangles([0, 6], Gltf)),
            "the default scene must hold the default draws, turned Y up, in meters");

        // ⛔ Controls, each of which must fail: no turn, the opposite quarter turn, the stored integers (the exporter's
        // scale), the world unit without the inch, and the hidden segment drawn as well.
        Assert.False(Same(drawn.Triangles, Triangles([0, 6], static stored => stored * MetersPerStoredUnit)));
        Assert.False(Same(drawn.Triangles,
            Triangles([0, 6], static stored => new Vector3(stored.X, -stored.Z, stored.Y) * MetersPerStoredUnit)));
        Assert.False(Same(drawn.Triangles,
            Triangles([0, 6], static stored => new Vector3(stored.X, stored.Z, -stored.Y))));
        Assert.False(Same(drawn.Triangles,
            Triangles([0, 6], static stored => new Vector3(stored.X, stored.Z, -stored.Y) / 16f)));
        Assert.False(Same(drawn.Triangles, Triangles([0, 3, 6], Gltf)));

        // The stored +Z normals point up (+Y), and every corner keeps its vertex's UV, stored / 32767.
        foreach (var corner in drawn.Triangles.SelectMany(static triangle => triangle))
        {
            Assert.True(Near(Vector3.UnitY, corner.Normal), $"normal {corner.Normal}");
            var vertex = Array.FindIndex(Positions, stored => Near(Gltf(Stored(stored)), corner.Position));
            Assert.InRange(vertex, 0, Positions.Length - 1);
            Assert.True(Near(Uv(vertex), corner.Uv), $"uv {corner.Uv} of vertex {vertex}");
        }

        // One material, double-sided, as the exporter's.
        Assert.Equal([true], drawn.DoubleSided);
    }

    /// <summary>The game's Z-up stored integers in glTF's Y up, in meters.</summary>
    private static Vector3 Gltf(Vector3 stored)
    {
        return new Vector3(stored.X, stored.Z, -stored.Y) * MetersPerStoredUnit;
    }

    private static Vector3 Stored((short X, short Y, short Z) position)
    {
        return new Vector3(position.X, position.Y, position.Z);
    }

    /// <summary>The UV the fixture stores for <paramref name="vertex" />, over 32767.</summary>
    private static Vector2 Uv(int vertex)
    {
        return new Vector2(4000 * vertex / 32767f, (32767 - 4000 * vertex) / 32767f);
    }

    /// <summary>
    ///     The triangles (first, first + 1, first + 2) of the fixture, each corner through <paramref name="frame" />.
    /// </summary>
    private static List<Vector3[]> Triangles(int[] firsts, Func<Vector3, Vector3> frame)
    {
        var triangles = new List<Vector3[]>(firsts.Length);
        foreach (var first in firsts)
        {
            triangles.Add([
                frame(Stored(Positions[first])), frame(Stored(Positions[first + 1])),
                frame(Stored(Positions[first + 2]))
            ]);
        }

        return triangles;
    }

    /// <summary>
    ///     True when the drawn triangles are the expected ones as an unordered set: equal counts, and each expected
    ///     triangle's corners within <see cref="Tolerance" /> of a distinct drawn triangle's, in any order (the reader
    ///     orients a triangle by its stored normals where the exporter kept the strip order; both draw double-sided).
    /// </summary>
    private static bool Same(IReadOnlyList<BosMeshGlbReadBack.Corner[]> drawn, List<Vector3[]> expected)
    {
        if (drawn.Count != expected.Count)
        {
            return false;
        }

        var used = new bool[drawn.Count];
        foreach (var triangle in expected)
        {
            var match = -1;
            for (var i = 0; i < drawn.Count && match < 0; i++)
            {
                if (!used[i] && SameCorners(triangle, drawn[i]))
                {
                    match = i;
                }
            }

            if (match < 0)
            {
                return false;
            }

            used[match] = true;
        }

        return true;
    }

    private static bool SameCorners(Vector3[] expected, BosMeshGlbReadBack.Corner[] drawn)
    {
        return Array.TrueForAll(expected,
            corner => Array.Exists(drawn, candidate => Near(corner, candidate.Position)));
    }

    private static bool Near(Vector3 expected, Vector3 actual)
    {
        return Vector3.Distance(expected, actual) <= Tolerance;
    }

    private static bool Near(Vector2 expected, Vector2 actual)
    {
        return Vector2.Distance(expected, actual) <= Tolerance;
    }

    /// <summary>
    ///     An Xbox section of the 16-byte world layout (spec 15.3): N = 2 and T = (0, 3, 6, 6, 9, 9), so batch 1 holds
    ///     segment 0 (indices 0 .. 2) and segment 1 (3 .. 5) and batch 2 segment 0 (6 .. 8); the u64 at <c>+0x08</c>
    ///     hides segment 1. The strip is 0 .. 8, every normal +Z, vertex i's UV (4000 i, 32767 - 4000 i).
    /// </summary>
    private static byte[] Section()
    {
        const int indexBuffer = BosXboxMesh.HeaderLength;
        int[] segments = [0, 3, 6, 6, 9, 9];
        var vertexBuffer = indexBuffer + 2 * Positions.Length;
        var section = new byte[vertexBuffer + 4 + 16 * Positions.Length];
        section.AsSpan(BosXboxMesh.BonePaletteOffset, 2 * BosXboxMesh.BonePaletteLength)
            .Fill(BosXboxMesh.BonePaletteUnused);
        BinaryPrimitives.WriteUInt64LittleEndian(section.AsSpan(BosXboxMesh.HiddenMaskOffset), 0b10);
        section[BosXboxMesh.SegmentCountOffset] = (byte)(segments.Length / 2 - 1);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.VertexBufferPointerOffset), vertexBuffer);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.IndexBufferPointerOffset), indexBuffer);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.VertexCountOffset), Positions.Length);
        for (var i = 0; i < segments.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.SegmentTableOffset + 4 * i),
                segments[i]);
        }

        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(vertexBuffer), 16 * Positions.Length);
        for (var i = 0; i < Positions.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(section.AsSpan(indexBuffer + 2 * i), (ushort)i);
            var at = section.AsSpan(vertexBuffer + 4 + 16 * i);
            BinaryPrimitives.WriteInt16LittleEndian(at, Positions[i].X);
            BinaryPrimitives.WriteInt16LittleEndian(at[2..], Positions[i].Y);
            BinaryPrimitives.WriteInt16LittleEndian(at[4..], Positions[i].Z);
            BinaryPrimitives.WriteInt16LittleEndian(at[10..], short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(at[12..], (short)(4000 * i));
            BinaryPrimitives.WriteInt16LittleEndian(at[14..], (short)(short.MaxValue - 4000 * i));
        }

        return section;
    }
}
