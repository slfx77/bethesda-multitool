namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The rules an Oblivion PSP item (<c>OPIT</c>), rule (<c>OPRU</c>), icon (<c>OPIC</c>) or journal entry (<c>OPJE</c>)
///     record may quote, in the order its <c>Rules</c> field lists them (docs/formats/reference/oblivion-psp.md, "Oblivion
///     PSP: items, rules and icons", the rule table; <see cref="OblivionPspItemRules.Id" /> gives the id each is printed
///     under).
/// </summary>
internal enum OblivionPspItemRule
{
    /// <summary>item rule 1: the shown name.</summary>
    ShownName,

    /// <summary>item rule 2: the placeholders NO STRING, NULL STRING and ZERO STRING.</summary>
    Placeholders,

    /// <summary>item rule 3: the description from journaldata.xml.</summary>
    Description,

    /// <summary>item rule 4: the five numbers.</summary>
    Numbers,

    /// <summary>item rule 5: the shield's armor rating.</summary>
    Shield,

    /// <summary>item rule 6: the hash compare and the use order.</summary>
    HashOnly,

    /// <summary>the tab rule: the inventory groups.</summary>
    Tabs,

    /// <summary>the strike rule: the strike and the bow hit.</summary>
    Strike,

    /// <summary>item rule 7: the three rule texts.</summary>
    RuleTexts,

    /// <summary>item rule 8: the ranked rule names.</summary>
    Ranks,

    /// <summary>the 2006-11-21 rank rule.</summary>
    Ranks20061121,

    /// <summary>item rule 9: the item lookup by name hash.</summary>
    Lookup,

    /// <summary>item rule 11: the icon lookup.</summary>
    Icons,

    /// <summary>the 2006-11-21 icon rule.</summary>
    Icons20061121,

    /// <summary>item rule 12: the element name and the last word have no reader.</summary>
    Census
}
