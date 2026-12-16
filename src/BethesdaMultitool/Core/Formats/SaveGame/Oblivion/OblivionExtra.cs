namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>Extra data of a reference or of a stack of items: its kind, and the record or number it holds.</summary>
internal readonly record struct OblivionExtra(byte Kind, uint Record = 0, float Number = 0)
{
    public const byte Worn = 0x1B;
    public const byte WornLeft = 0x1C;
    public const byte Owner = 0x27;
    public const byte Count = 0x2A;
    public const byte Health = 0x2B;
    public const byte Uses = 0x2C;
    public const byte TimeLeft = 0x2D;
    public const byte Charge = 0x2E;
    public const byte Soul = 0x2F;
    public const byte Scale = 0x37;
    public const byte CrimeGold = 0x3D;
    public const byte Poison = 0x48;
    public const byte QuickKey = 0x55;

    /// <summary>
    ///     What each kind is called and holds: r a record, f a decimal, h, b and n an unsigned number of two, one and
    ///     four bytes, a digit string as many bytes that are not read, nothing for a mark without data. The names are
    ///     those of the game's own classes; a kind without a layout is read in <see cref="Read" />.
    /// </summary>
    private static readonly Dictionary<byte, (string Name, string? Layout)> Kinds = new()
    {
        [0x10] = ("DetachTime", null),
        [0x11] = ("PersistentCell", "r"),
        [0x12] = ("Script", null),
        [Worn] = ("Worn", ""),
        [WornLeft] = ("WornLeft", ""),
        [0x1E] = ("PackageStartLocation", "20"),
        [0x1F] = ("Package", null),
        [0x20] = ("TrespassPackage", null),
        [0x21] = ("RunOncePackages", null),
        [0x22] = ("ReferencePointer", "r"),
        [0x23] = ("Follower", null),
        [0x25] = ("Ghost", ""),
        [Owner] = ("Ownership", "r"),
        [0x28] = ("Global", "r"),
        [0x29] = ("Rank", "n"),
        [Count] = ("Count", "h"),
        [Health] = ("Health", "f"),
        [Uses] = ("Uses", "b"),
        [TimeLeft] = ("TimeLeft", "f"),
        [Charge] = ("Charge", "f"),
        [Soul] = ("Soul", "b"),
        [0x31] = ("Lock", "6"),
        [0x32] = ("Teleport", "28"),
        [0x33] = ("MapMarker", "1"),
        [0x35] = ("LeveledCreature", ""),
        [0x36] = ("LeveledItem", "5"),
        [Scale] = ("Scale", "f"),
        [0x39] = ("NonActorMagicCaster", "12"),
        [0x3A] = ("NonActorMagicTarget", null),
        [CrimeGold] = ("CrimeGold", "f"),
        [0x3E] = ("OblivionEntry", "16"),
        [0x41] = ("ItemDropper", "r"),
        [0x46] = ("PersuasionPercent", "13"),
        [0x47] = ("CannotWear", ""),
        [Poison] = ("Poison", "r"),
        [0x4A] = ("LastFinishedSequence", null),
        [0x4B] = ("SavedMovementData", null),
        [0x4E] = ("FriendHitList", null),
        [0x4F] = ("HeadingTarget", "r"),
        [0x50] = ("BoundArmor", ""),
        [0x52] = ("InvestmentGold", "4"),
        [0x53] = ("StartingWorldOrCell", "r"),
        [QuickKey] = ("QuickKey", "b"),
        [0x59] = ("InfoGeneralTopic", null),
        [0x5A] = ("HasNoRumors", "1"),
        [0x5C] = ("HaggleAmount", "4"),
        [0x5D] = ("AltarBPVariant", "4"),
        [0x5E] = ("AltarActorGUID", "16"),
        [0x5F] = ("AltarCellName", "128"),
        [0x60] = ("AltarData", null)
    };

    public string Name => Kinds.TryGetValue(Kind, out var kind) ? kind.Name : $"0x{Kind:X2}";

    /// <summary>Reads a list of extra data.</summary>
    /// <exception cref="InvalidDataException">A kind is not known, so what follows it cannot be found.</exception>
    public static List<OblivionExtra> ReadList(OblivionSaveReader reader) => reader.ShortList(Read);

    private static OblivionExtra Read(OblivionSaveReader reader)
    {
        var kind = reader.Byte();
        if (!Kinds.TryGetValue(kind, out var known))
        {
            throw new InvalidDataException($"Unknown extra data {kind:X2}.");
        }

        switch (known.Layout)
        {
            case "":
                return new OblivionExtra(kind);
            case "r":
                return new OblivionExtra(kind, Record: reader.Id());
            case "f":
                return new OblivionExtra(kind, Number: reader.Single());
            case "h":
                return new OblivionExtra(kind, Number: reader.UInt16());
            case "b":
                return new OblivionExtra(kind, Number: reader.Byte());
            case "n":
                return new OblivionExtra(kind, Number: reader.Int32());
            case { } length:
                reader.Take(int.Parse(length, System.Globalization.CultureInfo.InvariantCulture));
                return new OblivionExtra(kind);
        }

        switch (kind)
        {
            case 0x12:
                var script = reader.Id();
                reader.SkipScriptVariables();
                return new OblivionExtra(kind, script);
            case 0x1F:
                OblivionProcessReader.SkipExtraPackage(reader);
                return new OblivionExtra(kind);
            case 0x20:
                var trespass = reader.Id();
                if (trespass != 0)
                {
                    OblivionProcessReader.SkipPackage(reader);
                }

                return new OblivionExtra(kind, trespass);
            case 0x21:
                reader.Take(5 * reader.UInt16());
                return new OblivionExtra(kind);
            case 0x23:
                reader.Take(sizeof(uint) * reader.UInt16());
                return new OblivionExtra(kind);
            case 0x3A:
                var target = reader.Id();
                OblivionActiveEffect.ReadList(reader);
                return new OblivionExtra(kind, target);
            case 0x4A:
                reader.Take(reader.Byte());
                return new OblivionExtra(kind);
            case 0x4B:
                reader.SkipShortBlock();
                reader.SkipShortBlock();
                reader.SkipShortBlock();
                return new OblivionExtra(kind);
            case 0x4E:
                reader.Take(10 * reader.UInt16());
                return new OblivionExtra(kind);
            case 0x59:
                reader.Take(reader.Byte());
                reader.Take(3 + 3 * sizeof(uint));
                return new OblivionExtra(kind);
            default:
                throw new InvalidDataException($"Extra data {known.Name} is not read.");
        }
    }
}
