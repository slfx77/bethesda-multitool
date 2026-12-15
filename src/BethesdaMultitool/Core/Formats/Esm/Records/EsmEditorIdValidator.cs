namespace BethesdaMultitool.Core.Formats.Esm.Records;

/// <summary>
///     Validates Editor ID strings extracted from Xbox 360 memory dumps.
///     Shared by <see cref="EsmEditorIdExtractor" />, <see cref="EditorIdLookupTables" />,
///     and <see cref="EsmMiscDetector" />.
/// </summary>
internal static class EsmEditorIdValidator
{
    /// <summary>
    ///     Validate an Editor ID string (alphanumeric + underscore, starts with letter or digit).
    /// </summary>
    internal static bool IsValidEditorId(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length < 2 || name.Length > 200)
        {
            return false;
        }

        if (!char.IsLetterOrDigit(name[0]))
        {
            return false;
        }

        // Require 100% valid characters (alphanumeric + underscore)
        foreach (var c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        // Reject repeated-pattern junk (e.g., "katSkatSkatS...")
        if (name.Length >= 8 && HasRepeatedPattern(name))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    ///     Whether a key of the game's own editor ID map is an editor ID. A key that leads to a form is one however
    ///     short it is: New Vegas names a faction "NCR", a creature "Rex", an item "Jet" and a topic "p". A key
    ///     without a readable form has only its text to go by.
    /// </summary>
    /// <param name="key">The map item's key.</param>
    /// <param name="leadsToForm">Whether the map item's value is a form with a valid header.</param>
    internal static bool IsMapKey(string key, bool leadsToForm)
    {
        return leadsToForm && key.Length is > 0 and < 4
            ? key.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_')
            : key.Length >= 4 && IsValidEditorId(key);
    }

    /// <summary>
    ///     Detect repeated substring patterns (e.g., "katSkatSkatS" repeats "katS").
    /// </summary>
    internal static bool HasRepeatedPattern(string s)
    {
        // Check for patterns of length 2-6 that repeat 3+ times
        for (var patLen = 2; patLen <= Math.Min(6, s.Length / 3); patLen++)
        {
            var pattern = s[..patLen];
            var repeatCount = 0;
            for (var i = 0; i + patLen <= s.Length; i += patLen)
            {
                if (s.AsSpan(i, patLen).SequenceEqual(pattern))
                {
                    repeatCount++;
                }
                else
                {
                    break;
                }
            }

            if (repeatCount >= 3)
            {
                return true;
            }
        }

        return false;
    }
}
