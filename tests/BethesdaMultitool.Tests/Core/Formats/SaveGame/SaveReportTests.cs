using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Export;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>Checks what the reports say about a save. The save is made up.</summary>
public class SaveReportTests
{
    private const byte Reference = 0;
    private const byte Note = 31;
    private const byte NoReader = 30;

    [Fact]
    public void EveryChangedRecordIsCountedOnceAndAllBytesCount()
    {
        var save = Save(
            Form(Reference, 0x00000001, [0, 0, 4, 0, 0x7C]), // form flags, read whole
            Form(Reference, 0x00000001, [0, 0, 4, 0, 0x7C, 9, 9, 9]), // three bytes too many
            Form(Note, 0x80000000, []), // the change is the flag itself
            Form(NoReader, 0, [1, 2, 3, 4]));

        var reports = Reports(save);

        Assert.Contains("Changed forms:   4", reports["save_summary.txt"], StringComparison.Ordinal);
        Assert.Contains("No data:         1", reports["save_summary.txt"], StringComparison.Ordinal);
        Assert.Contains("No reader:       1", reports["save_summary.txt"], StringComparison.Ordinal);
        Assert.Contains("(10 / 17)", reports["save_summary.txt"], StringComparison.Ordinal);
        var total = Lines(reports["decode_coverage.txt"])
            .Single(line => line.Contains("TOTAL", StringComparison.Ordinal));
        Assert.Equal(["TOTAL", "4", "1", "1", "0", "1", "1", $"{1000.0 / 17:F1}%"],
            total.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(["Full", "Partial", "NoData", "NotDecoded"],
            Lines(reports["changed_forms.csv"]).Skip(1).Select(line => line.Split(',')[7]));
    }

    [Fact]
    public void ACarriedItemSaysThatItIsWornAndItsHealth()
    {
        byte[] data =
        [
            1 << 2, 0x7C, 0x40, 0x42, 0x0A, 0x7C, 1, 0, 0, 0, 0x7C, 1 << 2, 0x7C, 2 << 2, 0x7C,
            0x25, 0x7C, .. BitConverter.GetBytes(62.5f), 0x7C, 0x16, 0x7C
        ];
        var save = Save(Form(Reference, 0x00000020, data));

        var fields = Lines(Reports(save)["changed_fields.csv"]);

        Assert.Equal("FormID,Type,EditorID,Field,Offset,Length,Value", fields[0]);
        var item = Assert.Single(fields, line => line.Contains("/Item[0],", StringComparison.Ordinal));
        Assert.EndsWith("\"0x0000420A, Count=1, Worn, Health=62.5\"", item, StringComparison.Ordinal);
        Assert.Contains(fields, line => line.EndsWith(",Worn", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Fallout3.esm", "Fallout 3")]
    [InlineData("falloutnv.esm", "Fallout: New Vegas")]
    [InlineData("Other.esm", null)]
    public void TheMasterFileNamesTheGame(string plugin, string? game) =>
        Assert.Equal(game, new SaveFileHeader { Plugins = [plugin] }.Game);

    [Fact]
    public void ThePictureIsCopiedOnlyWhenItIsWhole()
    {
        var header = new SaveFileHeader
            { ScreenshotWidth = 2, ScreenshotHeight = 1, ScreenshotDataOffset = 3, ScreenshotDataSize = 6 };

        Assert.Equal([10, 20, 30, 40, 50, 60],
            SaveScreenshot.Read([0, 0, 0, 10, 20, 30, 40, 50, 60, 99], header)!.Rgb);
        Assert.Null(SaveScreenshot.Read([0, 0, 0, 10, 20, 30, 40, 50], header));
    }

    private static Dictionary<string, string> Reports(SaveFile save)
    {
        var decoded = new Dictionary<int, DecodedFormData>();
        for (var index = 0; index < save.ChangedForms.Count; index++)
        {
            if (ChangedFormDecoder.Decode(save.ChangedForms[index], []) is { } fields)
            {
                decoded[index] = fields;
            }
        }

        return SaveReportGenerator.GenerateAllReports(save, decoded, null);
    }

    private static string[] Lines(string report) =>
        report.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    private static ChangedForm Form(byte type, uint flags, byte[] data) =>
        new() { ChangeType = type, ChangeFlags = flags, Data = data };

    private static SaveFile Save(params ChangedForm[] forms) => new()
    {
        Header = new SaveFileHeader(),
        Statistics = new SaveStatistics(),
        LocationTable = new FileLocationTable(),
        ChangedForms = forms
    };
}
