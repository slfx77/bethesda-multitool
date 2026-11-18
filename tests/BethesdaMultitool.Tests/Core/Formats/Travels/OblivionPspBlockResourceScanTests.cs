using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspBlockFixtures;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The scan that finds the block resources of an Oblivion PSP pack (<see cref="OblivionPspBlockResourceScan" />), on
///     temporary <c>GR.ARC</c> files written by <see cref="OblivionPspFixtures.Pack" />: exact type names in pack order,
///     the payload as the wrapper bounds it, the members it skips, notes and bounds.
/// </summary>
public sealed class OblivionPspBlockResourceScanTests
{
    private const string Conversation = OblivionPspBlockResourceScan.ConversationType;
    private const string Quests = OblivionPspBlockResourceScan.QuestsType;

    private static readonly string[] ConversationOnly = [Conversation];

    private static readonly (string Member, int Index, int Ordinal)[] ExpectedConversations =
    [
        ("MemberA", 0, 1),
        ("MemberC", 2, 0)
    ];

    private static readonly (string Member, int Index, int Ordinal)[] ExpectedQuests = [("MemberB", 1, 2)];

    private static readonly int[] KeptOrdinals = [0, 2];

    /// <summary>
    ///     Member A holds rwID_CLUMP then rwID_CONVERSATION; member B rwID_CONVERSATIONX, rwid_conversation and
    ///     rwID_QUESTS; member C one rwID_CONVERSATION. The conversations are (A, ordinal 1) and (C, 0) in that order, the
    ///     quests (B, 2). Catches a substring or case-insensitive match (B's first two would be conversations), an ordinal
    ///     that counts the registry chunk (A's would be 2), and any order but the pack's.
    /// </summary>
    [Fact]
    public void Scan_ReturnsResourcesByExactTypeName_InPackOrder()
    {
        var a = Member(Wrapped("rwID_CLUMP", Payload(1)), Wrapped(Conversation, Payload(2)));
        var b = Member(Wrapped("rwID_CONVERSATIONX", Payload(3)), Wrapped("rwid_conversation", Payload(4)),
            Wrapped(Quests, Payload(5)));
        var c = Member(Wrapped(Conversation, Payload(6)));
        using var temp = WritePack(("MemberA", a), ("MemberB", b), ("MemberC", c));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);

        var set = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);

        var conversations = set.Of(Conversation);
        Assert.Equal(ExpectedConversations,
            conversations.Select(static payload => (payload.MemberName, payload.MemberIndex, payload.ResourceOrdinal)));
        Assert.Equal(Payload(2), conversations[0].Payload.ToArray());
        Assert.Equal(Payload(6), conversations[1].Payload.ToArray());
        Assert.Equal(ExpectedQuests,
            set.Of(Quests).Select(static payload => (payload.MemberName, payload.MemberIndex, payload.ResourceOrdinal)));
        Assert.Equal(Payload(5), set.Of(Quests)[0].Payload.ToArray());
        Assert.Empty(set.Of(OblivionPspBlockResourceScan.ItemsType));
        Assert.Empty(set.Of(OblivionPspBlockResourceScan.RulesType));
        Assert.Empty(set.Of(OblivionPspBlockResourceScan.IconsType));
        Assert.Equal(OblivionPspBlockResourceScan.BlockTypeNames, set.TypeNames);
        Assert.Empty(set.MemberNotes);
        Assert.Equal(3, set.MembersRead);
        Assert.Equal(0, set.MembersSkipped);
        Assert.Equal(0, set.MembersNotRead);
        Assert.Equal(24, set.KeptPayloadBytes);
    }

    /// <summary>
    ///     A 37-byte payload is followed by three 'X' in its chunk: exactly 37 bytes are handed over. Catches a scan that
    ///     hands over the chunk's tail after the payload (40 bytes).
    /// </summary>
    [Fact]
    public void Scan_HandsOverExactlyThePayloadLength()
    {
        var payload = Enumerable.Range(1, 37).Select(static value => (byte)value).ToArray();
        using var temp = WritePack(("Quests", Member(Wrapped(Conversation, payload))));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);

        var found = Assert.Single(OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken)
            .Of(Conversation));

        Assert.Equal(payload, found.Payload.ToArray());
        Assert.Equal(37, found.Wrapper.PayloadLength);
        Assert.Equal(3, found.Wrapper.Slack);
    }

    /// <summary>
    ///     A member whose registry declares one CZone entity and holds none is refused by the strict entry reader: it is
    ///     noted with that reason, and the member after it is still scanned. Catches a scan that throws, stops or skips
    ///     the member silently.
    /// </summary>
    [Fact]
    public void Scan_NotesAMemberTheStrictReaderRefuses()
    {
        var refused = Concat(Registry(("CZone", 1)), Wrapped(Conversation, Payload(1)));
        var good = Member(Wrapped(Conversation, Payload(2)));
        using var temp = WritePack(("Refused", refused), ("Good", good));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);

        var set = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);

        var note = Assert.Single(set.MemberNotes);
        Assert.Equal(("Refused", 0), (note.MemberName, note.MemberIndex));
        Assert.Equal("The member does not read strictly: The registry declares 1 CZone entities; the entry holds 0.",
            note.Reason);
        Assert.Equal("Good", Assert.Single(set.Of(Conversation)).MemberName);
        Assert.Equal(1, set.MembersRead);
        Assert.Equal(1, set.MembersNotRead);
    }

    /// <summary>
    ///     A string-database-shaped member (first word 2) and a 5-byte member are skipped and counted, with no note; a
    ///     12-byte member that opens like a resource chunk is entry-shaped, so its refusal is noted. Catches a scan that
    ///     notes every member it does not read, and one that skips by anything but the first word.
    /// </summary>
    [Fact]
    public void Scan_SkipsAMemberThatIsNotEntryShaped_WithoutANote()
    {
        var database = Concat(U32(2), U32(0), U32(0));
        byte[] tiny = [1, 2, 3, 4, 5];
        var junk = Concat(U32(0x0716), U32(1000), U32(0));
        var good = Member(Wrapped(Conversation, Payload(1)));
        using var temp = WritePack(("Strings.sdb", database), ("Tiny", tiny), ("Junk", junk), ("Good", good));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);

        var set = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);

        Assert.Equal(2, set.MembersSkipped);
        Assert.Equal(1, set.MembersRead);
        Assert.Equal(1, set.MembersNotRead);
        var note = Assert.Single(set.MemberNotes);
        Assert.Equal("Junk", note.MemberName);
        Assert.Equal("The member does not read strictly: Chunk 0 at 0 does not fit the 12-byte entry.", note.Reason);
        Assert.Single(set.Of(Conversation));
    }

    /// <summary>
    ///     Under an entry bound equal to the smaller member's length, that member is read and the larger one is noted and
    ///     not read. Catches a scan without the bound, or with the bound off by one.
    /// </summary>
    [Fact]
    public void Scan_NotesAMemberOverItsBound()
    {
        var small = Member(Wrapped(Conversation, Payload(1)));
        var large = Member(Wrapped(Conversation, Payload(2, 64)));
        using var temp = WritePack(("Small", small), ("Large", large));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);

        var set = OblivionPspBlockResourceScan.Scan(pack, ConversationOnly, small.Length,
            OblivionPspBlockResourceScan.MaximumKeptPayloadBytes, TestContext.Current.CancellationToken);

        var note = Assert.Single(set.MemberNotes);
        Assert.Equal("Large", note.MemberName);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                $"The member is {large.Length} bytes, more than the scan's {small.Length}-byte bound; it is not read."),
            note.Reason);
        Assert.Equal("Small", Assert.Single(set.Of(Conversation)).MemberName);
        Assert.Equal(1, set.MembersRead);
        Assert.Equal(1, set.MembersNotRead);
        Assert.Equal(0, set.MembersSkipped);
    }

    /// <summary>
    ///     The scan's own entry bound mirrors the member catalog's (64 MiB), which it no longer imports. Catches the two
    ///     drifting apart.
    /// </summary>
    [Fact]
    public void MaximumEntryBytes_EqualsTheMemberCatalogs()
    {
        Assert.Equal(64L * 1024 * 1024, OblivionPspBlockResourceScan.MaximumEntryBytes);
        Assert.Equal(OblivionPspMemberCatalog.MaximumEntryBytes, OblivionPspBlockResourceScan.MaximumEntryBytes);
    }

    /// <summary>
    ///     A refused member and a read member with one payload past the kept bound give two notes, but one member not
    ///     read: MembersRead + MembersNotRead + MembersSkipped is the member count. Catches a count of notes taken for
    ///     the members not read.
    /// </summary>
    [Fact]
    public void MembersNotRead_CountsMembers_NotNotes()
    {
        var refused = Concat(Registry(("CZone", 1)), Wrapped(Conversation, Payload(1)));
        var read = Member(Wrapped(Conversation, Payload(2, 6)), Wrapped(Conversation, Payload(3, 6)));
        using var temp = WritePack(("Refused", refused), ("Read", read));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);

        var set = OblivionPspBlockResourceScan.Scan(pack, ConversationOnly, OblivionPspBlockResourceScan.MaximumEntryBytes,
            10, TestContext.Current.CancellationToken);

        Assert.Equal(2, set.MemberNotes.Count);
        Assert.Equal(1, set.MembersNotRead);
        Assert.Equal(1, set.MembersRead);
        Assert.Equal(0, set.MembersSkipped);
        Assert.Equal(("Read", 1), (set.MemberNotes[1].MemberName, set.MemberNotes[1].MemberIndex));
    }

    /// <summary>
    ///     Under a kept bound of 10 bytes, three payloads of 6, 6 and 4 bytes: the first is kept, the second would pass
    ///     the bound and is noted, the third still fits (6 + 4 = 10). Catches a scan without the bound, one that stops
    ///     at the first payload over it, and one off by one at the edge.
    /// </summary>
    [Fact]
    public void Scan_NotesAPayloadPastTheKeptBound()
    {
        var member = Member(Wrapped(Conversation, Payload(1, 6)), Wrapped(Conversation, Payload(2, 6)),
            Wrapped(Conversation, Payload(3, 4)));
        using var temp = WritePack(("Quests", member));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);

        var set = OblivionPspBlockResourceScan.Scan(pack, ConversationOnly, OblivionPspBlockResourceScan.MaximumEntryBytes,
            10, TestContext.Current.CancellationToken);

        Assert.Equal(KeptOrdinals, set.Of(Conversation).Select(static payload => payload.ResourceOrdinal));
        Assert.Equal(10, set.KeptPayloadBytes);
        var note = Assert.Single(set.MemberNotes);
        Assert.Equal(
            "Resource 1 (rwID_CONVERSATION, 6 bytes) is not kept: the kept payloads would pass the scan's 10-byte bound.",
            note.Reason);
    }

    /// <summary>
    ///     A scan given only the conversation name refuses to answer for the quests, and for the name in another case,
    ///     instead of an empty list; the given name answers. Catches a silent empty list for a typo.
    /// </summary>
    [Fact]
    public void Of_RefusesANameTheScanWasNotGiven()
    {
        using var temp = WritePack(("Quests", Member(Wrapped(Quests, Payload(1)))));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);

        var set = OblivionPspBlockResourceScan.Scan(pack, ConversationOnly, OblivionPspBlockResourceScan.MaximumEntryBytes,
            OblivionPspBlockResourceScan.MaximumKeptPayloadBytes, TestContext.Current.CancellationToken);

        Assert.Equal(ConversationOnly, set.TypeNames);
        Assert.Empty(set.Of(Conversation));
        Assert.Throws<ArgumentException>(() => set.Of(Quests));
        Assert.Throws<ArgumentException>(() => set.Of("rwid_conversation"));
    }

    /// <summary>A cancelled token stops the scan before its first member.</summary>
    [Fact]
    public void Scan_ChecksTheTokenBeforeEachMember()
    {
        using var temp = WritePack(("Quests", Member(Wrapped(Conversation, Payload(1)))));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => OblivionPspBlockResourceScan.Scan(pack, source.Token));
    }

    /// <summary>A payload of <paramref name="length" /> bytes, each <paramref name="fill" />.</summary>
    private static byte[] Payload(byte fill, int length = 8)
    {
        var payload = new byte[length];
        payload.AsSpan().Fill(fill);
        return payload;
    }
}
