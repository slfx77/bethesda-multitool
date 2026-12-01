using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>An object of a level that names a talk prefix: a STRU record of kind 0x6C under an OBJD or a FLAD.</summary>
/// <param name="Level">The BS6.BSA entry's name ("L1.BS6").</param>
/// <param name="Owner">"OBJD" or "FLAD".</param>
/// <param name="Id">The owner's IDNB (the key GAME.EXE's table at 0xFE684 holds).</param>
/// <param name="Prefix">The prefix as stored (any case: <c>sr5</c>, <c>SR2</c>, <c>Vm2</c>).</param>
/// <param name="Sprite">A FLAD's FILN, or null.</param>
internal sealed record BattlespireTalker(string Level, string Owner, int Id, string Prefix, string? Sprite);

/// <summary>A level object that sets a talk flag when used: a STRU record of kind 0x77 (READ 7.3).</summary>
/// <param name="Level">The BS6.BSA entry's name.</param>
/// <param name="Owner">"OBJD" or "FLAD".</param>
/// <param name="Id">The owner's IDNB.</param>
/// <param name="Flag">The flag's name, <c>&amp;</c> dropped.</param>
/// <param name="Hash">The flag's hash.</param>
internal sealed record BattlespireTalkObjectFlag(string Level, string Owner, int Id, string Flag, uint Hash);

/// <summary>
///     A flag GAME.EXE keeps itself (sub_59935 from the table at 0xF185C, and sub_5ae82): an item test on the player's
///     container, or the player's sex, or SkelServe, which every refresh forces to 0.
/// </summary>
/// <param name="Name">The flag's name.</param>
/// <param name="Items">
///     The items it tests, each (type, id), id -1 for any item of the type; all must be carried. Empty for the sex and
///     SkelServe.
/// </param>
/// <param name="Negated">Whether the result is negated (bit 0 of +0x28: NotReiver, NotArmor).</param>
internal sealed record BattlespireTalkBuiltIn(string Name, IReadOnlyList<(int Type, int Id)> Items, bool Negated);

/// <summary>What writes a flag.</summary>
internal enum BattlespireTalkFlagSourceKind
{
    /// <summary>The SET1 of a reply some step offers.</summary>
    Reply,

    /// <summary>The SET1 of a table line no step of any conversation offers.</summary>
    UnofferedReply,

    /// <summary>A level object used (STRU 0x77).</summary>
    LevelObject,

    /// <summary>The game itself (an item test or the player's sex).</summary>
    BuiltIn,

    /// <summary>The game itself, always 0 (SkelServe).</summary>
    ForcedOff
}

/// <summary>One writer of a flag.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="File">The table (a reply) or the level (an object); empty for a built-in.</param>
/// <param name="Name">The reply's Replycode, the object's chunk tag ("OBJD" or "FLAD"), or the built-in's name.</param>
/// <param name="Id">A level object's IDNB (L1's cogpage object, 450); 0 for any other writer.</param>
internal sealed record BattlespireTalkFlagSource(
    BattlespireTalkFlagSourceKind Kind,
    string File,
    string Name,
    int Id = 0);

/// <summary>A talk flag: every spelling of its hash, what tests it and what writes it.</summary>
internal sealed class BattlespireTalkFlag
{
    /// <summary>The flag's hash (the game's identity of a flag).</summary>
    public required uint Hash { get; init; }

    /// <summary>The first spelling met.</summary>
    public required string Name { get; init; }

    /// <summary>How many CHECK operands and talkcheck conditions of the conversations name it.</summary>
    public int Tested { get; set; }

    /// <summary>Its writers; empty when nothing writes it, so it always reads 0.</summary>
    public List<BattlespireTalkFlagSource> Sources { get; } = [];

    /// <summary>The talkcheck files that declare it local to their talker.</summary>
    public List<string> DeclaredBy { get; } = [];
}

/// <summary>
///     Every talker of a Battlespire install and its conversations as GAME.EXE reads them
///     (docs/formats/battlespire-game-exe-talk-20261201.md): the prefixes the levels' STRU 0x6C records name, those of
///     the static monster table, the files each opens for either sex (<see cref="BattlespireTalkFiles" />), one
///     conversation per distinct pair of files (<see cref="BattlespireTalkConversation" />), the level objects that
///     set flags (STRU 0x77), and a census of every flag the conversations test with what writes it.
/// </summary>
internal sealed class BattlespireTalkInstall
{
    /// <summary>The STRU record kind naming a talk prefix (0x24A9F: <c>cmp kind, 0x6C</c>).</summary>
    public const int TalkerKind = 0x6C;

    /// <summary>The STRU record kind naming a flag a used object sets (0x24D7E..0x24DFD).</summary>
    public const int FlagKind = 0x77;

    /// <summary>
    ///     The static table at 0xF1CC6: per value of the level counter <c>[0xDA43A]</c> (1 to 8; rows 9 on are empty),
    ///     five (kind, prefix) entries; a monster with no STRU prefix takes the first entry of its kind. Row n is level Ln
    ///     by our reading of their prefixes (Inferred).
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<(int Kind, string Prefix)>> StaticRows { get; } =
    [
        [(0, "SK1"), (1, "VM1"), (2, "DR1"), (2, "DR1"), (2, "DR1")],
        [(0, "SK2"), (1, "VM2"), (2, "DR2"), (3, "SD1"), (3, "SD1")],
        [(4, "SN1"), (5, "GH1"), (6, "WR1"), (7, "MD1"), (7, "MD1")],
        [(8, "FR1"), (9, "FT1"), (2, "DR4"), (12, "SR1"), (13, "DS5")],
        [(8, "FR2"), (9, "FT2"), (13, "DS1"), (10, "MA1"), (10, "MA1")],
        [(11, "CF1"), (10, "MA3"), (12, "SR5"), (14, "ML1"), (14, "ML1")],
        [(14, "ML2"), (15, "DL1"), (13, "DS3"), (6, "WR2"), (6, "WR2")],
        [(14, "ML2"), (15, "DL1"), (13, "DS3"), (6, "WR2"), (6, "WR2")]
    ];

    /// <summary>
    ///     The 22 named flags of the built-in table at 0xF185C (26 records; a nameless record ANDs into the next: Armor and
    ///     NotArmor take three each), then PCMale, PCFemale and SkelServe, which sub_5ae82 keeps.
    /// </summary>
    public static IReadOnlyList<BattlespireTalkBuiltIn> BuiltIns { get; } =
    [
        new("Tayem", [(31, 9020), (31, 9046)], false),
        new("Cess", [(31, 9003), (31, 9029)], false),
        new("Payem", [(31, 9016), (31, 9042)], false),
        new("Iya", [(31, 9009), (31, 9035)], false),
        new("WarAxe", [(6, 9412)], false),
        new("Dagger", [(0, 9405)], false),
        new("Reiver", [(3, 8011)], false),
        new("NotReiver", [(3, 8011)], true),
        new("Case", [(40, -1)], false),
        new("WearAmuletD", [(31, 9004), (31, 9030)], false),
        new("WearAmuletM", [(31, 9013), (31, 9039)], false),
        new("WearAmuletR", [(31, 9018), (31, 9044)], false),
        new("WearAmuletZ", [(31, 9026), (31, 9052)], false),
        new("WearAmuletW", [(31, 9023), (31, 9049)], false),
        new("WearAmuletH", [(31, 9008), (31, 9034)], false),
        new("WearAmuletO", [(31, 9015), (31, 9041)], false),
        new("WearAmuletU", [(31, 9021), (31, 9047)], false),
        new("Scourge", [(7, 2017)], false),
        new("InvVoidguide1", [(30, -1)], false),
        new("Armor", [(24, 5010), (25, 5011), (26, 5012), (27, 5013), (28, 5014), (29, 5015)], false),
        new("NotArmor", [(24, 5010), (25, 5011), (26, 5012), (27, 5013), (28, 5014), (29, 5015)], true),
        new("Pauldron", [(26, 1011)], false),
        new("PCMale", [], false),
        new("PCFemale", [], false),
        new("SkelServe", [], false)
    ];

    /// <summary>The chunk groups whose records may carry STRU records, with their record's tag.</summary>
    private static readonly (string Group, string Owner)[] RecordOwners = [("OBJS", "OBJD"), ("FLAS", "FLAD")];

    /// <summary>The flag every refresh forces to 0 (0x5AF5A..0x5AF6F).</summary>
    public const string ForcedOffFlag = "SkelServe";

    private readonly Dictionary<string, BattlespireTalkConversation> _byPair;

    private BattlespireTalkInstall(List<string> names, List<BattlespireTalker> talkers,
        List<BattlespireTalkObjectFlag> objectFlags, List<string> prefixes,
        Dictionary<string, BattlespireTalkConversation> byPair, List<BattlespireTalkConversation> conversations,
        Dictionary<uint, BattlespireTalkFlag> flags)
    {
        Names = names;
        Talkers = talkers;
        ObjectFlags = objectFlags;
        Prefixes = prefixes;
        _byPair = byPair;
        Conversations = conversations;
        Flags = flags;
    }

    /// <summary>TXT.BSA's entry names in directory order.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>Every STRU 0x6C record, by level in BS6.BSA order, then OBJS before FLAS, then file order.</summary>
    public IReadOnlyList<BattlespireTalker> Talkers { get; }

    /// <summary>Every STRU 0x77 record, in the same order.</summary>
    public IReadOnlyList<BattlespireTalkObjectFlag> ObjectFlags { get; }

    /// <summary>The prefixes a level or the static table asks for, upper-cased, in ordinal order.</summary>
    public IReadOnlyList<string> Prefixes { get; }

    /// <summary>One conversation per distinct (talkcheck file, table) pair the prefixes open, by prefix then sex.</summary>
    public IReadOnlyList<BattlespireTalkConversation> Conversations { get; }

    /// <summary>Every flag the conversations test or write, by hash.</summary>
    public IReadOnlyDictionary<uint, BattlespireTalkFlag> Flags { get; }

    /// <summary>The conversation a prefix opens for a sex letter, or null when it opens no table or no talkcheck file.</summary>
    /// <param name="prefix">The prefix (any case).</param>
    /// <param name="sex">'M' or 'F'.</param>
    /// <returns>The conversation, or null.</returns>
    public BattlespireTalkConversation? ConversationOf(string prefix, char sex)
    {
        var files = BattlespireTalkFiles.Choose(Names, prefix, sex);
        return files is { Check: { } check, Table: { } table }
            ? _byPair.GetValueOrDefault(PairKey(check, table))
            : null;
    }

    /// <summary>Reads an install's GAMEDATA: TXT.BSA and BS6.BSA (an absent archive reads as empty).</summary>
    /// <param name="dataRoot">The GAMEDATA folder.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The talk of the install.</returns>
    public static BattlespireTalkInstall Read(string dataRoot, CancellationToken cancellationToken = default)
    {
        var (texts, levels) = ReadArchives(dataRoot, cancellationToken);
        return Build(texts, levels, cancellationToken);
    }

    /// <summary>
    ///     What <see cref="Read" /> reads of an install's GAMEDATA: TXT.BSA's entries in directory order and BS6.BSA's
    ///     levels in archive order (an absent archive reads as empty; an entry that is no level is left out). The
    ///     Dialogue view reads them so it keeps the tables' bytes beside the talk (BattlespireDialogueView).
    /// </summary>
    /// <param name="dataRoot">The GAMEDATA folder.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The texts and the levels.</returns>
    public static (List<(string Name, byte[] Bytes)> Texts, List<Bs6File> Levels) ReadArchives(string dataRoot,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        var texts = new List<(string Name, byte[] Bytes)>();
        if (HostPath.TryResolveExisting(dataRoot, "TXT.BSA") is { } textPath && File.Exists(textPath))
        {
            using var archive = ArchiveReader.Open(textPath);
            foreach (var entry in archive.ListFiles())
            {
                cancellationToken.ThrowIfCancellationRequested();
                texts.Add((entry.Name, archive.ReadFile(entry.FullPath) ?? []));
            }
        }

        var levels = new List<Bs6File>();
        if (HostPath.TryResolveExisting(dataRoot, "BS6.BSA") is { } levelPath && File.Exists(levelPath))
        {
            using var archive = ArchiveReader.Open(levelPath);
            foreach (var entry in archive.ListFiles())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (archive.ReadFile(entry.FullPath) is not { } bytes)
                {
                    continue;
                }

                try
                {
                    levels.Add(Bs6File.Parse(bytes, entry.Name));
                }
                catch (InvalidDataException)
                {
                    // Two retail entries are not levels (ADR.TXT, C).
                }
            }
        }

        return (texts, levels);
    }

    /// <summary>The talk of TXT.BSA's entries and BS6.BSA's levels.</summary>
    /// <param name="texts">TXT.BSA's entries in directory order.</param>
    /// <param name="levels">The levels in BS6.BSA order.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The talk of the install.</returns>
    public static BattlespireTalkInstall Build(IReadOnlyList<(string Name, byte[] Bytes)> texts,
        IReadOnlyList<Bs6File> levels, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(levels);
        var names = texts.Select(static text => text.Name).ToList();
        var bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (name, content) in texts)
        {
            bytes.TryAdd(name, content);
        }

        var talkers = new List<BattlespireTalker>();
        var objectFlags = new List<BattlespireTalkObjectFlag>();
        foreach (var level in levels)
        {
            ReadRecords(level, talkers, objectFlags);
        }

        var prefixes = talkers.Select(static talker => talker.Prefix.ToUpperInvariant())
            .Concat(StaticRows.SelectMany(static row => row).Select(static entry => entry.Prefix))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        var loaded = new Dictionary<string, BattlespireTalkText>(StringComparer.Ordinal);
        var byPair = new Dictionary<string, BattlespireTalkConversation>(StringComparer.Ordinal);
        var conversations = new List<BattlespireTalkConversation>();
        foreach (var prefix in prefixes)
        {
            foreach (var sex in "MF")
            {
                cancellationToken.ThrowIfCancellationRequested();
                var files = BattlespireTalkFiles.Choose(names, prefix, sex);
                if (files is not { Check: { } check, Table: { } table } || byPair.ContainsKey(PairKey(check, table)))
                {
                    continue;
                }

                var conversation = BattlespireTalkConversation.Read(Text(loaded, bytes, check),
                    Text(loaded, bytes, table));
                byPair[PairKey(check, table)] = conversation;
                conversations.Add(conversation);
            }
        }

        var flags = Census(conversations, loaded, objectFlags);
        return new BattlespireTalkInstall(names, talkers, objectFlags, prefixes, byPair, conversations, flags);
    }

    /// <summary>The loaded text of an entry, made once.</summary>
    private static BattlespireTalkText Text(Dictionary<string, BattlespireTalkText> made,
        Dictionary<string, byte[]> bytes, string name)
    {
        if (!made.TryGetValue(name, out var text))
        {
            text = new BattlespireTalkText(name, bytes.GetValueOrDefault(name) ?? []);
            made[name] = text;
        }

        return text;
    }

    private static string PairKey(string check, string table)
    {
        return check + "|" + table;
    }

    /// <summary>
    ///     A level's talkers (STRU 0x6C) and flag objects (STRU 0x77), in the order <see cref="Talkers" /> keeps.
    /// </summary>
    /// <param name="level">The level.</param>
    /// <returns>Its talkers and flag objects.</returns>
    public static (List<BattlespireTalker> Talkers, List<BattlespireTalkObjectFlag> Flags) RecordsOf(Bs6File level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var talkers = new List<BattlespireTalker>();
        var flags = new List<BattlespireTalkObjectFlag>();
        ReadRecords(level, talkers, flags);
        return (talkers, flags);
    }

    /// <summary>The STRU records under the level's OBJDs and FLADs: a RAWD read under its group's latest IDNB.</summary>
    private static void ReadRecords(Bs6File level, List<BattlespireTalker> talkers,
        List<BattlespireTalkObjectFlag> objectFlags)
    {
        foreach (var (group, owner) in RecordOwners)
        {
            var parents = level.Root.Children.FirstOrDefault(chunk => chunk.Tag == group)?.Children
                .Where(chunk => chunk.Tag == owner) ?? [];
            foreach (var parent in parents)
            {
                var id = parent.Children.FirstOrDefault(static chunk => chunk.Tag == "IDNB") is { } idChunk &&
                         idChunk.Payload.Length >= 4
                    ? BinaryPrimitives.ReadInt32LittleEndian(idChunk.Payload.Span)
                    : 0;
                var sprite = parent.Children.FirstOrDefault(static chunk => chunk.Tag == "FILN") is { } nameChunk
                    ? CString(nameChunk.Payload.Span)
                    : null;
                foreach (var stru in parent.Children.Where(static chunk => chunk.Tag == "STRU"))
                {
                    int? kind = null;
                    foreach (var chunk in stru.Children)
                    {
                        if (chunk.Tag == "IDNB")
                        {
                            kind = chunk.Payload.Length >= 4
                                ? BinaryPrimitives.ReadInt32LittleEndian(chunk.Payload.Span)
                                : null;
                        }
                        else if (chunk.Tag == "RAWD" && kind == TalkerKind)
                        {
                            talkers.Add(new BattlespireTalker(level.Name, owner, id, CString(chunk.Payload.Span),
                                sprite));
                        }
                        else if (chunk.Tag == "RAWD" && kind == FlagKind)
                        {
                            var flag = CString(chunk.Payload.Span).TrimStart('&');
                            objectFlags.Add(new BattlespireTalkObjectFlag(level.Name, owner, id, flag,
                                BattlespireTalkText.Hash(flag)));
                        }
                    }
                }
            }
        }
    }

    private static string CString(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return System.Text.Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }

    /// <summary>
    ///     Every flag the conversations test (talkcheck conditions, the offered replies' CHECKs) or write: the offered
    ///     replies' SET1, the other table lines' SET1 (a line that starts with a tab and holds a Replycode), the level
    ///     objects, the built-ins.
    /// </summary>
    private static Dictionary<uint, BattlespireTalkFlag> Census(List<BattlespireTalkConversation> conversations,
        Dictionary<string, BattlespireTalkText> texts, List<BattlespireTalkObjectFlag> objectFlags)
    {
        var flags = new Dictionary<uint, BattlespireTalkFlag>();
        foreach (var conversation in conversations)
        {
            foreach (var start in conversation.Starts)
            {
                Test(flags, start.Condition);
            }

            foreach (var name in conversation.Declared)
            {
                FlagOf(flags, BattlespireTalkText.Hash(name), name).DeclaredBy.Add(conversation.CheckName);
            }

            foreach (var reply in conversation.Steps.SelectMany(static step => step.Replies))
            {
                foreach (var check in reply.Checks)
                {
                    Test(flags, check);
                }

                if (reply.Set is { } set)
                {
                    AddSource(FlagOf(flags, set.Hash, set.Flag),
                        new BattlespireTalkFlagSource(BattlespireTalkFlagSourceKind.Reply, conversation.TableName,
                            reply.Replycode));
                }
            }
        }

        foreach (var table in conversations.Select(static conversation => conversation.TableName)
                     .Distinct(StringComparer.Ordinal))
        {
            var text = texts[table];
            foreach (var start in text.LineStarts.Skip(2))
            {
                if (text.At(start) != BattlespireTalkText.Terminator || text.Column(start, 3, 0) is not { } column ||
                    text.At(column) <= 0 || BattlespireTalkReply.Read(text, column, 0) is not { Set: { } set } reply)
                {
                    continue;
                }

                var flag = FlagOf(flags, set.Hash, set.Flag);
                if (!flag.Sources.Exists(source => source.File == table && source.Name == reply.Replycode))
                {
                    AddSource(flag, new BattlespireTalkFlagSource(BattlespireTalkFlagSourceKind.UnofferedReply, table,
                        reply.Replycode));
                }
            }
        }

        foreach (var objectFlag in objectFlags)
        {
            AddSource(FlagOf(flags, objectFlag.Hash, objectFlag.Flag),
                new BattlespireTalkFlagSource(BattlespireTalkFlagSourceKind.LevelObject, objectFlag.Level,
                    objectFlag.Owner, objectFlag.Id));
        }

        foreach (var builtIn in BuiltIns)
        {
            var hash = BattlespireTalkText.Hash(builtIn.Name);
            if (flags.TryGetValue(hash, out var flag))
            {
                AddSource(flag, new BattlespireTalkFlagSource(
                    builtIn.Name == ForcedOffFlag
                        ? BattlespireTalkFlagSourceKind.ForcedOff
                        : BattlespireTalkFlagSourceKind.BuiltIn, string.Empty, builtIn.Name));
            }
        }

        return flags;
    }

    private static void Test(Dictionary<uint, BattlespireTalkFlag> flags, BattlespireTalkCheck? check)
    {
        if (check is null)
        {
            return;
        }

        foreach (var token in check.Tokens.Where(static token => token.Kind == BattlespireTalkTokenKind.Flag))
        {
            FlagOf(flags, token.Hash, token.Text.TrimStart('&')).Tested++;
        }
    }

    private static BattlespireTalkFlag FlagOf(Dictionary<uint, BattlespireTalkFlag> flags, uint hash, string name)
    {
        if (!flags.TryGetValue(hash, out var flag))
        {
            flag = new BattlespireTalkFlag
            {
                Hash = hash,
                Name = name
            };
            flags[hash] = flag;
        }

        return flag;
    }

    private static void AddSource(BattlespireTalkFlag flag, BattlespireTalkFlagSource source)
    {
        if (!flag.Sources.Contains(source))
        {
            flag.Sources.Add(source);
        }
    }
}
