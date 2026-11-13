// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Deterministic orthographic three-quarter framing for a bounded Z-up terrain region.</summary>
/// <param name="ViewProjection">Absolute-world reversed-Z transform used by the native terrain pipeline.</param>
/// <param name="Eye">Fixed three-quarter camera position.</param>
/// <param name="Center">Center of the complete visible terrain bounds.</param>
/// <param name="Size">Source-space extent before fitting.</param>
internal sealed record WorldTerrainCaptureCamera(Matrix4x4 ViewProjection, Vector3 Eye, Vector3 Center, Vector3 Size)
{
    /// <summary>Fits visible projected extrema with a fixed margin; world-box corners serve callers without geometry bounds.</summary>
    /// <param name="minimum">Smallest finite visible source coordinates.</param>
    /// <param name="maximum">Largest finite visible source coordinates.</param>
    /// <param name="framing">Visible geometry projected before world-union bounds discard coordinate correlations.</param>
    /// <returns>The square-output camera, with near terrain mapping to greater depth values.</returns>
    internal static WorldTerrainCaptureCamera Create(Vector3 minimum, Vector3 maximum, WorldCaptureBounds? framing = null)
    {
        if (!Finite(minimum) || !Finite(maximum) || maximum.X <= minimum.X || maximum.Y <= minimum.Y || maximum.Z < minimum.Z)
        {
            throw new ArgumentException("Terrain capture requires finite, ordered bounds with a positive ground extent.");
        }
        var size = maximum - minimum;
        var center = minimum + size * 0.5f;
        var radius = MathF.Max(size.Length() * 0.5f, 1f);
        var eye = center + WorldCaptureBounds.EyeDirection * (radius * 3f);
        if (!Finite(center) || !Finite(eye) || !float.IsFinite(radius))
        {
            throw new ArgumentException("Terrain capture bounds exceed finite camera coordinates.");
        }
        var view = WorldCaptureBounds.CreateView(eye);
        if (framing is null || framing.RequiresWorldBox)
        {
            framing = new WorldCaptureBounds();
            for (var corner = 0; corner < 8; corner++)
            {
                framing.Include(new Vector3((corner & 1) == 0 ? minimum.X : maximum.X,
                    (corner & 2) == 0 ? minimum.Y : maximum.Y, (corner & 4) == 0 ? minimum.Z : maximum.Z));
            }
        }
        var projectedMin = framing.ProjectedMinimum + view.Translation;
        var projectedMax = framing.ProjectedMaximum + view.Translation;
        if (!Finite(projectedMin) || !Finite(projectedMax) || projectedMax.X < projectedMin.X ||
            projectedMax.Y < projectedMin.Y || projectedMax.Z < projectedMin.Z)
        {
            throw new ArgumentException("Terrain capture requires finite, populated projected geometry bounds.");
        }
        var halfExtent = MathF.Max(projectedMax.X - projectedMin.X, projectedMax.Y - projectedMin.Y) * 0.55f;
        var midX = (projectedMin.X + projectedMax.X) * 0.5f;
        var midY = (projectedMin.Y + projectedMax.Y) * 0.5f;
        var near = MathF.Max(1f, -projectedMax.Z - radius * 0.1f);
        var far = -projectedMin.Z + radius * 0.1f;
        if (!float.IsFinite(halfExtent) || halfExtent <= 0 || !float.IsFinite(far) || far <= near)
        {
            throw new ArgumentException("Terrain capture cannot construct a finite projection.");
        }
        // The native world target clears depth to zero and terrain uses GreaterEqual: near must map to one.
        var projection = Matrix4x4.CreateOrthographicOffCenter(midX - halfExtent, midX + halfExtent,
            midY - halfExtent, midY + halfExtent, far, near);
        var result = view * projection;
        if (!Matrix4x4.Invert(result, out _))
        {
            throw new ArgumentException("Terrain capture projection is singular.");
        }
        return new(result, eye, center, size);
    }

    /// <summary>Checks all coordinates before any native allocation.</summary>
    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
