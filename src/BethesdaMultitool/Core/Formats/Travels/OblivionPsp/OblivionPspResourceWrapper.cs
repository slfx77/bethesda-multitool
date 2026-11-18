using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One named resource of an Oblivion PSP pack entry: the body of a <c>0x0716</c> chunk, read strictly.
/// </summary>
/// <remarks>
///     <para>
///         Layout (the world census of 2026-10-13 and its independent verifier,
///         <c>TestOutput/oblivion-psp-world-census-verify-20261013/REPORT.md</c> section 9.B; little-endian):
///     </para>
///     <code>
///     +0           u32 headerLength            the offset of the 8-byte tail, from the body start
///     +4           u32 n, n bytes              the resource NAME, a padded string ("" on 2,892 of 7,657; "soap" on every CBSP)
///                  16 bytes                    GUID, Windows binary layout (Data1 LE u32, Data2 and Data3 LE u16, 8 bytes)
///                  u32 n, n bytes              the type name ("rwID_WORLD", "rwID_TEXDICTIONARY", "rwaID_WAVEDICT", ...)
///                  u32 n, n bytes              the authoring path
///                  u32 n, n bytes              an extra string (a texture search path, or empty)
///     headerLength u32 flag                    0, or 0xFFFFFFFF on 87 wrappers (meaning not read)
///     +4           u32 payloadLength
///     +8           payload[payloadLength], then 0 to 3 bytes 'X' (0x58) to the body end
///     </code>
///     <para>
///         The five fields end exactly at <c>headerLength</c> on 7,657 of 7,657 wrappers, every string is padded
///         (<see cref="OblivionPspPaddedText" />), and <c>payloadLength</c> plus 0 to 3 bytes of <c>'X'</c> closes the body
///         on all of them; a RenderWare payload's root chunk is exactly <c>payloadLength</c> bytes (WORLD 456 of 456, CLUMP
///         963 of 963, TEXDICTIONARY 576 of 576, and every other single-root type). Each condition is checked, so a body
///         that does not tile is refused with the first broken one.
///     </para>
///     <para>
///         ⛔ <b>The word at +4 is the length of the NAME string, not a version word.</b> The earlier reading (a version
///         word, the GUID at +8) tiles 0 of 7,707 wrappers; it held up only because most names are empty, whose length is
///         4. Do not treat the GUID as a resource identity for texture dictionaries or CBSP: it equals the GUID in the
///         authoring path on 7,040 wrappers and on none of those (the verifier's correction).
///     </para>
/// </remarks>
/// <param name="BodyOffset">The body's offset in the buffer it was read from (the pack entry).</param>
/// <param name="BodyLength">The body's length.</param>
/// <param name="HeaderLength">The declared header length, the offset of the tail.</param>
/// <param name="Name">The resource name; empty for most.</param>
/// <param name="Guid">The resource GUID the entities attach.</param>
/// <param name="TypeName">The declared type.</param>
/// <param name="AuthoringPath">The path the resource was built to on the developers' machine.</param>
/// <param name="Extra">The extra string (a texture search path), or empty.</param>
/// <param name="Flag">The tail's first word, kept raw.</param>
/// <param name="PayloadOffset">The payload's offset in the buffer it was read from.</param>
/// <param name="PayloadLength">The payload's length.</param>
internal sealed record OblivionPspResourceWrapper(
    int BodyOffset,
    int BodyLength,
    int HeaderLength,
    string Name,
    Guid Guid,
    string TypeName,
    string AuthoringPath,
    string Extra,
    uint Flag,
    int PayloadOffset,
    int PayloadLength)
{
    /// <summary>The declared type of a RenderWare world.</summary>
    public const string WorldType = "rwID_WORLD";

    /// <summary>The declared type of a texture dictionary.</summary>
    public const string TextureDictionaryType = "rwID_TEXDICTIONARY";

    /// <summary>The declared type of a model.</summary>
    public const string ClumpType = "rwID_CLUMP";

    /// <summary>The pad byte after the payload.</summary>
    public const byte SlackByte = 0x58;

    /// <summary>The most bytes of slack after the payload.</summary>
    public const int MaximumSlack = 3;

    /// <summary>Bytes of the tail: the flag and the payload length.</summary>
    public const int TailLength = 8;

    /// <summary>Bytes of a GUID.</summary>
    public const int GuidLength = 16;

    /// <summary>The bytes of slack between the payload's end and the body's end.</summary>
    public int Slack => BodyLength - (HeaderLength + TailLength + PayloadLength);

    /// <summary>Reads a wrapper body (see the type remarks).</summary>
    /// <param name="body">The <c>0x0716</c> chunk's body.</param>
    /// <param name="bodyOffset">The body's offset in the buffer the caller holds, added to the payload offset.</param>
    /// <param name="error">Why the body is not a wrapper, or null.</param>
    /// <returns>The wrapper, or null.</returns>
    public static OblivionPspResourceWrapper? TryParse(ReadOnlySpan<byte> body, int bodyOffset, out string? error)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bodyOffset);
        if (body.Length < sizeof(uint) + TailLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The {body.Length}-byte resource body is shorter than its header length word and its 8-byte tail.");
            return null;
        }

        var declared = BinaryPrimitives.ReadUInt32LittleEndian(body);
        if (declared > (uint)(body.Length - TailLength))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The resource header length {declared} leaves no room for its 8-byte tail in a {body.Length}-byte body.");
            return null;
        }

        var headerLength = (int)declared;
        var header = body[..headerLength];
        if (!OblivionPspPaddedText.TryReadPrefixed(header, sizeof(uint), out var name, out var next))
        {
            error = "The resource name at +4 is not a length-prefixed padded string.";
            return null;
        }

        if (next > headerLength - GuidLength)
        {
            error = "The resource GUID runs past the declared header.";
            return null;
        }

        var guid = new Guid(header.Slice(next, GuidLength));
        next += GuidLength;
        if (!OblivionPspPaddedText.TryReadPrefixed(header, next, out var typeName, out next) ||
            !OblivionPspPaddedText.TryReadPrefixed(header, next, out var path, out next) ||
            !OblivionPspPaddedText.TryReadPrefixed(header, next, out var extra, out next))
        {
            error = "The resource type, path and extra strings are not three length-prefixed padded strings.";
            return null;
        }

        if (next != headerLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The resource fields end at {next}, not at the declared header length {headerLength}.");
            return null;
        }

        var flag = BinaryPrimitives.ReadUInt32LittleEndian(body[headerLength..]);
        var payloadLength = BinaryPrimitives.ReadUInt32LittleEndian(body[(headerLength + sizeof(uint))..]);
        var payloadStart = headerLength + TailLength;
        if (payloadLength > (uint)(body.Length - payloadStart))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The {payloadLength}-byte payload at {payloadStart} runs past the {body.Length}-byte body.");
            return null;
        }

        var slack = body[(payloadStart + (int)payloadLength)..];
        if (slack.Length > MaximumSlack || slack.IndexOfAnyExcept(SlackByte) >= 0)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The payload is followed by {slack.Length} byte(s) that are not 0 to 3 bytes of 'X'.");
            return null;
        }

        error = null;
        return new OblivionPspResourceWrapper(bodyOffset, body.Length, headerLength, name, guid, typeName, path, extra,
            flag, bodyOffset + payloadStart, (int)payloadLength);
    }
}
