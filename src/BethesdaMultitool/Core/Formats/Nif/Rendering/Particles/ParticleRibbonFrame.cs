// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;

/// <summary>The direction of a ribbon at one of its points and the two sides across it.</summary>
/// <param name="Direction">Along the ribbon.</param>
/// <param name="First">Across it; the front of the band that reaches to both ends of <paramref name="Second" />.</param>
/// <param name="Second">Across both.</param>
internal readonly record struct ParticleRibbonFrame(Vector3 Direction, Vector3 First, Vector3 Second)
{
    private static readonly Vector3 Up = new(0f, 0.1f, 1f);

    /// <summary>
    ///     NiRenderer::PackParticleStripUtil_GetVerts (TESV.exe C35060): the first frame stands across the first step, every later
    ///     one is the frame before it, turned by as much as the path turns.
    /// </summary>
    /// <param name="before">The frame of the older neighbor, or null.</param>
    /// <param name="place">The place of the point.</param>
    /// <param name="next">The place of the newer neighbor, or null.</param>
    /// <returns>The frame; null for a point without neighbors.</returns>
    internal static ParticleRibbonFrame? At(ParticleRibbonFrame? before, Vector3 place, Vector3? next)
    {
        if (next is not { } ahead)
        {
            return before;
        }

        var step = Unit(ahead - place);
        if (before is not { } older)
        {
            var second = Unit(Vector3.Cross(Up, step));
            return new ParticleRibbonFrame(step, Unit(Vector3.Cross(second, step)), second);
        }

        var direction = Unit(step + older.Direction);
        var axis = Unit(Vector3.Cross(older.Direction, direction));
        if (axis == Vector3.Zero)
        {
            return older;
        }

        var turn = Quaternion.CreateFromAxisAngle(axis, MathF.Acos(Math.Clamp(Vector3.Dot(older.Direction, direction), -1f, 1f)));
        return new ParticleRibbonFrame(direction, Vector3.Transform(older.First, turn), Vector3.Transform(older.Second, turn));
    }

    private static Vector3 Unit(Vector3 value)
    {
        var length = value.Length();
        return length > 1e-6f ? value / length : Vector3.Zero;
    }
}
