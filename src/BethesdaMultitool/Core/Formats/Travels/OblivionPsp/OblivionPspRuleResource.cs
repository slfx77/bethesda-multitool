namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>An Oblivion PSP <c>rwID_RULES</c> table as <see cref="OblivionPspRuleReader" /> read it (little-endian on disk).</summary>
internal sealed class OblivionPspRuleResource
{
    /// <summary>Holds a read rule table.</summary>
    /// <param name="container">The block container.</param>
    /// <param name="rules">The records, array order.</param>
    /// <param name="findings">The reader's findings, walking order.</param>
    /// <param name="headerFill">The type header's two unwritten bytes.</param>
    internal OblivionPspRuleResource(OblivionPspBlockResource container, IReadOnlyList<OblivionPspRule> rules,
        IReadOnlyList<OblivionPspFinding> findings, ReadOnlyMemory<byte> headerFill)
    {
        Container = container;
        Rules = rules;
        Findings = findings;
        HeaderFill = headerFill;
    }

    /// <summary>The block container.</summary>
    public OblivionPspBlockResource Container { get; }

    /// <summary>The records in array order.</summary>
    public IReadOnlyList<OblivionPspRule> Rules { get; }

    /// <summary>The reader's value findings (<see cref="OblivionPspNamedTextTable" />), walking order; the container's notes are in <see cref="OblivionPspBlockResource.Notes" />.</summary>
    public IReadOnlyList<OblivionPspFinding> Findings { get; }

    /// <summary>The type header's two unwritten bytes at block offset 2, as stored.</summary>
    public ReadOnlyMemory<byte> HeaderFill { get; }

    /// <summary>
    ///     Every record whose stored name hash equals <paramref name="hash" />, array order. Which one the program takes when
    ///     a name is held twice is not read (no retail rule table holds a name twice, Measured).
    /// </summary>
    /// <param name="hash">A stored name hash.</param>
    /// <returns>The array indexes; empty when none.</returns>
    public IReadOnlyList<int> IndexesWithNameHash(uint hash)
    {
        var indexes = new List<int>();
        for (var index = 0; index < Rules.Count; index++)
        {
            if (Rules[index].Name.StoredHash == hash)
            {
                indexes.Add(index);
            }
        }

        return indexes.AsReadOnly();
    }
}
