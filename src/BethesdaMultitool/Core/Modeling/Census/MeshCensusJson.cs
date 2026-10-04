using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     Reflection-free readers over the readers' native-state payloads (plan section 3: each row's
///     <see cref="SceneNativeState.PayloadJson" /> parsed as a <see cref="JsonNode" />). They follow the payload conventions every BMT reader
///     shares: integers are JSON integers, a float is the shortest round-trip decimal of its single (read back with
///     <see cref="TryGetSingle" />, exact) or, when not finite, its IEEE bits as <c>0x</c> hex text, and an array or
///     byte string over its inline bound is a summary object of <c>count</c>, <c>sha256</c> and <c>hashOf</c>.
/// </summary>
internal static class MeshCensusJson
{
    /// <summary>The payloads of every native row of one kind, in document order.</summary>
    /// <param name="document">The read's document.</param>
    /// <param name="kind">The row kind, for example <c>bmt.nif.block</c>.</param>
    /// <returns>The parsed payload objects.</returns>
    public static List<JsonObject> Rows(ModelDocument document, string kind)
    {
        ArgumentNullException.ThrowIfNull(document);
        var rows = new List<JsonObject>();
        foreach (var row in document.NativeStates)
        {
            if (string.Equals(row.Kind, kind, StringComparison.Ordinal) &&
                JsonNode.Parse(row.PayloadJson) is JsonObject payload)
            {
                rows.Add(payload);
            }
        }

        return rows;
    }

    /// <summary>The payload of the first native row of one kind, or null when the document has none.</summary>
    /// <param name="document">The read's document.</param>
    /// <param name="kind">The row kind.</param>
    /// <returns>The parsed payload, or null.</returns>
    public static JsonObject? FirstRow(ModelDocument document, string kind)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var row in document.NativeStates)
        {
            if (string.Equals(row.Kind, kind, StringComparison.Ordinal))
            {
                return JsonNode.Parse(row.PayloadJson) as JsonObject;
            }
        }

        return null;
    }

    /// <summary>True for a count-plus-digest summary object (an array or byte string over its inline bound).</summary>
    /// <param name="node">A payload value.</param>
    /// <returns>Whether the value was summarized.</returns>
    public static bool IsSummary(JsonNode? node)
    {
        return node is JsonObject value && value.ContainsKey("count") && value.ContainsKey("sha256") &&
               value.ContainsKey("hashOf");
    }

    /// <summary>A member of an object, distinguishing a JSON null (true, null) from a missing member (false).</summary>
    /// <param name="value">The object, or null.</param>
    /// <param name="name">The member name.</param>
    /// <param name="member">The member value.</param>
    /// <returns>Whether the member exists.</returns>
    public static bool TryGetMember(JsonNode? value, string name, out JsonNode? member)
    {
        member = null;
        return value is JsonObject json && json.TryGetPropertyValue(name, out member);
    }

    /// <summary>An integer value (a JSON integer, or a JSON boolean as 0 or 1).</summary>
    /// <param name="node">The value.</param>
    /// <param name="value">The integer.</param>
    /// <returns>Whether the value is an integer.</returns>
    public static bool TryGetInt64(JsonNode? node, out long value)
    {
        value = 0;
        if (node is not JsonValue json)
        {
            return false;
        }

        if (json.TryGetValue<long>(out value))
        {
            return true;
        }

        if (json.TryGetValue<bool>(out var flag))
        {
            value = flag ? 1 : 0;
            return true;
        }

        return false;
    }

    /// <summary>A single-precision value: a JSON number, or the <c>0x</c> hex IEEE bits of a non-finite one.</summary>
    /// <param name="node">The value.</param>
    /// <param name="value">The single, exactly as stored.</param>
    /// <returns>Whether the value is a float.</returns>
    public static bool TryGetSingle(JsonNode? node, out float value)
    {
        value = 0f;
        if (node is not JsonValue json)
        {
            return false;
        }

        if (json.TryGetValue<float>(out value))
        {
            return true;
        }

        if (json.TryGetValue<string>(out var text) && text is { Length: 10 } &&
            text.StartsWith("0x", StringComparison.Ordinal) &&
            uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var bits))
        {
            value = BitConverter.UInt32BitsToSingle(bits);
            return true;
        }

        return false;
    }

    /// <summary>A JSON boolean, or an integer read as non-zero.</summary>
    /// <param name="node">The value.</param>
    /// <param name="value">The boolean.</param>
    /// <returns>Whether the value is a boolean or an integer.</returns>
    public static bool TryGetBoolean(JsonNode? node, out bool value)
    {
        value = false;
        if (node is JsonValue json && json.TryGetValue<bool>(out value))
        {
            return true;
        }

        if (TryGetInt64(node, out var number))
        {
            value = number != 0;
            return true;
        }

        return false;
    }

    /// <summary>A JSON string.</summary>
    /// <param name="node">The value.</param>
    /// <param name="value">The text.</param>
    /// <returns>Whether the value is a string.</returns>
    public static bool TryGetString(JsonNode? node, out string? value)
    {
        value = null;
        return node is JsonValue json && json.TryGetValue(out value);
    }

    /// <summary>The integer member of an object, or null when it is missing or not an integer.</summary>
    /// <param name="value">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The integer, or null.</returns>
    public static long? Int64(JsonNode? value, string name)
    {
        return TryGetMember(value, name, out var member) && TryGetInt64(member, out var number) ? number : null;
    }

    /// <summary>The string member of an object, or null.</summary>
    /// <param name="value">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The text, or null.</returns>
    public static string? String(JsonNode? value, string name)
    {
        return TryGetMember(value, name, out var member) && TryGetString(member, out var text) ? text : null;
    }

    /// <summary>The boolean member of an object, or null.</summary>
    /// <param name="value">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The boolean, or null.</returns>
    public static bool? Boolean(JsonNode? value, string name)
    {
        return TryGetMember(value, name, out var member) && TryGetBoolean(member, out var flag) ? flag : null;
    }
}
