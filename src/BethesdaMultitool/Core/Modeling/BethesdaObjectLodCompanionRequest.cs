using System.Globalization;
using BethesdaMultitool.Core.WorldData.ObjectLod;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     Carries an authored Fallout 76 resource ID through the existing named-companion contract. This is a resolver
///     request, never an asset path: successful resolution returns the actual winning source occurrence.
/// </summary>
internal static class BethesdaObjectLodCompanionRequest
{
    /// <summary>The reserved prefix for resource-ID requests.</summary>
    public const string Prefix = "bmt-object-lod:";

    /// <summary>Formats all three stored unsigned fields without culture-dependent text.</summary>
    public static string Format(ObjectLodResourceId id)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{Prefix}{id.FileHash:X8}:{id.Extension:X8}:{id.DirectoryHash:X8}");
    }

    /// <summary>Reads exactly three eight-digit hexadecimal fields; malformed requests never become paths.</summary>
    public static bool TryParse(string name, out ObjectLodResourceId id)
    {
        id = default;
        if (name.Length != Prefix.Length + 26 || !name.StartsWith(Prefix, StringComparison.Ordinal) ||
            name[Prefix.Length + 8] != ':' || name[Prefix.Length + 17] != ':')
        {
            return false;
        }

        var fields = name.AsSpan(Prefix.Length);
        if (!uint.TryParse(fields[..8], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var file) ||
            !uint.TryParse(fields.Slice(9, 8), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                out var extension) ||
            !uint.TryParse(fields.Slice(18, 8), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                out var directory))
        {
            return false;
        }

        id = new ObjectLodResourceId(file, extension, directory);
        return true;
    }
}
