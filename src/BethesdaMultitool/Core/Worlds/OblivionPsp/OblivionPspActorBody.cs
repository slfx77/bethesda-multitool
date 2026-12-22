namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     What an Oblivion PSP template character is drawn from in bind pose: its body model, the head part it names and
///     the set it names for its animations, each as stored; or why it has no body.
/// </summary>
/// <remarks>
///     <para>
///         <b>Which templates.</b> A template whose entity is of its family's class, for the families
///         <c>CEnemyBehaviourLoot</c> and June 2006's <c>CEnemyBehaviour</c>; and <c>CPlayerBehaviour.Oblivion</c> when
///         its entity attaches a CLUMP (2006-6-9 and 2006-11-21). Containers are not characters; 2007-4-27's paper doll
///         (class <c>CPaperDollBehaviour</c>) is not an enemy character.
///     </para>
///     <para>
///         <b>Body.</b> The template's own model when it is a CLUMP (<see cref="OblivionPspPlacementRules.ChooseModel" />);
///         else the body part its <c>CCharacterBehaviour</c> names, in the set <c>Body</c>, else <c>Body2</c>
///         (<see cref="OblivionPspSpareParts.FindClump" />). An <c>rwID_RWS</c> is never a body: the two templates whose
///         only model is one (PrisonGuard and RhaltaMage, 2007-1-31) attach a projectile effect. The 2007-1-31 program
///         takes a template's body from the set <c>Body</c>, else <c>Body2</c> (Read:
///         TestOutput/matrix-plan-20261116/PSP-PROGRAM-READS/actors/READ.md section Q12, lines 190 to 207, confirmed in
///         actors-verify/VERIFY.md lines 65 to 70); that the own CLUMP comes first is BMT's choice, and no retail template
///         has both (Measured: RESULT.md, P2).
///     </para>
///     <para>
///         <b>Not applied.</b> A spawner can name another head and body (<c>CGenericSpawner</c> 26 and 27 in 2007-1-31,
///         its body looked up in the set <c>Body</c> only; 17 and 18 in 2007-4-27; Read, the same places): the list
///         shows the templates, not the placed characters. No retail spawner does: the fields are empty on all 492
///         spawners of each of 2007-1-11, 2007-1-31 and 2007-2-1 and on all 36 of 2007-4-27 (Measured).
///     </para>
///     <para>
///         <b>Head.</b> The head part the template names, in the set <c>Head</c>. Measured
///         (TestOutput/mobile-20261111/PSP-ACTORS/measure/survey/RESULT.md, P3): every head a template names has the
///         30-node skeleton of the body that names it and is stored at that body's head height; the four villager
///         bodies stop at height 1.80 and have no head of their own. The program attaches the head as an equipped model at
///         node 9999 (0x270F) of the body (Read: READ.md section Q12); BMT draws it where it is stored
///         (<see cref="BethesdaMultitool.Core.AssetBrowse.OblivionPspActorPreviewSource" />).
///     </para>
///     <para>
///         <b>Command indices</b> (<c>CCharacterBehaviour</c>): head 10, body 11, animation set 12 in 2007-1-11,
///         2007-1-31, 2007-2-1 and 2007-4-27; head 11 and body 12 with no set in 2006-11-21 (Measured: PSP-ACTORS
///         SURVEY.md 1.9). Read in the 2007-1-31 program only. A pack outside the six names no part here.
///     </para>
/// </remarks>
/// <param name="BodyAddress">The body's model address (<c>member/NNNN.clump</c>), or null.</param>
/// <param name="BodySet">The set the body was found in, or null when it is the template's own model.</param>
/// <param name="BodyPartName">The body part name the template stores, or null.</param>
/// <param name="HeadAddress">The head's model address, or null.</param>
/// <param name="HeadPartName">The head part name the template stores, or null.</param>
/// <param name="AnimationSet">The set the template names for its animations (command 12), or null.</param>
/// <param name="UnavailableReason">Why there is no body, or null.</param>
internal sealed record OblivionPspActorBody(
    string? BodyAddress,
    string? BodySet,
    string? BodyPartName,
    string? HeadAddress,
    string? HeadPartName,
    string? AnimationSet,
    string? UnavailableReason)
{
    /// <summary>The template's member, which holds its state list and, for some characters, clips of its own.</summary>
    public string? Member { get; init; }

    /// <summary>The member of the first set of the name <see cref="AnimationSet" />, or null.</summary>
    public string? AnimationMember { get; init; }

    /// <summary>The section holding the part names.</summary>
    public const string CharacterSection = "CCharacterBehaviour";

    /// <summary>The set a head is looked up in.</summary>
    public const string HeadSet = "Head";

    /// <summary>The sets a body is looked up in, in order.</summary>
    public static IReadOnlyList<string> BodySets { get; } = ["Body", "Body2"];

    private const string PlayerFamily = "CPlayerBehaviour";
    private const string JuneBuild = "2006-6-9";
    private static readonly string[] CharacterFamilies = [OblivionPspSpawnerSections.TemplateLoot, "CEnemyBehaviour"];

    /// <summary>The body of a template that is a character (see the type remarks), else null.</summary>
    /// <param name="template">The template.</param>
    /// <param name="sets">The pack's spare-part sets, in table order.</param>
    /// <param name="buildLabel">The build the pack's directory names, or null.</param>
    /// <returns>The body, or null for a template that is no character.</returns>
    public static OblivionPspActorBody? Resolve(OblivionPspActorTemplate template,
        IReadOnlyList<OblivionPspSparePartSet> sets, string? buildLabel)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(sets);
        return Parts(template, sets, buildLabel) is not { } body
            ? null
            : body with
            {
                Member = template.MemberName,
                AnimationMember = body.AnimationSet is { } name
                    ? sets.FirstOrDefault(set => string.Equals(OblivionPspSpareParts.Fold(set.SetName),
                        OblivionPspSpareParts.Fold(name), StringComparison.Ordinal))?.MemberName
                    : null
            };
    }

    private static OblivionPspActorBody? Parts(OblivionPspActorTemplate template,
        IReadOnlyList<OblivionPspSparePartSet> sets, string? buildLabel)
    {
        var ownClump = template.Model is { Kind: OblivionPspPlacedModelKind.Clump } ? template.ModelAddress : null;
        var isCharacter = CharacterFamilies.Contains(template.Family, StringComparer.Ordinal) &&
                          string.Equals(template.EntityClass, template.Family, StringComparison.Ordinal);
        var isPlayer = string.Equals(template.Family, PlayerFamily, StringComparison.Ordinal) && ownClump is not null;
        if (!isCharacter && !isPlayer)
        {
            return null;
        }

        var indices = isCharacter ? IndicesOf(buildLabel) : null;
        var headName = indices is { } a ? TextAt(template, a.Head) : null;
        var bodyName = indices is { } b ? TextAt(template, b.Body) : null;
        var animationSet = indices is { Set: { } setIndex } ? TextAt(template, setIndex) : null;
        var head = headName is null ? null : OblivionPspSpareParts.FindClump(sets, HeadSet, headName);
        var headAddress = head is { } foundHead ? AddressOf(foundHead) : null;
        if (ownClump is not null)
        {
            return new OblivionPspActorBody(ownClump, null, bodyName, headAddress, headName, animationSet, null);
        }

        if (bodyName is not null)
        {
            foreach (var setName in BodySets)
            {
                if (OblivionPspSpareParts.FindClump(sets, setName, bodyName) is { } body)
                {
                    return new OblivionPspActorBody(AddressOf(body), body.Set.SetName, bodyName, headAddress, headName,
                        animationSet, null);
                }
            }

            return new OblivionPspActorBody(null, null, bodyName, headAddress, headName, animationSet,
                "Its body part " + bodyName + " is in neither set Body nor set Body2 of this pack.");
        }

        string reason;
        if (indices is not null)
        {
            reason = template.Model is { Kind: OblivionPspPlacedModelKind.Rws }
                ? "It attaches no model of its own, only an effect (rwID_RWS), and names no body part."
                : "It attaches no model of its own and names no body part.";
        }
        else
        {
            reason = string.Equals(buildLabel, JuneBuild, StringComparison.Ordinal)
                ? "It attaches no model of its own, and this build's characters name no parts."
                : "It attaches no model of its own, and which of this build's commands name its parts is not known.";
        }

        return new OblivionPspActorBody(null, null, null, headAddress, headName, animationSet, reason);
    }

    private static (uint Head, uint Body, uint? Set)? IndicesOf(string? buildLabel)
    {
        return buildLabel switch
        {
            "2006-11-21" => (11u, 12u, null),
            "2007-1-11" or "2007-1-31" or "2007-2-1" or "2007-4-27" => (10u, 11u, 12u),
            _ => null
        };
    }

    private static string? TextAt(OblivionPspActorTemplate template, uint index)
    {
        // Bound: the template entity's commands.
        foreach (var command in template.Commands)
        {
            if (command.Index == index && string.Equals(command.Section, CharacterSection, StringComparison.Ordinal))
            {
                return command.Text is { Length: > 0 } text ? text : null;
            }
        }

        return null;
    }

    private static string AddressOf((OblivionPspSparePartSet Set, OblivionPspSparePart Part) found)
    {
        return OblivionPspMemberCatalog.AddressOf(found.Set.MemberName, found.Part.Ordinal, OblivionPspMemberRole.Clump);
    }
}
