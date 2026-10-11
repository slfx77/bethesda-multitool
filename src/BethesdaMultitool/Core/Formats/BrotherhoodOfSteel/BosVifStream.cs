using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The VIF row registers an UNPACK in offset mode (STMOD 1) adds to the components it writes. The world draw loads
///     the element position into them with STROW before each packet, as raw sign-extended 32-bit integers
///     (docs/formats/bos-level-worlds.md section 6.1), so a world packet read with <see cref="FromElement" /> yields
///     positions v + p, and one read with <see cref="Zero" /> yields the stored v.
/// </summary>
/// <param name="X">Row register 0, added to component x.</param>
/// <param name="Y">Row register 1, added to component y.</param>
/// <param name="Z">Row register 2, added to component z.</param>
/// <param name="W">
///     Row register 3, added to component w. What the world draw loads there is not established; no retail packet
///     writes a four-component vector in offset mode, so it is never added on retail.
/// </param>
internal readonly record struct BosVifRow(int X, int Y, int Z, int W)
{
    /// <summary>All four registers zero: an UNPACK in offset mode then writes the stored values.</summary>
    public static BosVifRow Zero => default;

    /// <summary>The element position in x, y, z (quarter world units, as the draw sends it) and 0 in w.</summary>
    public static BosVifRow FromElement(BosWorldElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return new BosVifRow(element.PositionX, element.PositionY, element.PositionZ, 0);
    }

    /// <summary>Register <paramref name="component" />: 0 x, 1 y, 2 z, anything else w.</summary>
    public int Get(int component)
    {
        return component switch
        {
            0 => X,
            1 => Y,
            2 => Z,
            _ => W
        };
    }
}

/// <summary>One VIFcode as walked (public VIF1 layout: IMMEDIATE bits 0..15, NUM bits 16..23, CMD bits 24..30).</summary>
/// <param name="Offset">Byte offset of the code in the packet.</param>
/// <param name="Command">CMD.</param>
/// <param name="Num">NUM (an UNPACK reads 0 as 256).</param>
/// <param name="Immediate">IMMEDIATE.</param>
internal readonly record struct BosVifCommand(int Offset, int Command, int Num, int Immediate);

/// <summary>An MSCAL: a VU1 program the packet starts, with the pool size ITOP handed it.</summary>
/// <param name="Offset">Byte offset of the MSCAL code.</param>
/// <param name="Address">
///     The program's start address (the MSCAL immediate): 70 or 72 for a world batch (spec 6.3), 66 or 68 for an
///     object batch (spec 15.2).
/// </param>
/// <param name="PoolCount">The ITOPS register at the MSCAL, which the program reads as its pool vertex count n.</param>
internal readonly record struct BosVifProgramStart(int Offset, int Address, int PoolCount);

/// <summary>
///     A DIRECT transfer: qwords the VIF passes straight to the GS, kept raw (spec 6.2: one A+D GIF tag setting the
///     element's render state; spec 17.1 lists the values).
/// </summary>
/// <param name="Offset">Byte offset of the DIRECT code.</param>
/// <param name="DataOffset">Byte offset of the first transferred qword (the next qword boundary).</param>
/// <param name="Qwords">Qwords transferred (an IMMEDIATE of 0 reads as 65,536).</param>
internal readonly record struct BosVifDirect(int Offset, int DataOffset, int Qwords)
{
    /// <summary>Bytes transferred.</summary>
    public int Length => Qwords * BosVifStream.QwordLength;
}

/// <summary>
///     One VIF1 command stream of Fallout: Brotherhood of Steel, walked and decoded: a world element's packet
///     (docs/formats/bos-level-worlds.md section 6) or an object mesh's submesh span (section 15.2). The walk keeps
///     every command, every UNPACK with the VU addresses it writes, every program start and every DIRECT; grouping
///     them into batches is <see cref="BosVifBatch" />, and the strip replay is <see cref="BosStripAssembler" />.
///     <para>
///         Commands read, with the public VIF1 semantics: NOP; STCYCL (only skipping writes, CL &gt;= WL &gt;= 1);
///         ITOP; STMOD (modes 0 normal and 1 offset); FLUSH; MSCAL (starts a program and flips the double buffer);
///         DIRECT (its code must be the last word of a qword, so its data starts on a qword boundary); UNPACK of
///         V2-16, V3-8, V3-16, V4-8, V4-16 and V4-32 with FLG set, signed or unsigned by USN. Anything else is refused
///         with its offset: an unknown command, the interrupt bit, a masked UNPACK, a filling write, difference mode,
///         an UNPACK without FLG, and every count or length the packet cannot hold. Fields the hardware ignores (NUM
///         on commands without data, ITOP bits 10..15, STMOD bits 2..15, UNPACK IMMEDIATE bits 10..13) are ignored.
///     </para>
///     <para>
///         ⚑ Measured on every distinct PS2 world packet (scripts/explore_vif_commands.py, explore_vif_shapes.py,
///         2026-10-11): 6,505 packets walk exactly to their qword length using only these commands: 118,675 NOP,
///         129,838 STCYCL (3,1 x51,189; 4,1 x13,730; 1,1 x64,919), 64,919 ITOP, 129,838 STMOD (1 and 0, 64,919
///         each), 64,919 MSCAL (70 x51,189, 72 x13,730), 42 FLUSH, 6,547 DIRECT (all in a qword's last word, 3 or 4
///         qwords) and 389,514 UNPACK (64,919 of each of the six formats, FLG set on all). The 615 distinct PS2 object
///         meshes use the same subset without STMOD, FLUSH or DIRECT (scripts/explore_object_vif.py).
///     </para>
///     <para>
///         ⚠ Assumed at packet entry: CL = WL = 1 and normal mode. The packet does not set them before its first
///         batch, so that batch's addresses rest on it; with it every first batch of the 6,505 world packets reads and
///         fills like the rest, every world and object batch restores STCYCL 1, 1 before the next one, and spec 15.2
///         calls object positions absolute (no offset mode; a world batch sets STMOD 1 itself). The ITOPS register has
///         no assumed value: an MSCAL before any ITOP is refused.
///     </para>
/// </summary>
internal sealed class BosVifStream
{
    /// <summary>Bytes per qword.</summary>
    public const int QwordLength = 16;

    /// <summary>
    ///     Largest packet read: 65,535 qwords, the most one DMA REF moves (the DMA tag's QWC is 16 bits). The largest
    ///     retail world packet is 96,656 bytes (scripts/census_packet_sizes.py).
    /// </summary>
    public const int MaxPacketLength = 0xFFFF * QwordLength;

    /// <summary>The CMD bits every UNPACK sets.</summary>
    public const int UnpackCommandBits = 0x60;

    private const int NopCommand = 0x00;
    private const int StCyclCommand = 0x01;
    private const int ITopCommand = 0x04;
    private const int StModCommand = 0x05;
    private const int FlushCommand = 0x11;
    private const int MsCalCommand = 0x14;
    private const int DirectCommand = 0x50;
    private const uint InterruptBit = 0x80000000;
    private const int UnpackMaskBit = 0x10;
    private const int UnsignedBit = 0x4000;
    private const int RelativeBit = 0x8000;
    private const int AddressMask = 0x3FF;

    private BosVifStream(int length, Walk walk)
    {
        Length = length;
        Commands = walk.Commands;
        Unpacks = walk.Unpacks;
        Programs = walk.Programs;
        Directs = walk.Directs;
    }

    /// <summary>Bytes of the packet.</summary>
    public int Length { get; }

    /// <summary>Every VIFcode, in packet order.</summary>
    public IReadOnlyList<BosVifCommand> Commands { get; }

    /// <summary>Every UNPACK, decoded, in packet order.</summary>
    public IReadOnlyList<BosVifUnpack> Unpacks { get; }

    /// <summary>Every MSCAL, in packet order.</summary>
    public IReadOnlyList<BosVifProgramStart> Programs { get; }

    /// <summary>Every DIRECT, in packet order.</summary>
    public IReadOnlyList<BosVifDirect> Directs { get; }

    /// <summary>
    ///     Walks <paramref name="packet" />, adding <paramref name="row" /> to every UNPACK that runs in offset mode,
    ///     and reports why when the packet is not one this reading can follow.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> packet, BosVifRow row, out BosVifStream stream, out string error)
    {
        stream = null!;
        if (packet.Length % QwordLength != 0 || packet.Length > MaxPacketLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"VIF packet: {packet.Length} bytes is not whole qwords or is past the {MaxPacketLength}-byte DMA REF limit.");
            return false;
        }

        var walk = new Walk(row);
        var at = 0;
        while (at < packet.Length)
        {
            if (!walk.TryStep(packet, ref at, out error))
            {
                return false;
            }
        }

        stream = new BosVifStream(packet.Length, walk);
        error = string.Empty;
        return true;
    }

    /// <summary>The walk's registers and what it has decoded so far.</summary>
    private sealed class Walk(BosVifRow row)
    {
        private int _cycleLength = 1;
        private int _writeLength = 1;
        private bool _offsetMode;
        private int _itop = -1;

        public List<BosVifCommand> Commands { get; } = [];

        public List<BosVifUnpack> Unpacks { get; } = [];

        public List<BosVifProgramStart> Programs { get; } = [];

        public List<BosVifDirect> Directs { get; } = [];

        /// <summary>Reads the VIFcode at <paramref name="at" /> and whatever data it carries, advancing past both.</summary>
        public bool TryStep(ReadOnlySpan<byte> packet, ref int at, out string error)
        {
            var here = at;
            var word = BinaryPrimitives.ReadUInt32LittleEndian(packet[at..]);
            at += 4;
            var code = new BosVifCommand(here, (int)((word >> 24) & 0x7F), (int)((word >> 16) & 0xFF),
                (int)(word & 0xFFFF));
            Commands.Add(code);
            if ((word & InterruptBit) != 0)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{here:X}: VIFcode 0x{word:X8} sets the interrupt bit, which hands control to the EE; no static reading follows it.");
                return false;
            }

            error = string.Empty;
            switch (code.Command)
            {
                case NopCommand:
                case FlushCommand:
                    return true;
                case StCyclCommand:
                    return TrySetCycle(code, out error);
                case ITopCommand:
                    _itop = code.Immediate & AddressMask;
                    return true;
                case StModCommand:
                    return TrySetMode(code, out error);
                case MsCalCommand:
                    return TryStartProgram(code, out error);
                case DirectCommand:
                    return TryDirect(packet, ref at, code, out error);
                default:
                    if ((code.Command & UnpackCommandBits) == UnpackCommandBits)
                    {
                        return TryUnpack(packet, ref at, code, out error);
                    }

                    error = string.Create(CultureInfo.InvariantCulture,
                        $"VIF packet offset 0x{here:X}: command 0x{code.Command:X2} is not one a world or object packet uses (NOP, STCYCL, ITOP, STMOD, FLUSH, MSCAL, DIRECT, UNPACK).");
                    return false;
            }
        }

        private bool TrySetCycle(BosVifCommand code, out string error)
        {
            var cycle = code.Immediate & 0xFF;
            var write = (code.Immediate >> 8) & 0xFF;
            if (cycle == 0 || write == 0 || write > cycle)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{code.Offset:X}: STCYCL {cycle}, {write} is not a skipping write (CL >= WL >= 1); a filling write needs STMASK and STCOL, which no packet sends.");
                return false;
            }

            _cycleLength = cycle;
            _writeLength = write;
            error = string.Empty;
            return true;
        }

        private bool TrySetMode(BosVifCommand code, out string error)
        {
            var mode = code.Immediate & 3;
            if (mode > 1)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{code.Offset:X}: STMOD {mode} is not normal (0) or offset (1) mode; no packet feeds its writes back into the row.");
                return false;
            }

            _offsetMode = mode == 1;
            error = string.Empty;
            return true;
        }

        private bool TryStartProgram(BosVifCommand code, out string error)
        {
            if (_itop < 0)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{code.Offset:X}: MSCAL {code.Immediate} starts a program before any ITOP gave it a pool size.");
                return false;
            }

            Programs.Add(new BosVifProgramStart(code.Offset, code.Immediate, _itop));
            error = string.Empty;
            return true;
        }

        private bool TryDirect(ReadOnlySpan<byte> packet, ref int at, BosVifCommand code, out string error)
        {
            if (code.Offset % QwordLength != QwordLength - 4)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{code.Offset:X}: DIRECT is not the last word of a qword, so its data would not start on a qword boundary.");
                return false;
            }

            var qwords = code.Immediate == 0 ? 0x10000 : code.Immediate;
            if ((long)qwords * QwordLength > packet.Length - at)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{code.Offset:X}: DIRECT moves {qwords} qwords but the packet ends {packet.Length - at} bytes later.");
                return false;
            }

            Directs.Add(new BosVifDirect(code.Offset, at, qwords));
            at += qwords * QwordLength;
            error = string.Empty;
            return true;
        }

        private bool TryUnpack(ReadOnlySpan<byte> packet, ref int at, BosVifCommand code, out string error)
        {
            if ((code.Command & UnpackMaskBit) != 0)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{code.Offset:X}: UNPACK 0x{code.Command:X2} sets the mask bit (STMASK), which no world or object packet uses.");
                return false;
            }

            if (!BosVifFormats.TryFromCommand(code.Command, out var format))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{code.Offset:X}: UNPACK 0x{code.Command:X2} has a format no world or object packet uses (V2-16, V3-8, V3-16, V4-8, V4-16, V4-32 are read).");
                return false;
            }

            if ((code.Immediate & RelativeBit) == 0)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{code.Offset:X}: UNPACK without FLG writes absolute VU memory, which this reading (relative to TOPS, spec 6.3) cannot place.");
                return false;
            }

            var count = code.Num == 0 ? 256 : code.Num;
            var components = BosVifFormats.Components(format);
            var bits = BosVifFormats.Bits(format);
            var length = (count * components * bits + 31) / 32 * 4;
            if (length > packet.Length - at)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{code.Offset:X}: UNPACK {BosVifFormats.Name(format)} of {count} needs {length} bytes of data but the packet ends {packet.Length - at} bytes later.");
                return false;
            }

            var signed = (code.Immediate & UnsignedBit) == 0;
            var data = packet.Slice(at, length);
            var vectors = new BosVifVector[count];
            Span<int> part = stackalloc int[4];
            for (var k = 0; k < count; k++)
            {
                part.Clear();
                for (var c = 0; c < components; c++)
                {
                    var value = ReadComponent(data, bits, signed, k * components + c);
                    part[c] = _offsetMode ? unchecked(value + row.Get(c)) : value;
                }

                vectors[k] = new BosVifVector(part[0], part[1], part[2], part[3]);
            }

            Unpacks.Add(new BosVifUnpack
            {
                Offset = code.Offset,
                Format = format,
                IsSigned = signed,
                Address = code.Immediate & AddressMask,
                Count = count,
                CycleLength = _cycleLength,
                WriteLength = _writeLength,
                OffsetMode = _offsetMode,
                Generation = Programs.Count,
                DataOffset = at,
                DataLength = length,
                Vectors = vectors
            });
            at += length;
            error = string.Empty;
            return true;
        }

        /// <summary>Component <paramref name="index" /> of the packed data, sign- or zero-extended (32-bit ones as stored).</summary>
        private static int ReadComponent(ReadOnlySpan<byte> data, int bits, bool signed, int index)
        {
            if (bits == 8)
            {
                return signed ? (sbyte)data[index] : data[index];
            }

            if (bits == 16)
            {
                var half = BinaryPrimitives.ReadUInt16LittleEndian(data[(2 * index)..]);
                return signed ? (short)half : half;
            }

            return BinaryPrimitives.ReadInt32LittleEndian(data[(4 * index)..]);
        }
    }
}
