// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The eye a classic mesh tile looks from, "best octant" (owner rule, 2026-11-24): among the eight diagonal eyes
///     (±1, ±1, ±1), the tile keeps <see cref="Default" /> unless another eye shows at least twice its front-facing
///     projected area, and then takes the eye with the largest. Ties go to the earlier eye of
///     <see cref="Candidates" />: the default, then the upper eyes, then the lower ones.
///     <para>
///         The frame is the tile camera's (<c>BethesdaSceneViewerCamera.CreateModelThumbnailFrame</c>): the viewer's
///         Z-up basis the classic adapter maps into (<c>XnGineViewerSceneAdapter</c>: a stored <c>(x, y, z)</c> becomes
///         <c>(x, z, -y)</c>, a proper rotation that keeps the corner order), the up hint +Z, and an eye direction that
///         points from the bounds' center toward the eye. "Upper" means z = +1 there.
///     </para>
///     <para>
///         Front-facing follows the renderer's culling of a classic material: single-sided (no XnGine submesh sets
///         <see cref="RenderableSubmesh.IsDoubleSided" />), counter-clockwise front (<c>ReferencePipelineRecipe12</c>:
///         <c>CullMode.Back</c>, <c>FrontCounterClockwise</c>) under a right-handed, unmirrored view. A triangle
///         <c>(a, b, c)</c> of <see cref="RenderableSubmesh.Triangles" />, taken in its node's world transform, faces an
///         eye <c>d</c> when <c>((b - a) x (c - a)) . d &gt; 0</c>; its front-facing projected area for that eye is that
///         product over <c>2 |d|</c>. There is no occlusion: the measure is the orthographic projection of every front
///         face, not the visible area. A non-finite triangle adds nothing. A double-sided submesh (the object meshes of
///         Brotherhood of Steel, the only classic ones) shows both faces of a triangle, so each counts for both winding
///         orders and an eye and its opposite tie.
///     </para>
///     <para>
///         Why: classic materials are single-sided, and some meshes are authored upside down or inside out and stood up by
///         their placement in a level, which a tile never applies. From the default eye such a tile shows nothing
///         (Battlespire's <c>1CHAMTEL.3D</c>, a floor disc facing down) or a sliver (<c>1CORR12.3D</c>, a staircase whose
///         treads face down). The source geometry is still not rotated; only the eye moves, and +Z stays screen-up.
///     </para>
/// </summary>
internal sealed class ClassicMeshThumbnailEye
{
    /// <summary>How many times the default's front-facing area another eye must show to replace it.</summary>
    internal const double SwitchFactor = 2.0;

    /// <summary>
    ///     Relative difference under which two areas count as a tie, so a mirror-symmetric mesh whose two halves round
    ///     differently still keeps the earlier eye.
    /// </summary>
    internal const double TieTolerance = 1e-9;

    /// <summary>Converts a sum of <c>n . d</c> over an eye with unit components into projected area.</summary>
    private static readonly double ProjectedAreaScale = 1.0 / (2.0 * Math.Sqrt(3.0));

    /// <summary>The sum of the positive <c>n . d</c> per candidate, in <see cref="Candidates" /> order.</summary>
    private readonly double[] _frontSums = new double[Candidates.Count];

    /// <summary>
    ///     The eight eyes in tie order: the default (-1, 1, 1) first, then the upper eyes (z = +1), then the lower ones;
    ///     within each, y = +1 before y = -1 and x = -1 before x = +1 (each eye as near the default as the order allows:
    ///     the upper eyes differ from it in one, one and two signs, the lower in one, two, two and three).
    /// </summary>
    internal static IReadOnlyList<Vector3> Candidates { get; } =
    [
        new Vector3(-1, 1, 1), new Vector3(1, 1, 1), new Vector3(-1, -1, 1), new Vector3(1, -1, 1),
        new Vector3(-1, 1, -1), new Vector3(1, 1, -1), new Vector3(-1, -1, -1), new Vector3(1, -1, -1)
    ];

    /// <summary>
    ///     The eye every model tile looks from unless its source states another: above, from the northwest. It equals
    ///     <c>BethesdaSceneViewerCamera.ModelThumbnailEyeDirection</c>, which this assembly cannot name.
    /// </summary>
    internal static Vector3 Default => Candidates[0];

    /// <summary>The eye for a prepared classic scene: its rest parts, each in its node's world transform.</summary>
    /// <param name="scene">The scene the tile draws.</param>
    /// <returns>One of <see cref="Candidates" />; <see cref="Default" /> for a scene with no front-facing area.</returns>
    internal static Vector3 For(BethesdaViewerScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var eye = new ClassicMeshThumbnailEye();
        var parts = Math.Min(scene.RestMeshPartCount ?? scene.MeshParts.Count, scene.MeshParts.Count);
        for (var index = 0; index < parts; index++)
        {
            var part = scene.MeshParts[index];
            var world = part.NodeIndex is int node && node >= 0 && node < scene.Nodes.Count
                ? scene.Nodes[node].WorldTransform
                : Matrix4x4.Identity;
            eye.Add(part.Submesh, world);
        }

        return eye.Choose();
    }

    /// <summary>Adds every triangle of a submesh, its positions carried by <paramref name="world" />.</summary>
    /// <param name="submesh">The submesh; a triangle naming a vertex it does not hold is skipped.</param>
    /// <param name="world">The world transform of the submesh's node.</param>
    internal void Add(RenderableSubmesh submesh, Matrix4x4 world)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        var positions = submesh.Positions;
        var triangles = submesh.Triangles;
        var vertexCount = positions.Length / 3;
        for (var i = 0; i + 2 < triangles.Length; i += 3)
        {
            var i0 = triangles[i];
            var i1 = triangles[i + 1];
            var i2 = triangles[i + 2];
            if (i0 >= vertexCount || i1 >= vertexCount || i2 >= vertexCount)
            {
                continue;
            }

            var a = Vector3.Transform(Position(positions, i0), world);
            var b = Vector3.Transform(Position(positions, i1), world);
            var c = Vector3.Transform(Position(positions, i2), world);
            Add(a, b, c);
            if (submesh.IsDoubleSided)
            {
                Add(a, c, b);
            }
        }
    }

    /// <summary>Adds one triangle in draw order.</summary>
    /// <param name="a">The first corner.</param>
    /// <param name="b">The second corner.</param>
    /// <param name="c">The third corner.</param>
    internal void Add(Vector3 a, Vector3 b, Vector3 c)
    {
        var ux = (double)b.X - a.X;
        var uy = (double)b.Y - a.Y;
        var uz = (double)b.Z - a.Z;
        var vx = (double)c.X - a.X;
        var vy = (double)c.Y - a.Y;
        var vz = (double)c.Z - a.Z;
        var nx = uy * vz - uz * vy;
        var ny = uz * vx - ux * vz;
        var nz = ux * vy - uy * vx;
        if (!double.IsFinite(nx) || !double.IsFinite(ny) || !double.IsFinite(nz))
        {
            return;
        }

        for (var k = 0; k < _frontSums.Length; k++)
        {
            var d = Candidates[k];
            var facing = nx * d.X + ny * d.Y + nz * d.Z;
            if (facing > 0)
            {
                _frontSums[k] += facing;
            }
        }
    }

    /// <summary>The front-facing projected area seen so far from one candidate, in squared scene units.</summary>
    /// <param name="candidate">One of <see cref="Candidates" />.</param>
    /// <returns>The area.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The direction is not a candidate.</exception>
    internal double FrontArea(Vector3 candidate)
    {
        for (var k = 0; k < Candidates.Count; k++)
        {
            if (Candidates[k] == candidate)
            {
                return _frontSums[k] * ProjectedAreaScale;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(candidate), candidate, "Not one of the eight diagonal eyes.");
    }

    /// <summary>The rule over the triangles added so far.</summary>
    /// <returns>
    ///     The largest eye (ties to the earlier candidate) when it shows at least twice the default's area, else the
    ///     default.
    /// </returns>
    internal Vector3 Choose()
    {
        var best = 0;
        for (var k = 1; k < _frontSums.Length; k++)
        {
            if (_frontSums[k] - _frontSums[best] > TieTolerance * _frontSums[best])
            {
                best = k;
            }
        }

        return best != 0 && _frontSums[best] >= SwitchFactor * _frontSums[0] ? Candidates[best] : Default;
    }

    private static Vector3 Position(float[] positions, int vertex) =>
        new(positions[vertex * 3], positions[vertex * 3 + 1], positions[vertex * 3 + 2]);
}
