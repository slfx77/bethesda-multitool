namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Reads the payload of an Oblivion PSP <c>rwID_RULES</c> resource (type word 0x1104; every number LITTLE-endian, as on
///     the PSP, unlike the big-endian J2ME titles of the same family) into its 40-byte records, strictly, through the walker
///     the icon reader shares (<see cref="OblivionPspNamedTextTable" />: its refusals and findings). A name hash held twice
///     is a C14 value finding (Measured: every rule name occurs once per table in the five builds).
/// </summary>
internal static class OblivionPspRuleReader
{
    /// <summary>Reads a rule table.</summary>
    /// <param name="payload">Exactly the wrapper's payload (<see cref="OblivionPspBlockPayload.Payload" />).</param>
    /// <param name="error">Why the table is refused, or null.</param>
    /// <returns>The table, or null.</returns>
    public static OblivionPspRuleResource? TryRead(ReadOnlyMemory<byte> payload, out string? error)
    {
        var table = OblivionPspNamedTextTable.TryRead(payload, OblivionPspNamedTextLayout.RulesTypeWord, "rule", "text",
            false, out error);
        if (table is null)
        {
            return null;
        }

        var rules = table.Entries
            .Select(static entry => new OblivionPspRule(entry.Index, entry.BlockOffset, entry.Name, entry.Text))
            .ToList();
        return new OblivionPspRuleResource(table.Container, rules.AsReadOnly(), table.Findings, table.HeaderFill);
    }
}
