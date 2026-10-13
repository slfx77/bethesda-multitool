using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the corrected <see cref="BosXboxMesh" /> (spec 15.3; BoS level plan,
///     slice S8) over every mesh section of the Xbox disc, and of its positions against the PS2 twins. Every number was
///     measured by the package's Python scripts (TestOutput/bos-s8-20261012/scripts, 2026-10-12).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosXboxMeshSegmentRetailTests
{
    /// <summary>The reader's section bound (BosMeshModelFormat.MaximumSourceBytes).</summary>
    private const int MaximumMeshBytes = 4 * 1024 * 1024;

    [Fact]
    public void All2358MeshSectionsKeepTheSegmentTableRules()
    {
        var meshes = XboxMeshes(out var sections);
        Assert.Equal(21905, sections);
        Assert.Equal(2358, meshes.Count);
        Assert.Equal((1885, 473), (meshes.Count(static m => m.Mesh.Stride == 32), meshes.Count(static m => m.Mesh.Stride == 38)));
        Assert.All(meshes, static m =>
        {
            var t = m.Mesh.SegmentOffsets;
            Assert.Equal(2 * m.Mesh.SegmentCount + 2, t.Count);
            Assert.Equal(0, t[0]);
            Assert.Equal(m.Mesh.StripIndices.Count, t[^1]);
        });

        // ⛔ Controls: the same rules read one dword late (+0xB0, the old LOD table's start) or early (+0xA8), or with N
        // from +0x13, hold on 0, 0 and 96 sections.
        Assert.Equal(0, meshes.Count(static m => RulesHold(m.Bytes, 0xB0, m.Bytes[0x12])));
        Assert.Equal(0, meshes.Count(static m => RulesHold(m.Bytes, 0xA8, m.Bytes[0x12])));
        Assert.Equal(96, meshes.Count(static m => RulesHold(m.Bytes, 0xAC, m.Bytes[0x13])));
    }

    [Fact]
    public void TheSecondBatchIsDrawnOnExactlyThe89SectionsWhoseSecondBoneTableRebinds()
    {
        var meshes = XboxMeshes(out _);

        Assert.Equal(89, meshes.Count(static m => m.Mesh.IsSecondBatchDrawn));
        Assert.Equal(89, meshes.Count(static m => m.Mesh.RebindsBones));
        Assert.All(meshes, static m => Assert.Equal(m.Mesh.RebindsBones, m.Mesh.IsSecondBatchDrawn));
        Assert.Equal(35, meshes.Where(static m => m.Mesh.IsSecondBatchDrawn)
            .Select(static m => Convert.ToHexString(m.Bytes)).Distinct(StringComparer.Ordinal).Count());

        // ⛔ Control: "the second table differs in any byte" is true on every section (an unused table is all 0xFF), so
        // only the live-entry reading separates the 89.
        Assert.Equal(2358, meshes.Count(static m =>
            !m.Mesh.BonePaletteEntries.SequenceEqual(m.Mesh.SecondBonePaletteEntries)));
    }

    [Fact]
    public void OnRetailTheGapIsEmptyEverySeamIsDegenerateAndTheOneStripReadingKeepsTheSameTriangles()
    {
        var meshes = XboxMeshes(out _);

        Assert.All(meshes, static m => Assert.Equal(0, m.Mesh.GapIndexCount));
        var seams = 0;
        var differ = 0;
        foreach (var (mesh, _) in meshes)
        {
            var draws = mesh.GetDraws(0);
            var triangles = draws.SelectMany(mesh.GetTriangles).ToList();
            seams += triangles.Count(static t => t.IsSeam);
            var oneStrip = Sorted(BosXboxMesh.ToTriangleList(mesh.StripIndices));
            var twoBatches = Sorted(triangles.SelectMany(static t => new[] { t.A, t.B, t.C }).ToList());
            differ += oneStrip.SequenceEqual(twoBatches) ? 0 : 1;
        }

        Assert.Equal((0, 0), (seams, differ));
    }

    [Fact]
    public void XboxPositionsAreThePs2TwinsStoredIntegersAndNoScaledRivalMatches()
    {
        // Each distinct PS2 content once: its submesh count and its set of stored pool positions.
        var ps2Data = BosMeshRetailCorpus.RequirePs2Data();
        var contents = new Dictionary<string, (int Submeshes, HashSet<BosVifInt3> Pool)>(StringComparer.Ordinal);
        var ps2 = new Dictionary<(string, uint), string>();
        foreach (var section in BosMeshRetailCorpus.Sections(ps2Data, out _, out _))
        {
            var head = BosMeshRetailCorpus.Read(section, BosMeshRetailCorpus.HeadLength);
            if (!BosPs2Mesh.TryReadLayout(head, section.Section.Size, out _, out _))
            {
                continue;
            }

            var bytes = BosMeshRetailCorpus.Read(section);
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            if (!contents.ContainsKey(hash))
            {
                Assert.True(BosPs2Mesh.TryParse(bytes, section.Relative, out var mesh, out var error), error);
                contents.Add(hash, (mesh.SubmeshCount, mesh.Submeshes.SelectMany(static s => s.Batches)
                    .SelectMany(static b => b.Batch.Positions).ToHashSet()));
            }

            ps2[BosMeshRetailCorpus.TwinKey(section)] = hash;
        }

        var twins = 0;
        var vertices = 0;
        var exact = 0;
        var quadrupled = 0;
        var countsAgree = 0;
        var pairs = new HashSet<(string, string)>();
        foreach (var (xbox, bytes, key) in XboxMeshesWithKeys())
        {
            if (!ps2.TryGetValue(key, out var twinHash))
            {
                continue;
            }

            var (submeshes, pool) = contents[twinHash];
            twins++;
            countsAgree += submeshes == xbox.SegmentCount ? 1 : 0;
            if (!pairs.Add((twinHash, Convert.ToHexString(SHA256.HashData(bytes)))))
            {
                continue;
            }

            foreach (var vertex in xbox.Vertices)
            {
                var stored = new BosVifInt3((int)vertex.Position.X, (int)vertex.Position.Y, (int)vertex.Position.Z);
                vertices++;
                exact += pool.Contains(stored) ? 1 : 0;
                quadrupled += pool.Contains(new BosVifInt3(4 * stored.X, 4 * stored.Y, 4 * stored.Z)) ? 1 : 0;
            }
        }

        Assert.Equal((2356, 2356), (twins, countsAgree));
        Assert.Equal((615, 305257, 305257), (pairs.Count, vertices, exact));

        // ⛔ Control: the Xbox positions scaled by 4 land on a PS2 pool position once in 305,257.
        Assert.Equal(1, quadrupled);
    }

    /// <summary>Whether T0 = 0, T non-decreasing and T(2N+1) = the index count hold with the table at <paramref name="at" />.</summary>
    private static bool RulesHold(byte[] bytes, int at, int n)
    {
        var entries = 2 * n + 2;
        if (at + 4 * entries > bytes.Length)
        {
            return false;
        }

        var previous = 0u;
        for (var i = 0; i < entries; i++)
        {
            var value = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 4 * i));
            if ((i == 0 && value != 0) || value < previous)
            {
                return false;
            }

            previous = value;
        }

        var indexBuffer = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(BosXboxMesh.IndexBufferPointerOffset));
        var vertexBuffer = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(BosXboxMesh.VertexBufferPointerOffset));
        return previous == (uint)((vertexBuffer - indexBuffer) / 2);
    }

    /// <summary>A flat triangle list as its triangles' sorted corner triples, sorted: a multiset that ignores winding.</summary>
    private static List<(int, int, int)> Sorted(IReadOnlyList<int> list)
    {
        var triples = new List<(int, int, int)>(list.Count / 3);
        for (var i = 0; i + 2 < list.Count; i += 3)
        {
            int[] corners = [list[i], list[i + 1], list[i + 2]];
            Array.Sort(corners);
            triples.Add((corners[0], corners[1], corners[2]));
        }

        triples.Sort();
        return triples;
    }

    /// <summary>Every section of the Xbox disc that parses as a mesh, with its bytes.</summary>
    private static List<(BosXboxMesh Mesh, byte[] Bytes)> XboxMeshes(out int sections)
    {
        var resx = BosMeshRetailCorpus.RequireXboxResx();
        var all = BosMeshRetailCorpus.Sections(resx, out var opened, out var refused);
        Assert.Equal((230, 1), (opened, refused));
        sections = all.Count;
        var meshes = new List<(BosXboxMesh, byte[])>();
        foreach (var section in all)
        {
            // No mesh section is near 4 MiB (the largest is 198,094 bytes): skip reading the big texture and sound ones.
            if (section.Section.Size > MaximumMeshBytes)
            {
                continue;
            }

            var bytes = BosMeshRetailCorpus.Read(section);
            if (BosXboxMesh.TryParse(bytes, section.Relative, out var mesh, out _))
            {
                meshes.Add((mesh, bytes));
            }
        }

        return meshes;
    }

    private static IEnumerable<(BosXboxMesh Mesh, byte[] Bytes, (string, uint) Key)> XboxMeshesWithKeys()
    {
        var resx = BosMeshRetailCorpus.RequireXboxResx();
        foreach (var section in BosMeshRetailCorpus.Sections(resx, out _, out _))
        {
            if (section.Section.Size > MaximumMeshBytes)
            {
                continue;
            }

            var bytes = BosMeshRetailCorpus.Read(section);
            if (BosXboxMesh.TryParse(bytes, section.Relative, out var mesh, out _))
            {
                yield return (mesh, bytes, BosMeshRetailCorpus.TwinKey(section));
            }
        }
    }
}
