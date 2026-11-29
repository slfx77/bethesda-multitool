using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     One Oblivion PSP quest record (<c>OPQU</c>) per distinct quest of a pack (docs/formats/reference/oblivion-psp.md, the
///     conversation and quest records). The resources are little-endian; every value shown is as stored. Task and goal
///     are the data's own words for what the layout study calls Stage and Objective.
/// </summary>
/// <remarks>
///     Up front: <c>Variants</c>, <c>Title</c>, <c>Description</c> (when stored), <c>Start</c>, <c>Tasks</c> and
///     <c>HowToRead</c>; then <c>Rules</c> and <c>Basis</c>; then the details. A sentence about what the game does is
///     printed only for the build label and layout family its rule was read for. Every loop runs over the model's lists.
/// </remarks>
internal static class OblivionPspQuestRecords
{
    /// <summary>The declared field order of a quest record.</summary>
    public static IReadOnlyList<string> FieldOrder { get; } =
    [
        "Variants", "Title", "Description", "Start", "Tasks", "HowToRead", "Rules", "Basis", "Name", "Places",
        "Family", "Counts", "Icon", "Names", "TaskLists", "TasksDetail", "Status", "UnknownFields", "ValueFindings",
        "ContentNotes", "Hashes", "Resource", "EditorIdNote"
    ];

    private const string Words =
        "Task and goal are the data's own words; \"task 1 of 2\" and \"goal 1 of 1\" are positions in stored order.";

    /// <summary>Builds the record of one entry (see the type remarks).</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="index">The record index (24 bits).</param>
    /// <param name="editorId">The record's EditorID.</param>
    /// <param name="editorIdNote">Why the EditorID is not the name, or null.</param>
    /// <param name="context">The pack's context.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord Build(OblivionPspQuestEntry entry, uint index, string editorId, string? editorIdNote,
        OblivionPspTalkContext context)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(context);
        var quest = entry.Quest;
        var resource = entry.Resource;
        var texts = context.Talk.Texts;
        var reading = OblivionPspTalkReading.ForQuests(context.BuildLabel, resource.Family);
        var rules = new OblivionPspTalkRuleSet(reading);
        var basis = new List<string>();
        var front = new OblivionPspTalkFieldList(context.Budget);

        if (entry.VariantCount > 1)
        {
            front.Text("Variants", VariantsSentence(entry, context));
            basis.Add("Variants: two places are one quest when the name and every stored byte but the stored addresses are equal; the contents of a name are numbered in the order the pack stores them.");
        }

        front.Text("Title", HashedText(texts.FindHashed(quest.Title)));
        basis.Add(HashedBasis("Title", "title", quest.Title, texts));
        if (quest.Description.StoredHash != 0)
        {
            front.Text("Description", HashedText(texts.FindHashed(quest.Description)));
            basis.Add(HashedBasis("Description", "description", quest.Description, texts));
        }

        var startRead = reading.Reads(OblivionPspTalkRule.Rule14);
        front.Text("Start", Start(quest, startRead, reading));
        basis.Add(StartBasis(quest, startRead, reading, rules));
        front.Lines("Tasks", Tasks(quest, resource.Family, reading, texts));
        basis.Add(TasksBasis(reading, rules));

        var details = new OblivionPspTalkFieldList(context.Budget);
        details.Text("Name", OblivionPspStringDatabase.Escape(quest.Name.Name) +
                             (quest.Name.NameTerminated ? string.Empty : " (no 0x00 in its 32 bytes)"));
        details.Lines("Places", [.. entry.Places.Select(static place => place.Label)]);
        details.Text("Family", resource.Family.ToString());
        details.Text("Counts", Counts(quest, resource.Family));
        details.Text("Icon", quest.Icon.StoredHash == 0
            ? "none"
            : OblivionPspStringDatabase.Escape(quest.Icon.Name) +
              string.Create(CultureInfo.InvariantCulture, $" (key 0x{quest.Icon.StoredHash:X8})"));
        details.Lines("Names", Names(entry, reading, rules, context));
        if (resource.Family == OblivionPspQuestFamily.H14)
        {
            details.Lines("TaskLists", TaskLists(quest, reading, rules));
        }

        details.Lines("TasksDetail", TasksDetail(entry, reading, rules, context));
        details.Text("Status", Status(quest, reading, rules));
        details.Lines("UnknownFields", UnknownFields(quest));
        var (valueFindings, contentNotes) = Findings(resource, quest);
        details.Lines("ValueFindings", valueFindings);
        details.Lines("ContentNotes", contentNotes);
        details.Text("Hashes", string.Create(CultureInfo.InvariantCulture,
                                   $"name 0x{quest.Name.StoredHash:X8}; second name hash 0x{quest.SecondName.StoredHash:X8}, text ") +
                               OblivionPspTalkWords.Quote(quest.SecondName.Name));
        details.Text("Resource", OblivionPspTalkRecords.ResourceText(entry.FirstPlace, resource.Container,
            context.PayloadOf(resource)));
        details.Text("EditorIdNote", editorIdNote);

        var fields = OblivionPspTalkRecords.Assemble(front, HowToRead(reading, resource.Family), rules, basis, details,
            context.Budget, out var over);
        context.NoteOverBudget(entry.FirstPlace.MemberIndex, editorId, over);
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(OblivionPspRecordSource.QuestDomain, index),
            RecordType = OblivionPspRecordSource.QuestRecordType,
            EditorId = editorId,
            FullName = FullName(quest, texts),
            Fields = fields
        };
    }

    /// <summary>Whether a block offset lies inside one of the quest's records (Quest, task lists, tasks, goals).</summary>
    /// <param name="resource">The quest's resource.</param>
    /// <param name="quest">The quest.</param>
    /// <param name="blockOffset">The block offset of a finding.</param>
    /// <returns>True when it does.</returns>
    internal static bool InRecords(OblivionPspQuestResource resource, OblivionPspQuest quest, int blockOffset)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(quest);
        var layout = OblivionPspQuestLayout.For(resource.Family);
        if (Inside(blockOffset, quest.BlockOffset, layout.QuestSize))
        {
            return true;
        }

        foreach (var list in quest.Lists)
        {
            if (Inside(blockOffset, list.BlockOffset, OblivionPspQuestLayout.StageListSize))
            {
                return true;
            }
        }

        foreach (var stage in quest.Stages)
        {
            if (Inside(blockOffset, stage.BlockOffset, OblivionPspQuestLayout.StageSize))
            {
                return true;
            }

            foreach (var objective in stage.Objectives)
            {
                if (Inside(blockOffset, objective.BlockOffset, layout.ObjectiveSize))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Inside(int offset, int start, int length)
    {
        return offset >= start && offset < start + length;
    }

    private static string VariantsSentence(OblivionPspQuestEntry entry, OblivionPspTalkContext context)
    {
        var numbers = new List<string>();
        var editorIds = new List<string>();
        foreach (var variant in context.Talk.Quests.VariantsOf(entry.Name))
        {
            if (!ReferenceEquals(variant, entry))
            {
                numbers.Add(variant.Variant.ToString(CultureInfo.InvariantCulture));
                editorIds.Add(context.EditorIdOf(variant));
            }
        }

        return OblivionPspTalkRecords.VariantsSentence("quests", entry.Name, entry.VariantCount, entry.Variant,
            entry.Places, numbers, editorIds);
    }

    private static string HashedText(OblivionPspText text)
    {
        return text.State switch
        {
            OblivionPspTextState.Present => OblivionPspStringDatabase.Escape(text.Text ?? string.Empty),
            OblivionPspTextState.Absent => "[no text]",
            OblivionPspTextState.NoDatabase => "[no string database]",
            _ => "none"
        };
    }

    private static string HashedBasis(string field, string what, OblivionPspHashedName name, OblivionPspTextLookup texts)
    {
        if (name.StoredHash == 0)
        {
            return field + ": not stored (hash 0).";
        }

        var head = string.Create(CultureInfo.InvariantCulture, $"{field}: the {what} key 0x{name.StoredHash:X8} (") +
                   OblivionPspStringDatabase.Escape(name.Name) + ")";
        return texts.Database is { } database
            ? head + " looked up in " + database.Name + "."
            : head + "; no string database was read.";
    }

    private static string Start(OblivionPspQuest quest, bool startRead, OblivionPspTalkReading reading)
    {
        if (startRead)
        {
            return quest.NameAtC8 is { } start
                ? "Starts when it hears " + OblivionPspTalkWords.Quote(start) + "."
                : "Names no start message.";
        }

        return quest.NameAtC8 is { } stored ? OblivionPspTalkWords.Quote(stored) + " (" + reading.NotRead + ")." : "none";
    }

    private static string StartBasis(OblivionPspQuest quest, bool startRead, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules)
    {
        if (quest.NameAtC8 is not { } start)
        {
            return startRead
                ? "Start: the pointer at Quest +0xC8 is null."
                : "Start: the pointer at Quest +0xC8 is null; " + reading.NotRead + ".";
        }

        return startRead
            ? "Start: the string at Quest +0xC8 " + OblivionPspTalkWords.Quote(start) +
              "; a quest of status 0 starts when it hears it (" + rules.Cite(OblivionPspTalkRule.Rule14) + ")."
            : "Start: the string at Quest +0xC8 " + OblivionPspTalkWords.Quote(start) + "; " + reading.NotRead + ".";
    }

    private static List<string> Tasks(OblivionPspQuest quest, OblivionPspQuestFamily family,
        OblivionPspTalkReading reading, OblivionPspTextLookup texts)
    {
        var lines = new List<string>();
        if (quest.Stages.Count == 0)
        {
            lines.Add("No task.");
            return lines;
        }

        if (family == OblivionPspQuestFamily.H14)
        {
            for (var list = 0; list < quest.Lists.Count; list++)
            {
                if (list > 0)
                {
                    lines.Add(string.Create(CultureInfo.InvariantCulture, $"(task list {list + 1})"));
                }

                var first = Math.Max(0, quest.Lists[list].FirstStage);
                var end = Math.Min(quest.Stages.Count, first + quest.Lists[list].StageCount);
                for (var stage = first; stage < end; stage++)
                {
                    AddTask(lines, quest.Stages[stage], stage - first + 1, end - first, reading, texts);
                }
            }
        }
        else
        {
            for (var stage = 0; stage < quest.Stages.Count; stage++)
            {
                AddTask(lines, quest.Stages[stage], stage + 1, quest.Stages.Count, reading, texts);
            }
        }

        return lines;
    }

    private static void AddTask(List<string> lines, OblivionPspQuestStage stage, int position, int count,
        OblivionPspTalkReading reading, OblivionPspTextLookup texts)
    {
        var culture = CultureInfo.InvariantCulture;
        lines.Add(string.Create(culture, $"task {position} of {count}: ") +
                  OblivionPspTalkWords.Shown(texts.Find(stage.Key)));
        for (var goal = 0; goal < stage.Objectives.Count; goal++)
        {
            var objective = stage.Objectives[goal];
            var text = string.Create(culture, $"  goal {goal + 1} of {stage.Objectives.Count}: ") +
                       GoalSentence(objective, reading);
            if (reading.Reads(OblivionPspTalkRule.Rule15) && objective.FailTrigger is { } fail)
            {
                text += "; fails when it hears " + OblivionPspTalkWords.Quote(fail);
            }

            lines.Add(text);
        }
    }

    private static string GoalSentence(OblivionPspQuestObjective objective, OblivionPspTalkReading reading)
    {
        var culture = CultureInfo.InvariantCulture;
        var type = objective.Type;
        if (!reading.Reads(OblivionPspTalkRule.Rule16))
        {
            return string.Create(culture, $"type {type}");
        }

        var named = reading.Reads(OblivionPspTalkRule.Rule15);
        var hears = objective.Trigger is { } heard
            ? "met when it hears " + OblivionPspTalkWords.Quote(heard)
            : "met on its trigger";
        var noTrigger = objective.Trigger is null ? "; it names no trigger" : string.Empty;
        var parameter = objective.Parameter is { } stored
            ? OblivionPspStringDatabase.Escape(stored)
            : "its parameter";
        var quotedParameter = objective.Parameter is { } quoted
            ? OblivionPspTalkWords.Quote(quoted)
            : "of its parameter";
        var noParameter = objective.Parameter is null ? "; it names no parameter" : string.Empty;
        if (type == 4 && objective.ItemParameter is null)
        {
            return objective.Parameter is { } text
                ? "type 4, whose text " + OblivionPspTalkWords.Quote(text) + " names no item and count"
                : "type 4, which names no item and count";
        }

        if (type >= 6 || (type == 5 && reading.Program == OblivionPspTalkProgram.November21))
        {
            return reading.Program == OblivionPspTalkProgram.November21 && type == 5
                ? "type 5, never met in this build"
                : string.Create(culture, $"type {type}, never met");
        }

        if (type == 5)
        {
            return "met the moment it becomes active";
        }

        // Type 4 without an item parameter returned above, so the default value is never shown.
        var item = objective.ItemParameter.GetValueOrDefault();
        if (named)
        {
            return type switch
            {
                0 => hears + noTrigger,
                1 => hears + " carrying a number other than " + parameter + noTrigger + noParameter,
                2 => hears + " carrying a value other than " + parameter + noTrigger + noParameter,
                3 => hears + " carrying the text " + quotedParameter + noTrigger + noParameter,
                _ => hears + " carrying the item " + OblivionPspStringDatabase.Escape(item.Name) +
                     string.Create(culture, $" while the player holds at least {item.Count}") + noTrigger
            };
        }

        return type switch
        {
            0 => "met on its trigger message",
            1 => "met on its trigger when the number it carries is not " + parameter + noParameter,
            2 => "met on its trigger when the value it carries is not " + parameter + noParameter,
            3 => "met on its trigger when the text it carries is " +
                 (objective.Parameter is { } carried ? OblivionPspTalkWords.Quote(carried) : "its parameter") + noParameter,
            _ => "met on its trigger when it carries the item " + OblivionPspStringDatabase.Escape(item.Name) +
                 string.Create(culture, $" and the player holds at least {item.Count}")
        };
    }

    private static string TasksBasis(OblivionPspTalkReading reading, OblivionPspTalkRuleSet rules)
    {
        if (reading.Reads(OblivionPspTalkRule.Rule17))
        {
            return "Tasks: the tasks in stored order; a task made current makes its goals listen for their strings at +0x08 (trigger) and +0x10 (fail trigger) (" +
                   rules.Cite(OblivionPspTalkRule.Rule15) + "), the goal types are those of " +
                   rules.Cite(OblivionPspTalkRule.Rule16) + ", and a finished task makes the next current, the last completing the quest (" +
                   rules.Cite(OblivionPspTalkRule.Rule17) + ").";
        }

        if (reading.Reads(OblivionPspTalkRule.Rule18))
        {
            return "Tasks: the tasks of task list 1 in stored order; only the first task list runs, and when it finishes the quest completes (" +
                   rules.Cite(OblivionPspTalkRule.Rule18) + "); the goal types are those of " +
                   rules.Cite(OblivionPspTalkRule.Rule16) + "; which goal string is its trigger was read for 2007-1-31 only.";
        }

        if (reading.Reads(OblivionPspTalkRule.Rule16))
        {
            return "Tasks: the tasks in stored order; the goal types are those of " +
                   rules.Cite(OblivionPspTalkRule.Rule16) +
                   "; which goal string is its trigger, and how tasks advance, are not read for this build.";
        }

        return "Tasks: the stored tasks and goals in stored order; " + reading.NotRead + ".";
    }

    private static string HowToRead(OblivionPspTalkReading reading, OblivionPspQuestFamily family)
    {
        if (reading.Matches)
        {
            return Words + " What this record says the game does was read in the " + reading.Label +
                   " program; Rules quotes each rule with its mark, and Basis names the stored values behind the lines above.";
        }

        if (reading.Program != OblivionPspTalkProgram.None)
        {
            return Words + " This build's program was read for another layout of quests: the record states stored values only.";
        }

        return reading.IsUnreadLaterBuild(family == OblivionPspQuestFamily.H10Quest248)
            ? Words + " This build's program was not read: the record states stored values only. Its quests have the layout of the 2007-1-31 build, whose program was read; that the two programs agree is not read."
            : Words + " This build's program was not read: the record states stored values only.";
    }

    private static string Counts(OblivionPspQuest quest, OblivionPspQuestFamily family)
    {
        var goals = 0;
        foreach (var stage in quest.Stages)
        {
            goals += stage.Objectives.Count;
        }

        var parts = new List<string>(4);
        if (family == OblivionPspQuestFamily.H14)
        {
            parts.Add(OblivionPspTalkWords.Count(quest.Lists.Count, "task list", "task lists"));
        }

        parts.Add(OblivionPspTalkWords.Count(quest.Stages.Count, "task", "tasks"));
        parts.Add(OblivionPspTalkWords.Count(goals, "goal", "goals"));
        parts.Add(OblivionPspTalkWords.Count(quest.ElementCount, "element", "elements"));
        return string.Join(", ", parts);
    }

    private static List<string> Names(OblivionPspQuestEntry entry, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules, OblivionPspTalkContext context)
    {
        var quest = entry.Quest;
        var lines = new List<string>(3);
        var start = reading.Reads(OblivionPspTalkRule.Rule14);
        var sent = start && reading.Reads(OblivionPspTalkRule.Rule17);
        string NameLine(string offset, string? text, string? meaning, OblivionPspTextRole role, int field)
        {
            if (text is null)
            {
                return offset + " none";
            }

            return offset + " " + OblivionPspTalkWords.Quote(text) + (meaning ?? string.Empty) +
                   OblivionPspTalkRecords.ActionPartners(entry.FirstPlace, role, quest.BlockOffset + field, context);
        }

        var prepared = start && !sent && (quest.NameAtC0 is not null || quest.NameAtC4 is not null)
            ? ": prepared for sending when the quest starts (" + rules.Cite(OblivionPspTalkRule.Rule14) +
              "); when it is sent was read for 2007-1-31 only"
            : null;
        var done = sent && quest.NameAtC0 is not null
            ? ": the done name, sent when the last task completes (" +
              rules.Cite(OblivionPspTalkRule.Rule14, OblivionPspTalkRule.Rule17) + ")"
            : prepared;
        var failed = sent && quest.NameAtC4 is not null
            ? ": the failed name, sent when a task fails (" +
              rules.Cite(OblivionPspTalkRule.Rule14, OblivionPspTalkRule.Rule17) + ")"
            : prepared;
        lines.Add(NameLine("+0xC0", quest.NameAtC0, done, OblivionPspTextRole.QuestNameAtC0,
            OblivionPspQuestLayout.QuestNameAtC0));
        lines.Add(NameLine("+0xC4", quest.NameAtC4, failed, OblivionPspTextRole.QuestNameAtC4,
            OblivionPspQuestLayout.QuestNameAtC4));
        lines.Add(NameLine("+0xC8", quest.NameAtC8, start ? ": the start name (see Start)" : null,
            OblivionPspTextRole.QuestNameAtC8, OblivionPspQuestLayout.QuestNameAtC8));
        return lines;
    }

    private static List<string> TaskLists(OblivionPspQuest quest, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules)
    {
        var lines = new List<string>(quest.Lists.Count);
        for (var index = 0; index < quest.Lists.Count; index++)
        {
            var list = quest.Lists[index];
            var text = string.Create(CultureInfo.InvariantCulture, $"task list {index + 1}: ") +
                       OblivionPspTalkWords.Count(list.StageCount, "task", "tasks") + ", bytes at +0x0C " +
                       OblivionPspTalkWords.Hex(list.BytesAt0C.Span) + ", " + StatusOf(list.ElementNumber, list.Status);
            if (index == 0 && reading.Reads(OblivionPspTalkRule.Rule18))
            {
                text += " (only the first task list runs, " + rules.Cite(OblivionPspTalkRule.Rule18) + ")";
            }

            lines.Add(text);
        }

        return lines;
    }

    private static string StatusOf(byte element, byte? status)
    {
        return status is byte value
            ? string.Create(CultureInfo.InvariantCulture, $"element {element} status {value}")
            : string.Create(CultureInfo.InvariantCulture, $"element {element}, past the status bytes");
    }

    private static List<string> TasksDetail(OblivionPspQuestEntry entry, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules, OblivionPspTalkContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        var quest = entry.Quest;
        var texts = context.Talk.Texts;
        var lines = new List<string>();
        for (var index = 0; index < quest.Stages.Count; index++)
        {
            var stage = quest.Stages[index];
            var text = string.Create(culture, $"task {index + 1} (index {index}): ") +
                       OblivionPspStringDatabase.Escape(stage.IdName) +
                       string.Create(culture, $", key 0x{stage.Key:X8}, name at +0x0C ") +
                       OblivionPspTalkWords.QuoteOrNone(stage.Name) + ", " + StatusOf(stage.ElementNumber, stage.Status);
            if (stage.Name is not null && reading.Reads(OblivionPspTalkRule.Rule15))
            {
                text += "; that name is sent when the task becomes current (" + rules.Cite(OblivionPspTalkRule.Rule15) +
                        ")";
            }

            var found = texts.Find(stage.Key);
            text += found.State switch
            {
                OblivionPspTextState.Absent => ": no text in " + (texts.Database?.Name ?? string.Empty),
                OblivionPspTextState.NoDatabase => ": no string database was read",
                _ => string.Empty
            };
            lines.Add(text);
            for (var goal = 0; goal < stage.Objectives.Count; goal++)
            {
                var objective = stage.Objectives[goal];
                var line = string.Create(culture, $"  goal {goal + 1} (index {goal}): type {objective.Type}, +0x04 ") +
                           OblivionPspTalkWords.QuoteOrNone(objective.Parameter) + ", +0x08 " +
                           OblivionPspTalkWords.QuoteOrNone(objective.Trigger) + ", +0x0C " +
                           OblivionPspTalkWords.QuoteOrNone(objective.SentWhenMet) + ", +0x10 " +
                           OblivionPspTalkWords.QuoteOrNone(objective.FailTrigger) + ", +0x14 " +
                           OblivionPspTalkWords.QuoteOrNone(objective.SentWhenFailed) + ", " +
                           StatusOf(objective.ElementNumber, objective.Status);
                if (objective.ZeroRun.Span.IndexOfAnyExcept((byte)0) >= 0)
                {
                    line += ", zero run not 0";
                }

                line += OblivionPspTalkRecords.ActionPartners(entry.FirstPlace, OblivionPspTextRole.ObjectiveAt04,
                            objective.BlockOffset + OblivionPspQuestLayout.ObjectiveAt04, context) +
                        OblivionPspTalkRecords.ActionPartners(entry.FirstPlace, OblivionPspTextRole.ObjectiveAt08,
                            objective.BlockOffset + OblivionPspQuestLayout.ObjectiveAt08, context) +
                        OblivionPspTalkRecords.ActionPartners(entry.FirstPlace, OblivionPspTextRole.ObjectiveAt0C,
                            objective.BlockOffset + OblivionPspQuestLayout.ObjectiveAt0C, context) +
                        OblivionPspTalkRecords.ActionPartners(entry.FirstPlace, OblivionPspTextRole.ObjectiveAt10,
                            objective.BlockOffset + OblivionPspQuestLayout.ObjectiveAt10, context) +
                        OblivionPspTalkRecords.ActionPartners(entry.FirstPlace, OblivionPspTextRole.ObjectiveAt14,
                            objective.BlockOffset + OblivionPspQuestLayout.ObjectiveAt14, context);
                lines.Add(line);
            }
        }

        return lines;
    }

    private static string Status(OblivionPspQuest quest, OblivionPspTalkReading reading, OblivionPspTalkRuleSet rules)
    {
        if (quest.StatusBytes.Length == 0)
        {
            return "no status bytes";
        }

        var bytes = quest.StatusBytes.Span;
        var text = OblivionPspTalkWords.Hex(bytes) + ": " +
                   OblivionPspTalkWords.Count(quest.ElementCount, "element", "elements") + "; " +
                   OblivionPspTalkWords.StatusSummary(bytes, quest.ElementCount) + ".";
        if (reading.Reads(OblivionPspTalkRule.Rule14) && OblivionPspStatusBits.Get(bytes, 0) == 0)
        {
            text += " Element 0 is the quest: 0, not started (" + rules.Cite(OblivionPspTalkRule.Rule14) + ").";
        }

        if (reading.Reads(OblivionPspTalkRule.Rule13))
        {
            text += " The status bytes are saved with the game (" + rules.Cite(OblivionPspTalkRule.Rule13) + ").";
        }

        return text;
    }

    private static List<string> UnknownFields(OblivionPspQuest quest)
    {
        var lines = new List<string>();
        var zero = 0;
        foreach (var field in quest.Unknown)
        {
            var bytes = field.Bytes.Span;
            if (bytes.IndexOfAnyExcept((byte)0) < 0)
            {
                zero++;
            }
            else
            {
                lines.Add(field.Bytes.Length <= 8
                    ? string.Create(CultureInfo.InvariantCulture, $"+0x{field.Offset:X2}: ") +
                      OblivionPspTalkWords.Hex(bytes)
                    : OblivionPspTalkWords.UnknownLine(string.Empty, field.Offset, bytes)!);
            }
        }

        for (var index = 0; index < quest.Stages.Count; index++)
        {
            var stage = quest.Stages[index];
            for (var goal = 0; goal < stage.Objectives.Count; goal++)
            {
                var line = OblivionPspTalkWords.UnknownLine(
                    string.Create(CultureInfo.InvariantCulture, $"task {index + 1}, goal {goal + 1}"),
                    OblivionPspQuestLayout.ObjectiveZeroRun, stage.Objectives[goal].ZeroRun.Span);
                if (line is null)
                {
                    zero++;
                }
                else
                {
                    lines.Add(line);
                }
            }
        }

        if (zero > 0)
        {
            lines.Add("All other unknown fields hold only 0 bytes (" +
                      OblivionPspTalkWords.Count(zero, "field", "fields") + ").");
        }

        return lines;
    }

    private static (List<string> ValueFindings, List<string> ContentNotes) Findings(OblivionPspQuestResource resource,
        OblivionPspQuest quest)
    {
        var values = new List<string>();
        var notes = new List<string>();
        foreach (var finding in resource.Findings)
        {
            if (InRecords(resource, quest, finding.BlockOffset))
            {
                (finding.Class == OblivionPspFindingClass.ValueFinding ? values : notes).Add(finding.Text);
            }
        }

        return (values, notes);
    }

    private static string? FullName(OblivionPspQuest quest, OblivionPspTextLookup texts)
    {
        var title = texts.FindHashed(quest.Title);
        var shown = title.State switch
        {
            OblivionPspTextState.Present => ClassicRecordNaming.Summarize(title.Text ?? string.Empty),
            OblivionPspTextState.NotStored => quest.Name.Name,
            _ => "[" + quest.Title.Name + "]"
        };
        return shown.Length == 0 ? null : shown;
    }
}
