namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     The chunk that opens every entity template, and that each placed copy on a map carries again: the values an
///     entity changes in its kind. Little-endian.
/// </summary>
/// <remarks>
///     Read in <c>F3.exe</c> (0x552000) on December 15, 2026. The 285 templates are version 2, the placed copies
///     version 1 or 2, and all 460 read to the last byte. The skin goes into the joined picture of a person
///     (<see cref="VanBurenJoinedPicture" />) under the name stated here, whatever the body: two women of the tutorial
///     name a man's. On the ten placed people that state one it is their template's.
/// </remarks>
internal sealed class VanBurenEntityOverride
{
    /// <summary>The chunk's tag.</summary>
    public const string Tag = VanBurenEntityTemplate.FirstChunkTag;

    private VanBurenEntityOverride(string name, string skin, IReadOnlyList<string> belongings)
    {
        Name = name;
        Skin = skin;
        Belongings = belongings;
    }

    /// <summary>The name of a placed copy, empty in a template.</summary>
    public string Name { get; }

    /// <summary>The skin's picture (<c>Skin_HumM_Yellow01_LG.dds</c>), or empty for the body's own.</summary>
    public string Skin { get; }

    /// <summary>The templates of things the entity carries and neither wears nor holds when a map opens.</summary>
    public IReadOnlyList<string> Belongings { get; }

    /// <summary>Reads a template's chunk.</summary>
    /// <param name="record">The template's bytes.</param>
    /// <param name="template">The template.</param>
    /// <returns>The values, or null for a version this does not know.</returns>
    /// <exception cref="InvalidDataException">The chunk does not read.</exception>
    public static VanBurenEntityOverride? Read(ReadOnlySpan<byte> record, VanBurenEntityTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Find(Tag) is { } chunk ? Read(record, chunk) : null;
    }

    /// <summary>Reads a chunk.</summary>
    /// <param name="record">What the chunk lies in.</param>
    /// <param name="chunk">The chunk.</param>
    /// <returns>The values, or null for a version this does not know.</returns>
    /// <exception cref="InvalidDataException">The chunk does not read.</exception>
    public static VanBurenEntityOverride? Read(ReadOnlySpan<byte> record, VanBurenEntityChunk chunk)
    {
        if (chunk.Version > 2)
        {
            return null;
        }

        var reader = new VanBurenChunkReader(record, chunk);
        var name = reader.Text();
        reader.Skip(3 + 4 + 4);
        reader.Text(); // the conversation
        reader.Text(); // the script
        for (var pairs = reader.Count(6); pairs > 0; pairs--)
        {
            reader.Text();
            reader.Dword();
        }

        reader.Skip(1 + 4);
        var skin = reader.Text();
        reader.Texts(reader.Byte());
        reader.Skip(chunk.Version >= 1 ? 2 : 0);
        var belongings = chunk.Version >= 2 ? reader.Texts() : [];
        return reader.Remaining == 0
            ? new VanBurenEntityOverride(name, skin, belongings)
            : throw new InvalidDataException($"The {Tag} chunk holds {reader.Remaining} bytes after its fields.");
    }
}
