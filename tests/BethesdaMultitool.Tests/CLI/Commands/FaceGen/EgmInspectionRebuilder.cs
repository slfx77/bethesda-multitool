using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;

namespace BethesdaMultitool.Tests.CLI.Commands.FaceGen;

/// <summary>
///     Rebuilds FREGM002 wire bytes from an <c>egm inspect --data</c> document without the production reader or writer: the
///     header fields, the reserved bytes, each mode's scale from its exact bit pattern and every packed component in
///     document order, in the byte order the document names.
/// </summary>
internal static class EgmInspectionRebuilder
{
    /// <summary>Writes the layout the document describes, little- or big-endian as its <c>byteOrder</c> says.</summary>
    /// <param name="root">A complete inspection document written with packed data.</param>
    /// <returns>The encoded bytes the document describes.</returns>
    /// <exception cref="InvalidDataException">The document names no known byte order.</exception>
    internal static byte[] Rebuild(JsonElement root)
    {
        var bigEndian = root.GetProperty("byteOrder").GetString() switch
        {
            "little-endian" => false,
            "big-endian" => true,
            var other => throw new InvalidDataException($"Unknown byte order '{other}'."),
        };
        using var stream = new MemoryStream();
        stream.Write("FREGM002"u8);
        var header = root.GetProperty("header");
        WriteUInt32(stream, header.GetProperty("vertices").GetUInt32(), bigEndian);
        WriteUInt32(stream, header.GetProperty("symmetricModes").GetUInt32(), bigEndian);
        WriteUInt32(stream, header.GetProperty("asymmetricModes").GetUInt32(), bigEndian);
        WriteUInt32(stream, header.GetProperty("basisKey").GetUInt32(), bigEndian);
        stream.Write(header.GetProperty("reservedBytes").GetBytesFromBase64());
        Span<byte> component = stackalloc byte[2];
        foreach (var family in new[] { "symmetricModes", "asymmetricModes" })
        {
            foreach (var mode in root.GetProperty(family).EnumerateArray())
            {
                WriteUInt32(stream, uint.Parse(mode.GetProperty("scaleBitsHex").GetString()!, NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture), bigEndian);
                foreach (var value in mode.GetProperty("packedDeltasXYZ").EnumerateArray())
                {
                    if (bigEndian)
                    {
                        BinaryPrimitives.WriteInt16BigEndian(component, value.GetInt16());
                    }
                    else
                    {
                        BinaryPrimitives.WriteInt16LittleEndian(component, value.GetInt16());
                    }

                    stream.Write(component);
                }
            }
        }

        return stream.ToArray();
    }

    /// <summary>Appends one unsigned word in the requested byte order.</summary>
    /// <param name="stream">The rebuilt document so far.</param>
    /// <param name="value">The word to append.</param>
    /// <param name="bigEndian">Write big-endian instead of little-endian.</param>
    private static void WriteUInt32(Stream stream, uint value, bool bigEndian)
    {
        Span<byte> word = stackalloc byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(word, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(word, value);
        }

        stream.Write(word);
    }
}
