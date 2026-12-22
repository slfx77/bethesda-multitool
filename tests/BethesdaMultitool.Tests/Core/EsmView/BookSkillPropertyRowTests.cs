using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>A book's skill in the record panel: its name, and no row for a book that teaches none.</summary>
public class BookSkillPropertyRowTests
{
    [Theory]
    [InlineData(0, "Barter")]
    [InlineData(8, "Science")]
    [InlineData(13, "Unarmed")]
    [InlineData(200, "Skill 200")]
    [InlineData(255, null)]
    public void ABooksSkill_ReadsByName(int skill, string? expected)
    {
        var resolver = new FormIdResolver([], []);

        Assert.Equal(expected, EsmPropertyFormatter.FormatPropertyValue(
            nameof(BookRecord.SkillTaught), (byte)skill, typeof(byte), resolver));
    }
}
