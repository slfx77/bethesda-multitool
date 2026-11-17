using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Morrowind's own table: the record types the record tree's builder does not place by signature (its Pick calls
///     name the other 35 types of Morrowind.esm), each in a category the builder fills through
///     <see cref="ClassicRecordCategories.TakeTreeGroups" />, with the label of its node and its <c>stats</c> heading.
///     Topics, responses and start scripts under Quests &amp; Dialogue; cells, landscape and path grids under World
///     Objects (<c>stats</c>: World). The grouping and the labels are ours, in a modder's words; Morrowind.exe has no
///     record categories. The TES3 parser keeps CELL and LAND out of the generic records (Tes3RecordParser builds
///     typed cells and terrain from them), so their two rows place nothing today; they are listed so that every
///     Morrowind type has a category and a label.
/// </summary>
internal static class Tes3RecordCategories
{
    /// <summary>The DIAL signature: a topic.</summary>
    public const string TopicRecordType = "DIAL";

    /// <summary>The INFO signature: a response of the topic before it in file order.</summary>
    public const string ResponseRecordType = "INFO";

    /// <summary>The table, in display order.</summary>
    public static IReadOnlyList<ClassicRecordCategoryRow> Rows { get; } =
    [
        new(TopicRecordType, "Quests & Dialogue", "Topics", "Quests & Dialogue"),
        new(ResponseRecordType, "Quests & Dialogue", "Responses", "Quests & Dialogue"),
        new("SSCR", "Quests & Dialogue", "Start Scripts", "Quests & Dialogue"),
        new("CELL", "World Objects", "Cells", "World"),
        new("LAND", "World Objects", "Landscape", "World"),
        new("PGRD", "World Objects", "Path Grids", "World")
    ];

    /// <summary>
    ///     The name of the topic each Morrowind response belongs to, by the response's FormID: the typed responses of
    ///     <paramref name="records" /> carry their topic's FormID (an INFO belongs to the most recent DIAL in file
    ///     order, Tes3RecordParser), and the topic's name is its editor id (Tes3DialogueExtractor.BuildTopic). A
    ///     response whose topic is not in the collection, or whose topic has no name, is left out. Empty for every
    ///     collection that is not Morrowind's.
    /// </summary>
    /// <param name="records">The loaded records.</param>
    /// <returns>The topic names by response FormID.</returns>
    public static IReadOnlyDictionary<uint, string> TopicNamesByResponse(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var names = new Dictionary<uint, string>();
        if (!records.IsTes3)
        {
            return names;
        }

        var topicNames = new Dictionary<uint, string>();
        foreach (var topic in records.DialogTopics)
        {
            var name = topic.EditorId ?? topic.FullName;
            if (!string.IsNullOrEmpty(name))
            {
                topicNames[topic.FormId] = name;
            }
        }

        foreach (var response in records.Dialogues)
        {
            if (response.TopicFormId is { } topicFormId && topicNames.TryGetValue(topicFormId, out var name))
            {
                names[response.FormId] = name;
            }
        }

        return names;
    }
}
