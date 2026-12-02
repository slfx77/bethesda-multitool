using System.Numerics;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The heights of one <see cref="DrawnTerrainSurface" /> for the length of one call, row-major from the cell's
///     south-west corner, <see cref="DrawnTerrainSurface.Edge" /> squared. A ref struct, so it cannot be kept in a field
///     or across frames: a Fallout 76 or Starfield grid is the BTD provider's array, which callers may not hold
///     (<c>LandHeightmap.ExactHeightsProvider</c>). Take one per tile from
///     <see cref="DrawnTerrainSurface.TryGetHeights" />, sample every pixel through it, then drop it.
/// </summary>
internal readonly ref struct DrawnTerrainHeights
{
    private readonly DrawnTerrainSurface _surface;

    internal DrawnTerrainHeights(DrawnTerrainSurface surface, ReadOnlySpan<float> values)
    {
        _surface = surface;
        Values = values;
    }

    /// <summary>The heights, Edge x Edge, row 0 the south edge; the analysis grid's or the record's array, not a copy.</summary>
    internal ReadOnlySpan<float> Values { get; }

    /// <summary>
    ///     The drawn plane's height at a local point (world units from the cell's south-west corner): the three vertices
    ///     <see cref="DrawnTerrainSurface.TryLocate" /> picks, weighted as it weights them, the same sum
    ///     <c>TerrainSurfaceTopology.TrySampleTriangle</c> takes. False outside the cell or where a vertex is not finite.
    /// </summary>
    internal bool TryHeightAt(float localX, float localY, out float z)
    {
        z = 0f;
        if (!_surface.TryLocate(localX, localY, out var i0, out var i1, out var i2, out var b0, out var b1, out var b2))
        {
            return false;
        }

        var height = Values[i0] * b0 + Values[i1] * b1 + Values[i2] * b2;
        if (!float.IsFinite(height))
        {
            return false;
        }

        z = height;
        return true;
    }

    /// <summary>
    ///     <see cref="DrawnTerrainSurface.TryNormalAt" /> without fetching the heights again: the stored normals where
    ///     the record has them, else the 3D view's mesh normals from these heights at the drawn triangle's three
    ///     vertices (<see cref="DrawnTerrainNormalSource.HeightDerivedVertexNormals" />), weighted as
    ///     <see cref="DrawnTerrainSurface.TryLocate" /> weights them and renormalised.
    /// </summary>
    internal bool TryNormalAt(float localX, float localY, out Vector3 normal)
    {
        if (_surface.NormalSource == DrawnTerrainNormalSource.StoredVertexNormals)
        {
            return _surface.TryNormalAt(localX, localY, out normal);
        }

        normal = Vector3.UnitZ;
        if (!_surface.TryLocate(localX, localY, out var i0, out var i1, out var i2, out var b0, out var b1, out var b2))
        {
            return false;
        }

        var sum = MeshNormal(i0) * b0 + MeshNormal(i1) * b1 + MeshNormal(i2) * b2;
        var lengthSquared = sum.LengthSquared();
        if (!float.IsFinite(lengthSquared) || lengthSquared <= 1e-12f)
        {
            return false;
        }

        normal = sum / MathF.Sqrt(lengthSquared);
        return true;
    }

    /// <summary>
    ///     The normal the 3D view's terrain mesh gives vertex <paramref name="vertex" /> when the record stores none
    ///     (<c>TerrainMeshBuilder.ComputeNormal</c>, the same form): central differences over two spacings inside the
    ///     grid, one-sided over one spacing on its edges, (-dz/dx, -dz/dy, 1) normalised, +Z when that fails.
    /// </summary>
    private Vector3 MeshNormal(int vertex)
    {
        var edge = _surface.Edge;
        var spacing = _surface.Spacing;
        var last = edge - 1;
        var j = vertex / edge;
        var i = vertex - j * edge;
        var here = Values[vertex];
        var hxMinus = i > 0 ? Values[vertex - 1] : here;
        var hxPlus = i < last ? Values[vertex + 1] : here;
        var hyMinus = j > 0 ? Values[vertex - edge] : here;
        var hyPlus = j < last ? Values[vertex + edge] : here;
        var xSpan = i > 0 && i < last ? 2f * spacing : spacing;
        var ySpan = j > 0 && j < last ? 2f * spacing : spacing;
        var dx = (hxPlus - hxMinus) / xSpan;
        var dy = (hyPlus - hyMinus) / ySpan;
        var normal = new Vector3(-dx, -dy, 1f);
        var length = normal.Length();
        return length > 0 ? normal / length : Vector3.UnitZ;
    }
}
