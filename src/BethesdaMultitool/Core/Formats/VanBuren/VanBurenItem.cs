namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     What an item template says about the looks of somebody who uses the item: the parts an armor puts on and takes
///     off, and the model and the hold of a weapon. Little-endian.
/// </summary>
/// <remarks>
///     Read in <c>F3.exe</c> (0x410B80 and 0x4111E0 for <c>GITM</c>, 0x463B80 for the hold) on December 15, 2026. The
///     98 items of the build are version 1 and each ends with the chunk's last byte. A part's fields stand in the
///     order the chunk was extended in, not in the order of <see cref="VanBurenBodyPart" />.
/// </remarks>
internal sealed class VanBurenItem
{
    /// <summary>The chunk's tag.</summary>
    public const string Tag = "GITM";

    /// <summary>The chunk that only weapons have; its first dword is the weapon's class.</summary>
    public const string WeaponTag = "GIWP";

    /// <summary>The version this reads, the only one of the build.</summary>
    public const uint Version = 1;

    /// <summary>The parts that the five bytes after the first pair take off.</summary>
    private static readonly VanBurenBodyPart[] TakenOffFirst =
    [
        VanBurenBodyPart.Hair, VanBurenBodyPart.Beard, VanBurenBodyPart.Mustache, VanBurenBodyPart.Eyes,
        VanBurenBodyPart.Ponytail
    ];

    private VanBurenItem(IReadOnlyDictionary<VanBurenBodyPart, VanBurenWornPart> parts,
        IReadOnlySet<VanBurenBodyPart> takesOff, string heldModel, VanBurenWeaponHold? hold)
    {
        Parts = parts;
        TakesOff = takesOff;
        HeldModel = heldModel;
        Hold = hold;
    }

    /// <summary>The parts the item puts on.</summary>
    public IReadOnlyDictionary<VanBurenBodyPart, VanBurenWornPart> Parts { get; }

    /// <summary>The parts that come off first, such as the hair under a helmet.</summary>
    public IReadOnlySet<VanBurenBodyPart> TakesOff { get; }

    /// <summary>The model somebody holds (<c>WP_9mmAutoloader</c>), or empty.</summary>
    public string HeldModel { get; }

    /// <summary>How the item is held, or null for an item that is no weapon.</summary>
    public VanBurenWeaponHold? Hold { get; }

    /// <summary>Reads a template's item chunks.</summary>
    /// <param name="record">The template's bytes.</param>
    /// <param name="template">The template.</param>
    /// <returns>The item, or null when the template holds no item chunk of this version.</returns>
    /// <exception cref="InvalidDataException">A chunk does not read.</exception>
    public static VanBurenItem? Read(ReadOnlySpan<byte> record, VanBurenEntityTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (template.Find(Tag) is not { Version: Version } chunk)
        {
            return null;
        }

        var reader = new VanBurenChunkReader(record, chunk);
        var parts = new Dictionary<VanBurenBodyPart, VanBurenWornPart>();
        var takesOff = new HashSet<VanBurenBodyPart>();
        reader.Skip(8);
        reader.Skip(reader.Count(4) * 4);
        Pair(ref reader, parts, VanBurenBodyPart.Head);
        foreach (var part in TakenOffFirst)
        {
            if (reader.Byte() != 0)
            {
                takesOff.Add(part);
            }
        }

        // The byte after each of these five pairs is 1 on all 98 items; what the game does with it was not read.
        foreach (var part in (ReadOnlySpan<VanBurenBodyPart>)
                 [
                     VanBurenBodyPart.Hair, VanBurenBodyPart.Beard, VanBurenBodyPart.Mustache, VanBurenBodyPart.Eyes,
                     VanBurenBodyPart.Ponytail
                 ])
        {
            Pair(ref reader, parts, part);
            reader.Byte();
        }

        Pair(ref reader, parts, VanBurenBodyPart.Body);
        Pair(ref reader, parts, VanBurenBodyPart.Back);
        Pair(ref reader, parts, VanBurenBodyPart.Hands);
        if (reader.Byte() != 0)
        {
            takesOff.Add(VanBurenBodyPart.Vanity);
        }

        Pair(ref reader, parts, VanBurenBodyPart.Feet);
        Pair(ref reader, parts, VanBurenBodyPart.Shoulders);
        Pair(ref reader, parts, VanBurenBodyPart.Vanity);
        reader.Byte();
        var held = reader.Text();
        reader.Text();
        reader.Dword();
        return reader.Remaining == 0
            ? new VanBurenItem(parts, takesOff, held, HoldOf(record, template))
            : throw new InvalidDataException($"The {Tag} chunk holds {reader.Remaining} bytes after its fields.");
    }

    /// <summary>The hold of a weapon class (0x463B80); one the game does not know counts as bare hands.</summary>
    /// <param name="weaponClass">The first dword of the weapon's chunk.</param>
    internal static VanBurenWeaponHold HoldOf(uint weaponClass)
    {
        return weaponClass switch
        {
            1 or 6 => VanBurenWeaponHold.OneHanded,
            2 or 3 => VanBurenWeaponHold.TwoHandedR,
            4 => VanBurenWeaponHold.TwoHandedH,
            5 => VanBurenWeaponHold.TwoHandedS,
            7 => VanBurenWeaponHold.TwoHandedO,
            8 => VanBurenWeaponHold.TwoHandedC,
            _ => VanBurenWeaponHold.Unarmed
        };
    }

    private static VanBurenWeaponHold? HoldOf(ReadOnlySpan<byte> record, VanBurenEntityTemplate template)
    {
        return template.Find(WeaponTag) is { } chunk
            ? HoldOf(new VanBurenChunkReader(record, chunk).Dword())
            : null;
    }

    private static void Pair(ref VanBurenChunkReader reader, Dictionary<VanBurenBodyPart, VanBurenWornPart> parts,
        VanBurenBodyPart part)
    {
        var worn = new VanBurenWornPart(reader.Text(), reader.Text());
        if (worn.Name.Length > 0)
        {
            parts.Add(part, worn);
        }
    }
}
