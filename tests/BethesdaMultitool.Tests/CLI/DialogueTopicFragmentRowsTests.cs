using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     VMAD-DECODE fix pass (F7): <c>dialogue topic</c>'s Papyrus fragment rows, built by
///     <see cref="DialogueCommand.AddTopicFragmentRows" /> while the loaded file is open (the load is disposed before
///     the tables are printed), on an in-memory collection with a stored-byte source as the schema parser attaches.
/// </summary>
public sealed class DialogueTopicFragmentRowsTests
{
    private const uint TopicFormId = 0x00017223;
    private const uint InfoFormId = 0x0002C2FB;

    private static readonly (string Label, string Value)[] ExpectedRows =
    [
        ("Papyrus Fragment (Begin)", "Fragment_1 in TIF__0002C2FB"),
        ("Papyrus Fragment (End)", "Fragment_0 in TIF__0002C2FB")
    ];

    private static readonly Dictionary<string, RecordDef> NoDefinitions = new(StringComparer.Ordinal);

    [Fact]
    public void A_skyrim_topics_line_gets_its_begin_and_end_rows()
    {
        var rows = new Dictionary<uint, List<(string Label, string Value)>>();

        DialogueCommand.AddTopicFragmentRows(Collection(BethesdaGame.Skyrim), "0x00017223", rows);

        // Near misses: the rows of another topic's line, and Begin and End named by the function's number.
        var (formId, lineRows) = Assert.Single(rows);
        Assert.Equal(InfoFormId, formId);
        Assert.Equal(ExpectedRows, lineRows);
    }

    [Fact]
    public void A_game_without_VMAD_and_another_topic_get_nothing()
    {
        var rows = new Dictionary<uint, List<(string Label, string Value)>>();

        // Near misses: rows for New Vegas (whose topic output must stay byte-identical), or for every INFO of the file.
        DialogueCommand.AddTopicFragmentRows(Collection(BethesdaGame.FalloutNewVegas), "0x00017223", rows);
        DialogueCommand.AddTopicFragmentRows(Collection(BethesdaGame.Skyrim), "0x00017224", rows);

        Assert.Empty(rows);
    }

    private static RecordCollection Collection(BethesdaGame game)
    {
        var (info, _) = VmadTestBytes.Record("INFO", InfoFormId, false, NoDefinitions, null,
            ("VMAD", VmadReaderTests.InfoPayload(new VmadTestBytes()).ToArray()));
        return new RecordCollection
        {
            Game = game,
            GenericRecords = [info],
            Dialogues = [new DialogueRecord { FormId = InfoFormId, TopicFormId = TopicFormId }]
        };
    }
}
