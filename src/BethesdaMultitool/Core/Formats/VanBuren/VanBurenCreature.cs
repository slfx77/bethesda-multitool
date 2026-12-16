namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     What a creature template (<c>_CRT</c>) says about the creature: its numbers, the parts it wears without any
///     item, the items it starts with, and for a creature made of exchangeable groups which of them show.
///     Little-endian.
/// </summary>
/// <remarks>
///     Read in <c>F3.exe</c> (0x40E360, the version 4 branch) on December 15, 2026. All 108 templates of the build are
///     version 4; on each the walk ends at the chunk's end or at a nested <c>GWAM</c> chunk (30 of them, a creature's
///     natural weapon, which is not read). A character that the demo writes is version 5, which adds one dword after
///     the items. The fields passed over are the perks, which have no names in the build, the hit chances and those
///     whose meaning no code gives.
/// </remarks>
internal sealed class VanBurenCreature
{
    /// <summary>The chunk's tag.</summary>
    public const string Tag = "GCRE";

    /// <summary>The version of the build's templates.</summary>
    public const uint Version = 4;

    /// <summary>The version of a character that the demo writes.</summary>
    public const uint CharacterVersion = 5;

    /// <summary>The chunk that can follow the items inside this one.</summary>
    public const string NestedTag = "GWAM";

    private const int PartCount = 12;

    private VanBurenCreature(VanBurenCreatureNumbers numbers, bool composed, IReadOnlyList<string> groups,
        IReadOnlyDictionary<VanBurenBodyPart, VanBurenWornPart> parts, IReadOnlyList<string> items)
    {
        Numbers = numbers;
        Composed = composed;
        Groups = groups;
        Parts = parts;
        Items = items;
    }

    /// <summary>The level, attributes, skills and the like.</summary>
    public VanBurenCreatureNumbers Numbers { get; }

    /// <summary>
    ///     Whether the model holds groups that exclude each other, of which only the body's regions and
    ///     <see cref="Groups" /> show. The floating eyebot is one: its model holds three sets of arms.
    /// </summary>
    public bool Composed { get; }

    /// <summary>The groups a composed creature shows besides the body's regions.</summary>
    public IReadOnlyList<string> Groups { get; }

    /// <summary>The parts the creature wears before its items go on: hair, beards, and the clothes of a few.</summary>
    public IReadOnlyDictionary<VanBurenBodyPart, VanBurenWornPart> Parts { get; }

    /// <summary>The templates of its items, in the order in which the game puts them on.</summary>
    public IReadOnlyList<string> Items { get; }

    /// <summary>Reads a template's creature chunk.</summary>
    /// <param name="record">The template's bytes.</param>
    /// <param name="template">The template.</param>
    /// <returns>The creature, or null when the template holds no such chunk of this version.</returns>
    /// <exception cref="InvalidDataException">The chunk does not read.</exception>
    public static VanBurenCreature? Read(ReadOnlySpan<byte> record, VanBurenEntityTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (template.Find(Tag) is not { Version: Version or CharacterVersion } chunk)
        {
            return null;
        }

        var reader = new VanBurenChunkReader(record, chunk);
        var attributes = Dwords(ref reader, VanBurenCreatureNumbers.AttributeNames.Count);
        var level = reader.Dword();
        reader.Skip(2 * 4);
        var race = reader.Dword();
        var age = reader.Dword();
        var gender = reader.Dword();
        reader.Skip(2 * 4);
        var skills = new SortedDictionary<uint, uint>();
        for (var count = reader.Count(8); count > 0; count--)
        {
            var skill = reader.Dword();
            skills[skill] = reader.Dword();
        }

        reader.Skip(reader.Count(8) * 8); // the perks
        reader.Skip(reader.Count(4) * 4);
        var tagSkills = Dwords(ref reader, reader.Count(4));
        reader.Dword();
        var numbers = new VanBurenCreatureNumbers
        {
            Level = level,
            Race = race,
            Age = age,
            Gender = gender,
            Attributes = attributes,
            Skills = skills,
            TagSkills = tagSkills,
            Portrait = reader.Text()
        };
        reader.Dword();
        reader.Text();
        reader.Dword();
        var composed = reader.Byte() != 0;
        var groups = reader.Texts(PartCount);
        var parts = new Dictionary<VanBurenBodyPart, VanBurenWornPart>();
        for (var index = 1; index <= PartCount; index++)
        {
            var part = new VanBurenWornPart(reader.Text(), reader.Text());
            if (part.Name.Length > 0)
            {
                parts.Add((VanBurenBodyPart)index, part);
            }
        }

        reader.Text(); // a thirteenth pair, empty on every template
        reader.Text();
        reader.Skip(8 + 4 + 8 * 4 + 6 * 4 + 6 * 4);
        var items = reader.Texts();
        reader.Skip(chunk.Version == CharacterVersion ? 4 : 0);
        if (reader.Remaining != 0 && !reader.IsAt(NestedTag))
        {
            throw new InvalidDataException($"The {Tag} chunk holds {reader.Remaining} bytes after its items.");
        }

        return new VanBurenCreature(numbers, composed, [.. groups.Where(static name => name.Length > 0)], parts, items);
    }

    private static uint[] Dwords(ref VanBurenChunkReader reader, int count)
    {
        var values = new uint[count];
        for (var index = 0; index < count; index++)
        {
            values[index] = reader.Dword();
        }

        return values;
    }
}
