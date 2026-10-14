using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The stable identities of the Oblivion PSP world catalog, each derived from names in the pack, never from enumeration
///     order: <c>oblivion-psp/zone/rhalta_2</c> is the zone entry's catalog entry, its documents' frame and its scene's model
///     key; areas are groups named by the authoring path's area segment.
/// </summary>
/// <remarks>
///     The key is the pack entry's name lower-cased: no two entries of one pack share a name case-insensitively (measured
///     over the six dated builds), and entry names keep their case across builds where the zone directory in the authoring
///     path matches them case-insensitively on 281 of 281 zones.
/// </remarks>
internal static class OblivionPspWorldIds
{
    /// <summary>The prefix of zone entries, documents, frames and model keys.</summary>
    public const string ZonePrefix = "oblivion-psp/zone/";

    /// <summary>The one root group: the install's build.</summary>
    public const string BuildGroup = "oblivion-psp.build";

    /// <summary>The prefix of an area group, nested under <see cref="BuildGroup" />.</summary>
    public const string AreaGroupPrefix = "oblivion-psp.area/";

    /// <summary>The area key of a zone whose authoring path names no area.</summary>
    public const string NoAreaKey = "-";

    /// <summary>The identity of a zone.</summary>
    /// <param name="entryName">The zone's pack entry name (any case).</param>
    /// <returns>The identity.</returns>
    public static string Zone(string entryName)
    {
        return ZonePrefix + Key(entryName);
    }

    /// <summary>The lower-case key of an entry name, the part of the identity after the prefix.</summary>
    /// <param name="entryName">The entry name.</param>
    /// <returns>The key.</returns>
    public static string Key(string entryName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);
        return entryName.ToLowerInvariant();
    }

    /// <summary>The identity of an area group.</summary>
    /// <param name="area">The area as the authoring path spells it, or null for none.</param>
    /// <returns>The identity.</returns>
    public static string AreaGroup(string? area)
    {
        return AreaGroupPrefix + (string.IsNullOrWhiteSpace(area) ? NoAreaKey : area.ToLowerInvariant());
    }

    /// <summary>The key a model key names, or false for a key that is not a zone's identity.</summary>
    /// <param name="modelKey">A model key.</param>
    /// <param name="key">The lower-case entry name on success.</param>
    /// <returns>True for <c>oblivion-psp/zone/NAME</c>.</returns>
    public static bool TryParseZone(string modelKey, [NotNullWhen(true)] out string? key)
    {
        ArgumentNullException.ThrowIfNull(modelKey);
        key = null;
        if (!modelKey.StartsWith(ZonePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = modelKey[ZonePrefix.Length..];
        if (rest.Length == 0 || rest.Contains('/', StringComparison.Ordinal))
        {
            return false;
        }

        key = rest;
        return true;
    }
}
