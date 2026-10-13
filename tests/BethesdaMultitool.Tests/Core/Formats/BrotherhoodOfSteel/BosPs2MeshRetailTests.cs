using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of <see cref="BosPs2Mesh" /> against the PS2 disc (BoS level plan, slice
///     S8): the type-1 population re-counted (spec 15.2 "[U: re-count]"), the last offset at the section end, the weight
///     walk, the shell normals and the strip replay, each with a control that fails on the same data. Every number was
///     measured by the package's Python scripts (TestOutput/bos-s8-20261012/scripts, 2026-10-12).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosPs2MeshRetailTests
{
    /// <summary>Spec 15.1: the per-class slot type tables (slot i at record +0x30 + 4 i).</summary>
    private static readonly Dictionary<uint, int[]> ClassSlots = new()
    {
        [0] = [1, 2, 2, 1, 2],
        [1] = [1, 2, 2, 1, 2, 2, 2, 2, 2, 3],
        [2] = [1, 2, 2, 3, 3, 3],
        [3] = [1, 2, 2, 3],
        [4] = [1, 2, 2, 0, 1, 2, 2, 1, 2, 0],
        [13] = [1, 2, 2, 0, 1, 2, 2, 1, 2, 0],
        [6] = [3, 3, 2],
        [12] = [1, 2, 2, 1, 1, 1, 2, 2, 2]
    };

    [Fact]
    public void ThePopulationIs2356SectionsOf648TagsAnd615ContentsAndEveryOneParses()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var sections = BosMeshRetailCorpus.Sections(data, out var opened, out var refused);
        Assert.Equal((227, 0, 21092), (opened, refused, sections.Count));

        var shaped = 0;
        var parsed = 0;
        var tags = new HashSet<uint>();
        var contents = new HashSet<string>(StringComparer.Ordinal);
        var shiftedEarlier = 0;
        var shiftedLater = 0;
        foreach (var section in sections)
        {
            var head = BosMeshRetailCorpus.Read(section, BosMeshRetailCorpus.HeadLength);
            shiftedEarlier += ShapedAt(head, section.Section.Size, BosPs2Mesh.SubmeshTableOffset - 4) ? 1 : 0;
            shiftedLater += ShapedAt(head, section.Section.Size, BosPs2Mesh.SubmeshTableOffset + 4) ? 1 : 0;
            if (!BosPs2Mesh.TryReadLayout(head, section.Section.Size, out _, out _))
            {
                continue;
            }

            shaped++;
            tags.Add(section.Section.Tag);
            var bytes = BosMeshRetailCorpus.Read(section);
            contents.Add(Convert.ToHexString(SHA256.HashData(bytes)));
            parsed += BosPs2Mesh.TryParse(bytes, section.Relative, out _, out _) ? 1 : 0;
        }

        Assert.Equal((2356, 2356, 648, 615), (shaped, parsed, tags.Count, contents.Count));

        // ⛔ Controls: the offset table read one dword early or late shapes no section of the 21,092.
        Assert.Equal((0, 0), (shiftedEarlier, shiftedLater));
    }

    [Fact]
    public void TheDdfTypeOneSlotsName646MeshSectionsAndNoOtherShapeWhileTheTextureSlotsNameNone()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var shapeByTag = new Dictionary<uint, bool>();
        foreach (var section in BosMeshRetailCorpus.Sections(data, out _, out _))
        {
            var head = BosMeshRetailCorpus.Read(section, BosMeshRetailCorpus.HeadLength);
            var shaped = BosPs2Mesh.TryReadLayout(head, section.Section.Size, out _, out _);
            shapeByTag[section.Section.Tag] = shapeByTag.GetValueOrDefault(section.Section.Tag) || shaped;
        }

        var meshTags = new HashSet<uint>();
        var textureTags = new HashSet<uint>();
        var files = 0;
        foreach (var path in Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories)
                     .Where(static file => string.Equals(Path.GetExtension(file), ".ddf", StringComparison.OrdinalIgnoreCase)))
        {
            var bytes = File.ReadAllBytes(path);
            Assert.True(BosDataFile.TryParse(bytes, path, out var dataFile, out var error), error);
            files++;
            foreach (var record in dataFile.Records)
            {
                var payload = BosDataFile.Read(bytes, record);
                Collect(record.Type, payload, 1, meshTags);
                Collect(record.Type, payload, 2, textureTags);
            }
        }

        Assert.Equal((55, 823, 737), (files, meshTags.Count, textureTags.Count));
        Assert.Equal(646, meshTags.Count(tag => shapeByTag.GetValueOrDefault(tag)));
        Assert.Equal(177, meshTags.Count(tag => !shapeByTag.ContainsKey(tag)));
        Assert.Equal(0, meshTags.Count(tag => shapeByTag.TryGetValue(tag, out var shaped) && !shaped));

        // ⛔ Control: of the texture tags that resolve (625), none names a section the gate shapes.
        Assert.Equal((625, 0), (textureTags.Count(shapeByTag.ContainsKey), textureTags.Count(tag => shapeByTag.GetValueOrDefault(tag))));
    }

    [Fact]
    public void EveryBatchFillsItsSlotsAndTheWeightWalkCoversNPlusTwoExactly()
    {
        var meshes = DistinctMeshes();
        var batches = meshes.SelectMany(static mesh => mesh.Submeshes).SelectMany(static submesh => submesh.Batches).ToList();

        Assert.Equal(10209, batches.Count);
        Assert.Equal(10209, batches.Count(static batch => batch.Strip.FillsEverySlot));
        Assert.Equal(10209, batches.Count(static batch => batch.Batch.UvWrites == batch.Batch.LoopCount));
        Assert.Equal(10209, batches.Count(static batch => batch.Skin.IsExact));
        Assert.Equal(3606, batches.Sum(static batch => batch.Skin.MultiBoneVertices));
        Assert.Equal(3606, batches.Sum(static batch => batch.Skin.MultiBoneVerticesSummingToFull));
        Assert.Equal(4, batches.Max(static batch => batch.Skin.MostBones));
        Assert.Equal(27991, batches.Sum(static batch => batch.Batch.Weights.Count));

        // Every batch's last entry is the open run (x, 255, 0xFF, 255).
        Assert.All(batches, static batch => Assert.Equal((255, 0xFF, 255),
            (batch.Batch.Weights[^1].Y, batch.Batch.Weights[^1].Z, batch.Batch.Weights[^1].W)));

        // ⛔ Control: a walk of n vertices (not n + 2) is exact on 10,184; the other 25 leave the open run unread.
        Assert.Equal(10184,
            batches.Count(static batch => BosPs2MeshSkin.Walk(batch.Batch.Weights, batch.Batch.PoolCount - 2).IsExact));
    }

    [Fact]
    public void ShellNormalsAreReadOnEveryBatchOfThe202Flag0x20MeshesAndOnNoOther()
    {
        var meshes = DistinctMeshes();
        var withFlag = meshes.Where(static mesh => mesh.HasShellNormals).ToList();
        var withoutFlag = meshes.Where(static mesh => !mesh.HasShellNormals).ToList();
        Assert.Equal((202, 413), (withFlag.Count, withoutFlag.Count));

        var flagged = withFlag.SelectMany(static mesh => mesh.Submeshes).SelectMany(static s => s.Batches).ToList();
        Assert.Equal(5183, flagged.Count);
        Assert.All(flagged, static batch => Assert.Equal(batch.Batch.PoolCount, batch.Batch.ShellNormals.Count));
        Assert.Equal(5026, withoutFlag.SelectMany(static mesh => mesh.Submeshes).Sum(static s => s.Batches.Count));

        // ⛔ Control: shell normals requested on a flag-clear span are refused on all 875 such spans (triple 0's y is
        // the fill entry's 0, where the positions are).
        var refused = 0;
        var spans = 0;
        foreach (var (mesh, bytes) in DistinctMeshBytes().Where(static pair => !pair.Mesh.HasShellNormals))
        {
            foreach (var submesh in mesh.Submeshes)
            {
                spans++;
                var span = bytes.AsSpan(submesh.Offset, submesh.Length);
                refused += BosVifBatch.TryReadPacket(span, BosVifRow.Zero, BosVifLayout.ObjectWithShellNormals, out _,
                    out _) ? 0 : 1;
            }
        }

        Assert.Equal((875, 875), (spans, refused));
    }

    [Fact]
    public void TheStripsKeep337719TrianglesAndProgram68RunsOnlyInFlag0x10Meshes()
    {
        var meshes = DistinctMeshes();
        var batches = meshes.SelectMany(static mesh => mesh.Submeshes.SelectMany(static s => s.Batches)
            .Select(batch => (mesh.HasSecondPass, batch))).ToList();

        Assert.Equal(337719, batches.Sum(static pair => pair.batch.Strip.Triangles.Count));
        Assert.Equal(410914, batches.Sum(static pair => pair.batch.Strip.DrawnTriangles));
        Assert.Equal(73195, batches.Sum(static pair => pair.batch.Strip.IndexRepeatTriangles));
        Assert.Equal(161, meshes.Count(static mesh => mesh.HasSecondPass));
        Assert.Equal(2898, batches.Count(static pair => pair.batch.Batch.Program == 68));
        Assert.Equal(0, batches.Count(static pair => pair.batch.Batch.Program == 68 && !pair.HasSecondPass));
        Assert.Equal(7311, batches.Count(static pair => pair.batch.Batch.Program == 66));
    }

    [Fact]
    public void TheDefaultHiddenMaskHidesOwnSubmeshesOnThreeContentsAndNineteenOccurrences()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var occurrences = 0;
        var contents = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in BosMeshRetailCorpus.Sections(data, out _, out _))
        {
            var head = BosMeshRetailCorpus.Read(section, BosMeshRetailCorpus.HeadLength);
            if (!BosPs2Mesh.TryReadLayout(head, section.Section.Size, out var offsets, out _))
            {
                continue;
            }

            var count = offsets.Length - 1;
            var hidden = BinaryPrimitives.ReadUInt64LittleEndian(head.AsSpan(BosPs2Mesh.HiddenMaskOffset));
            if ((hidden & ((1UL << count) - 1)) != 0)
            {
                occurrences++;
                contents.Add(Convert.ToHexString(SHA256.HashData(BosMeshRetailCorpus.Read(section))));
            }
        }

        Assert.Equal((19, 3), (occurrences, contents.Count));
    }

    /// <summary>Whether the spec 15.2 shape holds with the offset table read at <paramref name="tableOffset" />.</summary>
    private static bool ShapedAt(byte[] head, int size, int tableOffset)
    {
        if (head.Length < BosPs2Mesh.SubmeshCountOffset + 1)
        {
            return false;
        }

        var count = (sbyte)head[BosPs2Mesh.SubmeshCountOffset];
        var end = tableOffset + 4 * (count + 1);
        if (count < 1 || end > head.Length)
        {
            return false;
        }

        var previous = (uint)end;
        for (var k = 0; k <= count; k++)
        {
            var value = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(tableOffset + 4 * k));
            if (value < previous)
            {
                return false;
            }

            previous = value;
        }

        return previous == (uint)size;
    }

    private static void Collect(uint type, ReadOnlySpan<byte> payload, int kind, HashSet<uint> tags)
    {
        if (!ClassSlots.TryGetValue(type, out var table))
        {
            return;
        }

        for (var i = 0; i < table.Length; i++)
        {
            var at = 0x30 + 4 * i;
            if (table[i] == kind && at + 4 <= payload.Length &&
                BinaryPrimitives.ReadUInt32LittleEndian(payload[at..]) is var tag and not 0)
            {
                tags.Add(tag);
            }
        }

        // Spec 15.1: class 1 also names a mesh at +0xB8 and a texture at +0xBC.
        var extra = kind == 1 ? 0xB8 : 0xBC;
        if (type == 1 && extra + 4 <= payload.Length &&
            BinaryPrimitives.ReadUInt32LittleEndian(payload[extra..]) is var more and not 0)
        {
            tags.Add(more);
        }
    }

    private static List<BosPs2Mesh> DistinctMeshes()
    {
        return DistinctMeshBytes().Select(static pair => pair.Mesh).ToList();
    }

    /// <summary>The 615 distinct PS2 mesh contents, parsed, with their bytes.</summary>
    private static List<(BosPs2Mesh Mesh, byte[] Bytes)> DistinctMeshBytes()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var meshes = new List<(BosPs2Mesh, byte[])>();
        foreach (var section in BosMeshRetailCorpus.Sections(data, out _, out _))
        {
            var head = BosMeshRetailCorpus.Read(section, BosMeshRetailCorpus.HeadLength);
            if (!BosPs2Mesh.TryReadLayout(head, section.Section.Size, out _, out _))
            {
                continue;
            }

            var bytes = BosMeshRetailCorpus.Read(section);
            if (seen.Add(Convert.ToHexString(SHA256.HashData(bytes))))
            {
                Assert.True(BosPs2Mesh.TryParse(bytes, section.Relative, out var mesh, out var error), error);
                meshes.Add((mesh, bytes));
            }
        }

        Assert.Equal(615, meshes.Count);
        return meshes;
    }
}
