using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>One resource of a spare-part set, as its member stores it.</summary>
/// <param name="Name">The wrapper's name.</param>
/// <param name="TypeName">The wrapper's declared type (<c>rwID_CLUMP</c>).</param>
/// <param name="Ordinal">The resource's ordinal among its member's resources.</param>
internal sealed record OblivionPspSparePart(string Name, string TypeName, int Ordinal);

/// <summary>
///     A spare-part set of an Oblivion PSP pack: a member holding an entity of class <c>cSpareParts</c>, named by that
///     entity's <c>cSpareParts</c> 0 text, with its member's resources in stored order.
/// </summary>
/// <remarks>
///     <para>
///         Measured over the six retail packs (TestOutput/mobile-20261111/PSP-ACTORS/measure/survey/RESULT.md, P1): each
///         such member holds one <c>cSpareParts</c> entity; its command 0 is the set's name (Head, Body, Body2, Armour,
///         BipedArmour, Weapons and Effects in 2007-1-31); and the entity attaches every resource of its member but the
///         texture dictionary. Whether the program takes a set's attachments or its whole member is not read; the two
///         agree on every model, so the member's resources are listed.
///     </para>
/// </remarks>
/// <param name="SetName">The set's name, the <c>cSpareParts</c> 0 text as stored.</param>
/// <param name="MemberName">The member's name.</param>
/// <param name="MemberIndex">The member's index in the pack's record table.</param>
/// <param name="Parts">The member's resources, in stored order.</param>
internal sealed record OblivionPspSparePartSet(
    string SetName,
    string MemberName,
    int MemberIndex,
    IReadOnlyList<OblivionPspSparePart> Parts)
{
    /// <summary>The class of the entity that makes a member a set, and of the section holding its name.</summary>
    public const string ClassName = "cSpareParts";

    /// <summary>
    ///     The set a member's content makes: from its first <c>cSpareParts</c> entity whose <c>cSpareParts</c> 0 is a
    ///     text that is not empty; null when there is none.
    /// </summary>
    /// <param name="memberName">The member's name.</param>
    /// <param name="memberIndex">The member's index in the pack's record table.</param>
    /// <param name="content">The member's content.</param>
    /// <returns>The set, or null.</returns>
    public static OblivionPspSparePartSet? TryRead(string memberName, int memberIndex, OblivionPspEntryContent content)
    {
        ArgumentNullException.ThrowIfNull(memberName);
        ArgumentNullException.ThrowIfNull(content);
        // Bound: the member's entities.
        foreach (var entity in content.Entities)
        {
            if (!string.Equals(entity.ClassName, ClassName, StringComparison.Ordinal) ||
                entity.CommandText(ClassName, 0) is not { Length: > 0 } name)
            {
                continue;
            }

            var parts = new OblivionPspSparePart[content.Resources.Count];
            for (var ordinal = 0; ordinal < parts.Length; ordinal++)
            {
                var resource = content.Resources[ordinal];
                parts[ordinal] = new OblivionPspSparePart(resource.Name, resource.TypeName, ordinal);
            }

            return new OblivionPspSparePartSet(name, memberName, memberIndex, Array.AsReadOnly(parts));
        }

        return null;
    }
}

/// <summary>Finds a named model in a pack's spare-part sets.</summary>
internal static class OblivionPspSpareParts
{
    /// <summary>
    ///     The program's fold of a name: the letters a to z upper-cased and every other character kept as stored
    ///     (Read in the 2007-1-31 program: TestOutput/matrix-plan-20261116/PSP-PROGRAM-READS/actors-verify/VERIFY.md
    ///     lines 65 to 67).
    /// </summary>
    /// <param name="text">The name.</param>
    /// <returns>The folded name.</returns>
    public static string Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                var c = source[i];
                span[i] = c is >= 'a' and <= 'z' ? (char)(c - ('a' - 'A')) : c;
            }
        });
    }

    /// <summary>
    ///     The first <c>rwID_CLUMP</c>, in stored order, whose folded wrapper name equals the folded part name, in the first
    ///     set, in table order, whose folded name equals the folded set name; null when there is none.
    /// </summary>
    /// <remarks>
    ///     Measured (RESULT.md, P2): every head and body name a template stores in 2006-11-21 to 2007-2-1 equals exactly one
    ///     clump's wrapper name in its set, and no other resource of the pack carries that name; an authoring path never
    ///     matches (it is the resource's GUID). That the program matches by the wrapper name is Inferred from that; it
    ///     compares the folded set and part names by their hash alone (Read: READ.md section Q12), and how its set finds
    ///     the part (0x18860 in the 2007-1-31 program) is not read: that a resource other than a CLUMP is skipped is
    ///     BMT's choice (no retail resource of another type carries a part's name). A later set of the same name is not searched (BMT's
    ///     choice: whether the program merges such sets is not read; only 2007-4-27 stores one name twice, Biped, and no
    ///     head or body set is among them).
    /// </remarks>
    /// <param name="sets">The pack's sets, in table order.</param>
    /// <param name="setName">The set's name.</param>
    /// <param name="partName">The part's name.</param>
    /// <returns>The set and the part, or null.</returns>
    public static (OblivionPspSparePartSet Set, OblivionPspSparePart Part)? FindClump(
        IReadOnlyList<OblivionPspSparePartSet> sets, string setName, string partName)
    {
        ArgumentNullException.ThrowIfNull(sets);
        ArgumentNullException.ThrowIfNull(setName);
        ArgumentNullException.ThrowIfNull(partName);
        var foldedSet = Fold(setName);
        var foldedPart = Fold(partName);
        // Bound: the pack's sets and their members' resources.
        foreach (var set in sets)
        {
            if (!string.Equals(Fold(set.SetName), foldedSet, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var part in set.Parts)
            {
                if (string.Equals(part.TypeName, OblivionPspResourceWrapper.ClumpType, StringComparison.Ordinal) &&
                    string.Equals(Fold(part.Name), foldedPart, StringComparison.Ordinal))
                {
                    return (set, part);
                }
            }

            return null;
        }

        return null;
    }
}
