namespace EsmSchemaGen.Pascal;

/// <summary>
///     Top-level Pascal constants the Starfield definitions use as builder arguments (SF-SCHEMA forms P3 and P10):
///     named signature arrays (<c>sigBaseObjects : TwbSignatures = ['NULL', 'ACTI', ...];</c>, SF1.pas:48), which a
///     FormID's target list may name or extend with <c>+</c>, and string constants (<c>csPropertyCount = 'Property
///     Count';</c>, SF1.pas:2832), which name the sibling a count path refers to. Collected by the extended file walker;
///     names compare ignoring case, as Pascal identifiers do.
/// </summary>
public sealed class PascalConstTable
{
    private readonly Dictionary<string, IReadOnlyList<WbValue>> _signatureArrays =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, string> _strings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The named signature arrays, by name.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<WbValue>> SignatureArrays => _signatureArrays;

    /// <summary>The string constants, by name.</summary>
    public IReadOnlyDictionary<string, string> Strings => _strings;

    /// <summary>Records (or replaces) a named signature array.</summary>
    public void AddSignatureArray(string name, IReadOnlyList<WbValue> items)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(items);
        _signatureArrays[name] = items;
    }

    /// <summary>Records (or replaces) a string constant.</summary>
    public void AddString(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        _strings[name] = value;
    }

    /// <summary>The value of a string constant, or null when the name is not one.</summary>
    public string? StringOrNull(string name)
    {
        return _strings.TryGetValue(name, out var value) ? value : null;
    }
}
