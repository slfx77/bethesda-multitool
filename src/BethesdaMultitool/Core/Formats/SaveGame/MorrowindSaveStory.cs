using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     What the player of a Morrowind save has done: quests, topics, factions, kills and the journal.
///     <para>
///         Measured December 15, 2026 on the two saves of this machine. A DIAL holds the stage of a journal dialogue
///         (XIDX, 0 for a topic); the INFO records behind it are its entries met so far. QUES lists every quest title
///         of the game, and a started one names its journal entries in DATA: that ties the title to the dialogue and
///         its stage. PCDT holds the known topics (DNAM) and the factions (FNAM: rank from 0, reputation, flags, ID),
///         KLST the kills (KNAM, then CNAM), JOUR the journal as the game's own markup.
///     </para>
/// </summary>
internal static class MorrowindSaveStory
{
    private const int Expelled = 2;

    public static IEnumerable<ClassicSaveField> Describe(IReadOnlyList<(string Type, byte[] Data)> records)
    {
        var stages = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var answers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var topicOf = new Dictionary<string, string>(StringComparer.Ordinal);
        var topic = "";
        foreach (var (type, data) in records.Where(record => record.Type is "DIAL" or "INFO"))
        {
            foreach (var (name, value) in Parts(data))
            {
                switch (type, name)
                {
                    case ("DIAL", "NAME"):
                        topic = Text(value);
                        break;
                    case ("DIAL", "XIDX"):
                        stages[topic] = Int32(value, 0);
                        break;
                    case ("INFO", "INAM"):
                        topicOf[Text(value)] = topic;
                        answers[topic] = answers.GetValueOrDefault(topic) + 1;
                        break;
                }
            }
        }

        return Quests(records, stages, topicOf).Concat(Player(records, answers)).Concat(Kills(records));
    }

    /// <summary>The journal as plain text, or null when the save has none.</summary>
    public static string? ReadJournal(IReadOnlyList<(string Type, byte[] Data)> records)
    {
        var markup = string.Concat(records.Where(record => record.Type == "JOUR")
            .SelectMany(record => Parts(record.Data)).Where(part => part.Name == "NAME").Select(part => Text(part.Data)));
        var plain = new StringBuilder(markup.Length);
        for (var position = 0; position < markup.Length; position++)
        {
            var opens = markup[position] == '<' && position + 1 < markup.Length &&
                        (markup[position + 1] == '/' || char.IsAsciiLetter(markup[position + 1]));
            var end = opens ? markup.IndexOf('>', position) : -1;
            if (end < 0)
            {
                plain.Append(markup[position]);
                continue;
            }

            // BR ends a line and P an entry; the line break the game writes behind either says nothing more.
            var breaks = markup[(position + 1)..end].ToUpperInvariant() switch { "BR" => "\n", "P" => "\n\n", _ => "" };
            plain.Append(breaks);
            position = end;
            while (breaks.Length > 0 && position + 1 < markup.Length && markup[position + 1] is '\r' or '\n')
            {
                position++;
            }
        }

        var text = plain.ToString().Trim();
        return text.Length > 0 ? text + "\n" : null;
    }

    private static IEnumerable<ClassicSaveField> Quests(IReadOnlyList<(string Type, byte[] Data)> records,
        Dictionary<string, int> stages, Dictionary<string, string> topicOf)
    {
        var titled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var quest in records.Where(record => record.Type == "QUES").Select(record => Parts(record.Data).ToArray()))
        {
            var topics = quest.Where(part => part.Name == "DATA").Select(part => topicOf.GetValueOrDefault(Text(part.Data)))
                .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (topics.Length == 0)
            {
                continue;
            }

            titled.UnionWith(topics);
            yield return new ClassicSaveField("Quests", Text(quest.First(part => part.Name == "NAME").Data),
                string.Join(", ", topics.Select(topic => FormattableString.Invariant(
                    $"stage {stages.GetValueOrDefault(topic)} ({topic})"))), IsSourceName: true);
        }

        foreach (var (topic, stage) in stages.Where(pair => pair.Value > 0 && !titled.Contains(pair.Key)))
        {
            yield return new ClassicSaveField("Quests", topic, FormattableString.Invariant($"stage {stage}"),
                IsSourceName: true);
        }
    }

    private static IEnumerable<ClassicSaveField> Player(IReadOnlyList<(string Type, byte[] Data)> records,
        Dictionary<string, int> answers)
    {
        var state = records.Where(record => record.Type == "PCDT").SelectMany(record => Parts(record.Data)).ToArray();
        foreach (var part in state.Where(part => part is { Name: "FNAM", Data.Length: > 12 }))
        {
            var (rank, reputation, flags) = (Int32(part.Data, 0), Int32(part.Data, 4), Int32(part.Data, 8));
            yield return new ClassicSaveField("Factions", Text(part.Data[12..]), FormattableString.Invariant(
                $"rank {rank}, reputation {reputation}{((flags & Expelled) != 0 ? ", expelled" : "")}"), IsSourceName: true);
        }

        foreach (var topic in state.Where(part => part.Name == "DNAM").Select(part => Text(part.Data)))
        {
            var count = answers.GetValueOrDefault(topic);
            yield return new ClassicSaveField("Known topics", topic,
                FormattableString.Invariant($"{count} {(count == 1 ? "answer" : "answers")}"), IsSourceName: true);
        }
    }

    private static IEnumerable<ClassicSaveField> Kills(IReadOnlyList<(string Type, byte[] Data)> records)
    {
        var victim = "";
        foreach (var (name, data) in records.Where(record => record.Type == "KLST").SelectMany(record => Parts(record.Data)))
        {
            if (name == "KNAM")
            {
                victim = Text(data);
            }
            else if (name == "CNAM")
            {
                yield return new ClassicSaveField("Kills", victim,
                    Int32(data, 0).ToString(CultureInfo.InvariantCulture), IsSourceName: true);
            }
        }
    }

    private static IEnumerable<(string Name, byte[] Data)> Parts(byte[] record) =>
        Tes3SubrecordUtils.IterateSubrecords(record, record.Length)
            .Select(part => (part.Signature, record[part.DataOffset..(part.DataOffset + part.DataLength)]));

    private static string Text(byte[] data) => new Tes3Cursor(data).ReadRemainingString();

    private static int Int32(byte[] data, int offset) =>
        data.Length >= offset + 4 ? BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset)) : 0;
}
