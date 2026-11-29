using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Which program reading an Oblivion PSP conversation or quest record may use: the program the build label names, and
///     whether the record's layout family is the one that program's offsets belong to (docs/formats/reference/oblivion-psp.md,
///     the rule table). A rule sentence is printed only where both hold. The resources are little-endian.
/// </summary>
/// <param name="Program">The program the label names.</param>
/// <param name="Matches">Whether the program was read and the record's family is that program's.</param>
/// <param name="Label">The build label, or null.</param>
internal readonly record struct OblivionPspTalkReading(OblivionPspTalkProgram Program, bool Matches, string? Label)
{
    /// <summary>The label of 2007-1-11, a build nobody read whose conversations and quests have the 2007-1-31 layout.</summary>
    public const string January11Label = "2007-1-11";

    /// <summary>The label of 2007-2-1, a build nobody read whose conversations and quests have the 2007-1-31 layout.</summary>
    public const string February1Label = "2007-2-1";

    /// <summary>The words for a use that was not read: for this build, or for this layout of a read build.</summary>
    public string NotRead => Program != OblivionPspTalkProgram.None && !Matches
        ? "not read for this layout"
        : "not read for this build";

    /// <summary>The reading of a conversation record.</summary>
    /// <param name="label">The build label, or null.</param>
    /// <param name="family">The record's family.</param>
    /// <returns>The reading.</returns>
    public static OblivionPspTalkReading ForConversations(string? label, OblivionPspConversationFamily family)
    {
        var program = OblivionPspTalkRules.ProgramOf(label);
        var matches = program != OblivionPspTalkProgram.None &&
                      OblivionPspTalkRules.ConversationFamilyOf(program) == family;
        return new OblivionPspTalkReading(program, matches, label);
    }

    /// <summary>The reading of a quest record.</summary>
    /// <param name="label">The build label, or null.</param>
    /// <param name="family">The record's family.</param>
    /// <returns>The reading.</returns>
    public static OblivionPspTalkReading ForQuests(string? label, OblivionPspQuestFamily family)
    {
        var program = OblivionPspTalkRules.ProgramOf(label);
        var matches = program != OblivionPspTalkProgram.None && OblivionPspTalkRules.QuestFamilyOf(program) == family;
        return new OblivionPspTalkReading(program, matches, label);
    }

    /// <summary>Whether a sentence of this rule may be printed: the family matches and the rule was read for the program.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>True when it may.</returns>
    public bool Reads(OblivionPspTalkRule rule)
    {
        return Matches && OblivionPspTalkRules.MarkOf(rule, Program) is not null;
    }

    /// <summary>Whether this is 2007-1-11 or 2007-2-1 and the record has the 2007-1-31 layout (the third HowToRead sentence).</summary>
    /// <param name="sharesTheJanuaryLayout">Whether the record's family is the 2007-1-31 program's.</param>
    /// <returns>True for that case.</returns>
    public bool IsUnreadLaterBuild(bool sharesTheJanuaryLayout)
    {
        return sharesTheJanuaryLayout && (string.Equals(Label, January11Label, StringComparison.Ordinal) ||
                                          string.Equals(Label, February1Label, StringComparison.Ordinal));
    }
}
