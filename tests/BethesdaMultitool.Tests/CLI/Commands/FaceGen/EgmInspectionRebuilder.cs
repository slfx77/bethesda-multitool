using System.Globalization;
using System.Text;
using System.Text.Json;

namespace BethesdaMultitool.Tests.CLI.Commands.FaceGen;

/// <summary>
///     Rebuilds FREGM002 wire bytes from an <c>egm inspect --data</c> document without the production reader or writer: the
///     header fields, the reserved bytes, each mode's scale from its exact bit pattern and every packed component in
///     document order.
/// </summary>
internal static class EgmInspectionRebuilder
{
    /// <summary>Writes the little-endian layout the document describes.</summary>
    /// <param name="root">A complete inspection document written with packed data.</param>
    /// <returns>The encoded bytes the document describes.</returns>
    internal static byte[] Rebuild(JsonElement root)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write("FREGM002"u8);
        var header = root.GetProperty("header");
        writer.Write(header.GetProperty("vertices").GetUInt32());
        writer.Write(header.GetProperty("symmetricModes").GetUInt32());
        writer.Write(header.GetProperty("asymmetricModes").GetUInt32());
        writer.Write(header.GetProperty("basisKey").GetUInt32());
        writer.Write(header.GetProperty("reservedBytes").GetBytesFromBase64());
        foreach (var family in new[] { "symmetricModes", "asymmetricModes" })
        {
            foreach (var mode in root.GetProperty(family).EnumerateArray())
            {
                writer.Write(uint.Parse(mode.GetProperty("scaleBitsHex").GetString()!, NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture));
                foreach (var value in mode.GetProperty("packedDeltasXYZ").EnumerateArray())
                {
                    writer.Write(value.GetInt16());
                }
            }
        }

        writer.Flush();
        return stream.ToArray();
    }
}
