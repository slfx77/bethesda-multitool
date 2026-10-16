using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>What an action does with the state in its slot 0, as the quest view words it.</summary>
internal enum DaggerfallQuestOwnerRole
{
    /// <summary>
    ///     Not enabled as a verified role: the view says "owner", which describes the stored slot. This is different
    ///     from a verified claim that the engine ignores the slot. Every production opcode remains here.
    /// </summary>
    Unread,

    /// <summary>
    ///     A condition: the condition evaluator (1.07 <c>sub_2FFA6</c>) reads the state, and the action runs while it is
    ///     set.
    /// </summary>
    Condition,

    /// <summary>The action writes the state (1.07 <c>sub_3045F</c> or <c>sub_304C8</c>) when it fires.</summary>
    Sets
}

/// <summary>
///     The one wording seam of the quest view: the role slot 0 plays for each opcode, and the words and resource keys
///     each role is shown with. Production keeps every opcode neutral in this slice. The injectable presentation
///     roles are exercised only by synthetic tests; they are not a complete model of the engine's state writers.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="Default" /> words every action "owner S7": the state the action names in slot 0. The preserved
///         RE-Q1 investigator report is awaiting independent verification. It proposes combined, ignored and
///         non-slot-0 writer roles that this presentation seam does not express; populating the table alone cannot
///         implement those claims faithfully.
///     </para>
///     <para>
///         The derived label of a state (the design's section 2.1, "S7 (set by clicked npc P0)", which the owner chose on
///         2026-10-16 for after RE-Q1) is built from the <see cref="DaggerfallQuestOwnerRole.Sets" /> steps, so it too
///         is disabled in production. Verified role wording requires a separately reviewed model and provenance.
///     </para>
/// </remarks>
internal sealed class DaggerfallQuestRoles
{
    /// <summary>The resource key of the neutral role's page text, "owner {0}".</summary>
    public const string UnreadKey = "DaggerfallQuest_RoleUnread";

    /// <summary>The resource key of the condition role's page text, "while {0} is set".</summary>
    public const string ConditionKey = "DaggerfallQuest_RoleCondition";

    /// <summary>The resource key of the setter role's page text, "sets {0}".</summary>
    public const string SetsKey = "DaggerfallQuest_RoleSets";

    // Deliberately empty: no investigator-only role claim is enabled by the neutral Q3 recovery.
    private static readonly (int Opcode, DaggerfallQuestOwnerRole Role)[] ReadRoles = [];

    private readonly Dictionary<int, DaggerfallQuestOwnerRole> _roles;

    /// <summary>A role table over the given (opcode, role) pairs; an opcode left out is unread.</summary>
    internal DaggerfallQuestRoles(IEnumerable<(int Opcode, DaggerfallQuestOwnerRole Role)> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);

        _roles = new Dictionary<int, DaggerfallQuestOwnerRole>();
        foreach (var (opcode, role) in roles)
        {
            _roles[opcode] = role;
        }
    }

    /// <summary>The neutral production table: every action is worded "owner" while role verification remains open.</summary>
    public static DaggerfallQuestRoles Default { get; } = new(ReadRoles);

    /// <summary>The role slot 0 plays for an opcode, or <see cref="DaggerfallQuestOwnerRole.Unread" />.</summary>
    public DaggerfallQuestOwnerRole RoleOf(int opcode)
    {
        return _roles.GetValueOrDefault(opcode, DaggerfallQuestOwnerRole.Unread);
    }

    /// <summary>
    ///     The listing's words for a step's slot 0 under a role: <c>owner S7</c>, <c>while S7</c> or <c>sets S7</c>.
    /// </summary>
    public static string Text(DaggerfallQuestOwnerRole role, string owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        var word = role switch
        {
            DaggerfallQuestOwnerRole.Condition => "while",
            DaggerfallQuestOwnerRole.Sets => "sets",
            _ => "owner"
        };
        return string.Create(CultureInfo.InvariantCulture, $"{word} {owner}");
    }

    /// <summary>The resource key of the page's words for a role; its one argument is the slot 0 label.</summary>
    public static string ResourceKey(DaggerfallQuestOwnerRole role)
    {
        return role switch
        {
            DaggerfallQuestOwnerRole.Condition => ConditionKey,
            DaggerfallQuestOwnerRole.Sets => SetsKey,
            _ => UnreadKey
        };
    }
}
