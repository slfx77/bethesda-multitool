namespace BethesdaMultitool.Core.Formats.Nif;

/// <summary>
///     The triangle data blocks that hold another type's fields: Oblivion's Xbox 360 disc keeps 89 grasses, ferns and
///     flowers in an NiTriShapeDynamicData or an NiTriStripsDynamicData, the ordinary block and one more number.
/// </summary>
internal static class NifTriangleDataTypes
{
    /// <summary>The type whose fields a block holds, or the type itself.</summary>
    /// <param name="type">A block's type.</param>
    public static string FieldType(string type)
    {
        return type switch
        {
            "NiTriShapeDynamicData" => "NiTriShapeData",
            "NiTriStripsDynamicData" => "NiTriStripsData",
            _ => type
        };
    }
}
