using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Checks the place a changed reference starts with, and what a save's file name says. All bytes are made up.
/// </summary>
public class SavedPlaceTests
{
    private const uint Moved = 0x2;
    private const uint MovedByPhysics = 0x4;
    private const uint CellChanged = 0x8;

    // Place: worldspace 0x000123, position (4100, -5, 30), rotation (0, 0, 1.5).
    private static readonly byte[] Place =
    [
        0x40, 0x01, 0x23, .. BitConverter.GetBytes(4100f), .. BitConverter.GetBytes(-5f), .. BitConverter.GetBytes(30f),
        .. BitConverter.GetBytes(0f), .. BitConverter.GetBytes(0f), .. BitConverter.GetBytes(1.5f)
    ];

    [Theory]
    [InlineData(Moved)]
    [InlineData(MovedByPhysics)]
    [InlineData(Moved | MovedByPhysics)]
    public void AMovedReferenceHasItsPlaceWhateverMovedIt(uint flags)
    {
        var place = Read(0x40000A, flags, Place);

        Assert.NotNull(place);
        Assert.Equal(4, place.DataType);
        Assert.Equal(0x000123u, place.CellRefId.ResolveFormId([]));
        Assert.Equal((4100f, -5f, 30f, 1.5f), (place.PosX, place.PosY, place.PosZ, place.RotZ));
        Assert.Null(place.OriginalCellRefId);
    }

    [Fact]
    public void ThePlaceComesBeforeTheCellItWasMovedFrom()
    {
        var place = Read(0x40000A, MovedByPhysics | CellChanged, [.. Place, 0x40, 0x04, 0x56, 0xEF, 0xFF, 0x02, 0x00]);

        Assert.NotNull(place);
        Assert.Equal(6, place.DataType);
        Assert.Equal(0x000123u, place.CellRefId.ResolveFormId([]));
        Assert.Equal(0x000456u, place.OriginalCellRefId?.ResolveFormId([]));
        Assert.Equal(((short?)-17, (short?)2), (place.OriginalGridX, place.OriginalGridY));
    }

    [Fact]
    public void ACreatedReferenceHasItsBaseRecordWithoutAnyMoveMark()
    {
        byte[] data = [.. Place, 0x01, 0x40, 0x07, 0x89];

        var place = Read(0x800001, 0, data);

        Assert.NotNull(place);
        Assert.Equal(5, place.DataType);
        Assert.Equal(0x000789u, place.BaseFormRefId?.ResolveFormId([]));
        var decoded = ChangedFormDecoder.Decode(
            new ChangedForm { RefId = new SaveRefId(0x800001), Data = [.. data, 0x7C], Initial = place }, []);
        Assert.NotNull(decoded);
        Assert.Equal(32, decoded.BytesConsumed);
    }

    [Theory]
    [InlineData(Moved, 26)]
    [InlineData(CellChanged, 33)]
    [InlineData(0u, 27)]
    public void ARecordThatIsTooShortOrDidNotMoveHasNoPlace(uint flags, int length) =>
        Assert.Null(Read(0x40000A, flags, new byte[length]));

    [Theory]
    [InlineData("autosave.fos", SaveKind.Automatic)]
    [InlineData("quicksave.fxs", SaveKind.Quick)]
    [InlineData("Save 13  Somewhere, 000.57.11.fxs", SaveKind.Manual)]
    [InlineData("Save game.fos", SaveKind.NotStated)]
    [InlineData("", SaveKind.NotStated)]
    [InlineData(null, SaveKind.NotStated)]
    public void TheFileNameTellsTheKindOfSave(string? name, SaveKind kind) =>
        Assert.Equal(kind, SaveKinds.FromFileName(name));

    private static InitialData? Read(uint refId, uint flags, byte[] data)
    {
        byte[] record =
        [
            (byte)(refId >> 16), (byte)(refId >> 8), (byte)refId, .. BitConverter.GetBytes(flags), 0, 21,
            (byte)data.Length, .. data
        ];
        return Assert.Single(ChangedFormParser.ParseChangedForms([.. record, 0, 0, 0, 0], 0, 0, 1)).Initial;
    }
}
