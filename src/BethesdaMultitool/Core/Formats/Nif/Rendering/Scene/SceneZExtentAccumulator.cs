using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     World Z extent of placed meshes: each local AABB is transformed by its instance world matrix and all eight
///     corners are kept (a rotated box's Z span needs every corner). Shared by the renderer's survivor scan and the
///     staged batch build, so a published set and its shadow fit use the same numbers.
/// </summary>
internal sealed class SceneZExtentAccumulator
{
    private float _min = float.MaxValue;
    private float _max = float.MinValue;
    private bool _any;

    /// <summary>The extent so far; null when no finite corner was added. (Not named Result: the UI-thread wait
    /// guard test reads every ".Result" in the D3D12 folder as a blocking task wait.)</summary>
    internal (float Min, float Max)? Extent => _any ? (_min, _max) : null;

    /// <summary>Adds one placed mesh: its local bounds and its world matrix. Non-finite corners are skipped, so the
    /// extent is never an inverted or infinite band.</summary>
    internal void Add(Vector3 localMin, Vector3 localMax, in Matrix4x4 world)
    {
        for (var c = 0; c < 8; c++)
        {
            var corner = new Vector3(
                (c & 1) == 0 ? localMin.X : localMax.X,
                (c & 2) == 0 ? localMin.Y : localMax.Y,
                (c & 4) == 0 ? localMin.Z : localMax.Z);
            var z = Vector3.Transform(corner, world).Z;
            if (!float.IsFinite(z))
            {
                continue;
            }

            if (z < _min)
            {
                _min = z;
            }

            if (z > _max)
            {
                _max = z;
            }

            _any = true;
        }
    }
}
