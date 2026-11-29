namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The rules the sentences of one Oblivion PSP conversation or quest record cite, each quoted once in its <c>Rules</c>
///     field (docs/formats/reference/oblivion-psp.md, the rule table). A sentence about the game is never printed for a
///     build and layout the rule was not read for: <see cref="Cite(OblivionPspTalkRule)" /> throws then.
/// </summary>
/// <param name="reading">The record's reading.</param>
internal sealed class OblivionPspTalkRuleSet(OblivionPspTalkReading reading)
{
    private readonly SortedSet<OblivionPspTalkRule> _used = [];

    /// <summary>Whether any rule was cited.</summary>
    public bool Any => _used.Count > 0;

    /// <summary>Records a rule as cited and returns its id (<c>conversation rule N</c>).</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The id.</returns>
    /// <exception cref="InvalidOperationException">The reading does not read the rule.</exception>
    public string Cite(OblivionPspTalkRule rule)
    {
        if (!reading.Reads(rule))
        {
            throw new InvalidOperationException(OblivionPspTalkRules.Id(rule) + " was not read for the build " +
                                                (reading.Label ?? "(none)") + " and this layout.");
        }

        _used.Add(rule);
        return OblivionPspTalkRules.Id(rule);
    }

    /// <summary>Records two rules and returns <c>conversation rules N and M</c>.</summary>
    /// <param name="first">The first rule.</param>
    /// <param name="second">The second rule.</param>
    /// <returns>The ids.</returns>
    /// <exception cref="InvalidOperationException">The reading does not read one of them.</exception>
    public string Cite(OblivionPspTalkRule first, OblivionPspTalkRule second)
    {
        Cite(first);
        Cite(second);
        return "conversation rules " + ((int)first).ToString(System.Globalization.CultureInfo.InvariantCulture) +
               " and " + ((int)second).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The quote of every cited rule, in rule order.</summary>
    /// <returns>The lines.</returns>
    public string[] Lines()
    {
        var lines = new string[_used.Count];
        var index = 0;
        foreach (var rule in _used)
        {
            lines[index++] = OblivionPspTalkRules.Quote(rule, reading.Program);
        }

        return lines;
    }
}
