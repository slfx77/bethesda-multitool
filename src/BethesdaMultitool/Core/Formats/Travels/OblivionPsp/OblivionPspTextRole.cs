namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Where a stored text of an Oblivion PSP conversation or quest sits (<see cref="OblivionPspTextOccurrence" />). The
///     quest and objective roles are named by offset, never by a meaning: what the game does with them is a rule of the
///     program reading for the builds it names (rules 14, 15 and 17), not this list's.
/// </summary>
internal enum OblivionPspTextRole
{
    /// <summary>An Action's text: an H24 Action record's +0x00, or an H28 or H1C Line's or Choice's inline text at +0x48.</summary>
    Action,

    /// <summary>An H24 Choice's tag at +0x2D, when not empty.</summary>
    ChoiceTag,

    /// <summary>The pool string a Quest's pointer at +0xC0 names.</summary>
    QuestNameAtC0,

    /// <summary>The pool string a Quest's pointer at +0xC4 names.</summary>
    QuestNameAtC4,

    /// <summary>The pool string a Quest's pointer at +0xC8 names.</summary>
    QuestNameAtC8,

    /// <summary>The pool string a Stage's pointer at +0x0C names.</summary>
    StageName,

    /// <summary>The pool string an Objective's pointer at +0x04 names.</summary>
    ObjectiveAt04,

    /// <summary>The pool string an Objective's pointer at +0x08 names.</summary>
    ObjectiveAt08,

    /// <summary>The pool string an Objective's pointer at +0x0C names.</summary>
    ObjectiveAt0C,

    /// <summary>The pool string an Objective's pointer at +0x10 names.</summary>
    ObjectiveAt10,

    /// <summary>The pool string an Objective's pointer at +0x14 names.</summary>
    ObjectiveAt14
}
