using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Walk;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     One decal's search for the surface in front of it. It asks for the models along the way one after the other, the
///     nearest first, and goes on in a later frame while one is still being read.
/// </summary>
/// <param name="start">Where the decal's reference stands.</param>
/// <param name="direction">Where the decal looks, of length one.</param>
/// <param name="reach">How far the game looks.</param>
internal sealed class PlacedDecalSearch12(Vector3 start, Vector3 direction, float reach)
{
    private readonly List<(float Entry, PlacedDecalObstacle12 Obstacle)> _ahead = [];
    private float _nearest = reach;
    private int _next;

    /// <summary>The surface point, once <see cref="Advance" /> has returned true and there is one.</summary>
    internal Vector3? Found { get; private set; }

    /// <summary>Adds the ground, when it lies that far ahead.</summary>
    /// <param name="distance">The distance to it.</param>
    internal void AddGround(float distance)
    {
        if (distance < _nearest)
        {
            _nearest = distance;
            Found = start + direction * distance;
        }
    }

    /// <summary>Adds the objects of a cell that the line can meet.</summary>
    /// <param name="obstacles">The cell's objects.</param>
    internal void AddObstacles(ReadOnlySpan<PlacedDecalObstacle12> obstacles)
    {
        foreach (ref readonly var obstacle in obstacles)
        {
            var along = Vector3.Dot(obstacle.Center - start, direction);
            var aside = (obstacle.Center - start - direction * along).LengthSquared();
            var rest = obstacle.Radius * obstacle.Radius - aside;
            if (rest < 0f)
            {
                continue;
            }

            var half = MathF.Sqrt(rest);
            if (along + half >= 0f && along - half <= _nearest)
            {
                _ahead.Add((MathF.Max(along - half, 0f), obstacle));
            }
        }

        _ahead.Sort(static (a, b) => a.Entry.CompareTo(b.Entry));
    }

    /// <summary>Goes on with the search.</summary>
    /// <param name="resolve">Gives the collision of a model, and asks for it to be read when it is not there yet.</param>
    /// <returns>Whether the search is over; false while a model is still being read.</returns>
    internal bool Advance(Func<string, PlacedObjectCategory, CollisionMeshResolution> resolve)
    {
        for (; _next < _ahead.Count && _ahead[_next].Entry < _nearest; _next++)
        {
            var obstacle = _ahead[_next].Obstacle;
            var collision = resolve(obstacle.ModelPath, obstacle.Category);
            if (collision.Mesh is { } mesh)
            {
                Test(mesh, obstacle.World);
            }
            else if (!collision.IsResolved && collision.ShouldOfferWarmup)
            {
                return false;
            }
        }

        return true;
    }

    private void Test(CollisionMesh mesh, Matrix4x4 world)
    {
        if (Matrix4x4.Invert(world, out var inverse) &&
            mesh.RaycastNearest(Vector3.Transform(start, inverse), Vector3.TransformNormal(direction, inverse),
                out var distance))
        {
            AddGround(distance);
        }
    }
}
