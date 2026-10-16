using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>The role FALL.EXE itself gives a quest message id, whatever the program does with it.</summary>
internal enum DaggerfallQuestEngineMessage
{
    /// <summary>The engine gives the id no role of its own.</summary>
    None,

    /// <summary>
    ///     1000, 1001 and 1002: the offer (read by the 2026-10-13 investigator; which of the three is which is not
    ///     read).
    /// </summary>
    Offer,

    /// <summary>1004: op 4 (give pc) shows it (read and verified 2026-10-13).</summary>
    GivePc,

    /// <summary>1005: shown after a load (1.07 0x4C053; read by the 2026-10-13 investigator).</summary>
    AfterLoad,

    /// <summary>
    ///     1006 and 1007: op 6 (end quest) shows one of the two, chosen by the header's reward-given bit, which op 4 sets
    ///     (1.07 0x29CBE; read and verified 2026-10-13).
    /// </summary>
    EndQuest
}

/// <summary>One place the program uses a message id (<see cref="DaggerfallQbnFile.MessageReferences" />).</summary>
/// <param name="Source">The field or opcode slot that carries the id.</param>
/// <param name="RecordIndex">The action, item, NPC or place index.</param>
/// <param name="Subject">
///     Where, as the listing names it: <c>#12</c> for an action, the record's display name (<c>I2:letter</c>) for a
///     record field.
/// </param>
/// <param name="Opcode">The action's opcode name and dispatch marker, or null for a record field.</param>
internal sealed record DaggerfallQuestMessageUse(DaggerfallQbnMessageSource Source, int RecordIndex, string Subject,
    string? Opcode);

/// <summary>One macro of a message, and the record the game's symbol lookup finds for it.</summary>
/// <param name="Macro">The macro as the scanner read it.</param>
/// <param name="Target">
///     The first item, place, NPC, foe or clock carrying the macro's hash, in the order FALL.EXE's lookup (qkey) searches
///     them (<see cref="DaggerfallQbnFile.FindByHash" />); null when none does (states are never searched).
/// </param>
/// <param name="TargetLabel">The target's display name, or null.</param>
internal sealed record DaggerfallQuestMacro(DaggerfallQrcMacro Macro, DaggerfallQbnRecord? Target, string? TargetLabel)
{
    /// <summary>The macro as written in the text: <c>_qgiver_</c>, <c>__qgiver_</c>, <c>=qgiver_</c>.</summary>
    public string Written
    {
        get
        {
            var second = Macro.SecondName is null ? string.Empty : "`" + Macro.SecondName;
            var close = Macro.IsTerminated ? "_" : string.Empty;
            return new string((char)Macro.Opener, Macro.RunLength) + Macro.Name + second + close;
        }
    }

    /// <summary>
    ///     The macro and what it names, as the listing would say it: <c>_qgiver_ -&gt; P0:qgiver (mode 0x00)</c>, or
    ///     <c>_x_ -&gt; no item, place, NPC, foe or clock (mode 0x00)</c>.
    /// </summary>
    public string Text
    {
        get
        {
            var target = TargetLabel ?? "no item, place, NPC, foe or clock";
            return string.Create(CultureInfo.InvariantCulture, $"{Written} -> {target} (mode 0x{Macro.Mode:X2})");
        }
    }
}

/// <summary>
///     One message of the quest: a QRC table entry, or an id the program uses that the QRC lacks. Its variants are the
///     0xFF-separated subrecords as <see cref="DaggerfallTextTokens.RenderPlain" /> renders them (code page 437 kept);
///     its macros stay macros, each with the record the game's lookup finds (which text a macro's mode yields is not
///     read).
/// </summary>
internal sealed class DaggerfallQuestMessage
{
    public DaggerfallQuestMessage(int id, DaggerfallTextRecord? record, bool isRepeated,
        IReadOnlyList<DaggerfallQuestMessageUse> uses, IReadOnlyList<DaggerfallQuestMacro> macros)
    {
        ArgumentNullException.ThrowIfNull(uses);
        ArgumentNullException.ThrowIfNull(macros);

        Id = id;
        Record = record;
        IsRepeated = isRepeated;
        Uses = uses;
        Macros = macros;
        EngineRole = EngineRoleOf(id);
    }

    /// <summary>The message id.</summary>
    public int Id { get; }

    /// <summary>The QRC table entry, or null when the program uses an id the QRC does not hold.</summary>
    public DaggerfallTextRecord? Record { get; }

    /// <summary>
    ///     Whether the QRC table holds the id more than once; which entry the game shows is not read (the design's RE-Q2),
    ///     and the view lists each.
    /// </summary>
    public bool IsRepeated { get; }

    /// <summary>The engine's own role for the id.</summary>
    public DaggerfallQuestEngineMessage EngineRole { get; }

    /// <summary>Where the program uses the id, in record order.</summary>
    public IReadOnlyList<DaggerfallQuestMessageUse> Uses { get; }

    /// <summary>The macros of every variant, in text order.</summary>
    public IReadOnlyList<DaggerfallQuestMacro> Macros { get; }

    /// <summary>The variants' plain text (none when the QRC lacks the id).</summary>
    public IReadOnlyList<string> Variants => Record?.Subrecords ?? [];

    /// <summary>Whether a known engine role or a decoded program reference uses the id.</summary>
    public bool IsUsed => EngineRole != DaggerfallQuestEngineMessage.None || Uses.Count > 0;

    /// <summary>The engine's role for a message id.</summary>
    public static DaggerfallQuestEngineMessage EngineRoleOf(int id)
    {
        return id switch
        {
            1000 or 1001 or 1002 => DaggerfallQuestEngineMessage.Offer,
            1004 => DaggerfallQuestEngineMessage.GivePc,
            1005 => DaggerfallQuestEngineMessage.AfterLoad,
            1006 or 1007 => DaggerfallQuestEngineMessage.EndQuest,
            _ => DaggerfallQuestEngineMessage.None
        };
    }
}

/// <summary>What a media use shows or plays.</summary>
internal enum DaggerfallQuestMediaKind
{
    /// <summary>Op 60 (play sound) or op 84 (play sound every): a DAGGER.SND sound, looked up by id.</summary>
    Sound,

    /// <summary>Op 50 (play video): the movie <c>anim%04d.vid</c>.</summary>
    Movie,

    /// <summary>Op 55 (add npc face) or op 63 (add foe face): a HUD face from one of the face sheets.</summary>
    Face,

    /// <summary>A letter item (template group 9, subgroup 5), whose text is its second message.</summary>
    Letter
}

/// <summary>
///     One use of media in a quest: a sound, a movie, a HUD face or a letter, with what the program and the install's
///     data say about it.
/// </summary>
internal sealed record DaggerfallQuestMediaUse
{
    /// <summary>
    ///     The face sheets a face can come from: FACE00I0, FACE01I0, FACE10I0 and FACE11I0 (set 2f + r, f the sex and r
    ///     the race byte FALL.EXE reads for the current region), read on 2026-10-14; which image the game draws is chosen
    ///     at run time.
    /// </summary>
    public static IReadOnlyList<string> FaceSheets { get; } =
        ["FACE00I0.CIF", "FACE01I0.CIF", "FACE10I0.CIF", "FACE11I0.CIF"];

    /// <summary>The sheet op 55 takes instead for a non-Monster of faction 514 (read 2026-10-14).</summary>
    public const string KidsSheet = "KIDS00I0.CIF";

    /// <summary>What the use shows or plays.</summary>
    public required DaggerfallQuestMediaKind Kind { get; init; }

    /// <summary>The action index, or the item index for a letter.</summary>
    public required int RecordIndex { get; init; }

    /// <summary>Where, as the listing names it: <c>#61</c>, or a letter's display name (<c>I2:letter</c>).</summary>
    public required string Subject { get; init; }

    /// <summary>The sound id or movie number as stored, or null when the slot holds no immediate the game reads so.</summary>
    public int? Value { get; init; }

    /// <summary>Op 84's interval in game minutes (slot 2).</summary>
    public int? IntervalMinutes { get; init; }

    /// <summary>Op 84's chance in percent (slot 3's +7).</summary>
    public int? Chance { get; init; }

    /// <summary>What the install's data names the sound or movie (null without a reference index).</summary>
    public DaggerfallQuestReference? Reference { get; init; }

    /// <summary>A face's NPC or foe (slot 1).</summary>
    public DaggerfallQuestTerm? Target { get; init; }

    /// <summary>A face's candidate sheets (<see cref="FaceSheets" />, and <see cref="KidsSheet" /> for op 55).</summary>
    public IReadOnlyList<string> Sheets { get; init; } = [];

    /// <summary>A letter's text message id (item +0x11), or null.</summary>
    public int? MessageId { get; init; }
}

/// <summary>One op 8 (start quest) action and the quests its range names.</summary>
/// <param name="ActionIndex">The action's index.</param>
/// <param name="First">Slot 1, the lowest quest number, when it holds an immediate the game reads so.</param>
/// <param name="Last">Slot 2, the highest quest number, likewise.</param>
/// <param name="Reference">What the install's data names the range (null without a reference index).</param>
internal sealed record DaggerfallQuestStart(int ActionIndex, int? First, int? Last, DaggerfallQuestReference? Reference)
{
    /// <summary>
    ///     The quests the range names that the install holds (<c>s%07d.qbn</c> for a number in [first, last]); empty
    ///     without a reference index, or when the install holds none of them.
    /// </summary>
    public IReadOnlyList<string> Quests
    {
        get
        {
            if (Reference is not { Status: DaggerfallQuestReferenceStatus.Named } named)
            {
                return [];
            }

            return [.. named.Targets.Select(target => target.Name)];
        }
    }
}
