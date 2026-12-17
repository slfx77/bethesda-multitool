namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>
///     What a save changes about a placed object (REFR), person (ACHR) or creature (ACRE). The place comes first, then
///     for an actor the level of its AI process, then the record's own flags, the items, the extra data, the state of
///     its physics and its scale. An actor ends with its AI process and what every actor has.
/// </summary>
internal sealed class OblivionSavedReference
{
    private const uint FormFlagsFlag = 1 << 0;

    /// <summary>The state of the physics is written for bit 3, and for bit 11, where the game skips it on loading.</summary>
    private const uint HavokFlags = (1 << 3) | (1 << 11);

    private const uint ScaleFlag = 1 << 4;
    private const uint DispositionFlag = 1 << 6;
    private const uint CrimesFlag = 1 << 15;
    private const uint ValuesFlag = 1 << 21;
    private const uint AnimationFlag = 1 << 25;
    private const uint ItemsFlag = 1 << 27;
    private const uint ActorLongFlag = 1 << 29;

    /// <summary>The flags that each announce extra data of an object.</summary>
    private const uint ExtraFlags = 0x177577E0;

    private OblivionSavedReference()
    {
    }

    public OblivionPlace? Place { get; private set; }

    /// <summary>Null when the save does not change them.</summary>
    public List<OblivionSavedItem>? Items { get; private set; }

    public List<OblivionExtra> Extras { get; private set; } = [];

    public float? Scale { get; private set; }

    /// <summary>The changes of an actor's values that stay, by the value's number.</summary>
    public List<(byte Value, float Amount)> Modifiers { get; private set; } = [];

    /// <summary>What an arrow or a spell in flight adds; null for anything else and for a spell nobody casts any more.</summary>
    public OblivionFlight? Flight { get; private set; }

    /// <summary>Why the reading stopped before the record's end, or null.</summary>
    public string? Unread { get; private set; }

    /// <summary>Reads a changed reference. A part that is not known ends the reading and leaves the rest out.</summary>
    /// <param name="reader">Stands at the record's start.</param>
    /// <param name="flags">The record's flags.</param>
    /// <param name="isActor">Whether it is a person or a creature.</param>
    /// <param name="isHorse">Whether the record says who rides the creature, as only a horse's does.</param>
    public static OblivionSavedReference Read(OblivionSaveReader reader, uint flags, bool isActor, bool isHorse = false)
    {
        var reference = new OblivionSavedReference();
        try
        {
            reference.Place = OblivionPlace.Read(reader, flags);
            if (isActor)
            {
                reference.ReadActor(reader, flags, isHorse);
            }
            else if (reference.Place is { Kind: OblivionObjectKind.Arrow or OblivionObjectKind.Spell } place)
            {
                reference.ReadFlight(reader, flags, place);
            }
            else if (reader.Left > 0)
            {
                reference.ReadObject(reader, flags);
            }

            // One object in a hundred has two zero bytes more.
            var rest = reader.Take(reader.Left);
            if (isActor || reference.Flight is not null ? rest.Length > 0 : rest.ContainsAnyExcept((byte)0))
            {
                reference.Unread = FormattableString.Invariant($"{rest.Length} bytes at the end are not read.");
            }
        }
        catch (InvalidDataException error)
        {
            reference.Unread = error.Message;
        }

        return reference;
    }

    /// <summary>Reads the player's reference up to the player's own data, where the reader stands afterwards.</summary>
    public static OblivionSavedReference ReadPlayer(OblivionSaveReader reader, uint flags, OblivionPlace? place)
    {
        var reference = new OblivionSavedReference { Place = place };
        reference.ReadActor(reader, flags, isHorse: false);
        return reference;
    }

    private void ReadObject(OblivionSaveReader reader, uint flags)
    {
        ReadFlagsAndItems(reader, flags);
        if ((flags & ExtraFlags) != 0)
        {
            Extras = OblivionExtra.ReadList(reader);
        }

        if ((flags & AnimationFlag) != 0)
        {
            reader.SkipShortBlock();
        }

        ReadHavokAndScale(reader, flags);
    }

    private void ReadFlight(OblivionSaveReader reader, uint flags, OblivionPlace place)
    {
        // A spell without a caster is saved as its place alone.
        if (reader.Left == 0 && place.Kind == OblivionObjectKind.Spell)
        {
            return;
        }

        var level = reader.Byte();
        ReadObject(reader, flags);
        if (level != OblivionProcessReader.None)
        {
            OblivionProcessReader.Skip(reader, level, flags);
        }

        Flight = place.Kind == OblivionObjectKind.Arrow
            ? OblivionFlight.ReadArrow(reader)
            : OblivionFlight.ReadSpell(reader, place.Shape);
    }

    private void ReadActor(OblivionSaveReader reader, uint flags, bool isHorse)
    {
        var level = reader.Byte();
        ReadFlagsAndItems(reader, flags);
        Extras = OblivionExtra.ReadList(reader);
        ReadHavokAndScale(reader, flags);
        if (level != OblivionProcessReader.None)
        {
            OblivionProcessReader.Skip(reader, level, flags);
        }

        reader.Take(7);
        if ((flags & DispositionFlag) != 0)
        {
            reader.Byte();
        }

        if (isHorse && reader.Byte() != 0)
        {
            reader.Id();
        }

        if ((flags & CrimesFlag) != 0)
        {
            reader.Take(8 * reader.UInt16());
        }

        if ((flags & ActorLongFlag) != 0)
        {
            reader.Take(4);
        }

        reader.Take(8 * reader.UInt16());
        reader.Take(8);
        if ((flags & ValuesFlag) != 0)
        {
            Modifiers = reader.Modifiers();
        }

        reader.Take(29);
    }

    private void ReadFlagsAndItems(OblivionSaveReader reader, uint flags)
    {
        if ((flags & FormFlagsFlag) != 0)
        {
            reader.UInt32();
        }

        if ((flags & ItemsFlag) != 0)
        {
            Items = OblivionSavedItem.ReadList(reader);
        }
    }

    private void ReadHavokAndScale(OblivionSaveReader reader, uint flags)
    {
        if ((flags & HavokFlags) != 0)
        {
            reader.SkipShortBlock();
        }

        if ((flags & ScaleFlag) != 0)
        {
            Scale = reader.Single();
        }
    }
}
