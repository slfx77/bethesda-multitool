using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     F4-SCENE-READ tests 6 to 11: the Fallout 4 INFO reads of the extractor (the whole ENAM word by the program's
///     names, scout-verify item 6; form flags, GNAM, TSCE, INTV, INCC, RNAM, DNAM; Fallout 4 rules 13, 19, 26, 31, 36).
///     Each fails on today's code, whose model holds only the three remapped bits of ENAM's low byte and none of the
///     other fields, and names its near miss.
/// </summary>
public sealed class Fallout4InfoReadTests
{
    /// <summary>
    ///     Test 6. ENAM 0x0005 is Start Scene On End and Say Once (the greeting 00056880 stores it). Near miss: Start
    ///     Scene On End lost, as today's remap drops 0x01 and keeps Say Once.
    /// </summary>
    [Fact]
    public void Enam0005_ReadsStartSceneOnEndAndSayOnce()
    {
        var info = Build([U16("ENAM", 0x0005)]);

        var data = Assert.IsType<Fallout4InfoData>(info.Fallout4);
        Assert.Equal((ushort)0x0005, data.Flags);
        Assert.True(Fallout4InfoFlags.Has(data.Flags, Fallout4InfoFlags.StartSceneOnEnd));
        Assert.True(Fallout4InfoFlags.Has(data.Flags, Fallout4InfoFlags.SayOnce));
        Assert.Equal(["Start Scene On End", "Say Once"], Fallout4InfoFlags.Words(data.Flags));
        Assert.True(info.IsSayOnce);
        Assert.False(info.IsGoodbye);
    }

    /// <summary>
    ///     Test 7. 0x0040 is End Running Scene, 0x0080 Force Greet For Scene, 0x0400 Can Move While Greeting, each read
    ///     alone and none of the others. Near miss: each lost, as today (the remap keeps 0x02, 0x04, 0x20 only).
    /// </summary>
    [Theory]
    [InlineData(0x0040)]
    [InlineData(0x0080)]
    [InlineData(0x0400)]
    public void Enam_ReadsTheSceneAndGreetingFlags(int bit)
    {
        var info = Build([U16("ENAM", (ushort)bit)]);

        var data = info.Fallout4!;
        Assert.Equal((ushort)bit, data.Flags);
        Assert.Equal(bit == 0x0040, Fallout4InfoFlags.EndsRunningScene(data));
        Assert.Equal(bit == 0x0080, Fallout4InfoFlags.Has(data.Flags, Fallout4InfoFlags.ForceGreetForScene));
        Assert.Equal(bit == 0x0400, Fallout4InfoFlags.Has(data.Flags, Fallout4InfoFlags.CanMoveWhileGreeting));
        Assert.Equal((byte)0, info.InfoFlags);
    }

    /// <summary>
    ///     Test 8. A group (form flag 0x40) with ENAM 0x0100 is Do All Before Repeating (its 0x800 is clear, read
    ///     inverted); 0x0900 is not. Near miss: 0x800 read as DAB.
    /// </summary>
    [Fact]
    public void GroupWithout0800_IsDoAllBeforeRepeating()
    {
        var dab = Build([U16("ENAM", 0x0100)], 0x40);
        var notDab = Build([U16("ENAM", 0x0900)], 0x40);
        var notAGroup = Build([U16("ENAM", 0x0100)]);

        Assert.True(Fallout4InfoFlags.IsDoAllBeforeRepeatingGroup(dab.Fallout4!));
        Assert.False(Fallout4InfoFlags.IsDoAllBeforeRepeatingGroup(notDab.Fallout4!));
        Assert.False(Fallout4InfoFlags.IsDoAllBeforeRepeatingGroup(notAGroup.Fallout4!));
    }

    /// <summary>
    ///     Test 9. Form flag 0x40 marks an INFO group and a member's GNAM names it (rule 19). Near miss: the group read
    ///     as an ordinary INFO (no form flags reach today's model).
    /// </summary>
    [Fact]
    public void FormFlag40_MarksAGroup_AndGnamNamesIt()
    {
        var group = Build([U16("ENAM", 0)], 0x40);
        var member = Build([U16("ENAM", 0), U32("GNAM", 0x0100ABCD)]);

        Assert.True(group.Fallout4!.IsGroup);
        Assert.Equal(0x40u, group.Fallout4.RecordFlags);
        Assert.False(member.Fallout4!.IsGroup);
        Assert.Equal(0x0100ABCDu, member.Fallout4.GroupFormId);
        Assert.Null(group.Fallout4.GroupFormId);
    }

    /// <summary>
    ///     Test 10. TSCE, INTV and INCC (rules 13, 36) read into the Fallout 4 data; an absent INTV stays null and a
    ///     stored INTV 0 stays 0. Near miss: an absent INTV read as "phase 0 stored".
    /// </summary>
    [Fact]
    public void TsceIntvIncc_AreRead_AndAbsentIntvStaysNull()
    {
        var stored = Build([U32("TSCE", 0x000A183C), U32("INTV", 8), U32("INCC", 4)]);
        var storedZero = Build([U32("TSCE", 0x000A183C), U32("INTV", 0)]);
        var absent = Build([U32("TSCE", 0x000A183D)]);

        Assert.Equal(0x000A183Cu, stored.Fallout4!.StartSceneFormId);
        Assert.Equal(8u, stored.Fallout4.StartScenePhase);
        Assert.Equal(4u, stored.Fallout4.ChallengeLevel);
        Assert.Equal(0u, storedZero.Fallout4!.StartScenePhase);
        Assert.Equal(0x000A183Du, absent.Fallout4!.StartSceneFormId);
        Assert.Null(absent.Fallout4.StartScenePhase);
        Assert.Null(absent.Fallout4.ChallengeLevel);
    }

    /// <summary>
    ///     Test 11. RNAM becomes PromptText (the option's button text, rule 31) and DNAM SharedInfoFormId. Near miss:
    ///     both null, as today for Fallout 4.
    /// </summary>
    [Fact]
    public void RnamAndDnam_BecomePromptAndSharedInfo()
    {
        var info = Build([Z("RNAM", "You okay?"), U32("DNAM", 0x0006FA0F)]);

        Assert.Equal("You okay?", info.PromptText);
        Assert.Equal(0x0006FA0Fu, info.SharedInfoFormId);
        Assert.Empty(info.Responses);
    }

    /// <summary>One INFO built by the Fallout 4 extractor for Fallout 4, with the given form flags.</summary>
    private static DialogueRecord Build(IReadOnlyList<RawSubrecord> subrecords, uint recordFlags = 0)
    {
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Fallout4 });
        return Fallout4DialogueExtractor.BuildInfo(0x100, null, 0x200, 0, subrecords, false, context, recordFlags);
    }
}
