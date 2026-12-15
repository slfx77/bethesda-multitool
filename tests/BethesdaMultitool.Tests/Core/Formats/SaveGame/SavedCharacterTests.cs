using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Export;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>Checks the saved player beside the master file's. The save and the record are made up.</summary>
public class SavedCharacterTests
{
    private const uint Class = 0x00000400;
    private const uint Race = 0x02000000;
    private const uint Face = 0x00000800;

    private static readonly NpcRecord Master = new()
    {
        FormId = SavedCharacter.PlayerRecord, FullName = "Master", Race = 0x19, Class = 0x1C, HairFormId = 0x2D,
        EyesFormId = 0x3E, HairColor = 0x00302010, HeadPartFormIds = [0x51, 0x52]
    };

    [Fact]
    public void APartTheSaveDidNotChangeComesFromTheMasterFile()
    {
        var parts = Read(Class, [0x40, 0x01, 0x23, 0x7C], Master);

        Check(parts, "Class", 0x123u, 0x1Cu);
        Check(parts, "Race", null, 0x19u);
        Check(parts, "Hair", null, 0x2Du);
        Check(parts, "Hair color", null, 0x00302010u);
        Check(parts, "Name", "Courier", "Master");
    }

    [Fact]
    public void AChangedRaceAndFaceAreBothRead()
    {
        byte[] data =
        [
            0x40, 0x00, 0x1A, 0x7C, 0x40, 0x00, 0x19, 0x7C, // race, original race
            0, 0x7C, .. Enumerable.Repeat<byte[]>([0, 0, 0x80, 0x3F, 0x7C], 130).SelectMany(value => value),
            0x40, 0x00, 0x2E, 0x7C, 0x40, 0x00, 0x3F, 0x7C, // hair, eyes
            0, 0, 0, 0x3F, 0x7C, 0x5C, 0x3A, 0x20, 0, 0x7C, // hair length 0.5, hair color
            1 << 2, 0x7C, 0x40, 0x00, 0x53, 0x7C // one head part
        ];

        var parts = Read(Race | Face, data, Master);

        Check(parts, "Race", 0x1Au, 0x19u);
        Check(parts, "Hair", 0x2Eu, 0x2Du);
        Check(parts, "Eyes", 0x3Fu, 0x3Eu);
        Assert.Equal(0.5f, Values(parts, "Hair length").Saved);
        Assert.Equal([0x53u], Assert.IsType<uint[]>(Values(parts, "Head parts").Saved));
        Assert.Equal(50, Assert.IsType<float[]>(Values(parts, "Face shape").Saved).Length);
        var report = SavedCharacterReport.Generate(parts, null);
        Assert.Contains("Hair color,\"#5C3A20 (92, 58, 32)\",\"#102030 (16, 32, 48)\"", report,
            StringComparison.Ordinal);
        Assert.Contains("Race,0x0000001A,0x00000019", report, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutAMasterFileOnlyTheSavedPartsAreStated()
    {
        var parts = Read(Class, [0x40, 0x01, 0x23, 0x7C], null);

        Assert.All(parts, part => Assert.Null(part.Master));
        Assert.Equal(["Name", "Class"], parts.Where(part => part.Saved != null).Select(part => part.Name));
    }

    private static void Check(IReadOnlyList<SavedCharacterPart> parts, string name, object? saved, object? master)
    {
        Assert.Equal(saved, Values(parts, name).Saved);
        Assert.Equal(master, Values(parts, name).Master);
    }

    private static (object? Saved, object? Master) Values(IReadOnlyList<SavedCharacterPart> parts, string name)
    {
        var part = Assert.Single(parts, part => part.Name == name);
        return (part.Saved, part.Master);
    }

    private static IReadOnlyList<SavedCharacterPart> Read(uint flags, byte[] data, NpcRecord? master)
    {
        var form = new ChangedForm
            { RefId = new SaveRefId(0x400007), ChangeType = 10, ChangeFlags = flags, Data = data };
        var decoded = ChangedFormDecoder.Decode(form, []);
        Assert.NotNull(decoded);
        Assert.Equal(data.Length, decoded.BytesConsumed);
        var save = new SaveFile
        {
            Header = new SaveFileHeader { PlayerName = "Courier" }, Statistics = new SaveStatistics(),
            LocationTable = new FileLocationTable(), ChangedForms = [form]
        };
        return SavedCharacter.Read(save, new Dictionary<int, DecodedFormData> { [0] = decoded }, [], master);
    }
}
