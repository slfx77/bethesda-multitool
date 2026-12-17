namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>
///     Walks over what an actor's AI is doing, which stands between the actor's extra data and the values worth showing.
///     The levels build on one another, as the game's classes do: base, low, middle low, middle high, high.
/// </summary>
internal static class OblivionProcessReader
{
    public const byte High = 0;
    public const byte MiddleHigh = 1;
    public const byte MiddleLow = 2;
    public const byte Low = 3;
    public const byte None = 0xFF;

    private const uint PackageFlag = 1 << 16;
    private const uint PackageChangedFlag = 1 << 17;
    private const uint RunningPackageFlag = 1 << 19;
    private const uint MiddleLowValuesFlag = 1 << 20;
    private const uint LowValuesFlag = 1 << 22;
    private const uint AnimationFlag = 1 << 25;

    public static void Skip(OblivionSaveReader reader, byte level, uint flags)
    {
        if (level > Low)
        {
            throw new InvalidDataException($"Unknown process level {level}.");
        }

        SkipLow(reader, flags);
        if (level == Low)
        {
            return;
        }

        reader.Take(4);
        if ((flags & MiddleLowValuesFlag) != 0)
        {
            reader.Modifiers();
        }

        if (level == MiddleLow)
        {
            return;
        }

        SkipMiddleHigh(reader, flags);
        if (level == High)
        {
            SkipHigh(reader, flags);
        }
    }

    /// <summary>A package that is attached as extra data. Its definition follows only when the game made it.</summary>
    public static void SkipExtraPackage(OblivionSaveReader reader)
    {
        var package = reader.Id();
        reader.Take(2 * sizeof(uint) + 2);
        if (OblivionSaveReader.IsCreated(package))
        {
            reader.Byte();
            SkipPackage(reader);
        }
    }

    /// <summary>
    ///     The definition of a package: flags, kind, where and at whom, when, then what its kind adds. Five kinds that the
    ///     game makes during play add something; the game reads every other kind as a plain package.
    /// </summary>
    public static void SkipPackage(OblivionSaveReader reader)
    {
        reader.UInt32();
        var kind = (byte)reader.UInt32();
        var parts = reader.Byte();
        if ((parts & 1) != 0)
        {
            reader.Take(9);
        }

        if ((parts & 2) != 0)
        {
            // The target is a record, an object's ID or a kind of object; the last has no second number.
            reader.Take(reader.Byte() <= 2 ? 8 : 4);
        }

        reader.Take(4);
        switch (kind)
        {
            case 12:
                SkipCombat(reader);
                break;
            case 15:
                reader.Take(3 * reader.UInt16());
                break;
            case 16:
                reader.Take(4 * reader.UInt16() + 29);
                break;
            case 17:
                reader.Take(28);
                break;
            case 18:
                SkipConversation(reader);
                break;
        }
    }

    /// <summary>A fight: the targets, the state of the fight, then the spells and potions the fighter can use.</summary>
    private static void SkipCombat(OblivionSaveReader reader)
    {
        reader.Take(17 * reader.UInt16());
        reader.Take(132);
        for (var list = 0; list < 3; list++)
        {
            reader.ShortList(SkipMagic);
        }

        // The records of the chosen magic, then the chosen magic with the items it comes from.
        reader.Take(5 * sizeof(uint));
        for (var choice = 0; choice < 5; choice++)
        {
            if (reader.Byte() != 0)
            {
                SkipMagic(reader);
            }
        }

        reader.ShortList(SkipMagic);
    }

    /// <summary>Magic that a fighter can use, behind the item it comes from if it comes from one.</summary>
    private static uint SkipMagic(OblivionSaveReader reader)
    {
        if (reader.Byte() != 0)
        {
            OblivionSavedItem.Read(reader);
        }

        return reader.Id();
    }

    private static void SkipConversation(OblivionSaveReader reader)
    {
        reader.Take(5 + 4 * sizeof(uint));
        var length = reader.UInt16();
        if (length != 0)
        {
            // What was said, then where the speaker stands in it.
            reader.Take(length + 4);
        }
    }

    private static void SkipLow(OblivionSaveReader reader, uint flags)
    {
        var package = reader.Id();
        if (package != 0)
        {
            if ((flags & PackageChangedFlag) != 0 && OblivionSaveReader.IsCreated(package))
            {
                reader.Byte();
                if ((flags & PackageFlag) == 0)
                {
                    SkipPackage(reader);
                }
            }

            reader.Take(4);
        }

        reader.Take(8 + 37);
        if ((flags & LowValuesFlag) != 0)
        {
            reader.Modifiers();
        }

        reader.Take(5);
    }

    private static void SkipMiddleHigh(OblivionSaveReader reader, uint flags)
    {
        reader.Take(11);
        if ((flags & RunningPackageFlag) != 0 && reader.Id() != 0)
        {
            reader.Byte();
            SkipPackage(reader);
            reader.Take(4);
        }

        reader.Take(51);
        if ((flags & AnimationFlag) != 0)
        {
            reader.SkipShortBlock();
        }

        reader.Take(8);
        OblivionActiveEffect.ReadList(reader);
        reader.Take(11);
        reader.Take(sizeof(uint) * reader.UInt16());
        reader.Take(5);
    }

    private static void SkipHigh(OblivionSaveReader reader, uint flags)
    {
        reader.Take(125);
        reader.Take(13 * reader.UInt16());
        if ((flags & AnimationFlag) != 0)
        {
            reader.Byte();
        }

        reader.SkipShortBlock();
        reader.Take(66);
    }
}
