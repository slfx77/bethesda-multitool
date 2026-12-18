// SPDX-License-Identifier: 0BSD

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.Formats.Esm.Inspection;

/// <summary>
///     Half the size of the box a room or multibound marker reference declares in its <c>XMBO</c> field, along X, Y and
///     Z about the reference's position.
/// </summary>
/// <param name="X">Half the box along X.</param>
/// <param name="Y">Half the box along Y.</param>
/// <param name="Z">Half the box along Z.</param>
internal readonly record struct PlacementBoundHalfExtents(float X, float Y, float Z)
{
    private const string Field = "XMBO";
    private const int FieldBytes = 12;

    /// <summary>Reads the field from the marker fields kept for a reference.</summary>
    /// <param name="marker">The kept fields, whose bytes are little-endian whatever the source was; or null.</param>
    /// <returns>The first whole field's three numbers, or null without one.</returns>
    internal static PlacementBoundHalfExtents? From(PlacedReferenceStructuralData? marker)
    {
        if (marker is null)
        {
            return null;
        }

        foreach (var field in marker.Subrecords)
        {
            if (field.Signature == Field && field.Data.Length >= FieldBytes)
            {
                var data = field.Data.AsSpan();
                return new PlacementBoundHalfExtents(
                    BinaryPrimitives.ReadSingleLittleEndian(data),
                    BinaryPrimitives.ReadSingleLittleEndian(data[4..]),
                    BinaryPrimitives.ReadSingleLittleEndian(data[8..]));
            }
        }

        return null;
    }
}
