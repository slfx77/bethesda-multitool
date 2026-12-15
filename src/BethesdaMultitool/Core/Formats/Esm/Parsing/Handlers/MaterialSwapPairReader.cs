using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     Collects the substitutions of a material swap record from its fields in stored order, as
///     <c>BGSMaterialSwap::Load</c> reads them: BNAM starts a pair, SNAM names its replacement, CNAM its palette row.
/// </summary>
internal sealed class MaterialSwapPairReader
{
    private readonly List<MaterialSwapPair> _pairs = [];

    /// <summary>The pairs read so far.</summary>
    internal IReadOnlyList<MaterialSwapPair> Pairs => _pairs;

    /// <summary>The replacements and palette rows by original path; a later pair replaces an earlier one.</summary>
    internal (Dictionary<string, string> Replacements, Dictionary<string, float> ColorIndices) ToDictionaries()
    {
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        var colors = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var pair in _pairs.Where(static pair => pair.Original.Length > 0))
        {
            replacements.Remove(pair.Original);
            colors.Remove(pair.Original);
            if (pair.Replacement is { } replacement)
            {
                replacements.Add(pair.Original, replacement);
            }

            if (pair.ColorRemappingIndex is { } index)
            {
                colors.Add(pair.Original, index);
            }
        }

        return (replacements, colors);
    }

    /// <summary>Reads one field; fields that hold no substitution are passed over.</summary>
    internal void Add(string signature, ReadOnlySpan<byte> data, bool bigEndian)
    {
        if (signature == "BNAM")
        {
            var original = EsmStringUtils.ReadNullTermString(data);
            _pairs.Add(new MaterialSwapPair(
                string.IsNullOrEmpty(original) ? "" : MaterialSwapRecord.NormalizeMaterialPath(original), null));
            return;
        }

        if (_pairs.Count == 0)
        {
            return;
        }

        if (signature == "SNAM" && EsmStringUtils.ReadNullTermString(data) is { Length: > 0 } replacement)
        {
            _pairs[^1] = _pairs[^1] with { Replacement = MaterialSwapRecord.NormalizeMaterialPath(replacement) };
        }
        else if (signature == "CNAM" && data.Length == 4 &&
                 BinaryUtils.ReadFloat(data, 0, bigEndian) is var index && float.IsFinite(index) && index < float.MaxValue)
        {
            _pairs[^1] = _pairs[^1] with { ColorRemappingIndex = index };
        }
    }
}
