namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     What a creature template (<c>_CRT</c>) says about the creature's looks: the parts it wears without any item, the
///     items it starts with, and for a creature made of exchangeable groups which of them show. Little-endian.
/// </summary>
/// <remarks>
///     Read in <c>F3.exe</c> (0x40E360, the version 4 branch) on December 15, 2026. All 108 templates of the build are
///     version 4; on each the walk ends at the chunk's end or at a nested <c>GWAM</c> chunk (30 of them, a creature's
///     natural weapon, which is not read). The fields passed over are the statistics, skills, perks and hit chances.
/// </remarks>
internal sealed class VanBurenCreature
{
    /// <summary>The chunk's tag.</summary>
    public const string Tag = "GCRE";

    /// <summary>The version this reads, the only one of the build.</summary>
    public const uint Version = 4;

    /// <summary>The chunk that can follow the items inside this one.</summary>
    public const string NestedTag = "GWAM";

    private const int PartCount = 12;

    private VanBurenCreature(bool composed, IReadOnlyList<string> groups,
        IReadOnlyDictionary<VanBurenBodyPart, VanBurenWornPart> parts, IReadOnlyList<string> items)
    {
        Composed = composed;
        Groups = groups;
        Parts = parts;
        Items = items;
    }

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
        if (template.Find(Tag) is not { Version: Version } chunk)
        {
            return null;
        }

        var reader = new VanBurenChunkReader(record, chunk);
        reader.Skip(15 * 4);
        reader.Skip(reader.Count(8) * 8);
        reader.Skip(reader.Count(8) * 8);
        reader.Skip(reader.Count(4) * 4);
        reader.Skip(reader.Count(4) * 4);
        reader.Dword();
        reader.Text(); // the portrait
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
        if (reader.Remaining != 0 && !reader.IsAt(NestedTag))
        {
            throw new InvalidDataException($"The {Tag} chunk holds {reader.Remaining} bytes after its items.");
        }

        return new VanBurenCreature(composed, [.. groups.Where(static name => name.Length > 0)], parts, items);
    }
}
