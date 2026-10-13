using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One bone's share of a skinned vertex of a PS2 object batch (docs/formats/bos-level-worlds.md section 15.2): the
///     weight entry's bone byte, a VU address whose quarter is the palette slot, and its weight out of 255.
/// </summary>
/// <param name="Address">The stored bone byte (a VU address; a multiple of 4 on every retail entry).</param>
/// <param name="Weight">The stored weight, 0 to 255 (the VU scales it by 1/255).</param>
internal readonly record struct BosPs2SkinInfluence(int Address, int Weight)
{
    /// <summary>The palette slot: <see cref="Address" /> / 4 (spec 15.2).</summary>
    public int Slot => Address / 4;
}

/// <summary>The outcome of one batch's skin-weight walk (<see cref="BosPs2MeshSkin.Walk" />).</summary>
internal sealed class BosPs2SkinWalk
{
    /// <summary>The vertices the walk assigned, in order: n + 2 on an exact walk, only 0 .. n - 1 being real.</summary>
    public required IReadOnlyList<IReadOnlyList<BosPs2SkinInfluence>> Vertices { get; init; }

    /// <summary>The batch's pool vertex count n.</summary>
    public required int PoolCount { get; init; }

    /// <summary>The weight entries the batch carries.</summary>
    public required int EntryCount { get; init; }

    /// <summary>The weight entries the walk read.</summary>
    public required int EntriesRead { get; init; }

    /// <summary>
    ///     True when the walk assigned all n + 2 vertices, read every entry and no vertex continued past the last entry
    ///     (10,209 of 10,209 retail batches).
    /// </summary>
    public bool IsExact => Problem is null;

    /// <summary>Why the walk is not exact, or null.</summary>
    public required string? Problem { get; init; }

    /// <summary>Real vertices (0 .. n - 1) that take more than one bone.</summary>
    public int MultiBoneVertices => RealVertices().Count(static vertex => vertex.Count > 1);

    /// <summary>Real vertices that take more than one bone and whose weights sum to 255.</summary>
    public int MultiBoneVerticesSummingToFull => RealVertices()
        .Count(static vertex => vertex.Count > 1 && vertex.Sum(static share => share.Weight) == BosPs2MeshSkin.FullWeight);

    /// <summary>The most bones a real vertex takes.</summary>
    public int MostBones => RealVertices().Select(static vertex => vertex.Count).DefaultIfEmpty(0).Max();

    private IEnumerable<IReadOnlyList<BosPs2SkinInfluence>> RealVertices()
    {
        return Vertices.Take(PoolCount);
    }
}

/// <summary>
///     The skin-weight walk of a PS2 object batch (docs/formats/bos-level-worlds.md section 15.2), read from the batch's
///     V4-8 entries (<see cref="BosVifBatch.Weights" />).
///     <para>
///         An entry is (bone A, weight A, bone B, weight B or run length). With bone B = 0xFF it is a single-bone RUN:
///         bone A at weight A assigns the next "weight B" vertices. Otherwise it assigns ONE vertex bones A and B; when
///         weight A + weight B &lt; 255 that vertex continues into the next entry (bones C and D, D = 0xFF adding none).
///         The palette slot is a bone byte / 4. The walk assigns n + 2 vertices (the program's loop is pipelined two deep,
///         as the strip triples are) and only vertices 0 .. n - 1 are real.
///     </para>
///     <para>
///         ⚑ Measured on every batch of the 615 distinct PS2 object meshes (scripts/census_ps2_weights.py, 2026-10-12):
///         the walk is exact on 10,209 of 10,209; every last entry is the open run (x, 255, 0xFF, 255) that the n + 2
///         bound cuts; every other run weighs 255 and runs 1 to 39 vertices; the 3,606 real vertices with more than one
///         bone all sum to 255 (3,480 two-bone, 119 three-bone, 7 four-bone); a continuation with D = 0xFF carries 255
///         there. ⛔ Controls: a run read as one vertex is exact on 0 batches; a two-bone entry read as a whole vertex
///         (no continuation) on 10,183; a walk of n vertices on 10,184 (the 25 others end their last real run exactly
///         at n and leave the open run unread). ⚠ The open run absorbs any longer walk, so n + 1 and n + 3 are exact on
///         all 10,209 too: the data separates n + 2 from n only, and the microcode's two-deep pipeline is the reason for
///         n + 2.
///     </para>
/// </summary>
internal static class BosPs2MeshSkin
{
    /// <summary>The bone byte that marks a run (in bone B) or no fourth bone (in bone D).</summary>
    public const int NoBone = 0xFF;

    /// <summary>The weight sum of a whole vertex (the VU scales weights by 1/255, stored at VU 1023.y by MSCAL 0).</summary>
    public const int FullWeight = 255;

    /// <summary>Walks one batch's weight entries for <paramref name="poolCount" /> real vertices (see the type remarks).</summary>
    /// <param name="entries">The batch's V4-8 entries, in VU order.</param>
    /// <param name="poolCount">n, the batch's pool vertex count.</param>
    /// <returns>The assigned vertices and whether the walk is exact; never throws on malformed entries.</returns>
    public static BosPs2SkinWalk Walk(IReadOnlyList<BosVifWeightEntry> entries, int poolCount)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentOutOfRangeException.ThrowIfNegative(poolCount);
        var target = poolCount + BosVifBatch.FillTriples;
        var vertices = new List<IReadOnlyList<BosPs2SkinInfluence>>(target);
        var read = 0;
        string? problem = null;
        while (vertices.Count < target)
        {
            if (read >= entries.Count)
            {
                problem = string.Create(CultureInfo.InvariantCulture,
                    $"the {entries.Count} weight entries end after {vertices.Count} of {target} vertices");
                break;
            }

            var entry = entries[read++];
            if (entry.Z == NoBone)
            {
                for (var k = 0; k < entry.W && vertices.Count < target; k++)
                {
                    vertices.Add(new[] { new BosPs2SkinInfluence(entry.X, entry.Y) });
                }

                continue;
            }

            var first = new BosPs2SkinInfluence(entry.X, entry.Y);
            var second = new BosPs2SkinInfluence(entry.Z, entry.W);
            if (entry.Y + entry.W >= FullWeight)
            {
                vertices.Add(new[] { first, second });
                continue;
            }

            if (read >= entries.Count)
            {
                problem = string.Create(CultureInfo.InvariantCulture,
                    $"vertex {vertices.Count} continues past the last of the {entries.Count} weight entries");
                break;
            }

            var next = entries[read++];
            var third = new BosPs2SkinInfluence(next.X, next.Y);
            vertices.Add(next.Z == NoBone
                ? new[] { first, second, third }
                : new[] { first, second, third, new BosPs2SkinInfluence(next.Z, next.W) });
        }

        if (problem is null && read != entries.Count)
        {
            problem = string.Create(CultureInfo.InvariantCulture,
                $"{entries.Count - read} of the {entries.Count} weight entries are left after the {target} vertices");
        }

        return new BosPs2SkinWalk
        {
            Vertices = vertices,
            PoolCount = poolCount,
            EntryCount = entries.Count,
            EntriesRead = read,
            Problem = problem
        };
    }
}
