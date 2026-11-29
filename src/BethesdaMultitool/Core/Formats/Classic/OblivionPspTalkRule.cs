namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The nineteen rules of the Oblivion PSP conversation and quest program reading that a conversation or quest record
///     may quote (<see cref="OblivionPspTalkRules" />; docs/formats/reference/oblivion-psp.md, the rule table). The value
///     is the rule's number.
/// </summary>
internal enum OblivionPspTalkRule
{
    /// <summary>How a character's conversation is found.</summary>
    Rule1 = 1,

    /// <summary>Where the current State lives and which State a number names.</summary>
    Rule2,

    /// <summary>A talk: lines, choices, targets.</summary>
    Rule3,

    /// <summary>The end of a talk and the next.</summary>
    Rule4,

    /// <summary>The 2006-11-21 choice target as an index.</summary>
    Rule5,

    /// <summary>Leaving a talk.</summary>
    Rule6,

    /// <summary>A target that names no State.</summary>
    Rule7,

    /// <summary>The State status bits.</summary>
    Rule8,

    /// <summary>The line, choice and group bits.</summary>
    Rule9,

    /// <summary>Actions are named messages.</summary>
    Rule10,

    /// <summary>The CONV message and the choice tags.</summary>
    Rule11,

    /// <summary>The outside set-state of a conversation.</summary>
    Rule12,

    /// <summary>Saving.</summary>
    Rule13,

    /// <summary>Quest start.</summary>
    Rule14,

    /// <summary>Tasks and goals.</summary>
    Rule15,

    /// <summary>Goal types.</summary>
    Rule16,

    /// <summary>Task result and advance.</summary>
    Rule17,

    /// <summary>The 2007-4-27 task list.</summary>
    Rule18,

    /// <summary>Text lookup and NO STRING.</summary>
    Rule19
}
