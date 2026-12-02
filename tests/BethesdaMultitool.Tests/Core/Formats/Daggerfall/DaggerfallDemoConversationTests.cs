using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

public sealed class DaggerfallDemoConversationTests
{
    private const int ActionStart = 56 + 4 * 8;

    [Fact]
    public void AnswersFollowTheirGatesAndMessageFields()
    {
        var program = Question();
        var quest = DaggerfallDemoConversations.Project("PROMPT", program, Text());
        Assert.NotNull(quest);
        Assert.Null(DaggerfallDemoConversations.Project("PROMPT", program, Text(question: "")));
        Assert.Null(DaggerfallDemoConversations.Project("PROMPT", program, Text(yes: "")));
        Assert.Null(DaggerfallDemoConversations.Project("PROMPT", program, Text(no: "")));
        Assert.Equal([17, 29], quest.Steps[0].NextMessages);
        Assert.Equal([34, 17, 29], quest.Steps.Select(step => step.MessageId));
        Assert.Equal("Question?", Assert.Single(quest.Steps[0].Variants));
        Assert.Equal("Yes response.", Assert.Single(quest.Steps[1].Variants));
        Assert.Equal("No response.", Assert.Single(quest.Steps[2].Variants));
        Assert.NotNull(quest.Steps[0].Condition);

        BinaryPrimitives.WriteInt32LittleEndian(program.AsSpan(ActionStart + 10), 2);
        Assert.Null(DaggerfallDemoConversations.Project("PROMPT", program, Text()));
        BinaryPrimitives.WriteInt32LittleEndian(program.AsSpan(ActionStart + 10), 1);

        // A feedback message uses a different presenter from a dialog response.
        BinaryPrimitives.WriteInt16LittleEndian(program.AsSpan(ActionStart + 266 + 246), 0);
        Assert.Null(DaggerfallDemoConversations.Project("PROMPT", program, Text()));
        BinaryPrimitives.WriteInt16LittleEndian(program.AsSpan(ActionStart + 266 + 246), 1);

        // Preserve every message number. Changing just the Yes action's state severs the demonstrated route.
        BinaryPrimitives.WriteInt32LittleEndian(program.AsSpan(ActionStart + 266 + 10), 3);
        Assert.Null(DaggerfallDemoConversations.Project("PROMPT", program, Text()));
    }

    [Fact]
    public void TruncatedAndLaterHeadersHaveNoEarlySteps()
    {
        var program = Question();
        Assert.Null(DaggerfallDemoConversations.Project("TEST", program.AsSpan(0, program.Length - 1), Text()));
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(34), 3);
        Assert.Null(DaggerfallDemoConversations.Project("TEST", program, Text()));
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(34), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(36), 60);
        Assert.Null(DaggerfallDemoConversations.Project("TEST", program, Text()));
    }

    private static DaggerfallTextFile Text(string question = "Question?", string yes = "Yes response.",
        string no = "No response.") => DaggerfallTextFile.Parse(DaggerfallTextFixture.TextRsc(
            (34, DaggerfallTextFixture.Bytes(question)), (17, DaggerfallTextFixture.Bytes(yes)),
            (29, DaggerfallTextFixture.Bytes(no))));

    private static byte[] Question()
    {
        const int size = 266;
        var program = new byte[ActionStart + 3 * size];
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(36), 56);
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(46), 56);
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(52), ActionStart);
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(34), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(54), 56);
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(32), 3);
        var rows = program.AsSpan(ActionStart);
        BinaryPrimitives.WriteInt16LittleEndian(rows, 29);
        BinaryPrimitives.WriteInt32LittleEndian(rows[10..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(rows[58..], 2);
        BinaryPrimitives.WriteInt32LittleEndian(rows[106..], 3);
        BinaryPrimitives.WriteInt32LittleEndian(rows[182..], 34);
        BinaryPrimitives.WriteInt32LittleEndian(rows[250..], -1);
        var yes = rows[size..];
        BinaryPrimitives.WriteInt16LittleEndian(yes, 51);
        BinaryPrimitives.WriteInt32LittleEndian(yes[10..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(yes[246..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(yes[250..], 17);
        var no = rows[(size * 2)..];
        BinaryPrimitives.WriteInt16LittleEndian(no, 51);
        BinaryPrimitives.WriteInt32LittleEndian(no[10..], 3);
        BinaryPrimitives.WriteInt16LittleEndian(no[246..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(no[250..], 29);
        return program;
    }
}
