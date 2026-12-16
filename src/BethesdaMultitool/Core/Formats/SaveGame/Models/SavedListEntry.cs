namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>One entry of a counted list in a changed record: its values in the order of the save.</summary>
/// <param name="Values">Numbers (byte, ushort, int, uint, float, three floats) and records.</param>
public sealed record SavedListEntry(IReadOnlyList<object> Values)
{
    /// <summary>The first record of the entry, or null when it has none.</summary>
    public SaveRefId? Record => Values.OfType<SaveRefId>().Select(record => (SaveRefId?)record).FirstOrDefault();

    /// <summary>The value at a place as a whole number, or 0 when it is none.</summary>
    public int Number(int index) => index < Values.Count ? Values[index] switch
    {
        byte small => small,
        ushort medium => medium,
        int large => large,
        _ => 0
    } : 0;
}
