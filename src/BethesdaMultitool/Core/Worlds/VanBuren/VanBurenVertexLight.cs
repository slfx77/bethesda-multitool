using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>
///     The light that the game multiplies a vertex's color by: an ambient color and the placed lights, summed and held
///     to white for each vertex, as Direct3D 9 lights one before it draws the triangle.
/// </summary>
/// <param name="Ambient">The ambient color.</param>
/// <param name="Placed">The placed lights.</param>
/// <param name="Place">Where the model stands, in the stored frame.</param>
internal sealed record VanBurenVertexLight(
    Vector3 Ambient,
    IReadOnlyList<VanBurenSceneLight> Placed,
    Matrix4x4 Place)
{
    /// <summary>What a level's own surfaces have: their stored color in full.</summary>
    public static VanBurenVertexLight White { get; } = new(Vector3.One, [], Matrix4x4.Identity);

    /// <summary>The light on one vertex. It may pass white: its product with the color is held to it.</summary>
    /// <param name="position">The vertex, in the model's stored frame.</param>
    /// <param name="normal">Its stored normal.</param>
    /// <returns>Red, green and blue.</returns>
    public Vector3 At(Vector3 position, Vector3 normal)
    {
        var light = Ambient;
        if (Placed.Count > 0)
        {
            var point = Vector3.Transform(position, Place);
            var facing = Vector3.TransformNormal(normal, Place);
            foreach (var placed in Placed)
            {
                light += placed.At(point, facing);
            }
        }

        return light;
    }
}
