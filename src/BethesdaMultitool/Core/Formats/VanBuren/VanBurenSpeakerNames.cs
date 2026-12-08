namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     Speaker names as the Dialogue view shows them. resource.rht stores 34 of its 36 conversation names with a number
///     in front (<c>07 Radian</c>, <c>10 Sheriff</c>, <c>00_Testocles</c>), and the game's English.stf has no numbered form
///     of them, so the view shows <c>Radian</c> and <c>Sheriff</c> (owner, review update 141). Where two speakers would
///     then read the same, both keep their stored names. Editor ids, the conversation's own quest node and the Records
///     view keep the stored names.
/// </summary>
internal static class VanBurenSpeakerNames
{
    /// <summary>The name without its leading number and the spaces or underscores after it.</summary>
    /// <param name="stored">The stored name.</param>
    /// <returns>The name from its first other character, or <paramref name="stored" /> when it has no such number.</returns>
    internal static string WithoutNumber(string stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var digits = 0;
        while (digits < stored.Length && char.IsAsciiDigit(stored[digits]))
        {
            digits++;
        }

        var rest = digits;
        while (rest < stored.Length && stored[rest] is ' ' or '_')
        {
            rest++;
        }

        return digits > 0 && rest > digits && rest < stored.Length ? stored[rest..] : stored;
    }

    /// <summary>Replaces each speaker's shown name by its name without the number, where no other speaker would share it.</summary>
    /// <param name="speakers">The speakers' view ids.</param>
    /// <param name="displayNames">The shown names by view id; changed in place.</param>
    internal static void DropStoredNumbers(IEnumerable<uint> speakers, Dictionary<uint, string> displayNames)
    {
        ArgumentNullException.ThrowIfNull(speakers);
        ArgumentNullException.ThrowIfNull(displayNames);
        var shown = new Dictionary<uint, string>();
        foreach (var speaker in speakers)
        {
            if (displayNames.TryGetValue(speaker, out var stored))
            {
                shown[speaker] = WithoutNumber(stored);
            }
        }

        var counts = shown.Values
            .GroupBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.OrdinalIgnoreCase);
        foreach (var (speaker, name) in shown)
        {
            if (counts[name] == 1)
            {
                displayNames[speaker] = name;
            }
        }
    }
}
