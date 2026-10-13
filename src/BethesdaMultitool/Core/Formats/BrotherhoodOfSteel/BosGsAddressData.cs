using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>One GS register write of an A+D transfer.</summary>
/// <param name="Register">The GS register address (the low byte of the address qword).</param>
/// <param name="Value">The 64-bit value written.</param>
internal readonly record struct BosGsRegisterWrite(int Register, ulong Value);

/// <summary>
///     The register writes of a VIF DIRECT transfer made of PACKED A+D GIF tags (public GS layout: NLOOP bits 0..14, EOP
///     bit 15, FLG bits 58..59 = 0, NREG bits 60..63 = 1, REGS = 0xE; then NLOOP qwords of value and address), the form
///     every retail world packet's DIRECT takes (spec 6.2, 17.1).
/// </summary>
internal static class BosGsAddressData
{
    /// <summary>The REGS descriptor of an A+D tag.</summary>
    public const int AddressDataDescriptor = 0xE;

    private const int QwordLength = 16;

    /// <summary>Reads every write of <paramref name="data" />, or reports false when a tag is not a PACKED A+D tag.</summary>
    /// <param name="data">The DIRECT's data.</param>
    /// <param name="writes">The writes in order, or empty.</param>
    /// <returns>True when every tag up to the first EOP (or the end of the data) is a PACKED A+D tag that fits.</returns>
    public static bool TryRead(ReadOnlySpan<byte> data, out List<BosGsRegisterWrite> writes)
    {
        var found = new List<BosGsRegisterWrite>();
        writes = [];
        var at = 0;
        while (at + QwordLength <= data.Length)
        {
            var tag = BinaryPrimitives.ReadUInt64LittleEndian(data[at..]);
            var registers = BinaryPrimitives.ReadUInt64LittleEndian(data[(at + 8)..]);
            at += QwordLength;
            var loops = (int)(tag & 0x7FFF);
            var endOfPacket = ((tag >> 15) & 1) != 0;
            var format = (int)((tag >> 58) & 3);
            var count = (int)(tag >> 60);
            if (format != 0 || count != 1 || (registers & 0xF) != AddressDataDescriptor ||
                (long)at + (long)QwordLength * loops > data.Length)
            {
                return false;
            }

            for (var i = 0; i < loops; i++)
            {
                var value = BinaryPrimitives.ReadUInt64LittleEndian(data[at..]);
                found.Add(new BosGsRegisterWrite(data[at + 8], value));
                at += QwordLength;
            }

            if (endOfPacket)
            {
                break;
            }
        }

        writes = found;
        return true;
    }
}
