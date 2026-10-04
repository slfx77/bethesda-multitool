using System.Globalization;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>A double-precision 3-vector for the camera tests' independent arithmetic (System.Numerics has float only).</summary>
/// <param name="X">The x component.</param>
/// <param name="Y">The y component.</param>
/// <param name="Z">The z component.</param>
internal readonly record struct NifTestVector3D(double X, double Y, double Z)
{
    /// <summary>The Euclidean length.</summary>
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    /// <summary>The vector with every component negated.</summary>
    public NifTestVector3D Negate()
    {
        return new NifTestVector3D(-X, -Y, -Z);
    }

    /// <summary>The vector scaled to unit length (a zero vector is returned unchanged).</summary>
    public NifTestVector3D Unit()
    {
        var length = Length;
        return length > 0 ? new NifTestVector3D(X / length, Y / length, Z / length) : this;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({X:R}, {Y:R}, {Z:R})");
    }
}
