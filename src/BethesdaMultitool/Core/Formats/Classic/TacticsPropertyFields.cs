using System.Globalization;
using BethesdaMultitool.Core.Formats.Tactics;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     A Fallout Tactics property bag as record fields (TAC-RECORDS-2): one field per property, in stored order, under
///     the property's own name, its value decoded by <see cref="TacticsPropertyValues" />. A property inside a nested
///     block or an embedded entity takes its container's key, <see cref="Separator" /> and its own name
///     (<c>Attributes / Stats / strength</c>, <c>Hand1 / EntPath</c>), so a field list (CLI <c>show</c>) reads as the
///     bag nests. The field's value:
///     <list type="bullet">
///         <item>a known type's value: a bool or the stored byte (a flag), a float, an int, a string;</item>
///         <item>an embedded entity: a <see cref="TacticsEntityReference" /> (its class), its properties after it;</item>
///         <item>a nested block: no field of its own, its properties after it; an empty block: nothing;</item>
///         <item>anything else: its code and bytes (a <see cref="TacticsRawPayload" />).</item>
///     </list>
///     A key met twice in one record takes " #2", " #3" (no retail bag repeats a name; measured 2026-11-30).
/// </summary>
internal static class TacticsPropertyFields
{
    /// <summary>What joins a container's key and a property name.</summary>
    public const string Separator = " / ";

    /// <summary>Appends <paramref name="properties" /> to <paramref name="fields" /> (see the type remarks).</summary>
    /// <param name="fields">The record's fields, in order.</param>
    /// <param name="properties">The bag's properties.</param>
    /// <param name="prefix">The container's key and <see cref="Separator" />, or empty for a bag's own properties.</param>
    /// <param name="depth">The level the properties sit at (0 for a bag's own).</param>
    public static void Append(
        IDictionary<string, object?> fields,
        IReadOnlyList<TacticsProperty> properties,
        string prefix = "",
        int depth = 0)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(prefix);
        foreach (var property in properties)
        {
            var key = UniqueKey(fields, prefix + property.Name);
            var value = TacticsPropertyValues.Decode(property, depth);
            switch (value.Kind)
            {
                case TacticsValueKind.Scalar:
                    fields[key] = value.Scalar;
                    break;
                case TacticsValueKind.Entity:
                    fields[key] = new TacticsEntityReference(value.Entity!.Kind);
                    Append(fields, value.Entity.Properties, key + Separator, depth + 1);
                    break;
                case TacticsValueKind.Block:
                    Append(fields, value.Children!, key + Separator, depth + 1);
                    break;
                case TacticsValueKind.Raw:
                    fields[key] = new TacticsRawPayload(property.Type, value.Raw.ToArray());
                    break;
                case TacticsValueKind.Empty:
                    break;
            }
        }
    }

    /// <summary>The container part of a field key (before its last <see cref="Separator" />), or empty for none.</summary>
    /// <param name="key">A field key.</param>
    /// <returns>The container's key.</returns>
    public static string ContainerOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var at = key.LastIndexOf(Separator, StringComparison.Ordinal);
        return at < 0 ? string.Empty : key[..at];
    }

    /// <summary>The property-name part of a field key (after its last <see cref="Separator" />).</summary>
    /// <param name="key">A field key.</param>
    /// <returns>The property's name.</returns>
    public static string NameOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var at = key.LastIndexOf(Separator, StringComparison.Ordinal);
        return at < 0 ? key : key[(at + Separator.Length)..];
    }

    private static string UniqueKey(IDictionary<string, object?> fields, string key)
    {
        if (!fields.ContainsKey(key))
        {
            return key;
        }

        for (var number = 2; ; number++)
        {
            var candidate = key + " #" + number.ToString(CultureInfo.InvariantCulture);
            if (!fields.ContainsKey(candidate))
            {
                return candidate;
            }
        }
    }
}
