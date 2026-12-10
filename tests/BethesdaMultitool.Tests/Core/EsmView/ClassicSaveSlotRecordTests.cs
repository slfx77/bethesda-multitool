using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

public sealed class ClassicSaveSlotRecordTests
{
    private static readonly string[] ExpectedSlotNames =
        ["DATA/SAVEGAME/SLOT01/SAVE.DAT", "DATA/SAVEGAME/SLOT02/SAVE.DAT"];

    [Fact]
    public void RebuiltRowAcceptsThePendingReadOnlyForTheSameGameAndSave()
    {
        var relative = Path.Combine("DATA", "SAVEGAME", "SLOT01", "SAVE.DAT");
        var path = Path.Combine(Path.GetTempPath(), "first-install", relative);
        var pending = new ClassicSaveSlotRecord(BethesdaGame.Fallout1, path);
        var rebuilt = new ClassicSaveSlotRecord(BethesdaGame.Fallout1, path) { FullName = relative };
        Assert.True(pending.MatchesSelection(rebuilt));
        Assert.False(pending.MatchesSelection(rebuilt with { Game = BethesdaGame.Fallout2 }));
        Assert.False(pending.MatchesSelection(rebuilt with { SavePath = Path.Combine(Path.GetTempPath(), "second-install", relative) }));
        Assert.False(pending.MatchesSelection(null));
    }

    [Fact]
    public void SlotListingAndSelection_ReadOnlyTheSelectedSaveAndUseItsGame()
    {
        var install = Directory.CreateTempSubdirectory();
        try
        {
            var slots = Path.Combine(install.FullName, "DATA", "SAVEGAME");
            var bytes = new byte[0x756B];
            "FALLOUT SAVE FILE\0"u8.CopyTo(bytes);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0x18), 0x00010002);
            "The Chosen One"u8.CopyTo(bytes.AsSpan(0x1D));
            "Temple"u8.CopyTo(bytes.AsSpan(0x3D));
            "ARTEMPLE.MAP"u8.CopyTo(bytes.AsSpan(0x73));
            var good = Path.Combine(Directory.CreateDirectory(Path.Combine(slots, "SLOT02")).FullName, "SAVE.DAT");
            File.WriteAllBytes(good, bytes);
            // Identifiable as a Fallout 2 slot, but its body cannot be decoded. Listing it must not read that body.
            var damaged = Path.Combine(Directory.CreateDirectory(Path.Combine(slots, "SLOT01")).FullName, "SAVE.DAT");
            File.WriteAllBytes(damaged, bytes[..0x1C]);

            var found = ClassicSaveSlotRecord.Find(BethesdaGame.Fallout2, install.FullName);
            Assert.Equal(ExpectedSlotNames, found.Select(slot => slot.FullName));
            Assert.NotEqual(found[0].FormId, found[1].FormId);
            Assert.Empty(ClassicSaveSlotRecord.Find(BethesdaGame.Fallout1, install.FullName));
            var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
            var rows = found[1].ReadRows(catalog.GetString);
            Assert.NotNull(rows);
            Assert.Contains(rows, row => row.Category == "Character" && row.Name == "Name" && row.Value == "The Chosen One");
            Assert.Contains(rows, row => row.Category == "Location" && row.Value == "ARTEMPLE.MAP");
            File.Delete(good);
            Assert.Null(found[1].ReadRows(catalog.GetString));
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    [Fact]
    public void AFileRootListsNoSavesForAGameInstalledAsAFolder()
    {
        // Only a J2ME game is installed as one file (its JAR). For any other game a file is not an install, so a
        // slot folder beside it is not listed; the folder root, the control, lists it.
        var install = Directory.CreateTempSubdirectory();
        try
        {
            var bytes = new byte[0x756B];
            "FALLOUT SAVE FILE\0"u8.CopyTo(bytes);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0x18), 0x00010002);
            var slot = Directory.CreateDirectory(Path.Combine(install.FullName, "DATA", "SAVEGAME", "SLOT01")).FullName;
            File.WriteAllBytes(Path.Combine(slot, "SAVE.DAT"), bytes);
            var executable = Path.Combine(install.FullName, "FALLOUT2.EXE");
            File.WriteAllBytes(executable, [0x4D, 0x5A]);

            Assert.Single(ClassicSaveSlotRecord.Find(BethesdaGame.Fallout2, install.FullName));
            Assert.Empty(ClassicSaveSlotRecord.Find(BethesdaGame.Fallout2, executable));
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    [Fact]
    public void LongSectionsRemainCollapsedAndKeepAllValuesIncludingRepeatedNames()
    {
        var fields = Enumerable.Range(0, 1_205)
            .Select(i => new ClassicSaveField("Campaign variables", "Time", i.ToString(CultureInfo.InvariantCulture),
                IsSourceName: true))
            .ToArray();
        var rows = ClassicSaveSlotRecord.ToRows(fields, key => key switch
        {
            "ClassicSave_Field_Campaignvariables" => "Variables de campagne",
            "ClassicSave_Field_Time" => "Heure",
            _ => key
        });
        Assert.Equal(13, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.True(row.IsExpandable);
            Assert.False(row.IsExpandedByDefault);
            Assert.Equal("Variables de campagne", row.Category);
            Assert.InRange(row.SubItems!.Count, 1, 100);
        });
        Assert.Equal("1201–1205", rows[^1].Name);
        Assert.Equal(fields.Select(field => field.Value), rows.SelectMany(row => row.SubItems!).Select(item => item.Value));
        Assert.All(rows.SelectMany(row => row.SubItems!), item => Assert.Equal("Time", item.Name));
    }
}
