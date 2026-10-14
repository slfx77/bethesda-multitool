using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>One attribute command of an entity section: its index and its data, copied out of the entry.</summary>
/// <param name="Index">The command index within its section's class.</param>
/// <param name="Data">The command's data bytes.</param>
internal sealed record OblivionPspEntityCommand(uint Index, ReadOnlyMemory<byte> Data);

/// <summary>One attribute section of an entity: the class it configures and its commands in stored order.</summary>
/// <param name="ClassName">The class the section's commands belong to (<c>CSystemCommands</c>, <c>CZone</c>, ...).</param>
/// <param name="Commands">The commands.</param>
internal sealed record OblivionPspEntitySection(string ClassName, IReadOnlyList<OblivionPspEntityCommand> Commands);

/// <summary>
///     One entity of an Oblivion PSP pack entry: the body of a <c>0x0704</c> chunk, a RenderWare Studio style attribute
///     stream, read strictly.
/// </summary>
/// <remarks>
///     <code>
///     u32 leading word                 0 (21,772) or 0xFFFFFFFF (1,545); meaning not read
///     packet*: u32 size (counting its own 8-byte head), u32 word, data[size - 8]
///        word 0x20000000               the class to create (padded string): always the first packet
///        word 0x40000000               the entity GUID (16 bytes): always the second packet
///        word 0x80000000               starts an attribute section for the named class (padded string)
///        any other word                an attribute command of the current section, by index, then its data
///     terminator: 8 zero bytes (a zero size and a zero word), ending exactly at the body's end
///     </code>
///     <para>
///         Measured over the six builds (2026-10-13; both census reports and this package's own census): 23,317 of 23,317
///         entities parse, each with one class packet and one GUID packet, in that order, every packet size a multiple of
///         four. The verifier corrected two earlier claims: the leading word is not always 0, and the stream ends with
///         EIGHT zero bytes, not four.
///     </para>
///     <para>
///         <b>System commands</b> (<see cref="SystemCommandsSection" />), collected across every section of that name,
///         because the section often appears twice (first the attachment GUIDs, then the matrix and three words; 2007-1-31:
///         1,725 GUID-only and 5,773 matrix sections): command 0 attaches a resource of the same entry by its 16-byte GUID,
///         command 1 is the placement <see cref="OblivionPspMatrix" />, commands 2 to 4 are words whose meaning is not
///         read. <c>CBaseBehaviour</c> command 0 is the entity's name (a padded string). A command of known meaning whose
///         data has the wrong length refuses the entity.
///     </para>
/// </remarks>
internal sealed class OblivionPspEntity
{
    /// <summary>The packet word that names the class.</summary>
    public const uint ClassWord = 0x2000_0000;

    /// <summary>The packet word that carries the GUID.</summary>
    public const uint GuidWord = 0x4000_0000;

    /// <summary>The packet word that starts a section.</summary>
    public const uint SectionWord = 0x8000_0000;

    /// <summary>The section that attaches resources and places the entity.</summary>
    public const string SystemCommandsSection = "CSystemCommands";

    /// <summary>The section whose command 0 names the entity.</summary>
    public const string BaseBehaviourSection = "CBaseBehaviour";

    /// <summary>The system command that attaches a resource.</summary>
    public const uint AttachCommand = 0;

    /// <summary>The system command that places the entity.</summary>
    public const uint MatrixCommand = 1;

    /// <summary>The bytes of a packet head: size and word.</summary>
    public const int PacketHeadLength = 8;

    private OblivionPspEntity(int ordinal, uint leadingWord, string className, Guid guid,
        IReadOnlyList<OblivionPspEntitySection> sections)
    {
        Ordinal = ordinal;
        LeadingWord = leadingWord;
        ClassName = className;
        Guid = guid;
        Sections = sections;
    }

    /// <summary>The entity's position among the entry's <c>0x0704</c> chunks.</summary>
    public int Ordinal { get; }

    /// <summary>The leading word, 0 or 0xFFFFFFFF.</summary>
    public uint LeadingWord { get; }

    /// <summary>The class created.</summary>
    public string ClassName { get; }

    /// <summary>The entity's GUID.</summary>
    public Guid Guid { get; }

    /// <summary>The attribute sections in stored order.</summary>
    public IReadOnlyList<OblivionPspEntitySection> Sections { get; }

    /// <summary>The resources attached by system command 0, in stored order across every system-commands section.</summary>
    public IReadOnlyList<Guid> Attachments { get; private init; } = [];

    /// <summary>The placement (the first system command 1), or null for an entity with none.</summary>
    public OblivionPspMatrix? Matrix { get; private init; }

    /// <summary>The <c>CBaseBehaviour</c> name, or null when the entity carries none.</summary>
    public string? Name { get; private init; }

    /// <summary>The data of the first command of a section and index, or false.</summary>
    /// <param name="section">The section's class name, compared ordinally.</param>
    /// <param name="index">The command index.</param>
    /// <param name="data">The data on success.</param>
    /// <returns>True when a section of that name holds the command.</returns>
    public bool TryGetCommand(string section, uint index, out ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(section);
        foreach (var candidate in Sections)
        {
            if (!string.Equals(candidate.ClassName, section, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var command in candidate.Commands)
            {
                if (command.Index == index)
                {
                    data = command.Data;
                    return true;
                }
            }
        }

        data = default;
        return false;
    }

    /// <summary>A command read as a padded string, or null when it is absent or not one.</summary>
    /// <param name="section">The section's class name.</param>
    /// <param name="index">The command index.</param>
    /// <returns>The text, or null.</returns>
    public string? CommandText(string section, uint index)
    {
        return TryGetCommand(section, index, out var data) && OblivionPspPaddedText.TryRead(data.Span, out var text)
            ? text
            : null;
    }

    /// <summary>A four-byte command read as a little-endian float, or null when it is absent or not four bytes.</summary>
    /// <param name="section">The section's class name.</param>
    /// <param name="index">The command index.</param>
    /// <returns>The value, or null.</returns>
    public float? CommandSingle(string section, uint index)
    {
        return TryGetCommand(section, index, out var data) && data.Length == sizeof(float)
            ? BinaryPrimitives.ReadSingleLittleEndian(data.Span)
            : null;
    }

    /// <summary>Reads an entity body (see the type remarks).</summary>
    /// <param name="body">The <c>0x0704</c> chunk's body.</param>
    /// <param name="ordinal">The entity's position among the entry's entities.</param>
    /// <param name="error">Why the body is not an entity, or null.</param>
    /// <returns>The entity, or null.</returns>
    public static OblivionPspEntity? TryParse(ReadOnlySpan<byte> body, int ordinal, out string? error)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        if (body.Length < sizeof(uint) + PacketHeadLength)
        {
            error = "The entity is shorter than its leading word and terminator.";
            return null;
        }

        var leading = BinaryPrimitives.ReadUInt32LittleEndian(body);
        if (leading is not (0 or uint.MaxValue))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The entity's leading word is 0x{leading:X8}, not 0 or 0xFFFFFFFF.");
            return null;
        }

        string? className = null;
        Guid? guid = null;
        var sections = new List<OblivionPspEntitySection>();
        List<OblivionPspEntityCommand>? commands = null;
        var position = sizeof(uint);
        var packet = 0;
        while (true)
        {
            if (position > body.Length - PacketHeadLength)
            {
                error = "The entity's packets run past its body without a terminator.";
                return null;
            }

            var size = BinaryPrimitives.ReadUInt32LittleEndian(body[position..]);
            var word = BinaryPrimitives.ReadUInt32LittleEndian(body[(position + sizeof(uint))..]);
            if (size == 0)
            {
                if (word != 0 || position + PacketHeadLength != body.Length)
                {
                    error = "The entity does not end on 8 zero bytes at its body's end.";
                    return null;
                }

                break;
            }

            if (size < PacketHeadLength || size % 4 != 0 || size > (uint)(body.Length - position))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"Packet {packet} of the entity declares {size} bytes at {position}.");
                return null;
            }

            var data = body.Slice(position + PacketHeadLength, (int)size - PacketHeadLength);
            error = packet switch
            {
                0 => ReadClass(word, data, out className),
                1 => ReadGuid(word, data, out guid),
                _ => ReadPacket(word, data, sections, ref commands)
            };
            if (error is not null)
            {
                return null;
            }

            position += (int)size;
            packet++;
        }

        if (className is null || guid is null)
        {
            error = "The entity has no class packet followed by a GUID packet.";
            return null;
        }

        return Assemble(ordinal, leading, className, guid.Value, sections, out error);
    }

    private static string? ReadClass(uint word, ReadOnlySpan<byte> data, out string? className)
    {
        className = null;
        if (word != ClassWord || !OblivionPspPaddedText.TryRead(data, out var text) || text.Length == 0)
        {
            return "The entity's first packet is not its class name.";
        }

        className = text;
        return null;
    }

    private static string? ReadGuid(uint word, ReadOnlySpan<byte> data, out Guid? guid)
    {
        guid = null;
        if (word != GuidWord || data.Length != OblivionPspResourceWrapper.GuidLength)
        {
            return "The entity's second packet is not its 16-byte GUID.";
        }

        guid = new Guid(data);
        return null;
    }

    private static string? ReadPacket(uint word, ReadOnlySpan<byte> data, List<OblivionPspEntitySection> sections,
        ref List<OblivionPspEntityCommand>? commands)
    {
        if (word is ClassWord or GuidWord)
        {
            return "The entity carries a second class or GUID packet.";
        }

        if (word == SectionWord)
        {
            if (!OblivionPspPaddedText.TryRead(data, out var name) || name.Length == 0)
            {
                return "An entity section does not name its class.";
            }

            commands = [];
            sections.Add(new OblivionPspEntitySection(name, commands));
            return null;
        }

        if (commands is null)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Entity command {word} comes before any section.");
        }

        commands.Add(new OblivionPspEntityCommand(word, data.ToArray()));
        return null;
    }

    private static OblivionPspEntity? Assemble(int ordinal, uint leading, string className, Guid guid,
        List<OblivionPspEntitySection> sections, out string? error)
    {
        var attachments = new List<Guid>();
        OblivionPspMatrix? matrix = null;
        string? name = null;
        foreach (var section in sections)
        {
            foreach (var command in section.Commands)
            {
                if (section.ClassName == SystemCommandsSection && command.Index == AttachCommand)
                {
                    if (command.Data.Length != OblivionPspResourceWrapper.GuidLength)
                    {
                        error = "A system attach command does not carry a 16-byte GUID.";
                        return null;
                    }

                    attachments.Add(new Guid(command.Data.Span));
                }
                else if (section.ClassName == SystemCommandsSection && command.Index == MatrixCommand)
                {
                    if (command.Data.Length != OblivionPspMatrix.Length)
                    {
                        error = "A system matrix command does not carry a 64-byte matrix.";
                        return null;
                    }

                    matrix ??= OblivionPspMatrix.Read(command.Data.Span);
                }
                else if (section.ClassName == BaseBehaviourSection && command.Index == 0 && name is null)
                {
                    if (!OblivionPspPaddedText.TryRead(command.Data.Span, out var text))
                    {
                        error = "The entity's name command is not a padded string.";
                        return null;
                    }

                    name = text;
                }
            }
        }

        error = null;
        var frozen = sections.Select(static section =>
            new OblivionPspEntitySection(section.ClassName, section.Commands.ToArray())).ToArray();
        return new OblivionPspEntity(ordinal, leading, className, guid, frozen)
        {
            Attachments = attachments.AsReadOnly(),
            Matrix = matrix,
            Name = name
        };
    }
}
