using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>One bone's share of a skinned vertex: the palette bone and its weight (1 in total over a vertex).</summary>
/// <param name="Bone">The palette bone (PS2: the weight entry's slot; Xbox: the bone table's entry for the lane's slot).</param>
/// <param name="Weight">The weight (PS2: stored / 255; Xbox: the FLOAT4 lane).</param>
internal readonly record struct BosMeshInfluence(int Bone, double Weight);

/// <summary>
///     Linear blend skinning of an object mesh's default draw by a bone palette (BoS level plan, slice S9c): each vertex
///     of a default-visible submesh moves to <c>sum_k w_k M_bone(k) v</c> and its normal to the renormalized
///     <c>sum_k w_k R_bone(k) n</c>, in double, rounded once to float; the S8 builder applies it to the vertices it emits
///     (<see cref="BosMeshModelGeometry" />), after orienting every triangle and repairing every normal on the stored
///     values, so the kept triangles, their winding and the vertex count are the bind pose's.
/// </summary>
/// <remarks>
///     <para>
///         Influences, read as the S8 readers read them: PS2, the batch's weight walk (<see cref="BosPs2MeshSkin" />), bone
///         = the entry's slot (VU address / 4; VU1 program 58 writes the palette at four qwords per bone), weight = stored
///         / 255 (the VU scales by 1/255; every retail multi-bone vertex sums to 255 and every run weighs 255); Xbox, the
///         vertex's two FLOAT4 lanes, bone = the first bone table's (<c>+0x24</c>) entry for the lane's slot, or the second
///         table's (<c>+0x64</c>) where it differs for a vertex the second batch draws (FUN_00077EA0 rebinds those slots
///         before batch 2). A zero weight is skipped. ⚑ Xbox control (S9c scratch/scripts/xbox_bone_map.py): over the 85
///         placed Xbox actor meshes, 119,231 vertices whose position stores one PS2 skin, the table reading names the
///         PS2 twin's bones on 119,192 (the raw slot read as the bone on 19,048); on the 4,389 vertices batch 2 rebinds,
///         4,389 against 0 for the first table alone; the 863 vertices both batches draw name the same bones under both
///         tables (0 conflicts).
///     </para>
///     <para>
///         Refused (the scene then draws the bind pose and says why): a PS2 batch whose weight walk is not exact, an
///         influence whose bone is not below the palette's bone count (the game would read stale palette slots), an Xbox
///         mesh without skinning lanes, a lane on a 0xFF (unused) table entry, and an Xbox vertex the two batches bind to
///         different bones. ⚑ None on retail: no rest animation has fewer bones than its mesh uses (2,568 PS2 and 2,501
///         Xbox placements; only 7 slot tags have fewer, all combat slots).
///     </para>
/// </remarks>
internal sealed class BosMeshPose
{
    private readonly IReadOnlyList<BosBoneMatrix> _palette;
    private readonly Dictionary<(int Submesh, int Batch, int Vertex), BosMeshInfluence[]> _ps2 = new();
    private readonly Dictionary<int, BosMeshInfluence[]> _xbox = new();

    private BosMeshPose(IReadOnlyList<BosBoneMatrix> palette)
    {
        _palette = palette;
    }

    /// <summary>The highest palette bone a drawn influence names, or -1 when none does.</summary>
    public int HighestBone { get; private init; } = -1;

    /// <summary>The skinning of a PS2 mesh's default-visible submeshes, or why not (see the type remarks).</summary>
    /// <param name="mesh">The mesh.</param>
    /// <param name="palette">The bone palette, in bone order.</param>
    /// <param name="pose">The skinning, on success.</param>
    /// <param name="problem">Why not.</param>
    /// <returns>True when every drawn influence names a palette bone.</returns>
    public static bool TryCreate(BosPs2Mesh mesh, IReadOnlyList<BosBoneMatrix> palette, out BosMeshPose pose,
        out string problem)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(palette);
        var culture = CultureInfo.InvariantCulture;
        var influences = new Dictionary<(int, int, int), BosMeshInfluence[]>();
        var highest = -1;
        pose = null!;
        foreach (var submesh in mesh.Submeshes)
        {
            if (!mesh.IsVisibleByDefault(submesh.Index))
            {
                continue;
            }

            for (var j = 0; j < submesh.Batches.Count; j++)
            {
                var batch = submesh.Batches[j];
                if (!batch.Skin.IsExact)
                {
                    problem = string.Create(culture,
                        $"submesh {submesh.Index} batch {j}'s weight walk is not exact: {batch.Skin.Problem}");
                    return false;
                }

                var vertices = batch.Strip.Triangles
                    .SelectMany(static triangle => new[] { triangle.First, triangle.Second, triangle.Third })
                    .Select(slot => batch.Strip.Slots[slot].PoolIndex)
                    .Distinct();
                foreach (var vertex in vertices)
                {
                    var shares = batch.Skin.Vertices[vertex].Where(static share => share.Weight > 0)
                        .Select(static share => new BosMeshInfluence(share.Slot,
                            share.Weight / (double)BosPs2MeshSkin.FullWeight)).ToArray();
                    if (!Check(shares, palette.Count, ref highest, out problem))
                    {
                        problem = string.Create(culture,
                            $"submesh {submesh.Index} batch {j} pool vertex {vertex}: {problem}");
                        return false;
                    }

                    influences.Add((submesh.Index, j, vertex), shares);
                }
            }
        }

        pose = new BosMeshPose(palette) { HighestBone = highest };
        foreach (var (key, shares) in influences)
        {
            pose._ps2.Add(key, shares);
        }

        problem = string.Empty;
        return true;
    }

    /// <summary>The skinning of an Xbox mesh's default draws, or why not (see the type remarks).</summary>
    /// <param name="mesh">The mesh.</param>
    /// <param name="palette">The bone palette, in bone order.</param>
    /// <param name="pose">The skinning, on success.</param>
    /// <param name="problem">Why not.</param>
    /// <returns>True when every drawn influence names a palette bone, one per vertex.</returns>
    public static bool TryCreate(BosXboxMesh mesh, IReadOnlyList<BosBoneMatrix> palette, out BosMeshPose pose,
        out string problem)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(palette);
        var culture = CultureInfo.InvariantCulture;
        pose = null!;
        if (!mesh.IsSkinned)
        {
            problem = string.Create(culture, $"the {mesh.Stride}-byte vertex layout carries no skinning lanes");
            return false;
        }

        var batches = new Dictionary<int, int>();
        foreach (var draw in mesh.DefaultDraws)
        {
            var bit = 1 << (draw.Batch - 1);
            foreach (var triangle in mesh.GetTriangles(draw))
            {
                batches[triangle.A] = batches.GetValueOrDefault(triangle.A) | bit;
                batches[triangle.B] = batches.GetValueOrDefault(triangle.B) | bit;
                batches[triangle.C] = batches.GetValueOrDefault(triangle.C) | bit;
            }
        }

        var highest = -1;
        var influences = new Dictionary<int, BosMeshInfluence[]>();
        foreach (var (vertex, mask) in batches)
        {
            var stored = mesh.Vertices[vertex];
            BosMeshInfluence[]? shares = null;
            for (var batch = 1; batch <= 2; batch++)
            {
                if ((mask & (1 << (batch - 1))) == 0)
                {
                    continue;
                }

                if (!TryXboxShares(mesh, stored, batch, out var these, out problem))
                {
                    problem = string.Create(culture, $"vertex {vertex}: {problem}");
                    return false;
                }

                if (shares is not null && !shares.SequenceEqual(these))
                {
                    problem = string.Create(culture,
                        $"vertex {vertex} is drawn by both batches, which bind its lanes to different bones");
                    return false;
                }

                shares = these;
            }

            if (!Check(shares!, palette.Count, ref highest, out problem))
            {
                problem = string.Create(culture, $"vertex {vertex}: {problem}");
                return false;
            }

            influences.Add(vertex, shares!);
        }

        pose = new BosMeshPose(palette) { HighestBone = highest };
        foreach (var (vertex, shares) in influences)
        {
            pose._xbox.Add(vertex, shares);
        }

        problem = string.Empty;
        return true;
    }

    /// <summary>A PS2 vertex posed, or unchanged when the pose holds no influence for it (a hidden submesh).</summary>
    /// <param name="submesh">The submesh index.</param>
    /// <param name="batch">The batch's index in the submesh.</param>
    /// <param name="vertex">The pool vertex.</param>
    /// <param name="stored">The bind-pose vertex the builder emits.</param>
    /// <returns>The posed vertex.</returns>
    public SceneVertex Ps2(int submesh, int batch, int vertex, SceneVertex stored)
    {
        return _ps2.TryGetValue((submesh, batch, vertex), out var shares) ? Skin(stored, shares) : stored;
    }

    /// <summary>An Xbox vertex posed, or unchanged when the pose holds no influence for it (outside the default draws).</summary>
    /// <param name="vertex">The vertex-buffer index.</param>
    /// <param name="stored">The bind-pose vertex the builder emits.</param>
    /// <returns>The posed vertex.</returns>
    public SceneVertex Xbox(int vertex, SceneVertex stored)
    {
        return _xbox.TryGetValue(vertex, out var shares) ? Skin(stored, shares) : stored;
    }

    /// <summary>sum_k w_k M_k p and the renormalized sum_k w_k R_k n (the stored normal kept if that sum vanishes).</summary>
    private SceneVertex Skin(SceneVertex stored, BosMeshInfluence[] shares)
    {
        double px = 0, py = 0, pz = 0, nx = 0, ny = 0, nz = 0;
        foreach (var share in shares)
        {
            var matrix = _palette[share.Bone];
            var (x, y, z) = matrix.TransformPoint(stored.Position.X, stored.Position.Y, stored.Position.Z);
            var (dx, dy, dz) = matrix.TransformDirection(stored.Normal.X, stored.Normal.Y, stored.Normal.Z);
            px += share.Weight * x;
            py += share.Weight * y;
            pz += share.Weight * z;
            nx += share.Weight * dx;
            ny += share.Weight * dy;
            nz += share.Weight * dz;
        }

        var length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        var normal = length > 0
            ? new Vector3((float)(nx / length), (float)(ny / length), (float)(nz / length))
            : stored.Normal;
        return stored with { Position = new Vector3((float)px, (float)py, (float)pz), Normal = normal };
    }

    /// <summary>An Xbox vertex's influences in one batch: lane slot to bone through the batch's table.</summary>
    private static bool TryXboxShares(BosXboxMesh mesh, BosXboxMeshVertex stored, int batch,
        out BosMeshInfluence[] shares, out string problem)
    {
        var list = new List<BosMeshInfluence>(2);
        shares = [];
        if (!TryXboxLane(mesh, stored.BoneA, stored.WeightA, batch, list, out problem) ||
            !TryXboxLane(mesh, stored.BoneB, stored.WeightB, batch, list, out problem))
        {
            return false;
        }

        shares = [.. list];
        return true;
    }

    /// <summary>One lane: skipped at weight 0, else its slot's bone in the batch's table (0xFF refused).</summary>
    private static bool TryXboxLane(BosXboxMesh mesh, int slot, float weight, int batch, List<BosMeshInfluence> list,
        out string problem)
    {
        problem = string.Empty;
        if (weight <= 0)
        {
            return true;
        }

        var first = slot < mesh.BonePaletteEntries.Count ? mesh.BonePaletteEntries[slot] : BosXboxMesh.BonePaletteUnused;
        var second = slot < mesh.SecondBonePaletteEntries.Count
            ? mesh.SecondBonePaletteEntries[slot]
            : BosXboxMesh.BonePaletteUnused;
        var bone = batch == 2 && second != first ? second : first;
        if (bone == BosXboxMesh.BonePaletteUnused)
        {
            problem = string.Create(CultureInfo.InvariantCulture,
                $"its lane names slot {slot}, an unused (0xFF) entry of batch {batch}'s bone table");
            return false;
        }

        list.Add(new BosMeshInfluence(bone, weight));
        return true;
    }

    /// <summary>Every share's bone below <paramref name="bones" />; tracks the highest bone named.</summary>
    private static bool Check(BosMeshInfluence[] shares, int bones, ref int highest, out string problem)
    {
        foreach (var share in shares)
        {
            if (share.Bone >= bones)
            {
                problem = string.Create(CultureInfo.InvariantCulture,
                    $"an influence names bone {share.Bone}, past the animation's {bones} bones");
                return false;
            }

            highest = Math.Max(highest, share.Bone);
        }

        problem = string.Empty;
        return true;
    }
}
