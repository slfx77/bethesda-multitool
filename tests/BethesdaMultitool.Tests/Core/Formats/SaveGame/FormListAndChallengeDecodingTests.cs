using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Changed form lists, leveled lists and challenges of New Vegas in the order <c>BGSListForm::SaveGame</c>,
///     <c>TESLeveledList::SaveGame</c> and <c>TESChallenge::SaveGame</c> write them. All records here are made up.
/// </summary>
public sealed class FormListAndChallengeDecodingTests
{
    private const byte FormList = 37;
    private const byte LeveledItem = 40;
    private const byte Challenge = 50;

    [Fact]
    public void AFormListGivesEveryRecordTheGameAdded()
    {
        var decoded = Decode(FormList, 0x80000000,
            [3, 0, 0, 0, 0x7C, 0x40, 0x12, 0x34, 0x7C, 0x40, 0x12, 0x35, 0x7C, 0, 0, 7, 0x7C]);

        Assert.True(decoded.FullyDecoded);
        var list = Assert.Single(decoded.Fields);
        Assert.Equal("3 added form(s)", list.DisplayValue);
        Assert.Equal([new SaveRefId(0x401234), new SaveRefId(0x401235), new SaveRefId(7)],
            list.Children!.Select(child => Assert.IsType<SaveRefId>(child.Value)));
    }

    [Fact]
    public void ALeveledListGivesLevelCountAndHealth()
    {
        var decoded = Decode(LeveledItem, 0x80000000,
        [
            2 << 2, 0x7C, 0x40, 0x12, 0x34, 0x7C, 8, 0, 0x7C, 2, 0, 0x7C, 0, 0, 0x80, 0x3F, 0x7C,
            0x40, 0x12, 0x35, 0x7C, 1, 0, 0x7C, 1, 0, 0x7C, 0, 0, 0, 0x3F, 0x7C
        ]);

        Assert.True(decoded.FullyDecoded);
        Assert.Equal(
            ["Form=0x001234, Level=8, Count=2, Health=1.0000", "Form=0x001235, Level=1, Count=1, Health=0.5000"],
            Assert.Single(decoded.Fields).Children!.Select(child => child.DisplayValue));
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, " (unlocked)")]
    [InlineData(3, " (unlocked; completed)")]
    [InlineData(5, " (unlocked; completed before)")]
    [InlineData(16, "")]
    public void AChallengeGivesItsAmountAndItsState(int flags, string state)
    {
        var decoded = Decode(Challenge, 2, [12, 1, 0, 0, 0x7C, (byte)flags, 0, 0, 0, 0x7C]);

        Assert.True(decoded.FullyDecoded);
        Assert.Equal(["CHALLENGE_VALUE", "CHALLENGE_STATE"], decoded.Fields.Select(field => field.Name));
        Assert.Equal(268u, decoded.Fields[0].Value);
        Assert.Equal((uint)flags, decoded.Fields[1].Value);
        Assert.Equal($"0x{flags:X8}{state}", decoded.Fields[1].DisplayValue);
    }

    private static DecodedFormData Decode(byte type, uint flags, byte[] data) =>
        ChangedFormDecoder.Decode(new ChangedForm { ChangeType = type, ChangeFlags = flags, Data = data }, [])!;
}
