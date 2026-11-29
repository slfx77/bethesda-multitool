namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The conversations and quests of one Oblivion PSP pack, read once per load: the distinct conversations and quests
///     (<see cref="OblivionPspConversationSet" />, <see cref="OblivionPspQuestSet" />) with their places and the resources
///     refused, the text lookup in the pack's read string database, the equal texts, and the scan's member notes. The
///     resources are little-endian; this type reads nothing itself.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="Load" /> is the one function per pack that the record builders and an analyzer call, after the
///         pack's one block resource scan (<see cref="OblivionPspBlockResourceScan.Scan(OblivionPspPackSource, CancellationToken)" />)
///         and string database load (<see cref="OblivionPspStringDatabases.Load(OblivionPspPackSource, CancellationToken)" />).
///         Nothing in the product calls it yet: the conversation and quest records are built on it later.
///     </para>
///     <para>
///         Cost (Inferred): one read of each kept conversation and quest payload (small: the largest is 13,828 bytes,
///         Measured), one content key per conversation and quest, one pass over their texts.
///     </para>
/// </remarks>
internal sealed class OblivionPspTalkResources
{
    private OblivionPspTalkResources(OblivionPspConversationSet conversations, OblivionPspQuestSet quests,
        OblivionPspTextLookup texts, OblivionPspTextLinks links, IReadOnlyList<OblivionPspBlockMemberNote> memberNotes)
    {
        Conversations = conversations;
        Quests = quests;
        Texts = texts;
        Links = links;
        MemberNotes = memberNotes;
    }

    /// <summary>The pack's distinct conversations, their places and the conversation resources refused.</summary>
    public OblivionPspConversationSet Conversations { get; }

    /// <summary>The pack's distinct quests, their places and the quest resources refused.</summary>
    public OblivionPspQuestSet Quests { get; }

    /// <summary>The text lookup in the pack's read string database.</summary>
    public OblivionPspTextLookup Texts { get; }

    /// <summary>The equal texts of the conversations and quests read.</summary>
    public OblivionPspTextLinks Links { get; }

    /// <summary>The scan's notes: the members it did not read and the resources it did not keep (<see cref="OblivionPspBlockResourceSet.MemberNotes" />).</summary>
    public IReadOnlyList<OblivionPspBlockMemberNote> MemberNotes { get; }

    /// <summary>Reads a pack's conversation and quest resources from its scan and its string databases.</summary>
    /// <param name="scan">The pack's block resource scan; it must have been given both type names.</param>
    /// <param name="strings">The pack's string databases; only the one read is looked in.</param>
    /// <param name="cancellationToken">Checked before each payload and between the steps.</param>
    /// <returns>The pack's conversations and quests.</returns>
    /// <exception cref="ArgumentException">The scan was not given <c>rwID_CONVERSATION</c> or <c>rwID_QUESTS</c>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static OblivionPspTalkResources Load(OblivionPspBlockResourceSet scan, OblivionPspStringDatabases strings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return LoadFromDatabase(scan, strings.Read, cancellationToken);
    }

    /// <summary><see cref="Load" /> with the read database given (tests, and a caller that holds no pack).</summary>
    /// <param name="scan">The pack's block resource scan.</param>
    /// <param name="database">The read string database, or null when there is none.</param>
    /// <param name="cancellationToken">Checked before each payload and between the steps.</param>
    /// <returns>The pack's conversations and quests.</returns>
    /// <exception cref="ArgumentException">The scan was not given <c>rwID_CONVERSATION</c> or <c>rwID_QUESTS</c>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static OblivionPspTalkResources LoadFromDatabase(OblivionPspBlockResourceSet scan,
        OblivionPspStringDatabase? database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scan);
        cancellationToken.ThrowIfCancellationRequested();
        var conversations = OblivionPspConversationSet.Build(scan.Of(OblivionPspBlockResourceScan.ConversationType),
            cancellationToken);
        var quests = OblivionPspQuestSet.Build(scan.Of(OblivionPspBlockResourceScan.QuestsType), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var links = OblivionPspTextLinks.Build(conversations, quests);
        return new OblivionPspTalkResources(conversations, quests, new OblivionPspTextLookup(database), links,
            scan.MemberNotes);
    }
}
