using System.Text.Json.Nodes;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     Typed accessors over a <c>bmt.nif.block</c> row's <c>fields</c> object and the structs nested in it (plan section
///     3): every decoded field under its nif.xml name, integers (enums, bitfields and <c>bool</c> included) as JSON
///     integers, a float as its exact single (or its hex bits when not finite), a <c>Ref</c> as its block index (-1 for
///     none), a <c>string</c> as <c>{"index", "text"}</c> (null for none) and a SizedString as <c>{"text"}</c>, a struct as
///     an object in file order, and an array over 64 elements (a string over 1024 bytes) as a count-plus-digest summary.
///     A value the summary hides is reported as undecidable, never guessed.
/// </summary>
internal static class NifCensusBlockFields
{
    /// <summary>The integer field, or null when it is missing or not an integer.</summary>
    /// <param name="value">The fields object or a nested struct.</param>
    /// <param name="name">The nif.xml field name.</param>
    /// <returns>The integer, or null.</returns>
    public static long? Int(JsonNode? value, string name)
    {
        return MeshCensusJson.Int64(value, name);
    }

    /// <summary>The float field, or null when it is missing or not a float.</summary>
    /// <param name="value">The fields object or a nested struct.</param>
    /// <param name="name">The nif.xml field name.</param>
    /// <returns>The single, exactly as stored, or null.</returns>
    public static float? Float(JsonNode? value, string name)
    {
        return MeshCensusJson.TryGetMember(value, name, out var member) &&
               MeshCensusJson.TryGetSingle(member, out var single)
            ? single
            : null;
    }

    /// <summary>The nested struct field, or null when it is missing or not an object.</summary>
    /// <param name="value">The fields object or a nested struct.</param>
    /// <param name="name">The nif.xml field name.</param>
    /// <returns>The struct's fields, or null.</returns>
    public static JsonObject? Struct(JsonNode? value, string name)
    {
        return MeshCensusJson.TryGetMember(value, name, out var member) && member is JsonObject json &&
               !MeshCensusJson.IsSummary(json)
            ? json
            : null;
    }

    /// <summary>An array field: inline items, or summarized (count plus digest).</summary>
    /// <param name="value">The fields object or a nested struct.</param>
    /// <param name="name">The nif.xml field name.</param>
    /// <param name="items">The inline items, or null.</param>
    /// <param name="summarized">True when the array was summarized, so its items cannot be read.</param>
    /// <returns>True when the field is present (inline or summarized).</returns>
    public static bool TryArray(JsonNode? value, string name, out JsonArray? items, out bool summarized)
    {
        items = null;
        summarized = false;
        if (!MeshCensusJson.TryGetMember(value, name, out var member))
        {
            return false;
        }

        if (member is JsonArray array)
        {
            items = array;
            return true;
        }

        summarized = MeshCensusJson.IsSummary(member);
        return summarized;
    }

    /// <summary>
    ///     A NIF string or SizedString field's text: null for a none string, the Latin-1 text otherwise. False when the
    ///     text cannot be read (an unresolved string index, a string over 1024 bytes summarized, a missing field).
    /// </summary>
    /// <param name="value">The fields object or a nested struct.</param>
    /// <param name="name">The nif.xml field name.</param>
    /// <param name="text">The text, or null for none.</param>
    /// <returns>Whether the text is known.</returns>
    public static bool TryText(JsonNode? value, string name, out string? text)
    {
        text = null;
        return MeshCensusJson.TryGetMember(value, name, out var member) && TryTextValue(member, out text);
    }

    /// <summary>The text of a string value already selected (see <see cref="TryText" />).</summary>
    /// <param name="member">The value: null (none), <c>{"index", "text"}</c> or <c>{"text"}</c>.</param>
    /// <param name="text">The text, or null for none.</param>
    /// <returns>Whether the text is known.</returns>
    public static bool TryTextValue(JsonNode? member, out string? text)
    {
        text = null;
        if (member is null)
        {
            return true;
        }

        if (member is not JsonObject json || MeshCensusJson.IsSummary(json) || json.ContainsKey("summary") ||
            !json.TryGetPropertyValue("text", out var inner) || inner is null)
        {
            return false;
        }

        return MeshCensusJson.TryGetString(inner, out text);
    }
}
