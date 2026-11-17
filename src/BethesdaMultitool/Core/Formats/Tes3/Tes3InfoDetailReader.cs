using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Reads a Morrowind INFO's stored subrecords into a <see cref="Tes3InfoDetail" /> (wbDefinitionsTES3.pas:
///     1360-1380), and the commands its result text names (<see cref="ReadResult" />: ours, except the Choice
///     argument, read by Morrowind rule 27 in <see cref="Tes3ChoiceArgument" />).
/// </summary>
internal static class Tes3InfoDetailReader
{
    private const int PcDataLength = 12;

    /// <summary>The GOTY Xbox master's INFO DATA (measured: 31,822 of 31,822 INFOs).</summary>
    private const int GotyXboxDataLength = 8;

    private const int ConditionHeaderLength = 5;

    internal static Tes3InfoDetail Read(IReadOnlyList<RawSubrecord> subrecords)
    {
        // DATA fills the numbers; the strings and flags are gathered below and set once.
        var detail = new Tes3InfoDetail();
        string? id = null;
        string? previousId = null;
        string? nextId = null;
        string? speaker = null;
        string? race = null;
        string? infoClass = null;
        string? faction = null;
        string? cell = null;
        string? playerFaction = null;
        string? soundFile = null;
        string? response = null;
        string? resultText = null;
        bool? questNamed = null;
        bool? questFinished = null;
        bool? questRestarted = null;
        var deleted = false;
        var conditions = new List<Tes3InfoCondition>();
        foreach (var sub in subrecords)
        {
            var data = sub.Data;
            switch (sub.Signature)
            {
                case "INAM":
                    id = Text(data);
                    break;
                case "PNAM":
                    previousId = Text(data);
                    break;
                case "NNAM":
                    nextId = Text(data);
                    break;
                case "DATA":
                    detail = ReadData(data);
                    break;
                case "ONAM":
                    speaker = Text(data);
                    break;
                case "RNAM":
                    race = Text(data);
                    break;
                case "CNAM":
                    infoClass = Text(data);
                    break;
                case "FNAM":
                    faction = Text(data);
                    break;
                case "ANAM":
                    cell = Text(data);
                    break;
                case "DNAM":
                    playerFaction = Text(data);
                    break;
                case "SNAM":
                    soundFile = Text(data);
                    break;
                case "NAME":
                    response = Text(data);
                    break;
                case "BNAM":
                    resultText = Text(data);
                    break;
                case "DELE":
                    deleted = true;
                    break;
                case "SCVR" when data.Length >= ConditionHeaderLength:
                    if (Condition(Text(data)) is { } condition)
                    {
                        conditions.Add(condition);
                    }

                    break;
                case "INTV" when data.Length >= 4 && LastWithoutValue(conditions):
                    conditions[^1] = conditions[^1] with { IntValue = BinaryPrimitives.ReadInt32LittleEndian(data) };
                    break;
                case "FLTV" when data.Length >= 4 && LastWithoutValue(conditions):
                    conditions[^1] = conditions[^1] with
                    {
                        FloatValue = BinaryPrimitives.ReadSingleLittleEndian(data)
                    };
                    break;
                case "QSTN" when data.Length >= 1:
                    questNamed = data[0] != 0;
                    break;
                case "QSTF" when data.Length >= 1:
                    questFinished = data[0] != 0;
                    break;
                case "QSTR" when data.Length >= 1:
                    questRestarted = data[0] != 0;
                    break;
            }
        }

        var (choices, journal, addedTopics, hasGoodbye) = ReadResult(resultText);
        return detail with
        {
            Id = id ?? "",
            PreviousId = previousId ?? "",
            NextId = nextId ?? "",
            Speaker = speaker,
            Race = race,
            Class = infoClass,
            Faction = faction,
            Cell = cell,
            PlayerFaction = playerFaction,
            SoundFile = soundFile,
            Response = response,
            Deleted = deleted,
            QuestNamed = questNamed,
            QuestFinished = questFinished,
            QuestRestarted = questRestarted,
            ResultText = resultText,
            Conditions = conditions,
            Choices = choices,
            JournalUpdates = journal,
            AddedTopics = addedTopics,
            HasGoodbye = hasGoodbye
        };
    }

    /// <summary>
    ///     The commands a result text names (ours: the stored source only; the game compiles it, and nothing here
    ///     evaluates it, so commands inside <c>if</c> blocks are read too). Lines split on '\n' ('\r' dropped); a ';'
    ///     outside double quotes ends a line (ours: how the game's script compiler treats a ';' is not read, Morrowind
    ///     rule 27). Tokens: a double-quoted run is one token without its quotes (an unclosed quote takes the rest of
    ///     the line); otherwise a run ending at whitespace or ','; whitespace and ',' separate. The first token, after
    ///     its last "->" when it has one, names the command, compared ignoring case; <c>choice:</c> with one
    ///     trailing ':' is Choice too (inferred for Choice alone from 161 shipped <c>Choice:</c> lines, VERIFY B23; the
    ///     compiler is not read; the colon is not stripped from any other command, and no <c>Journal:</c>,
    ///     <c>AddTopic:</c> or <c>Goodbye:</c> line is in the three masters, measured). <c>choice</c> gives the rest
    ///     of the line, from the end of that token to the line's end, to
    ///     <see cref="Tes3ChoiceArgument.Parse" /> (Morrowind rule 27, read in Morrowind.exe and confirmed by a second
    ///     reader); <c>journal</c> reads its id and index, <c>addtopic</c> its topic name, <c>goodbye</c> sets the
    ///     flag. Only a line's first command is read.
    /// </summary>
    internal static (IReadOnlyList<Tes3InfoChoice> Choices, IReadOnlyList<Tes3JournalUpdate> Journal,
        IReadOnlyList<string> AddedTopics, bool HasGoodbye) ReadResult(string? text)
    {
        var choices = new List<Tes3InfoChoice>();
        var journal = new List<Tes3JournalUpdate>();
        var addedTopics = new List<string>();
        var hasGoodbye = false;
        if (string.IsNullOrEmpty(text))
        {
            return (choices, journal, addedTopics, hasGoodbye);
        }

        foreach (var line in text.Split('\n'))
        {
            var clean = line.Replace("\r", "", StringComparison.Ordinal);
            var tokens = Tokens(clean, out var commandEnd, out var lineEnd);
            if (tokens.Count == 0)
            {
                continue;
            }

            var command = CommandName(tokens[0]);
            if (Is(command, "choice"))
            {
                choices.AddRange(Tes3ChoiceArgument.Parse(clean[commandEnd..lineEnd]));
            }
            else if (Is(command, "journal"))
            {
                if (tokens.Count >= 3 && TryNumber(tokens[2], out var index))
                {
                    journal.Add(new Tes3JournalUpdate { JournalId = tokens[1], Index = index });
                }
            }
            else if (Is(command, "addtopic"))
            {
                if (tokens.Count >= 2)
                {
                    addedTopics.Add(tokens[1]);
                }
            }
            else if (Is(command, "goodbye"))
            {
                hasGoodbye = true;
            }
        }

        return (choices, journal, addedTopics, hasGoodbye);
    }

    /// <summary>
    ///     INFO DATA. 12 bytes (PC and the 2002 Xbox master, wbDefinitionsTES3.pas:1365-1372): dialog type u32,
    ///     disposition or index u32 at 4, speaker rank s8 at 8, sex s8 at 9, player rank s8 at 10. 8 bytes (the GOTY
    ///     Xbox master, measured: type, index and ranks agree with the PC masters in 31,602 of 31,602 INFOs paired by
    ///     id): type byte 0, an unknown byte 1, the index u16 at 2, then the ranks and sex at 4, 5 and 6.
    /// </summary>
    private static Tes3InfoDetail ReadData(byte[] data)
    {
        switch (data.Length)
        {
            case PcDataLength:
                return new Tes3InfoDetail
                {
                    DataLength = data.Length,
                    DialogType = DialogType(data[0]),
                    DispositionOrIndex = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4, 4)),
                    SpeakerRank = (sbyte)data[8],
                    Sex = (sbyte)data[9],
                    PlayerRank = (sbyte)data[10]
                };
            case GotyXboxDataLength:
                return new Tes3InfoDetail
                {
                    DataLength = data.Length,
                    DialogType = DialogType(data[0]),
                    UnknownByte1 = data[1],
                    DispositionOrIndex = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2, 2)),
                    SpeakerRank = (sbyte)data[4],
                    Sex = (sbyte)data[5],
                    PlayerRank = (sbyte)data[6]
                };
            default:
                return new Tes3InfoDetail { DataLength = data.Length };
        }
    }

    private static Tes3DialogType? DialogType(byte value)
    {
        return value <= (byte)Tes3DialogType.Journal ? (Tes3DialogType)value : null;
    }

    private static Tes3InfoCondition? Condition(string stored)
    {
        if (stored.Length < ConditionHeaderLength)
        {
            return null;
        }

        return new Tes3InfoCondition
        {
            Stored = stored,
            Slot = stored[0] - '0',
            TypeCode = stored[1..2],
            FunctionCode = stored[2..4],
            OperatorCode = stored[4..5],
            Variable = stored[5..]
        };
    }

    private static bool LastWithoutValue(List<Tes3InfoCondition> conditions)
    {
        return conditions.Count > 0 && conditions[^1].IntValue is null && conditions[^1].FloatValue is null;
    }

    /// <summary>
    ///     The command's name in its token: after the last "->"; "choice:" (case ignored) is "choice" (inferred for
    ///     Choice alone, see <see cref="ReadResult" />).
    /// </summary>
    private static string CommandName(string token)
    {
        var arrow = token.LastIndexOf("->", StringComparison.Ordinal);
        var command = arrow >= 0 ? token[(arrow + 2)..] : token;
        return Is(command, "choice:") ? command[..^1] : command;
    }

    /// <summary>
    ///     The line's tokens; <paramref name="firstEnd" /> is where the first token ends (after its closing quote
    ///     when quoted), <paramref name="lineEnd" /> where the line ends: at a ';' outside quotes, else its length.
    /// </summary>
    private static List<string> Tokens(string line, out int firstEnd, out int lineEnd)
    {
        var tokens = new List<string>();
        firstEnd = line.Length;
        lineEnd = line.Length;
        var i = 0;
        while (i < line.Length)
        {
            var c = line[i];
            if (char.IsWhiteSpace(c) || c == ',')
            {
                i++;
                continue;
            }

            if (c == ';')
            {
                lineEnd = i;
                break;
            }

            if (c == '"')
            {
                var end = line.IndexOf('"', i + 1);
                if (end < 0)
                {
                    tokens.Add(line[(i + 1)..]);
                    break;
                }

                tokens.Add(line[(i + 1)..end]);
                i = end + 1;
                if (tokens.Count == 1)
                {
                    firstEnd = i;
                }

                continue;
            }

            var start = i;
            while (i < line.Length && !char.IsWhiteSpace(line[i]) && line[i] != ',' && line[i] != ';')
            {
                i++;
            }

            tokens.Add(line[start..i]);
            if (tokens.Count == 1)
            {
                firstEnd = i;
            }
        }

        return tokens;
    }

    private static bool Is(string command, string name)
    {
        return string.Equals(command, name, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryNumber(string token, out int number)
    {
        return int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
    }

    private static string Text(byte[] data)
    {
        return EsmStringUtils.ReadNullTermString(data.AsSpan());
    }
}
