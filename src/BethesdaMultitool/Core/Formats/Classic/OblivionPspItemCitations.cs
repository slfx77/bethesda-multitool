namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The rules the sentences of one Oblivion PSP item, rule or icon record cite, each quoted once in its <c>Rules</c>
///     field in <see cref="OblivionPspItemRule" /> order (docs/formats/reference/oblivion-psp.md, the rule table).
/// </summary>
internal sealed class OblivionPspItemCitations
{
    private readonly SortedSet<OblivionPspItemRule> _used = [];
    private readonly OblivionPspItemProgram _program;

    /// <summary>Starts the citations of a record of the program <paramref name="program" />.</summary>
    /// <param name="program">The record's program.</param>
    public OblivionPspItemCitations(OblivionPspItemProgram program)
    {
        _program = program;
    }

    /// <summary>Whether any rule was cited.</summary>
    public bool Any => _used.Count > 0;

    /// <summary>Records a rule as cited and returns its id as a sentence cites it.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The id.</returns>
    /// <exception cref="InvalidOperationException">The rule table holds no row of the rule for the record's program.</exception>
    public string Cite(OblivionPspItemRule rule)
    {
        if (OblivionPspItemRules.MarkOf(rule, _program) is null)
        {
            throw new InvalidOperationException("The rule table holds no row of " + OblivionPspItemRules.Id(rule) +
                                                " for the program " + _program + ".");
        }

        _used.Add(rule);
        return OblivionPspItemRules.Id(rule);
    }

    /// <summary>The full quote of every cited rule, in rule order.</summary>
    /// <returns>The quotes.</returns>
    public string[] Lines()
    {
        return [.. _used.Select(OblivionPspItemRules.Quote)];
    }
}
