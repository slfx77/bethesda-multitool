namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>An entry of a changed reference's inventory, with what its extras say about it.</summary>
/// <param name="Record">The item's record.</param>
/// <param name="Count">The change in the number carried, as the save states it.</param>
/// <param name="Worn">Whether one of them is equipped.</param>
/// <param name="Health">The health of the first one that states it.</param>
public sealed record SaveCarriedItem(SaveRefId Record, int Count, bool Worn, float? Health)
{
    private const byte WornExtra = 0x16;
    private const byte WornLeftExtra = 0x17;
    private const byte HealthExtra = 0x25;

    /// <summary>Reads the worn mark and the health from the entry's decoded extra lists.</summary>
    internal static SaveCarriedItem Create(SaveRefId record, int count, IEnumerable<DecodedField> extraLists)
    {
        var extras = extraLists.SelectMany(list => list.Children ?? []).Select(field => field.Value)
            .OfType<SaveExtra>().ToList();
        return new SaveCarriedItem(record, count, extras.Exists(extra => extra.Type is WornExtra or WornLeftExtra),
            extras.Find(extra => extra.Type == HealthExtra)?.Value as float?);
    }
}
