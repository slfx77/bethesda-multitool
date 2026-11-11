using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     Places a block's instances in world space (rule R5) and expands them to draw items. The placement is Measured
///     against the full REFRs (claims C1, C4, C5): world translation = the node translation + m[12..14]; the 3x3 A[r][c]
///     = m[4r + c] is the REFR rotation Rz(z) Ry(y) Rx(x) and m[15] its scale; as a System.Numerics row-vector matrix,
///     CreateScale(m15) x M(M44 = 1) x CreateTranslation(T) equals <c>PlacedReferenceTransform.ComposeWorldMatrix</c> of
///     the REFR on 954,247 of 954,252 transforms (the 5 are co-located duplicate REFRs that fit their twin). m3, m7 and
///     m11 are 0 on every retail transform and are not used (a nonzero value is a decode warning, not a refusal).
/// </summary>
internal static class ObjectLodInstanceExpansion
{
    /// <summary>
    ///     The instance world matrix: Matrix4x4(m15 m0, m15 m1, m15 m2, 0, m15 m4, m15 m5, m15 m6, 0, m15 m8, m15 m9,
    ///     m15 m10, 0, T.x + m12, T.y + m13, T.z + m14, 1), each product and sum in float32.
    /// </summary>
    /// <param name="raw">One transform's 16 floats in file order.</param>
    /// <param name="nodeTranslation">The InstancedShapes node translation.</param>
    /// <returns>The model-to-world matrix.</returns>
    public static Matrix4x4 ComposeWorldMatrix(ReadOnlySpan<float> raw, Vector3 nodeTranslation)
    {
        if (raw.Length != ObjectLodInstancedBlock.FloatsPerTransform)
        {
            throw new ArgumentException("A transform holds exactly 16 floats.", nameof(raw));
        }

        var s = raw[15];
        return new Matrix4x4(
            s * raw[0], s * raw[1], s * raw[2], 0f,
            s * raw[4], s * raw[5], s * raw[6], 0f,
            s * raw[8], s * raw[9], s * raw[10], 0f,
            nodeTranslation.X + raw[12], nodeTranslation.Y + raw[13], nodeTranslation.Z + raw[14], 1f);
    }

    /// <summary>
    ///     One draw item per resolved transform, in stored instance and transform order. A copy carries no REFR identity
    ///     (FormId and BaseFormId 0: pairing a copy with its REFR by position alone is wrong, correction K7, and owner call
    ///     7.6 keeps copies unpickable); its model path is the resolved record path; its bounds the translation with the
    ///     no-OBND fallback radius, as a reference without OBND starts; it is never initially disabled, a marker or an
    ///     imposter (the LOD path would otherwise make <c>RenderableReference.IsImposterModelPath</c> hide it); its
    ///     category comes from the path (Tree for a <c>trees</c> segment, else Landscape: SA-7, Inferred). An instance
    ///     whose resource ID resolves to no record is skipped and counted.
    /// </summary>
    /// <param name="block">A decoded block.</param>
    /// <param name="resources">The resource index over the world's mesh archives.</param>
    /// <param name="cellSize">The world's cell size.</param>
    /// <returns>The draw items, their sources and the unresolved resource IDs.</returns>
    public static ObjectLodExpansion Expand(ObjectLodInstancedBlock block, ObjectLodResourceIndex resources,
        float cellSize)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(resources);
        var references = new List<RenderableReference>(block.TransformCount);
        var sources = new List<ObjectLodExpansionSource>(block.TransformCount);
        var unresolved = new List<ObjectLodResourceId>();
        var radius = RenderableReference.NoBoundsFallbackRadiusFor(cellSize);
        for (var i = 0; i < block.Instances.Count; i++)
        {
            var instance = block.Instances[i];
            if (!resources.TryResolve(instance.ResourceId, out var resource))
            {
                unresolved.Add(instance.ResourceId);
                continue;
            }

            var meshId = RenderableReference.ComputeMeshId(resource.Path);
            var category = ObjectBoundsIndex.GetStaticCategoryFromModelPath(resource.Path) ?? PlacedObjectCategory.Landscape;
            for (var t = 0; t < instance.TransformCount; t++)
            {
                var world = ComposeWorldMatrix(instance.Transform(t), block.NodeTranslation);
                references.Add(new RenderableReference(
                    FormId: 0,
                    WorldMatrix: world,
                    ModelPath: resource.Path,
                    BoundsCenter: world.Translation,
                    BoundsRadius: radius,
                    MeshId: meshId,
                    IsInitiallyDisabled: false,
                    IsMarker: false,
                    IsImposter: false,
                    Category: category));
                sources.Add(new ObjectLodExpansionSource(i, t));
            }
        }

        return new ObjectLodExpansion(references, sources, unresolved);
    }
}

/// <summary>A block's draw items.</summary>
/// <param name="References">The draw items in stored order.</param>
/// <param name="Sources">Each item's instance and transform index, parallel to <paramref name="References" />.</param>
/// <param name="Unresolved">The resource IDs no record holds (their instances were skipped).</param>
internal sealed record ObjectLodExpansion(
    IReadOnlyList<RenderableReference> References,
    IReadOnlyList<ObjectLodExpansionSource> Sources,
    IReadOnlyList<ObjectLodResourceId> Unresolved);

/// <summary>Where a draw item came from in its block.</summary>
/// <param name="Instance">The instance index.</param>
/// <param name="Transform">The transform index within the instance.</param>
internal readonly record struct ObjectLodExpansionSource(int Instance, int Transform);
