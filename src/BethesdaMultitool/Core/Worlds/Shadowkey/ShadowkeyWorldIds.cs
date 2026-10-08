using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     The stable identities of the Shadowkey world catalog, each derived from the zone's file stem, never from enumeration
///     order: <c>shadowkey/zone/azra</c> is the zone's entry, its document, its frame and its model key.
/// </summary>
/// <remarks>
///     The stem is lower-cased, as <c>ShadowkeyRecordSource</c>'s name hash normalizes it: the zone files of one zone share
///     one stem whatever case the install spells it in (retail ships every file name in lower case, while the <c>.zmp</c>
///     headers spell four zones in mixed case, <c>Crypt3</c>, <c>GhstPass</c>, <c>GlacierCrawl</c> and <c>LothCav</c>).
/// </remarks>
internal static class ShadowkeyWorldIds
{
    /// <summary>The prefix of zone entries, documents, frames and model keys.</summary>
    public const string ZonePrefix = "shadowkey/zone/";

    /// <summary>The one root group: every zone.</summary>
    public const string ZonesGroup = "shadowkey.zones";

    /// <summary>The identity of a zone.</summary>
    /// <param name="stem">The zone's file stem (any case).</param>
    /// <returns>The identity.</returns>
    public static string Zone(string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        return ZonePrefix + Key(stem);
    }

    /// <summary>The lower-case key of a stem, the part of the identity after the prefix.</summary>
    /// <param name="stem">The stem.</param>
    /// <returns>The key.</returns>
    public static string Key(string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        return stem.ToLowerInvariant();
    }

    /// <summary>The key a model key names, or false for a key that is not a zone's identity.</summary>
    /// <param name="modelKey">A model key.</param>
    /// <param name="key">The lower-case stem on success.</param>
    /// <returns>True for <c>shadowkey/zone/STEM</c>.</returns>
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
