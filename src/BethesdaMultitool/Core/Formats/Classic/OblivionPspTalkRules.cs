using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The rule table of the Oblivion PSP conversation and quest program reading (docs/formats/reference/oblivion-psp.md,
///     the rule table): per rule and program the mark, "read by both readers" or "read by one reader", or none where the
///     rule was not read for that program; the builds each rule was read for; and the rule's sentence for each program it
///     was read for. The resources these rules are about are little-endian.
/// </summary>
/// <remarks>
///     2007-1-11 and 2007-2-1 were read by nobody, for every rule; the 2006-6-9 pack holds no conversation or quest
///     resource. A record quotes a rule only through <see cref="Quote" />, which refuses a rule with no mark for the
///     program.
/// </remarks>
internal static class OblivionPspTalkRules
{
    /// <summary>The mark of a rule both readers read for a program.</summary>
    public const string BothReaders = "read by both readers";

    /// <summary>The mark of a rule, or a part of one, that one reader read for a program.</summary>
    public const string OneReader = "read by one reader";

    /// <summary>The label of the 2006-11-21 build.</summary>
    public const string November21Label = "2006-11-21";

    /// <summary>The label of the 2007-1-31 build.</summary>
    public const string January31Label = "2007-1-31";

    /// <summary>The label of the 2007-4-27 build.</summary>
    public const string April27Label = "2007-4-27";

    /// <summary>The program a build label names (ordinal): one of the three read programs, else <see cref="OblivionPspTalkProgram.None" />.</summary>
    /// <param name="buildLabel">The build label of the pack (the persistent stream table's), or null.</param>
    /// <returns>The program.</returns>
    public static OblivionPspTalkProgram ProgramOf(string? buildLabel)
    {
        return buildLabel switch
        {
            November21Label => OblivionPspTalkProgram.November21,
            January31Label => OblivionPspTalkProgram.January31,
            April27Label => OblivionPspTalkProgram.April27,
            _ => OblivionPspTalkProgram.None
        };
    }

    /// <summary>The build label of a read program.</summary>
    /// <param name="program">A read program.</param>
    /// <returns>Its label.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The program is <see cref="OblivionPspTalkProgram.None" />.</exception>
    public static string LabelOf(OblivionPspTalkProgram program)
    {
        return program switch
        {
            OblivionPspTalkProgram.November21 => November21Label,
            OblivionPspTalkProgram.January31 => January31Label,
            OblivionPspTalkProgram.April27 => April27Label,
            _ => throw new ArgumentOutOfRangeException(nameof(program), program, "No program was read for this label.")
        };
    }

    /// <summary>The conversation family whose offsets the program's reading belongs to, or null.</summary>
    /// <param name="program">The program.</param>
    /// <returns>The family.</returns>
    public static OblivionPspConversationFamily? ConversationFamilyOf(OblivionPspTalkProgram program)
    {
        return program switch
        {
            OblivionPspTalkProgram.November21 => OblivionPspConversationFamily.H28,
            OblivionPspTalkProgram.January31 => OblivionPspConversationFamily.H1C,
            OblivionPspTalkProgram.April27 => OblivionPspConversationFamily.H24,
            _ => null
        };
    }

    /// <summary>The quest family whose offsets the program's reading belongs to, or null.</summary>
    /// <param name="program">The program.</param>
    /// <returns>The family.</returns>
    public static OblivionPspQuestFamily? QuestFamilyOf(OblivionPspTalkProgram program)
    {
        return program switch
        {
            OblivionPspTalkProgram.November21 => OblivionPspQuestFamily.H10Quest236,
            OblivionPspTalkProgram.January31 => OblivionPspQuestFamily.H10Quest248,
            OblivionPspTalkProgram.April27 => OblivionPspQuestFamily.H14,
            _ => null
        };
    }

    /// <summary>The mark of a rule for a program, or null when the rule was not read for it.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="program">The program.</param>
    /// <returns>The mark, or null.</returns>
    public static string? MarkOf(OblivionPspTalkRule rule, OblivionPspTalkProgram program)
    {
        const OblivionPspTalkProgram nov = OblivionPspTalkProgram.November21;
        const OblivionPspTalkProgram jan = OblivionPspTalkProgram.January31;
        const OblivionPspTalkProgram apr = OblivionPspTalkProgram.April27;
        return (rule, program) switch
        {
            (OblivionPspTalkRule.Rule1, jan or apr) => BothReaders,
            (OblivionPspTalkRule.Rule2, nov or jan or apr) => BothReaders,
            (OblivionPspTalkRule.Rule3, jan or apr) => BothReaders,
            (OblivionPspTalkRule.Rule4, nov or jan or apr) => BothReaders,
            (OblivionPspTalkRule.Rule5, nov) => BothReaders,
            (OblivionPspTalkRule.Rule6, jan) => BothReaders,
            (OblivionPspTalkRule.Rule7, jan) => BothReaders,
            (OblivionPspTalkRule.Rule7, apr) => OneReader,
            (OblivionPspTalkRule.Rule8, jan or apr) => OneReader,
            (OblivionPspTalkRule.Rule9, jan or apr) => BothReaders,
            (OblivionPspTalkRule.Rule10, jan or apr) => BothReaders,
            (OblivionPspTalkRule.Rule11, apr) => BothReaders,
            (OblivionPspTalkRule.Rule12, jan) => BothReaders,
            (OblivionPspTalkRule.Rule12, nov or apr) => OneReader,
            (OblivionPspTalkRule.Rule13, jan) => BothReaders,
            (OblivionPspTalkRule.Rule14, jan) => BothReaders,
            (OblivionPspTalkRule.Rule14, apr) => OneReader,
            (OblivionPspTalkRule.Rule15, jan) => BothReaders,
            (OblivionPspTalkRule.Rule16, nov or jan or apr) => BothReaders,
            (OblivionPspTalkRule.Rule17, jan) => BothReaders,
            (OblivionPspTalkRule.Rule18, apr) => BothReaders,
            (OblivionPspTalkRule.Rule19, jan) => BothReaders,
            _ => null
        };
    }

    /// <summary>The builds a rule was read for, in date order (<c>2007-1-31 and 2007-4-27</c>).</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The builds.</returns>
    public static string ReadFor(OblivionPspTalkRule rule)
    {
        var builds = new List<string>(3);
        if (MarkOf(rule, OblivionPspTalkProgram.November21) is not null)
        {
            builds.Add(November21Label);
        }

        if (MarkOf(rule, OblivionPspTalkProgram.January31) is not null)
        {
            builds.Add(January31Label);
        }

        if (MarkOf(rule, OblivionPspTalkProgram.April27) is not null)
        {
            builds.Add(April27Label);
        }

        return builds.Count switch
        {
            1 => builds[0],
            2 => builds[0] + " and " + builds[1],
            _ => builds[0] + ", " + builds[1] + " and " + builds[2]
        };
    }

    /// <summary>The id a sentence cites: <c>conversation rule N</c>.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The id.</returns>
    public static string Id(OblivionPspTalkRule rule)
    {
        return string.Create(CultureInfo.InvariantCulture, $"conversation rule {(int)rule}");
    }

    /// <summary>
    ///     The rule quoted for a program: <c>conversation rule N (mark in the label program; read for builds): sentence.</c>
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="program">The program whose reading the record uses.</param>
    /// <returns>The quote.</returns>
    /// <exception cref="ArgumentException">The rule has no mark for the program.</exception>
    public static string Quote(OblivionPspTalkRule rule, OblivionPspTalkProgram program)
    {
        var mark = MarkOf(rule, program) ?? throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
            $"{Id(rule)} was not read for the program {program}."), nameof(rule));
        return Id(rule) + " (" + mark + " in the " + LabelOf(program) + " program; read for " + ReadFor(rule) + "): " +
               Sentence(rule, program) + ".";
    }

    /// <summary>
    ///     The rule's sentence for a program, without its final period, starting in lower case; the other program's clause
    ///     is left out where the table has two.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="program">The program.</param>
    /// <returns>The sentence.</returns>
    /// <exception cref="ArgumentException">The rule has no mark for the program.</exception>
    public static string Sentence(OblivionPspTalkRule rule, OblivionPspTalkProgram program)
    {
        const OblivionPspTalkProgram nov = OblivionPspTalkProgram.November21;
        const OblivionPspTalkProgram jan = OblivionPspTalkProgram.January31;
        const OblivionPspTalkProgram apr = OblivionPspTalkProgram.April27;
        if (MarkOf(rule, program) is null)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"{Id(rule)} was not read for the program {program}."), nameof(rule));
        }

        return (rule, program) switch
        {
            (OblivionPspTalkRule.Rule1, _) =>
                "a character's conversation is found by the hash of its conversation name: the first registered conversation, in registration order and then stored order, whose stored hash equals it is used; the stored name is not compared",
            (OblivionPspTalkRule.Rule2, _) =>
                "the stored number is the conversation's current State, shared by every character that uses it; a talk opens in the first State in stored order with that number, and with 255 or a number no State has, no talk opens",
            (OblivionPspTalkRule.Rule3, _) =>
                "a talk shows the current State's lines one per confirm, then its choice group; confirming a line sends its actions and then, when its target is not 255, moves the talk to the first State of that number at once; picking a choice sends its actions, marks it taken and, when its target is not 255, moves at once",
            (OblivionPspTalkRule.Rule4, nov) =>
                "when the current State has no line and no choice group left, the State's next, 255 included, becomes the current State and the talk closes; 255 silences the conversation; a choice of target 255 closes the talk without applying the next",
            (OblivionPspTalkRule.Rule4, _) =>
                "when the current State has no line and no choice group left, or a choice of target 255 is picked, the State's next, 255 included, becomes the current State and the talk closes; 255 silences the conversation",
            (OblivionPspTalkRule.Rule5, _) =>
                "a choice's target is the index of a State in the conversation's stored order, not a State number: picking the choice stores the target as the current number and takes the State at that index",
            (OblivionPspTalkRule.Rule6, _) =>
                "leaving a talk (cancel, or the leave row) changes no byte of the conversation",
            (OblivionPspTalkRule.Rule7, jan) =>
                "a target that names no State: the program stores nothing and then works on no State",
            (OblivionPspTalkRule.Rule7, _) =>
                "a target that names no State: the program stores the number and then works on no State",
            (OblivionPspTalkRule.Rule8, jan) =>
                "only applying next, and a set-state from outside, rewrite the State status bits; a target move does not; a talk opens by the stored number, not by these bits",
            (OblivionPspTalkRule.Rule8, _) =>
                "every move and every talk start rewrites the State status bits (2 on the States of the old number, 1 on those of the new); a talk opens by the stored number, not by these bits",
            (OblivionPspTalkRule.Rule9, jan) =>
                "a taken line gets status 2 and the record after it 1 (also past the last line, the latter read by one reader), a picked choice 2, and every choice of a group is shown whatever its status",
            (OblivionPspTalkRule.Rule9, _) =>
                "a choice is offered while its status is not 0 (0 not offered, 1 offered, 2 taken)",
            (OblivionPspTalkRule.Rule10, apr) =>
                "an action's text up to its first space is the name of a message and everything after that space its parameter; the second text travels as an extra word; the message is sent when the line is confirmed or the choice picked, before the target, several in stored order, and every listener of that name runs at once in its list order",
            (OblivionPspTalkRule.Rule10, _) =>
                "an action's text up to its first space is the name of a message and everything after that space its parameter; the second text travels as an extra word; the message is sent when the line is confirmed or the choice picked, before the target, and every listener of that name runs at once in its list order",
            (OblivionPspTalkRule.Rule11, _) =>
                "every choice whose tag has a space is filed, when its resource is registered, under the text after that space (the first word is not checked); the message CONV whose parameter is a tag and the word ON offers every choice filed under that tag (exact and case-sensitive; a taken choice stays taken), any other word withdraws them; only resources registered before the message are touched",
            (OblivionPspTalkRule.Rule12, nov) =>
                "nothing outside a talk sets a conversation's current State",
            (OblivionPspTalkRule.Rule12, _) =>
                "a character listens to up to 8 names; when one arrives, the number its message carries becomes the current State of its conversation, unchecked",
            (OblivionPspTalkRule.Rule13, _) =>
                "the conversation and quest status bytes are saved with the game; the current State number is not saved, and nothing restores it",
            (OblivionPspTalkRule.Rule14, _) =>
                "a quest of status 0 with a start name listens for that name; on hearing it the quest stops listening, takes status 1, prepares its done and failed names for sending, shows a popup and makes its first task current",
            (OblivionPspTalkRule.Rule15, _) =>
                "a task made current takes status 1 and makes each goal active: the goal listens for the string at +0x08 (its trigger) and at +0x10 (its fail trigger) and prepares to send those at +0x0C and +0x14; the task's name at +0x0C is sent. An active goal whose trigger arrives and whose type test passes takes status 2 and sends +0x0C; on its fail trigger it takes 3 and sends +0x14",
            (OblivionPspTalkRule.Rule16, nov) =>
                "goal types: 0 is met on its trigger; 1 when the number it carries differs from the decimal parameter and 2 when the float differs from it (this inversion read by one reader); 3 when the text it carries equals the parameter; 4 \"NAME, n\" when it carries the item NAME and the player holds at least n of it; 5 and above never",
            (OblivionPspTalkRule.Rule16, _) =>
                "goal types: 0 is met on its trigger; 1 when the number it carries differs from the decimal parameter and 2 when the float differs from it (this inversion read by one reader); 3 when the text it carries equals the parameter; 4 \"NAME, n\" when it carries the item NAME and the player holds at least n of it; 5 the moment the goal becomes active; 6 and above never",
            (OblivionPspTalkRule.Rule17, _) =>
                "after any change a task's result is 3 if any goal failed, else 1 if any goal is still active, else 2; a task of 2 makes the next task in stored order current, and after the last the quest takes status 2 and sends its done name; a task of 3 gives the quest status 3 and sends its failed name",
            (OblivionPspTalkRule.Rule18, _) =>
                "only the first task list of a quest ever runs, and when it finishes, the quest completes",
            (OblivionPspTalkRule.Rule19, _) =>
                "a line's or choice's text is looked up by its key; key 0 or a key the string database lacks shows NO STRING",
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "Unknown rule.")
        };
    }
}
