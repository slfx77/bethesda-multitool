using System.Buffers.Binary;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Esm.Models.World;

/// <summary>
///     What a reference to a decal says about its size. With a box (<c>XPRM</c>) the decal fills that box around the
///     reference. Without one the game looks for the surface in front of the reference and takes the size from the
///     decal's own record, times the reference's two factors (<c>XPDD</c>). Starfield's box is <c>XCDD</c>, and its
///     <c>XPDD</c> also says how strongly the decal shows.
/// </summary>
public sealed record PlacedDecalBox : IReflectedEsmModel
{
    private const int BoxBytes = 12;
    private const int FactorBytes = 8;
    private const int OpacityBytes = 16;

    /// <summary>Half the box along the reference's own axes: width, depth, height. Null without a box.</summary>
    public Vector3? HalfExtents { get; init; }

    /// <summary>Factors on the decal's own width and height, or null.</summary>
    public Vector2? SizeFactors { get; init; }

    /// <summary>How strongly the decal shows, from 0 to 1.</summary>
    public float Opacity { get; init; } = 1f;

    /// <summary>Adds the box of an <c>XPRM</c> field to what is known of a reference.</summary>
    /// <param name="known">What the earlier fields gave, or null.</param>
    /// <param name="data">The field.</param>
    /// <param name="isBigEndian">Whether the file is big endian.</param>
    internal static PlacedDecalBox? WithBox(PlacedDecalBox? known, ReadOnlySpan<byte> data, bool isBigEndian)
    {
        if (data.Length < BoxBytes)
        {
            return known;
        }

        var half = new Vector3(Single(data, isBigEndian), Single(data[4..], isBigEndian), Single(data[8..], isBigEndian));
        return half is { X: > 0f, Y: > 0f, Z: > 0f } && float.IsFinite(half.X + half.Y + half.Z)
            ? (known ?? new PlacedDecalBox()) with { HalfExtents = half }
            : known;
    }

    /// <summary>Adds the box of Starfield's <c>XCDD</c> field, which holds its full size in meters.</summary>
    /// <param name="known">What the earlier fields gave, or null.</param>
    /// <param name="data">The field.</param>
    /// <param name="isBigEndian">Whether the file is big endian.</param>
    internal static PlacedDecalBox? WithFullBox(PlacedDecalBox? known, ReadOnlySpan<byte> data, bool isBigEndian)
    {
        return WithBox(null, data, isBigEndian)?.HalfExtents is { } full
            ? (known ?? new PlacedDecalBox()) with { HalfExtents = full * 0.5f }
            : known;
    }

    /// <summary>Adds the factors of an <c>XPDD</c> field to what is known of a reference.</summary>
    /// <param name="known">What the earlier fields gave, or null.</param>
    /// <param name="data">The field.</param>
    /// <param name="isBigEndian">Whether the file is big endian.</param>
    internal static PlacedDecalBox? WithFactors(PlacedDecalBox? known, ReadOnlySpan<byte> data, bool isBigEndian)
    {
        if (data.Length < FactorBytes)
        {
            return known;
        }

        var factors = new Vector2(Single(data, isBigEndian), Single(data[4..], isBigEndian));
        var opacity = data.Length >= OpacityBytes ? Single(data[8..], isBigEndian) : 1f;
        return factors is { X: > 0f, Y: > 0f } && float.IsFinite(factors.X + factors.Y + opacity)
            ? (known ?? new PlacedDecalBox()) with { SizeFactors = factors, Opacity = Math.Clamp(opacity, 0f, 1f) }
            : known;
    }

    private static float Single(ReadOnlySpan<byte> data, bool isBigEndian)
    {
        return isBigEndian ? BinaryPrimitives.ReadSingleBigEndian(data) : BinaryPrimitives.ReadSingleLittleEndian(data);
    }
}
