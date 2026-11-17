using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     VMAD-DECODE: a record's VMAD is read on demand from its stored subrecords, in the record's byte order; an Xbox
///     360 split INFO pair keeps its VMAD on the first record (measured 3,602 of 3,602), and a game without a layout
///     reads nothing.
/// </summary>
public sealed class RecordScriptDataTests
{
    private const uint InfoFormId = 0x0002C2FB;

    private static readonly Dictionary<string, RecordDef> NoDefinitions = new(StringComparer.Ordinal);

    [Fact]
    public void The_record_of_a_split_pair_that_holds_the_VMAD_is_found_in_either_order()
    {
        var (first, _) = VmadTestBytes.Record("INFO", InfoFormId, true, NoDefinitions, null,
            ("VMAD", VmadReaderTests.InfoPayload(new VmadTestBytes(true)).ToArray()));
        var (second, _) = VmadTestBytes.Record("INFO", InfoFormId, true, NoDefinitions, null,
            ("TRDT", new byte[24]));
        var (other, _) = VmadTestBytes.Record("INFO", 0x00015465, true, NoDefinitions, null,
            ("VMAD", VmadReaderTests.InfoPayload(new VmadTestBytes(true)).ToArray()));

        var found = RecordScriptData.FindByFormId([other, first, second], InfoFormId, BethesdaGame.Skyrim);
        var reversed = RecordScriptData.FindByFormId([second, first], InfoFormId, BethesdaGame.Skyrim);

        // Near misses: the first record of the FormID taken whatever it holds (the reversed list then finds none),
        // another FormID's record, and the big-endian payload read little-endian (Partial at the header).
        Assert.True(found.HasValue);
        var hit = found.GetValueOrDefault();
        Assert.Same(first, hit.Record);
        Assert.Equal(RecordScriptStatus.Read, hit.Read.Status);
        Assert.Equal(VmadReadStatus.Complete, hit.Read.Data!.Status);
        Assert.Equal(2, hit.Read.Data.Fragments!.Items.Count);
        Assert.True(reversed.HasValue);
        Assert.Same(first, reversed.GetValueOrDefault().Record);
    }

    [Fact]
    public void A_game_without_VMAD_reads_no_record()
    {
        var (record, context) = VmadTestBytes.Record("INFO", InfoFormId, false, NoDefinitions, null,
            ("VMAD", VmadReaderTests.InfoPayload(new VmadTestBytes()).ToArray()));
        var reads = 0;
        using var observer = context.ObserveRecordReads(_ => reads++);

        var newVegas = RecordScriptData.Read(record, BethesdaGame.FalloutNewVegas);
        var readsForNewVegas = reads;
        var skyrim = RecordScriptData.Read(record, BethesdaGame.Skyrim);

        // Near miss: the stored bytes re-read for every game (every New Vegas record shown would cost a file read).
        // The Skyrim read is the control that the counter sees a read at all.
        Assert.Null(newVegas);
        Assert.Equal(0, readsForNewVegas);
        Assert.NotNull(skyrim);
        Assert.True(reads > 0);
        Assert.Null(RecordScriptData.FindByFormId([record], InfoFormId, BethesdaGame.Fallout3));
    }

    [Fact]
    public void A_record_without_a_source_reads_nothing()
    {
        var record = new GenericEsmRecord { FormId = InfoFormId, RecordType = "INFO" };

        // A record with no file behind it (or a file already closed) has no stored bytes: its tree is unknown, so the
        // views state that its script data was not read. Near miss: reporting it as a record without script data.
        Assert.Null(RecordScriptData.Read(record, BethesdaGame.Skyrim));
        Assert.Equal(RecordScriptStatus.NotReadable, RecordScriptData.Inspect(record, BethesdaGame.Skyrim).Status);
        Assert.Equal(RecordScriptStatus.NoLayout,
            RecordScriptData.Inspect(record, BethesdaGame.FalloutNewVegas).Status);
    }
}
