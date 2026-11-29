namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The two marks an Oblivion PSP spawner and template record writes beside a rule of a program reading (the rule ids
///     of docs/formats/reference/oblivion-psp.md): a rule, or a part of one, that two readers read, or one that only one
///     reader read. Which mark a rule carries for which build is the record builder's table.
/// </summary>
internal static class OblivionPspActorRuleMarks
{
    /// <summary>The mark of a rule or part both readers read.</summary>
    public const string BothReaders = "read by both readers";

    /// <summary>The mark of a rule or part one reader read alone, or the second reader did not check.</summary>
    public const string OneReader = "read by one reader";
}
