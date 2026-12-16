using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Formats.Nif.Conversion;

/// <summary>
///     The fields of a big-endian model (Xbox 360, PlayStation 3) whose bytes are not nif.xml's fields in big-endian
///     order. The game wrote parts of its Havok structures as they lay in memory on the PC that built the file, and a
///     few pairs of small numbers as one 32-bit value.
/// </summary>
/// <remarks>
///     Measured in every model of four console builds: the body property is raw in all 44,944 rigid bodies and the
///     transform in all 207 phantoms of Skyrim, New Vegas and Fallout 3 on the Xbox 360 and New Vegas on the
///     PlayStation 3, the strip growth in all 75 shapes, the first radius and scale in all 13,097 packed shapes. The
///     compressed meshes (6,576) and furniture markers (188) are Skyrim's, compared with its PC disc word by word.
///     Every other field of these blocks is big-endian, the second radius and scale of a packed or compressed mesh
///     included, and so are the properties of the same type that shapes hold (convex vertices, lists).
/// </remarks>
internal static class NifConsoleFieldLayout
{
    private const string FurniturePosition = "FurniturePosition";

    /// <summary>Whether the file holds a value in the PC's byte order, so a conversion must leave its bytes.</summary>
    /// <param name="container">The struct or block that declares the field.</param>
    /// <param name="field">The field.</param>
    public static bool IsStoredAsOnPc(string container, NifFieldDef field)
    {
        return (container, field.Name) is
            ("bhkWorldObjectCInfo", "Property") or
            ("bhkSimpleShapePhantom", "Transform") or
            ("bhkCompressedMeshShape", "User Data" or "Radius" or "Unknown Float 1" or "Scale") or
            ("bhkPackedNiTriStripsShape", "Radius" or "Scale") or
            ("bhkNiTriStripsShape", "Grow By");
    }

    /// <summary>
    ///     Whether the field closes a pair of 16-bit values that the file holds as one 32-bit value, the second one
    ///     first: Skyrim's animation type and entry points of a furniture position.
    /// </summary>
    /// <param name="container">The struct or block that declares the field.</param>
    /// <param name="field">The field.</param>
    public static bool EndsExchangedPair(string container, NifFieldDef field)
    {
        return container == FurniturePosition && field.Name == "Entry Properties";
    }

    /// <summary>Exchanges the two 16-bit values that end at a position.</summary>
    /// <param name="buffer">The file.</param>
    /// <param name="end">The position after the second value.</param>
    public static void ExchangePair(byte[] buffer, int end)
    {
        var pair = buffer.AsSpan(end - 4, 4);
        (pair[0], pair[1], pair[2], pair[3]) = (pair[2], pair[3], pair[0], pair[1]);
    }
}
