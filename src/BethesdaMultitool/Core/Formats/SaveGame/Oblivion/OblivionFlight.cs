namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>What an arrow or a spell in flight adds behind what every object has.</summary>
/// <param name="Source">Who shot or cast it; 0 for nobody.</param>
/// <param name="Spell">The spell; 0 for an arrow.</param>
/// <param name="HasHit">Whether an arrow has hit something.</param>
internal sealed record OblivionFlight(uint Source, uint Spell = 0, bool HasHit = false)
{
    /// <summary>What was hit when it is an object, which the save then names.</summary>
    private const uint LastObjectHit = 1;

    public static OblivionFlight ReadArrow(OblivionSaveReader reader)
    {
        // Its state, five numbers of its flight and a direction.
        reader.Take(4 + 5 * 4 + 12);
        var shooter = reader.Id();

        // The bow's enchantment and the poison.
        reader.Id();
        reader.Id();
        var hasHit = reader.Byte() != 0;
        if (hasHit)
        {
            var hit = reader.UInt32();
            reader.Take(3 * 12 + 16);
            if (hit <= LastObjectHit)
            {
                reader.Id();
                reader.Take(4);
            }
        }

        reader.Take(2);
        return new OblivionFlight(shooter, HasHit: hasHit);
    }

    /// <summary>Follows the program's writers; no save on hand holds more of a spell than its place.</summary>
    public static OblivionFlight ReadSpell(OblivionSaveReader reader, OblivionSpellShape shape)
    {
        var flight = new OblivionFlight(reader.Id(), reader.Id());
        reader.Take(12);
        switch (shape)
        {
            case OblivionSpellShape.Ball:
                reader.Take(8);
                SkipTarget(reader, stateWithTarget: 2);
                break;
            case OblivionSpellShape.Bolt:
                reader.Take(40);
                reader.Id();
                reader.Ids();
                reader.Take(4);
                break;
            case OblivionSpellShape.Fog:
                reader.Take(12);
                SkipTarget(reader, stateWithTarget: 1);
                reader.Take(4);
                reader.ShortList(_ => (reader.Id(), reader.Byte()));
                break;
            default:
                throw new InvalidDataException($"Spells of shape {shape} are not read.");
        }

        return flight;
    }

    private static void SkipTarget(OblivionSaveReader reader, uint stateWithTarget)
    {
        var state = reader.UInt32();
        reader.Take(state == stateWithTarget ? 8 : 4);
    }
}
