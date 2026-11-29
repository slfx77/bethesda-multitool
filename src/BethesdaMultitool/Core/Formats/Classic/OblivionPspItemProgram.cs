namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The Oblivion PSP builds whose boot program was read for the item, rule and icon rules
///     (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons", the rule table). Every other
///     build, and a pack outside the known six, is <see cref="None" />: its records state stored values only.
/// </summary>
internal enum OblivionPspItemProgram
{
    /// <summary>No program reading: 2006-6-9, 2007-1-11, 2007-2-1, or a pack outside the known six.</summary>
    None,

    /// <summary>The 2006-11-21 program (176-byte item records).</summary>
    November21,

    /// <summary>The 2007-1-31 program (212-byte item records).</summary>
    January31,

    /// <summary>The 2007-4-27 program (212-byte item records).</summary>
    April27
}
