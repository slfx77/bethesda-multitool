using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>An object of a cell that a decal can lie on.</summary>
/// <param name="ModelPath">Its model.</param>
/// <param name="Category">What kind of object it is.</param>
/// <param name="World">Where it stands.</param>
/// <param name="Center">The middle of its bounds.</param>
/// <param name="Radius">The radius of its bounds.</param>
internal readonly record struct PlacedDecalObstacle12(
    string ModelPath, PlacedObjectCategory Category, Matrix4x4 World, Vector3 Center, float Radius);
