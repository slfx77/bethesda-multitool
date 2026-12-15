using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>Checks the names and values of item and reference extras. The data is made up.</summary>
public class ExtraDataNamesTests
{
    [Theory]
    [InlineData(0x16, "Worn")]
    [InlineData(0x1B, "RunOncePackages")]
    [InlineData(0x21, "Ownership")]
    [InlineData(0x24, "Count")]
    [InlineData(0x2A, "Lock")]
    [InlineData(0x4A, "HotKey")]
    [InlineData(0x5B, "ModelSwap")]
    [InlineData(0x6E, "Ammo")]
    [InlineData(0x8D, "WeaponModSlots")]
    [InlineData(0x17, "Extra0x17")]
    public void NamesFollowTheGamesOwnConstants(byte type, string name) =>
        Assert.Equal(name, ExtraDataTypeHandlers.ExtraTypeName(type));

    [Fact]
    public void AnEquippedWeaponShowsItsHealthAndThatItIsWorn()
    {
        // Two extras: health 62.5 (a decimal) and the worn mark, which holds no data.
        byte[] data = [2 << 2, 0x7C, 0x25, 0x7C, .. BitConverter.GetBytes(62.5f), 0x7C, 0x16, 0x7C];

        var list = Decode(data, out var left);

        Assert.Equal(0, left);
        Assert.Equal([$"Health: {62.5f:F4}", "Worn"], list.Children!.Select(extra => extra.DisplayValue));
    }

    [Fact]
    public void AGeneralTopicIsReadToItsEndSoTheNextExtraIsFound()
    {
        byte[] topic =
        [
            5, 0, 0x7C, .. Encoding.ASCII.GetBytes("Hello"), 0x7C, 1, 0x7C, 0, 0x7C, 0, 0x7C, 1, 0x7C, 0, 0x7C,
            0x40, 0, 0x14, 0x7C, 0, 0, 0, 0x7C, 0, 0, 0, 0x7C, 0, 0, 0, 0x7C
        ];
        byte[] data = [2 << 2, 0x7C, 0x4D, 0x7C, .. topic, 0x16, 0x7C];

        var list = Decode(data, out var left);

        Assert.Equal(0, left);
        Assert.Equal(2, list.Children!.Count);
        Assert.StartsWith("InfoGeneralTopic: \"Hello\", 0x000014, ", list.Children[0].DisplayValue,
            StringComparison.Ordinal);
        Assert.Equal("Worn", list.Children[1].DisplayValue);
    }

    private static DecodedField Decode(byte[] data, out int left)
    {
        var reader = new FormDataReader(data, []);
        var result = new DecodedFormData();
        ExtraDataDecoder.DecodeExtraDataList(ref reader, result, "EXTRA");
        left = reader.Remaining;
        return Assert.Single(result.Fields);
    }
}
