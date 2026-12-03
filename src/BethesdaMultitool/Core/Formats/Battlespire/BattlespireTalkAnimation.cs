using System.Buffers.Binary;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>Why a talker animates with a two-letter code on the talk screen.</summary>
internal enum BattlespireTalkAnimationReason
{
    /// <summary>A spawn marker's monster: the code of the kind its STRU 0x6A record names (0x58ADF..0x58AF6).</summary>
    Kind,

    /// <summary>A spawn marker with no STRU 0x6A record: one of the four kinds the game draws from (0x464C3).</summary>
    RandomKind,

    /// <summary>Any other talker: the first two letters of its talk prefix (0x585A4..0x585B6).</summary>
    Prefix,

    /// <summary>A row of the static monster table with no placed talker (BattlespireTalkInstall.StaticRows).</summary>
    Static
}

/// <summary>One code a conversation's talkers animate with, how many placed talkers use it, and why.</summary>
/// <param name="Code">
///     The two letters, upper-cased ("SK"): the clips are <c>SKTALK0n.FLC</c> and <c>SKWAIT0n.FLC</c>.
/// </param>
/// <param name="Talkers">The placed talkers that open the conversation with this code (0 for a static row).</param>
/// <param name="Reason">Why the first of them uses it.</param>
internal sealed record BattlespireTalkAnimationCode(string Code, int Talkers, BattlespireTalkAnimationReason Reason);

/// <summary>
///     Which FLC.BSA clips a conversation's talk screen plays (BS-DIALOGUE-SPRITE; read: sub_58043 and sub_584c6 of
///     GAME.EXE, re-read by the verification). The game knows its talker: a monster (object type 0x12) animates with
///     its kind's code (0 SK to 15 DL, the strings at 0xF1C86), any other talker with the first two letters of its
///     prefix, found ignoring case (stricmp 0x7816C: <c>ch1</c> finds CHTALK00.FLC). A FLAD whose FILN opens with
///     <c>monster1</c> or <c>monster2</c> (8-character strnicmp, 0x25841, 0x258C9) is a spawn marker; its monster takes
///     the marker's id and the kind of the first STRU 0x6A record filed with that id, its first RAWD dword minus 1
///     (0x24A0E..0x24A62, 0x469F2..0x46A30, 0x46474); a dword of 0 is refused ("Invalid monster override", 0x463B9) and
///     a dword past the table is never guessed; a marker with no such record takes one of four kinds at random
///     (0xE80A1, row <c>[0xDA43A]</c>; row n is level Ln by our reading, which decides only DG1's two markers).
///     <para>
///         The Dialogue view shows one conversation, which several talkers can open, so the code it shows is ours,
///         labelled so: the code most of the placed talkers that open it use (either sex; a random kind counted once
///         per candidate), a tie going to the two letters of the prefix that opens it first, then to ordinal order;
///         with no placed talker, the first static row's (Talkers 0). The other codes are listed in its Details.
///     </para>
/// </summary>
internal sealed class BattlespireTalkAnimation
{
    /// <summary>
    ///     The STRU record kind holding a spawn marker's monster kind, plus 1 (0x24A0E: <c>cmp kind, 0x6A</c>).
    /// </summary>
    public const int KindRecord = 0x6A;

    private BattlespireTalkAnimation(IReadOnlyList<BattlespireTalkAnimationCode> codes)
    {
        Codes = codes;
    }

    /// <summary>The sixteen kind codes at 0xF1C86 + 4 x kind (kind 0 Scamp to 15 Daedra Lord).</summary>
    public static IReadOnlyList<string> KindCodes { get; } =
        ["SK", "VM", "DR", "SD", "SN", "GH", "WR", "MD", "FR", "FT", "MA", "CF", "SR", "DS", "ML", "DL"];

    /// <summary>
    ///     The bytes at 0xE80A1, four kinds per row: a marker with no kind record draws one of its row's four.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<int>> RandomKindRows { get; } =
    [
        [0, 0, 0, 0], [0, 1, 0, 1], [0, 1, 2, 3], [4, 5, 6, 7], [2, 8, 9, 12], [8, 8, 9, 9], [11, 10, 14, 12],
        [6, 13, 14, 15], [6, 13, 14, 15]
    ];

    /// <summary>A conversation no talker or static row gives a code.</summary>
    public static BattlespireTalkAnimation None { get; } = new([]);

    /// <summary>The codes, the shown one first; empty for <see cref="None" />.</summary>
    public IReadOnlyList<BattlespireTalkAnimationCode> Codes { get; }

    /// <summary>The code the speaker box plays (ours, see the type remarks), or null.</summary>
    public string? Shown => Codes.Count > 0 ? Codes[0].Code : null;

    /// <summary>The Details words: the shown code, then the others ("WR; also SN, GH, MD"); null for none.</summary>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words, or null.</returns>
    public string? Words(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        if (Shown is not { } shown)
        {
            return null;
        }

        return Codes.Count == 1
            ? shown
            : strings.Format("Dialogue_Battlespire_Animation_Also", shown,
                string.Join(", ", Codes.Skip(1).Select(static code => code.Code)));
    }

    /// <summary>Whether a talker record is a spawn marker: a FLAD whose FILN opens with monster1 or monster2.</summary>
    /// <param name="owner">The record's tag ("OBJD" or "FLAD").</param>
    /// <param name="sprite">The FLAD's FILN, or null.</param>
    /// <returns>True for a marker.</returns>
    public static bool IsSpawnMarker(string owner, string? sprite)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return owner == "FLAD" && sprite is not null &&
               (sprite.StartsWith("monster1", StringComparison.OrdinalIgnoreCase) ||
                sprite.StartsWith("monster2", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A level's kind records: per IDNB id, the first RAWD dword of the first STRU 0x6A record of an OBJD or FLAD
    ///     filed with it, in file order (the BS6 loader files them so, and the spawn takes the first match).
    /// </summary>
    /// <param name="level">The level.</param>
    /// <returns>The dwords by id.</returns>
    public static Dictionary<int, int> KindRecordsOf(Bs6File level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var kinds = new Dictionary<int, int>();
        foreach (var group in level.Root.Children.Where(static chunk => chunk.Tag is "OBJS" or "FLAS"))
        {
            foreach (var parent in group.Children.Where(static chunk => chunk.Tag is "OBJD" or "FLAD"))
            {
                var id = parent.Children.FirstOrDefault(static chunk => chunk.Tag == "IDNB") is { } idChunk &&
                         idChunk.Payload.Length >= 4
                    ? BinaryPrimitives.ReadInt32LittleEndian(idChunk.Payload.Span)
                    : 0;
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
                        else if (chunk.Tag == "RAWD" && kind == KindRecord && chunk.Payload.Length >= 4)
                        {
                            kinds.TryAdd(id, BinaryPrimitives.ReadInt32LittleEndian(chunk.Payload.Span));
                        }
                    }
                }
            }
        }

        return kinds;
    }

    /// <summary>
    ///     The codes one talker animates with: a marker's kind (none for a refused or out-of-table dword), each of its
    ///     row's kinds when it has no kind record (none when its level has no row), else its prefix's two letters.
    /// </summary>
    /// <param name="talker">The talker.</param>
    /// <param name="kindRecords">Its level's kind records (<see cref="KindRecordsOf" />).</param>
    /// <returns>The codes, each once, with why.</returns>
    public static List<(string Code, BattlespireTalkAnimationReason Reason)> CodesOf(BattlespireTalker talker,
        Dictionary<int, int> kindRecords)
    {
        ArgumentNullException.ThrowIfNull(talker);
        ArgumentNullException.ThrowIfNull(kindRecords);
        if (!IsSpawnMarker(talker.Owner, talker.Sprite))
        {
            return talker.Prefix.Length >= 2
                ? [(talker.Prefix[..2].ToUpperInvariant(), BattlespireTalkAnimationReason.Prefix)]
                : [];
        }

        if (kindRecords.TryGetValue(talker.Id, out var dword))
        {
            return dword >= 1 && dword <= KindCodes.Count
                ? [(KindCodes[dword - 1], BattlespireTalkAnimationReason.Kind)]
                : [];
        }

        return RowOf(talker.Level) is { } row
            ? row.Distinct()
                .Select(static kind => (KindCodes[kind], BattlespireTalkAnimationReason.RandomKind))
                .ToList()
            : [];
    }

    /// <summary>
    ///     Every conversation's codes (see the type remarks), keyed by the conversation object: each placed talker
    ///     counted for the conversations its prefix opens for either sex, then each static row's code with no talker.
    /// </summary>
    /// <param name="install">The install's talk.</param>
    /// <param name="levels">The levels the talkers were read from, in the same order.</param>
    /// <returns>The animations; a conversation with no code is absent.</returns>
    public static Dictionary<BattlespireTalkConversation, BattlespireTalkAnimation> Census(
        BattlespireTalkInstall install, IReadOnlyList<Bs6File> levels)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(levels);
        var records = new Dictionary<string, Dictionary<int, int>>(StringComparer.Ordinal);
        foreach (var level in levels)
        {
            records.TryAdd(level.Name, KindRecordsOf(level));
        }

        var tallies = new Dictionary<BattlespireTalkConversation, List<(string Code, int Talkers,
            BattlespireTalkAnimationReason Reason)>>(ReferenceEqualityComparer.Instance);
        foreach (var talker in install.Talkers)
        {
            var kinds = records.GetValueOrDefault(talker.Level) ?? [];
            var codes = CodesOf(talker, kinds);
            foreach (var conversation in Opened(install, talker.Prefix))
            {
                var tally = TallyOf(tallies, conversation);
                foreach (var (code, reason) in codes)
                {
                    var at = tally.FindIndex(entry => entry.Code == code);
                    if (at < 0)
                    {
                        tally.Add((code, 1, reason));
                    }
                    else
                    {
                        tally[at] = (tally[at].Code, tally[at].Talkers + 1, tally[at].Reason);
                    }
                }
            }
        }

        foreach (var (kind, prefix) in BattlespireTalkInstall.StaticRows.SelectMany(static row => row))
        {
            foreach (var conversation in Opened(install, prefix))
            {
                var tally = TallyOf(tallies, conversation);
                if (!tally.Exists(entry => entry.Code == KindCodes[kind]))
                {
                    tally.Add((KindCodes[kind], 0, BattlespireTalkAnimationReason.Static));
                }
            }
        }

        var owners = Owners(install);
        var animations = new Dictionary<BattlespireTalkConversation, BattlespireTalkAnimation>(
            ReferenceEqualityComparer.Instance);
        foreach (var (conversation, tally) in tallies)
        {
            var letters = owners.TryGetValue(conversation, out var owner) && owner.Length >= 2
                ? owner[..2].ToUpperInvariant()
                : string.Empty;
            var placed = tally.Where(static entry => entry.Talkers > 0)
                .OrderByDescending(static entry => entry.Talkers)
                .ThenBy(entry => entry.Code == letters ? 0 : 1)
                .ThenBy(static entry => entry.Code, StringComparer.Ordinal);
            var codes = placed.Concat(tally.Where(static entry => entry.Talkers == 0))
                .Select(static entry => new BattlespireTalkAnimationCode(entry.Code, entry.Talkers, entry.Reason))
                .ToList();
            if (codes.Count > 0)
            {
                animations[conversation] = new BattlespireTalkAnimation(codes);
            }
        }

        return animations;
    }

    /// <summary>The kinds of a level's random row: level Ln is row n (ours, inferred), or null.</summary>
    private static IReadOnlyList<int>? RowOf(string level)
    {
        if (level.Length < 2 || char.ToUpperInvariant(level[0]) != 'L')
        {
            return null;
        }

        var row = 0;
        var at = 1;
        while (at < level.Length && char.IsAsciiDigit(level[at]))
        {
            row = row * 10 + (level[at] - '0');
            if (row >= RandomKindRows.Count)
            {
                return null;
            }

            at++;
        }

        return at > 1 ? RandomKindRows[row] : null;
    }

    /// <summary>The distinct conversations a prefix opens for either sex.</summary>
    private static List<BattlespireTalkConversation> Opened(BattlespireTalkInstall install, string prefix)
    {
        var opened = new List<BattlespireTalkConversation>(2);
        foreach (var sex in "MF")
        {
            if (install.ConversationOf(prefix, sex) is { } conversation &&
                !opened.Exists(existing => ReferenceEquals(existing, conversation)))
            {
                opened.Add(conversation);
            }
        }

        return opened;
    }

    /// <summary>
    ///     Each conversation's owner: the first prefix in ordinal order that opens it (the view's node owner).
    /// </summary>
    private static Dictionary<BattlespireTalkConversation, string> Owners(BattlespireTalkInstall install)
    {
        var owners = new Dictionary<BattlespireTalkConversation, string>(ReferenceEqualityComparer.Instance);
        foreach (var prefix in install.Prefixes)
        {
            foreach (var conversation in Opened(install, prefix))
            {
                owners.TryAdd(conversation, prefix);
            }
        }

        return owners;
    }

    private static List<(string Code, int Talkers, BattlespireTalkAnimationReason Reason)> TallyOf(
        Dictionary<BattlespireTalkConversation, List<(string Code, int Talkers, BattlespireTalkAnimationReason Reason)>>
            tallies, BattlespireTalkConversation conversation)
    {
        if (!tallies.TryGetValue(conversation, out var tally))
        {
            tally = [];
            tallies[conversation] = tally;
        }

        return tally;
    }
}
