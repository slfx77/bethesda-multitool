using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     STORY-OB (DIALOGUE-STORY-ORDER C): story order is the Dialogue tab's only; <c>dialogue topic</c> keeps the
///     stored order. Heirloom's three responses as a synthetic Oblivion plugin (20-byte record headers, HEDR at offset
///     20: the layout PluginFormat reads as Oblivion's): QUST FGC03Flagon with stages 22, 33 and 95, DIAL 0x00035680
///     with its INFO children 0x00002E56 (GetItemCount == 95), 0x00002E5A (GetStage == 33) and 0x00002E91 (GetStage ==
///     0), whose story order would be 0x2E91, 0x2E5A, 0x2E56. A pin of what does NOT change: it passes on today's code
///     too, and fails if the command ever takes the tab's order.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class DialogueTopicStoredOrderCliTests
{
    private const uint Quest = 0x00035681;
    private const uint Topic = 0x00035680;
    private const uint Newheim = 0x00035740;
    private const ushort GetStage = 58;
    private const ushort GetItemCount = 47;
    private const ushort GetIsId = 72;

    /// <summary>QUST DATA (flags, priority), DIAL DATA (Topic), INFO DATA (type, next speaker, flags).</summary>
    private static readonly byte[] QuestData = [0, 0];
    private static readonly byte[] TopicData = [0];
    private static readonly byte[] InfoData = [0, 0, 0];

    /// <summary>New Vegas's rows, and the model's INFO list, which an Oblivion topic does not print.</summary>
    private static readonly string[] NewVegasRows =
        ["Flags", "Speaker", "Priority", "Response Count", "Offset", "Endianness", "INFO Records"];

    /// <summary>
    ///     <c>dialogue topic</c> prints 0x00002E56, 0x00002E5A, 0x00002E91 in that order. Near miss: 0x00002E91 first
    ///     (the tab's story order).
    /// </summary>
    [Fact]
    public async Task Dialogue_topic_prints_the_stored_order()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "bmt-story-order-cli",
            Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var path = Path.Combine(folder, "Heirloom.esm");
            await File.WriteAllBytesAsync(path, Plugin(), TestContext.Current.CancellationToken);

            var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(DialogueCommand.Create(),
                ["topic", path, "0x00035680"], TestContext.Current.CancellationToken);

            Assert.Equal(0, exitCode);
            var first = output.IndexOf("0x00002E56", StringComparison.Ordinal);
            var second = output.IndexOf("0x00002E5A", StringComparison.Ordinal);
            var third = output.IndexOf("0x00002E91", StringComparison.Ordinal);
            Assert.True(first >= 0 && second >= 0 && third >= 0, output);
            Assert.True(first < second && second < third, output);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>
    ///     The topic prints what an Oblivion DIAL stores: its type and the quests it belongs to. Before, it printed New
    ///     Vegas's rows, of which Oblivion stores no Flags, Speaker or Priority, and a Response Count of 0.
    /// </summary>
    [Fact]
    public async Task An_Oblivion_topic_prints_the_fields_Oblivion_stores()
    {
        var path = Path.Combine(Path.GetTempPath(), $"bmt-topic-{Guid.NewGuid():N}.esm");
        try
        {
            await File.WriteAllBytesAsync(path, Plugin(), TestContext.Current.CancellationToken);
            var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(DialogueCommand.Create(),
                ["topic", path, "0x00035680"], TestContext.Current.CancellationToken);

            Assert.Equal(0, exitCode);
            var end = output.IndexOf("3 INFO record(s):", StringComparison.Ordinal);
            Assert.True(end > 0, output);
            var topic = output[..end];
            Assert.Contains("Type: Topic", topic, StringComparison.Ordinal);
            Assert.Contains("Responses: 3", topic, StringComparison.Ordinal);
            Assert.Contains("Associated Quests:", topic, StringComparison.Ordinal);
            Assert.Contains("FGC03Flagon: 0x00035681", topic, StringComparison.Ordinal);
            foreach (var other in NewVegasRows)
            {
                Assert.DoesNotContain(other, topic, StringComparison.Ordinal);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>The parser reports failure for bad lookups and success for a stored topic with no responses.</summary>
    [Theory]
    [InlineData("heirloom", 1, "Invalid FormID: heirloom")]
    [InlineData("0x000000FF", 1, "Topic 0x000000FF not found.")]
    [InlineData("0x00035680", 0, "No INFO records linked to this topic.")]
    public async Task Topic_lookup_reports_its_exit_code(string selector, int expectedCode, string expectedText)
    {
        var path = Path.Combine(Path.GetTempPath(), $"bmt-topic-{Guid.NewGuid():N}.esm");
        try
        {
            await File.WriteAllBytesAsync(path, Plugin(includeResponses: false), TestContext.Current.CancellationToken);
            var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(DialogueCommand.Create(),
                ["topic", path, selector], TestContext.Current.CancellationToken);

            Assert.Equal(expectedCode, exitCode);
            Assert.Contains(expectedText, output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>TES4, then GRUP QUST (FGC03Flagon), then GRUP DIAL (the topic and its optional INFO children's GRUP).</summary>
    private static byte[] Plugin(bool includeResponses = true)
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.0f);
        BinaryPrimitives.WriteUInt32LittleEndian(hedr.AsSpan(4), includeResponses ? 6u : 3u);
        BinaryPrimitives.WriteUInt32LittleEndian(hedr.AsSpan(8), 0x00040000);
        var tes4 = Record("TES4", 0, 0x01, Sub("HEDR", hedr));

        var quest = Record("QUST", Quest, 0, Sub("EDID", Text("FGC03Flagon")), Sub("DATA", QuestData),
            Sub("INDX", Stage(22)), Sub("INDX", Stage(33)), Sub("INDX", Stage(95)));
        var dial = Record("DIAL", Topic, 0, Sub("EDID", Text("heirloom")), Sub("FULL", Text("Heirloom")),
            Sub("QSTI", U32(Quest)), Sub("DATA", TopicData));
        var infos = Join(
            Info(0x00002E56, "I can't thank you enough for returning it, friend.",
                Ctda(GetItemCount, 0, 95, 0x00035750)),
            Info(0x00002E5A, "Ah, you've got it! Thank the gods!", Ctda(GetStage, 0, 33, Quest)),
            Info(0x00002E91, "Took my flagon, they did!", Ctda(GetStage, 0, 0, Quest)));
        return Join(tes4, Group("QUST"u8.ToArray(), 0, quest),
            Group("DIAL"u8.ToArray(), 0, includeResponses ? Join(dial, Group(U32(Topic), 7, infos)) : dial));
    }

    private static byte[] Info(uint formId, string text, byte[] stageCondition) =>
        Record("INFO", formId, 0, Sub("DATA", InfoData), Sub("QSTI", U32(Quest)), Sub("CTDA", stageCondition),
            Sub("CTDA", Ctda(GetIsId, 0, 1, Newheim)), Sub("NAM1", Text(text)));

    /// <summary>
    ///     A 24-byte Oblivion CTDA: type (operator in the top three bits), comparison, function, parameters.
    /// </summary>
    private static byte[] Ctda(ushort function, int op, float value, uint parameter1)
    {
        var data = new byte[24];
        data[0] = (byte)(op << 5);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(4), value);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), function);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), parameter1);
        return data;
    }

    /// <summary>A record with Oblivion's 20-byte header: type, data size, flags, FormID, version control.</summary>
    private static byte[] Record(string type, uint formId, uint flags, params byte[][] subrecords)
    {
        var payload = Join(subrecords);
        var header = new byte[20];
        Encoding.ASCII.GetBytes(type).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)payload.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), formId);
        return Join(header, payload);
    }

    /// <summary>A GRUP with Oblivion's 20-byte header; its size counts the header.</summary>
    private static byte[] Group(byte[] label, int groupType, byte[] contents)
    {
        var header = new byte[20];
        "GRUP"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)(contents.Length + 20));
        label.CopyTo(header, 8);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), groupType);
        return Join(header, contents);
    }

    private static byte[] Sub(string signature, byte[] data)
    {
        var header = new byte[6];
        Encoding.ASCII.GetBytes(signature).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), (ushort)data.Length);
        return Join(header, data);
    }

    private static byte[] Text(string text) => Encoding.ASCII.GetBytes(text + "\0");

    private static byte[] Stage(short stage)
    {
        var data = new byte[2];
        BinaryPrimitives.WriteInt16LittleEndian(data, stage);
        return data;
    }

    private static byte[] U32(uint value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return data;
    }

    private static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(part => part)];
}
