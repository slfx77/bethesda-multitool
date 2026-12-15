using System.Text;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

/// <summary>
///     The substitutions of one material swap record, looked up as Fallout 4 does it (1.10.155,
///     <c>BGSMaterialSwap::GetSwapMaterial</c> and <c>WildCard::Match</c>): the exact name first, then every pair
///     whose original holds a wildcard. A later pair with the same original replaces an earlier one.
/// </summary>
/// <remarks>
///     When two wildcards match one name, the game takes the first in the order of its hash table; this table takes the
///     first in the record. Paths are lower case with the <c>materials\</c> prefix
///     (<see cref="MaterialSwapRecord.NormalizeMaterialPath" />).
/// </remarks>
public sealed class MaterialSwapTable : IReflectedEsmModel
{
    private readonly Dictionary<string, MaterialSwapPair> _byOriginal = new(StringComparer.Ordinal);
    private readonly List<MaterialSwapPair> _wildcards = [];
    private MaterialSwapTable? _below;

    private MaterialSwapTable(IEnumerable<MaterialSwapPair> pairs)
    {
        foreach (var pair in pairs)
        {
            _byOriginal[pair.Original] = pair;
        }

        Pairs = _byOriginal.Values.ToArray();
        _wildcards.AddRange(Pairs.Where(static pair => pair.Original.AsSpan().ContainsAny('*', '?')));
    }

    /// <summary>The pairs in effect, in the order of the record.</summary>
    public IReadOnlyList<MaterialSwapPair> Pairs { get; }

    /// <summary>Builds the table, or returns null when no pair changes anything.</summary>
    public static MaterialSwapTable? Create(IEnumerable<MaterialSwapPair> pairs)
    {
        var table = new MaterialSwapTable(pairs.Where(static pair => pair.Original.Length > 0));
        return table.Pairs.Any(static pair => pair.Replacement is not null || pair.ColorRemappingIndex is not null)
            ? table
            : null;
    }

    /// <summary>
    ///     The same substitutions laid over those of another record, as an armor's own set lies over its clothes model
    ///     (<c>BGSModelMaterialSwap::SwapMaterials</c>). Both look at the name the model stores, so the last one wins.
    /// </summary>
    /// <param name="below">The table applied before this one, if any.</param>
    /// <returns>A table that answers with this record first; <see cref="Pairs" /> stay those of this record.</returns>
    public MaterialSwapTable Over(MaterialSwapTable? below)
    {
        return below is null ? this : new MaterialSwapTable(Pairs) { _below = _below?.Over(below) ?? below };
    }

    /// <summary>The material that takes the place of <paramref name="material" /> (a normalized path), if any.</summary>
    public string? Replace(string material)
    {
        return ReplaceHere(material) ?? _below?.Replace(material);
    }

    private string? ReplaceHere(string material)
    {
        if (_byOriginal.TryGetValue(material, out var exact))
        {
            return exact.Replacement == material ? null : exact.Replacement;
        }

        foreach (var pair in _wildcards)
        {
            if (pair.Replacement is { } target && Matches(material, pair.Original) &&
                Substitute(material, pair.Original, target) is { } replaced)
            {
                return replaced == material ? null : replaced;
            }
        }

        return null;
    }

    /// <summary>The palette row the record stores for <paramref name="material" />; the game reads it by exact name only.</summary>
    public float? ColorRemappingIndex(string material)
    {
        return _byOriginal.TryGetValue(material, out var pair) && pair.ColorRemappingIndex is { } row
            ? row
            : _below?.ColorRemappingIndex(material);
    }

    /// <summary>Whether a name fits a pattern: <c>*</c> stands for any run of characters, <c>?</c> for one.</summary>
    private static bool Matches(ReadOnlySpan<char> name, ReadOnlySpan<char> pattern)
    {
        var star = -1;
        var resume = 0;
        var n = 0;
        var p = 0;
        while (n < name.Length)
        {
            if (p < pattern.Length && (pattern[p] == '?' || (pattern[p] != '*' && pattern[p] == name[n])))
            {
                n++;
                p++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++;
                resume = n;
            }
            else if (star >= 0)
            {
                p = star + 1;
                n = ++resume;
            }
            else
            {
                return false;
            }
        }

        return pattern[p..].Trim('*').IsEmpty;
    }

    /// <summary>
    ///     Puts what each <c>*</c> of the original matched at the same place of the replacement. Null when the name does
    ///     not split at the first occurrence of each piece, which leaves it to the next pair.
    /// </summary>
    private static string? Substitute(string name, string original, string replacement)
    {
        if (!replacement.Contains('*'))
        {
            return replacement;
        }

        var from = Split(original);
        var to = Split(replacement);
        var result = new StringBuilder();
        var rest = name.AsSpan();
        for (var index = 0; index < from.Count; index++)
        {
            if (from[index] is { } piece)
            {
                if (!rest.StartsWith(piece, StringComparison.Ordinal))
                {
                    return null;
                }

                result.Append(index < to.Count ? to[index] : null);
                rest = rest[piece.Length..];
                continue;
            }

            var end = index + 1 < from.Count ? rest.IndexOf(from[index + 1], StringComparison.Ordinal) : rest.Length;
            if (end < 0)
            {
                return null;
            }

            result.Append(rest[..end]);
            rest = rest[end..];
        }

        if (to.Count == from.Count + 1)
        {
            result.Append(to[^1]);
        }

        return result.ToString();
    }

    /// <summary>Splits a path at its stars; null stands for a star, and neighboring stars count as one.</summary>
    private static List<string?> Split(string path)
    {
        var pieces = new List<string?>();
        foreach (var piece in path.Split('*'))
        {
            if (pieces.Count > 0 ? pieces[^1] is not null : piece.Length == 0)
            {
                pieces.Add(null);
            }

            if (piece.Length > 0)
            {
                pieces.Add(piece);
            }
        }

        return pieces;
    }
}
