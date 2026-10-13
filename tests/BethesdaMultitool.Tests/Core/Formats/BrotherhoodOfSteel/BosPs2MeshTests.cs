using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosPs2Mesh" /> and <see cref="BosPs2MeshSkin" /> (BoS level plan, slice S8;
///     docs/formats/bos-level-worlds.md section 15.2): the skin-weight walk (a run, a two-bone vertex, a four-bone vertex,
///     the n + 2 walk), the header and offset table, shell normals iff flag 0x20, and the variant table. Each test carries
///     the rival reading it rules out.
/// </summary>
public sealed class BosPs2MeshTests
{
    /// <summary>
    ///     n = 4: a run of 2 (bone slot 1), a two-bone vertex (slots 2 and 3, 200 + 55), a vertex continued into a second
    ///     entry (slots 0, 1, 2, 3; 100 + 50 + 60 + 45 = 255) and the open run (slot 4, length 255) that the n + 2 bound
    ///     cuts after vertices 4 and 5.
    /// </summary>
    private static readonly BosVifWeightEntry[] FourVertexEntries =
    [
        new(4, 255, 0xFF, 2),
        new(8, 200, 12, 55),
        new(0, 100, 4, 50),
        new(8, 60, 12, 45),
        new(16, 255, 0xFF, 255)
    ];

    [Fact]
    public void Walk_ReadsARunATwoBoneAndAFourBoneVertexAndCoversNPlusTwo()
    {
        var walk = BosPs2MeshSkin.Walk(FourVertexEntries, 4);

        Assert.True(walk.IsExact, walk.Problem);
        Assert.Equal(6, walk.Vertices.Count);
        Assert.Equal(5, walk.EntriesRead);

        // The run covers vertices 0 and 1 (its length is the fourth byte): one bone, slot 4 / 4 = 1.
        Assert.Equal([new BosPs2SkinInfluence(4, 255)], walk.Vertices[0]);
        Assert.Equal([new BosPs2SkinInfluence(4, 255)], walk.Vertices[1]);
        Assert.Equal(1, walk.Vertices[1][0].Slot);

        // A two-bone entry whose weights sum to 255 is one whole vertex.
        Assert.Equal([new BosPs2SkinInfluence(8, 200), new BosPs2SkinInfluence(12, 55)], walk.Vertices[2]);

        // 100 + 50 < 255 continues into the next entry: four bones, 255 in all.
        Assert.Equal(
            [new BosPs2SkinInfluence(0, 100), new BosPs2SkinInfluence(4, 50), new BosPs2SkinInfluence(8, 60),
                new BosPs2SkinInfluence(12, 45)], walk.Vertices[3]);

        // The open run supplies the two pipeline vertices n and n + 1, which are not real.
        Assert.Equal(16, walk.Vertices[4][0].Address);
        Assert.Equal(16, walk.Vertices[5][0].Address);
        Assert.Equal((2, 2, 4), (walk.MultiBoneVertices, walk.MultiBoneVerticesSummingToFull, walk.MostBones));

        // ⛔ Rival 1, a walk of n vertices: the last real vertex ends before the open run, which is left unread.
        var shortWalk = BosPs2MeshSkin.Walk(FourVertexEntries, 2);
        Assert.False(shortWalk.IsExact);
        Assert.Contains("1 of the 5 weight entries are left", shortWalk.Problem, StringComparison.Ordinal);

        // ⛔ Rival 2, no continuation: reading 100 + 50 as a whole vertex would make the second entry (slots 2 and 3)
        // vertex 4. The walk instead gives vertex 3 four bones and vertex 4 the open run's single bone.
        Assert.Single(walk.Vertices[4]);
    }

    [Fact]
    public void Walk_AContinuationWithNoFourthBoneAddsThreeBones()
    {
        BosVifWeightEntry[] entries = [new(0, 85, 8, 85), new(24, 85, 0xFF, 255), new(4, 255, 0xFF, 255)];

        var walk = BosPs2MeshSkin.Walk(entries, 1);

        Assert.True(walk.IsExact, walk.Problem);
        Assert.Equal([new BosPs2SkinInfluence(0, 85), new BosPs2SkinInfluence(8, 85), new BosPs2SkinInfluence(24, 85)],
            walk.Vertices[0]);

        // ⛔ Read as a run, (24, 85, 0xFF, 255) would cover the rest: vertices 1 and 2 would carry slot 6, not slot 1.
        Assert.Equal(1, walk.Vertices[1][0].Slot);
        Assert.Equal(1, walk.Vertices[2][0].Slot);
    }

    [Fact]
    public void Walk_ReportsAContinuationPastTheEndAndAWalkThatRunsOutOfEntries()
    {
        var dangling = BosPs2MeshSkin.Walk([new BosVifWeightEntry(0, 100, 4, 50)], 1);
        Assert.False(dangling.IsExact);
        Assert.Contains("continues past the last", dangling.Problem, StringComparison.Ordinal);

        var starved = BosPs2MeshSkin.Walk([new BosVifWeightEntry(0, 255, 0xFF, 2)], 3);
        Assert.False(starved.IsExact);
        Assert.Contains("end after 2 of 5 vertices", starved.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_ReadsTwoSubmeshesWithAbsolutePositionsWeightsAndTheDefaultHiddenMask()
    {
        var section = BosPs2MeshFixture.Section(
            [Span(BosPs2MeshFixture.Triangle(0)), Span(BosPs2MeshFixture.Triangle(160))], hidden: 0b10);

        Assert.True(BosPs2Mesh.TryParse(section, "two", out var mesh, out var error), error);

        Assert.Equal(2, mesh.SubmeshCount);
        Assert.Equal(section.Length, mesh.SubmeshOffsets[^1]);
        Assert.Equal(0b01UL, mesh.DefaultVisibleMask);
        Assert.True(mesh.IsVisibleByDefault(0));
        Assert.False(mesh.IsVisibleByDefault(1));
        var batch = Assert.Single(mesh.Submeshes[1].Batches);
        Assert.Equal(66, batch.Batch.Program);
        Assert.False(batch.Batch.PositionsOffsetMode);
        Assert.Equal(new BosVifInt3(160, 0, 0), batch.Batch.Positions[0]);
        Assert.True(batch.Skin.IsExact, batch.Skin.Problem);
        Assert.Equal(5, batch.Skin.Vertices.Count);
        Assert.Single(batch.Strip.Triangles);
        Assert.Empty(batch.Batch.ShellNormals);

        // ⛔ Control: the same bytes with the count at +0x12 one short leave the last offset at the second span's start,
        // not at the section end, and are refused.
        var shortCount = BosPs2MeshFixture.Section(
            [Span(BosPs2MeshFixture.Triangle(0)), Span(BosPs2MeshFixture.Triangle(160))], countOverride: 1);
        Assert.False(BosPs2Mesh.TryParse(shortCount, "short", out _, out var refusal));
        Assert.Contains("not the section size", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_ReadsShellNormalsAtTriple0YOnlyWhenFlag0x20IsSet()
    {
        int[][] shell = [[0, 0, 100], [0, 100, 0], [100, 0, 0]];
        var span = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(span, BosPs2MeshFixture.Triangle(0), BosPs2MeshFixture.OpenRun(0), shell);
        var withShell = BosPs2MeshFixture.Section([span.Build()], BosPs2Mesh.ShellNormalsFlag);

        Assert.True(BosPs2Mesh.TryParse(withShell, "shell", out var mesh, out var error), error);
        Assert.True(mesh.HasShellNormals);
        Assert.Equal([new BosVifInt3(0, 0, 100), new BosVifInt3(0, 100, 0), new BosVifInt3(100, 0, 0)],
            mesh.Submeshes[0].Batches[0].Batch.ShellNormals);

        // ⛔ The same span with the flag clear reads no shell normals: the extra V3-8 set lands past the tags and nothing
        // takes it.
        var cleared = (byte[])withShell.Clone();
        BinaryPrimitives.WriteUInt16LittleEndian(cleared.AsSpan(BosPs2Mesh.FlagsOffset), 0);
        Assert.True(BosPs2Mesh.TryParse(cleared, "clear", out var plain, out error), error);
        Assert.Empty(plain.Submeshes[0].Batches[0].Batch.ShellNormals);

        // ⛔ A flag-0x20 mesh whose triple 0 carries y = 0 (no shell set) is refused: VU 0 holds the positions, a
        // signed V3-16 UNPACK, not a V3-8 set.
        var noShell = BosPs2MeshFixture.Section([Span(BosPs2MeshFixture.Triangle(0))], BosPs2Mesh.ShellNormalsFlag);
        Assert.False(BosPs2Mesh.TryParse(noShell, "no shell", out _, out var refusal));
        Assert.Contains("shell normals at VU 0", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void VisibleMask_AppliesEachSetVariantAsShowThenHide()
    {
        var variants = new (ulong Show, ulong Hide)[BosPs2Mesh.VariantCount];
        variants[0] = (0b100, 0);
        variants[1] = (0, 0b001);
        variants[2] = (0b010, 0b010);
        var section = BosPs2MeshFixture.Section(
            [
                Span(BosPs2MeshFixture.Triangle(0)), Span(BosPs2MeshFixture.Triangle(64)),
                Span(BosPs2MeshFixture.Triangle(128))
            ], BosPs2Mesh.VariantFlag, 0b100, variants);

        Assert.True(BosPs2Mesh.TryParse(section, "variants", out var mesh, out var error), error);
        Assert.True(mesh.HasVariants);
        Assert.Equal(BosPs2Mesh.VariantCount, mesh.Variants.Count);
        Assert.Equal(0b011UL, mesh.DefaultVisibleMask);
        Assert.Equal(0b111UL, mesh.VisibleMask(0b001));
        Assert.Equal(0b110UL, mesh.VisibleMask(0b011));

        // ⛔ Variant 2 shows and hides submesh 1. (visible OR show) AND NOT hide hides it; the rival order
        // (visible AND NOT hide) OR show would leave it visible.
        Assert.Equal(0b001UL, mesh.VisibleMask(0b100));
        Assert.NotEqual((0b011UL & ~0b010UL) | 0b010UL, mesh.VisibleMask(0b100));
    }

    [Fact]
    public void TryReadLayout_RefusesAVariantTableThatOverlapsTheOffsetTable()
    {
        var variants = new (ulong Show, ulong Hide)[BosPs2Mesh.VariantCount];
        var section = BosPs2MeshFixture.Section([Span(BosPs2MeshFixture.Triangle(0))], BosPs2Mesh.VariantFlag, 0,
            variants);
        Assert.True(BosPs2Mesh.TryReadLayout(section, section.Length, out _, out var error), error);

        // Qword 2 is +0x20, inside the header: the table must lie between the offset table and the first span.
        section[BosPs2Mesh.VariantTableQwordOffset] = 2;
        Assert.False(BosPs2Mesh.TryReadLayout(section, section.Length, out _, out error));
        Assert.Contains("variant table", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_RefusesAnOffsetBatch()
    {
        // A world-style batch (STMOD 1 before the positions) inside an object span: object positions are absolute.
        var packet = new BosVifPacketBuilder().StMod(1);
        BosPs2MeshFixture.ObjectBatch(packet, BosPs2MeshFixture.Triangle(0), BosPs2MeshFixture.OpenRun(0));
        var section = BosPs2MeshFixture.Section([packet.Build()]);

        Assert.False(BosPs2Mesh.TryParse(section, "offset", out _, out var error));
        Assert.Contains("offset mode", error, StringComparison.Ordinal);
    }

    /// <summary>One span holding one program-66 batch of <paramref name="positions" /> with one open run.</summary>
    private static byte[] Span(IReadOnlyList<int[]> positions)
    {
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, positions, BosPs2MeshFixture.OpenRun(1));
        return builder.Build();
    }
}
