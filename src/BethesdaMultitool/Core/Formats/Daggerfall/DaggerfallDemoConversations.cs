using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>Quest questions and registered topic names from the 1995 demos' 56-byte program header.</summary>
internal static class DaggerfallDemoConversations
{
    private const int HeaderBytes = 56;
    private const int ActionBytes = 266;
    private const int TopicBytes = 16;

    public static List<DaggerfallQuestConversation> Read(string dataRoot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        using var files = new LooseFileSystem(dataRoot);
        var conversations = new List<DaggerfallQuestConversation>();
        foreach (var stem in DaggerfallQuestFile.EnumerateNames(dataRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var program = files.TryReadAllBytesBounded(stem + ".QBN", DaggerfallQuestPreviewLimits.HalfBytes)?.Data;
            var text = files.TryReadAllBytesBounded(stem + ".QRC", DaggerfallQuestPreviewLimits.HalfBytes)?.Data;
            if (program is null || text is null)
            {
                continue;
            }

            try
            {
                DaggerfallQuestPreviewLimits.MeasureText(text, cancellationToken);
                var quest = Project(stem, program, DaggerfallTextFile.Parse(text));
                if (quest is not null)
                {
                    conversations.Add(quest);
                }
            }
            catch (InvalidDataException)
            {
                // An invalid text table cannot supply lines. Continue with the other quests in this release.
            }
        }

        return conversations;
    }

    internal static DaggerfallQuestConversation? Project(string stem, ReadOnlySpan<byte> program,
        DaggerfallTextFile text)
    {
        ArgumentNullException.ThrowIfNull(stem);
        ArgumentNullException.ThrowIfNull(text);
        if (program.Length < HeaderBytes || Word(program, 36) != HeaderBytes)
        {
            return null;
        }

        var actionCount = Word(program, 32);
        var actionOffset = Word(program, 52);
        var topicCount = Word(program, 26);
        var topicOffset = Word(program, 46);
        var stateCount = Word(program, 34);
        var stateOffset = Word(program, 54);
        if (!Fits(program.Length, actionOffset, actionCount, ActionBytes) ||
            !Fits(program.Length, topicOffset, topicCount, TopicBytes) ||
            !Fits(program.Length, stateOffset, stateCount, 8))
        {
            return null;
        }

        var topics = program.Slice(topicOffset, topicCount * TopicBytes);
        var actions = program.Slice(actionOffset, actionCount * ActionBytes);
        var steps = new List<DaggerfallConversationStep>();
        var included = new HashSet<int>();
        for (var index = 0; index < actionCount; index++)
        {
            var action = actions.Slice(index * ActionBytes, ActionBytes);
            if (Word(action, 0) == 10 && Word(action, 2) == 0 &&
                BinaryPrimitives.ReadInt32LittleEndian(action[10..]) == -1)
            {
                // Op 10 registers this QRC label. The stock guild programs have no reply-consuming op 14 or 15.
                var topic = Word(action, 58);
                if (topic >= 0 && topic < topicCount)
                {
                    var id = BinaryPrimitives.ReadInt32LittleEndian(topics[(topic * TopicBytes + 8)..]);
                    if (id is >= 0 and <= short.MaxValue && text.FindById(id) is { Text.Length: > 0 } label &&
                        included.Add(id))
                    {
                        steps.Add(new DaggerfallConversationStep(id, DocumentText.Raw(label.Text), [], []));
                    }
                }
            }
            else if (Word(action, 0) == 29 && index + 2 < actionCount)
            {
                AddQuestion(actions.Slice(index * ActionBytes, 3 * ActionBytes), stateCount, text, steps, included);
            }
        }

        if (steps.Count == 0)
        {
            return null;
        }

        var title = text.FindById(0)?.Text;
        return new DaggerfallQuestConversation(stem, string.IsNullOrWhiteSpace(title) ? stem : title, steps);
    }

    private static void AddQuestion(ReadOnlySpan<byte> actions, int stateCount, DaggerfallTextFile text,
        List<DaggerfallConversationStep> steps, HashSet<int> included)
    {
        var prompt = actions[..ActionBytes];
        var yes = actions.Slice(ActionBytes, ActionBytes);
        var no = actions[(2 * ActionBytes)..];
        var gate = Word(prompt, 10);
        var yesState = Word(prompt, 58);
        var noState = Word(prompt, 106);
        if (Word(prompt, 2) != 0 || (Word(prompt, 6) & 1) != 0 || gate < 0 || yesState < 0 || noState < 0 ||
            gate >= stateCount || yesState >= stateCount || noState >= stateCount ||
            gate == yesState || gate == noState || yesState == noState ||
            !SaysWhen(yes, yesState) || !SaysWhen(no, noState) ||
            BinaryPrimitives.ReadInt32LittleEndian(prompt[250..]) > 0)
        {
            return;
        }

        // The demo presents the question from +0xB2 and the two gated say actions from +0xF6.
        var question = LocalText(prompt, 0xB2, text);
        var accepted = LocalText(yes, 0xF6, text);
        var declined = LocalText(no, 0xF6, text);
        if (question is null || accepted is null || declined is null || question.Id == accepted.Id ||
            question.Id == declined.Id || accepted.Id == declined.Id || included.Contains(question.Id) ||
            included.Contains(accepted.Id) || included.Contains(declined.Id))
        {
            return;
        }

        included.Add(question.Id);
        included.Add(accepted.Id);
        included.Add(declined.Id);
        steps.Add(new DaggerfallConversationStep(question.Id, DocumentText.Resource("Dialogue_Daggerfall_DemoQuestion"),
            question.Subrecords.Where(static line => line.Length > 0).ToArray(), [accepted.Id, declined.Id],
            DocumentText.Resource("Dialogue_Daggerfall_DemoWhenState", gate)));
        steps.Add(new DaggerfallConversationStep(accepted.Id, DocumentText.Resource("ClassicRecord_Yes"),
            accepted.Subrecords.Where(static line => line.Length > 0).ToArray(), []));
        steps.Add(new DaggerfallConversationStep(declined.Id, DocumentText.Resource("ClassicRecord_No"),
            declined.Subrecords.Where(static line => line.Length > 0).ToArray(), []));
    }

    private static DaggerfallTextRecord? LocalText(ReadOnlySpan<byte> action, int group, DaggerfallTextFile text)
    {
        var id = BinaryPrimitives.ReadInt32LittleEndian(action[(group + 4)..]);
        if (id is <= 0 or > short.MaxValue || Word(action, group + 2) != 0)
        {
            return null;
        }

        var record = text.FindById(id);
        return record is not null && record.Subrecords.Any(static line => line.Length > 0) ? record : null;
    }

    private static bool SaysWhen(ReadOnlySpan<byte> action, short state) =>
        Word(action, 0) == 51 && Word(action, 2) == 0 && (Word(action, 6) & 1) == 0 &&
        Word(action, 10) == state && Word(action, 0xF6) == 1;

    private static bool Fits(int length, int offset, int count, int stride) =>
        offset >= HeaderBytes && offset <= length && count >= 0 && count <= (length - offset) / stride;

    private static short Word(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadInt16LittleEndian(bytes[offset..]);
}
