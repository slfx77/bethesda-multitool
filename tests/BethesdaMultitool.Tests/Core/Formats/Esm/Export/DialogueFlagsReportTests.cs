using BethesdaMultitool.Core.Formats.Esm.Export.Csv;
using BethesdaMultitool.Core.Formats.Esm.Export.Geck;
using BethesdaMultitool.Core.Formats.Esm.Export.Report;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export;

/// <summary>
///     NV-INFO-FLAGS: the reports print the flags a New Vegas plugin response stores (its DATA, read through
///     StoredInfoFlags), where they read the model's InfoFlags, which the plugin parser never sets, and printed none.
///     The pinned line is the response's row of dialogue.csv (its InfoFlags and FlagsDescription columns); the GECK
///     text report's Flags line is checked too. Synthetic records only.
/// </summary>
public sealed class DialogueFlagsReportTests
{
    /// <summary>The structured report's Flags section keys, in order.</summary>
    private static readonly string[] FlagsSectionKeys = ["Flags", "InfoFlags"];

    /// <summary>
    ///     The DIALOGUE row of a response with nothing but its FormID, Editor ID and DATA 00 00 23 01 (INFO
    ///     0x00175830's Flags 1, Goodbye, Random and Random End, with Say Once a Day): 32 columns, the InfoFlags column
    ///     0x23 and FlagsDescription the one word list (fix list R1). Before: ",0x00," and an empty description; with
    ///     the model's flags set, the CSV's old words "Goodbye;Random;RandomEnd" and no Say Once a Day.
    /// </summary>
    private static readonly string GoodbyeRow = string.Join(",", new[]
    {
        "DIALOGUE", "0x0010E001", "SyntheticInfo",
        "", "", "", "", "", "", "", "", "", "", "", "", "",
        "0", "0x23", "Goodbye;Random;Random End;Say Once a Day", "", "", "", "LE", "0",
        "", "", "", "", "", "", "", ""
    });

    [Fact]
    public void Dialogue_csv_prints_the_stored_flags_of_a_New_Vegas_plugin_response_by_the_one_word_list()
    {
        var info = StoredInfoFlagsTests.Plugin(0x23, 0x01);

        var csv = Lines(CsvMiscWriter.GenerateDialogueCsv([info], FormIdResolver.Empty, BethesdaGame.FalloutNewVegas));
        var before = Lines(CsvMiscWriter.GenerateDialogueCsv([info], FormIdResolver.Empty, BethesdaGame.Unknown));

        Assert.Equal(32, GoodbyeRow.Split(',').Length);
        Assert.Contains(GoodbyeRow, csv);
        // Near miss: the model's flags, the row as it was printed before.
        Assert.Contains(GoodbyeRow.Replace(",0x23,Goodbye;Random;Random End;Say Once a Day,", ",0x00,,",
            StringComparison.Ordinal), before);
    }

    [Fact]
    public void Dialogue_report_prints_the_stored_Say_Once_flag_for_New_Vegas_and_not_for_Oblivion()
    {
        var info = StoredInfoFlagsTests.Plugin(0x04, 0x01);

        var newVegas = Lines(GeckDialogueWriter.GenerateDialogueReport([info], FormIdResolver.Empty,
            Context(info, BethesdaGame.FalloutNewVegas)));
        var oblivion = Lines(GeckDialogueWriter.GenerateDialogueReport([info], FormIdResolver.Empty,
            Context(info, BethesdaGame.Oblivion)));

        // Near miss: the report's old words, Say Once alone (Flags 2 left out).
        Assert.Contains("Flags:          Say Once, Say Once a Day", newVegas);
        // Near miss: DATA read for every game (an Oblivion record keeps its InfoFlags, here 0).
        Assert.DoesNotContain(oblivion, line => line.StartsWith("Flags:", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The structured report (what `dmp compare` and `report validate` read) keeps both stored bytes under the old
    ///     key InfoFlags after the Flags words, so reports from before and after this package still compare on it.
    ///     Near misses: the words only, or Flags 1 alone.
    /// </summary>
    [Fact]
    public void The_structured_report_keeps_both_stored_bytes_under_InfoFlags()
    {
        var info = StoredInfoFlagsTests.Plugin(0x23, 0x01);

        var report = GeckDialogueWriter.BuildDialogueReport(info, FormIdResolver.Empty,
            Context(info, BethesdaGame.FalloutNewVegas));
        var flags = Assert.Single(report.Sections, section => section.Name == "Flags");

        Assert.Equal(FlagsSectionKeys, flags.Fields.Select(field => field.Key).ToArray());
        Assert.Equal("Goodbye, Random, Random End, Say Once a Day",
            Assert.IsType<ReportValue.StringVal>(flags.Fields[0].Value).Raw);
        Assert.Equal("0x23 0x01", Assert.IsType<ReportValue.StringVal>(flags.Fields[1].Value).Raw);
    }

    private static ConditionDisplayContext Context(DialogueRecord info, BethesdaGame game)
    {
        return ConditionDisplayContext.From(new RecordCollection { Game = game, Dialogues = [info] },
            FormIdResolver.Empty);
    }

    private static List<string> Lines(string text)
    {
        return [.. text.Split(["\r\n", "\n"], StringSplitOptions.None)];
    }
}
