using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Which program reading an Oblivion PSP item, rule or icon record may use: its build's program, and whether the item
///     table's layout is the one that program's offsets belong to (docs/formats/reference/oblivion-psp.md, "Oblivion PSP:
///     items, rules and icons", the rule table). A rule sentence is printed only when both hold.
/// </summary>
/// <param name="Program">The program the build label names.</param>
/// <param name="Matches">Whether the item table's layout is the program's (always true for a rule or icon record).</param>
/// <param name="Label">The build label, or null for a pack outside the known six.</param>
internal readonly record struct OblivionPspItemReading(OblivionPspItemProgram Program, bool Matches, string? Label)
{
    /// <summary>Whether a program was read and the layout is its own.</summary>
    public bool Read => Program != OblivionPspItemProgram.None && Matches;

    /// <summary>The words for a use that was not read: for this build, or for this layout of a read build.</summary>
    public string NotRead => Program != OblivionPspItemProgram.None && !Matches
        ? OblivionPspItemRules.NotReadForLayout
        : OblivionPspItemRules.NotReadForBuild;

    /// <summary>The meanings of the first four numbers and the armor rule (item rule 4, 2007-1-31 only).</summary>
    public bool ReadsNumberMeanings => Read && Program == OblivionPspItemProgram.January31;

    /// <summary>The use tests up to ARMOUR (item rule 6, 2007-1-31 and 2007-4-27).</summary>
    public bool ReadsUseTests =>
        Read && Program is OblivionPspItemProgram.January31 or OblivionPspItemProgram.April27;

    /// <summary>
    ///     The rest of the use order (the spell slot and the fall-through), the shield and two-handed conditions and the
    ///     cast (item rule 6, 2007-1-31 only).
    /// </summary>
    public bool ReadsUseTail => Read && Program == OblivionPspItemProgram.January31;

    /// <summary>The spells group's class filter and the GOLDCOIN flag (the tab rule, 2007-4-27 only).</summary>
    public bool ReadsSpellClassFilter => Read && Program == OblivionPspItemProgram.April27;

    /// <summary>A coin rule of the inventory list (the tab rule: 2007-4-27 its flag, 2007-1-31 its two settings).</summary>
    public bool ReadsCoinRule =>
        Read && Program is OblivionPspItemProgram.January31 or OblivionPspItemProgram.April27;

    /// <summary>The bow hit (the strike rule, 2007-1-31 and 2007-4-27).</summary>
    public bool ReadsBowHit =>
        Read && Program is OblivionPspItemProgram.January31 or OblivionPspItemProgram.April27;

    /// <summary>
    ///     The rule runner's tests of a missing, short or RM_ text (item rule 7, 2007-1-31 and 2007-4-27; the 2006-11-21
    ///     runner was not read).
    /// </summary>
    public bool ReadsRunnerTests =>
        Read && Program is OblivionPspItemProgram.January31 or OblivionPspItemProgram.April27;

    /// <summary>Every use of rule text 3 (item rule 7, 2007-1-31 only).</summary>
    public bool ReadsAllRuleTextUses => Read && Program == OblivionPspItemProgram.January31;

    /// <summary>The NULL STRING and ZERO STRING tests (item rule 2, 2007-1-31 and 2007-4-27).</summary>
    public bool ReadsNullAssetTest =>
        Read && Program is OblivionPspItemProgram.January31 or OblivionPspItemProgram.April27;

    /// <summary>That an icon name's hash of 0 finds nothing (item rule 11, 2007-4-27 only).</summary>
    public bool ReadsZeroHash => Read && Program == OblivionPspItemProgram.April27;

    /// <summary>The reading of a record of the build <paramref name="buildLabel" />.</summary>
    /// <param name="buildLabel">The build the pack's directory names, or null.</param>
    /// <param name="itemFamily">The item table's layout; null for a rule or icon record.</param>
    /// <returns>The reading.</returns>
    public static OblivionPspItemReading For(string? buildLabel, OblivionPspItemFamily? itemFamily)
    {
        var program = OblivionPspItemRules.ProgramOf(buildLabel);
        var matches = program != OblivionPspItemProgram.None &&
                      (itemFamily is null || itemFamily == OblivionPspItemRules.FamilyOf(program));
        return new OblivionPspItemReading(program, matches, buildLabel);
    }

    /// <summary>Whether a rule may be cited: the program was read for it and the layout is the program's.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Whether a sentence may cite it.</returns>
    public bool Reads(OblivionPspItemRule rule)
    {
        return Read && OblivionPspItemRules.MarkOf(rule, Program) is not null;
    }
}
