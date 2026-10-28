using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The stable identities of the Oblivion PSP world catalog, each derived from names in the pack, never from enumeration
///     order: <c>oblivion-psp/zone/rhalta_2</c> is the zone entry's catalog entry, its documents' frame and the model key of
///     the whole-zone document; areas are groups named by the authoring path's area segment.
/// </summary>
/// <remarks>
///     <para>
///         The key is the pack entry's name lower-cased: no two entries of one pack share a name case-insensitively
///         (measured over the six dated builds), and entry names keep their case across builds where the zone directory in
///         the authoring path matches them case-insensitively on 281 of 281 zones.
///     </para>
///     <para>
///         <b>Model keys</b> (psp-map-and-picking). The bare zone key (<see cref="Zone" />) names the WHOLE-zone document
///         (the render world, every placement at E and the sky domes: <c>OblivionPspWorldModelBuilder.Build</c>), which the
///         export lane, tools and tests read; the viewer's scene never asks for it. The scene's instances name the zone's
///         parts (<see cref="TryParsePart" />): <see cref="World" /> (the render world and the sky domes),
///         <see cref="Entity" /> (one lit placement's own document) and <see cref="Model" /> (the document every unlit
///         placement of one resource shares, by hidden state and ceiling membership). <see cref="TryParseZone" /> refuses
///         every part key (a '/' after the zone key), so a part key never reads as a zone key.
///     </para>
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

    /// <summary>The part segment of a zone's render world and sky domes.</summary>
    public const string WorldPart = "world";

    /// <summary>The part segment of one lit placement's own document, followed by the entity ordinal.</summary>
    public const string EntityPart = "entity";

    /// <summary>The part segment of a shared unlit placement document, followed by the resource GUID ("N" format).</summary>
    public const string ModelPart = "model";

    /// <summary>The suffix of a shared document whose placements the game hides at load.</summary>
    public const string HiddenSuffix = "hidden";

    /// <summary>The suffix of a shared document whose placements enclose the zone (the ceilings layer set).</summary>
    public const string CeilingSuffix = "ceiling";

    /// <summary>The identity of a zone.</summary>
    /// <param name="entryName">The zone's pack entry name (any case).</param>
    /// <returns>The identity.</returns>
    public static string Zone(string entryName)
    {
        return ZonePrefix + Key(entryName);
    }

    /// <summary>The model key of a zone's render world and sky domes: <c>oblivion-psp/zone/KEY/world</c>.</summary>
    /// <param name="entryName">The zone's pack entry name (any case).</param>
    /// <returns>The model key.</returns>
    public static string World(string entryName)
    {
        return Zone(entryName) + "/" + WorldPart;
    }

    /// <summary>The model key of one placement's own document: <c>oblivion-psp/zone/KEY/entity/ORDINAL</c>.</summary>
    /// <param name="entryName">The zone's pack entry name (any case).</param>
    /// <param name="ordinal">The placement's entity ordinal.</param>
    /// <returns>The model key.</returns>
    public static string Entity(string entryName, int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return Zone(entryName) + "/" + EntityPart + "/" + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The model key of the document the unlit placements of one resource share:
    ///     <c>oblivion-psp/zone/KEY/model/GUID[/hidden][/ceiling]</c>, the GUID in lower-case "N" format.
    /// </summary>
    /// <param name="entryName">The zone's pack entry name (any case).</param>
    /// <param name="resource">The model resource's GUID.</param>
    /// <param name="hidden">Whether the game hides the placements at load.</param>
    /// <param name="ceiling">Whether the placements enclose the zone (the ceilings layer set).</param>
    /// <returns>The model key.</returns>
    public static string Model(string entryName, Guid resource, bool hidden, bool ceiling)
    {
        return Zone(entryName) + "/" + ModelPart + "/" + resource.ToString("N", CultureInfo.InvariantCulture) +
               (hidden ? "/" + HiddenSuffix : string.Empty) + (ceiling ? "/" + CeilingSuffix : string.Empty);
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

    /// <summary>
    ///     The zone key a part's model key names (<see cref="World" />, <see cref="Entity" />, <see cref="Model" />), or
    ///     false for any other key, the bare zone key included.
    /// </summary>
    /// <param name="modelKey">A model key.</param>
    /// <param name="zoneKey">The lower-case entry name on success (the segment before the first '/').</param>
    /// <returns>True for exactly the three part shapes.</returns>
    public static bool TryParsePart(string modelKey, [NotNullWhen(true)] out string? zoneKey)
    {
        ArgumentNullException.ThrowIfNull(modelKey);
        zoneKey = null;
        if (!modelKey.StartsWith(ZonePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var segments = modelKey[ZonePrefix.Length..].Split('/');
        if (segments.Length < 2 || segments[0].Length == 0)
        {
            return false;
        }

        var valid = segments[1] switch
        {
            WorldPart => segments.Length == 2,
            EntityPart => segments.Length == 3 && IsOrdinal(segments[2]),
            ModelPart => segments.Length is >= 3 and <= 5 && IsGuid(segments[2]) && Suffixes(segments.AsSpan(3)),
            _ => false
        };
        if (!valid)
        {
            return false;
        }

        zoneKey = segments[0];
        return true;
    }

    /// <summary>A non-negative int in invariant digits, without a sign or a leading zero.</summary>
    private static bool IsOrdinal(string text)
    {
        return text.Length > 0 && (text.Length == 1 || text[0] != '0') && text.All(char.IsAsciiDigit) &&
               int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _);
    }

    /// <summary>Thirty-two lower-case hexadecimal digits (a GUID in "N" format).</summary>
    private static bool IsGuid(string text)
    {
        return text.Length == 32 && text.All(static c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');
    }

    /// <summary>Zero, one or both suffixes, hidden before ceiling.</summary>
    private static bool Suffixes(ReadOnlySpan<string> suffixes)
    {
        return suffixes.Length switch
        {
            0 => true,
            1 => suffixes[0] is HiddenSuffix or CeilingSuffix,
            _ => suffixes[0] == HiddenSuffix && suffixes[1] == CeilingSuffix
        };
    }
}
