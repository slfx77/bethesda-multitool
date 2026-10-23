using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Core.Media.Opl.Ymfm;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     A MADE-UP driver image and banks for the synthetic driver tests: no game data, every byte from the formulas
///     and the hardware layout below, the same bytes as the package's receipts/scripts/driver_fixture.py
///     (TestOutput/music-s3s4-fm-core-20261022), which ran the validated prototype driver on them
///     (receipts/out/driver_synthetic.txt). Their SHA-256 values are pinned (<see cref="ImageSha256" /> and the
///     rest), so a drift here fails before a rule test is blamed.
///     <list type="bullet">
///         <item>
///             Image (0x318C bytes, zero but for): the bend switch 1; programs 0, bend MSB 64, flags 0, range 2,
///             channel volume 127, sustain 0 per channel; voice velocity 127; the slot pairs, the OPL2 hardware's
///             operator layout derived from ymfm's map, not made up (the installed driver's table holds the same 18
///             bytes: the SHA-256 HmiOpl2DriverRetailTests pins for it is theirs); the volume table V[i] = ((63 - i)^2)
///             &gt;&gt; 6 (62 down to 0; not linear, so the linear near miss can fail); the frequency table F[n] =
///             (min(n / 12, 7) &lt;&lt; 10) | FN[n mod 12]; the bend table B[k] = (FN[11 - k] + 1) &gt;&gt; 1. The
///             "hot" variant has V[63] = 65, only for the V &gt; 64 refusal.
///         </item>
///         <item>
///             Banks (5,404 bytes): "ADLIB-", 127 declared records, names at 0x1C, records at 0x61C, 128 of each;
///             record p's raw fields from q = p + 5 (melodic) or p + 55 (drum); connection 1 on records 3, 9 and 45;
///             melodic record 1's modulator MULT field 0x13, wider than its 4 bits; a drum key k's name byte 2 (its
///             pitch) is 36 + (5k mod 48).
///         </item>
///     </list>
/// </summary>
internal static class HmiOpl2DriverFixture
{
    public const string ImageSha256 = "a1df62bcd68868da7c10bd09f19f464082efc8cd30d2358d9aea9b22492b6454";
    public const string HotImageSha256 = "04c3e9161734575508d27b3d031bd305d7e18e9cb9b1de5e5de931a2a22d1661";
    public const string MelodicSha256 = "65ca6bc2c883d5cecbc339bc2cbabbdde95f2e3f9cdc7be02c8ced48d6395310";
    public const string DrumSha256 = "abbbcfd7f931eed3070b65c492f34f145f69a0fc7100dce0dab13b4047cc9746";

    private static readonly int[] Fn =
        [0x150, 0x165, 0x17A, 0x190, 0x1A8, 0x1C1, 0x1DB, 0x1F7, 0x214, 0x233, 0x254, 0x277];

    // voice v's modulator and carrier register offsets: 0, 3, 1, 4, 2, 5, 8, 11, 9, 12, 10, 13, 16, 19, 17, 20, 18, 21
    private static readonly byte[] Slots = HardwareSlots();
    private static readonly int[] AdditiveRecords = [3, 9, 45];

    public static int Volume(int i)
    {
        return ((63 - i) * (63 - i)) >> 6;
    }

    public static int Frequency(int n)
    {
        return (Math.Min(n / 12, 7) << 10) | Fn[n % 12];
    }

    public static int Bend(int k)
    {
        return (Fn[11 - k] + 1) >> 1;
    }

    public static int Pitch(int k)
    {
        return 36 + k * 5 % 48;
    }

    public static byte[] ImageBytes(bool hot = false)
    {
        var b = new byte[0x318C];
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x25E0), 1);
        for (var c = 0; c < 16; c++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x25E4 + 4 * c), 0);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x2648 + 4 * c), 64);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x2688 + 4 * c), 0);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x26C8 + 4 * c), 2);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x270C + 4 * c), 127);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x27B0 + 4 * c), 0);
        }

        for (var v = 0; v < 9; v++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x274C + 4 * v), 127);
        }

        Slots.CopyTo(b, 0x2EE5);
        for (var i = 0; i < 64; i++)
        {
            b[0x2F00 + i] = (byte)Volume(i);
        }

        if (hot)
        {
            b[0x2F00 + 63] = 65;
        }

        for (var n = 0; n < 103; n++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x2F4C + 4 * n), (uint)Frequency(n));
        }

        for (var k = 0; k < 12; k++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x30E8 + 4 * k), (uint)Bend(k));
        }

        return b;
    }

    public static byte[] RawRecord(int p, int recordBase)
    {
        var q = p + recordBase;
        var connection = AdditiveRecords.Contains(p) ? 1 : 0;
        var multiple = recordBase == 5 && p == 1 ? 0x13 : q % 15 + 1;
        int[] modulator =
        [
            q % 4, multiple, q % 8, 15 - q % 4, q % 16, q % 2, q * 3 % 16, q * 5 % 16, q * 7 % 64, (q >> 1) % 2,
            (q >> 2) % 2, (q >> 3) % 2, connection,
        ];
        int[] carrier =
        [
            (q + 1) % 4, q % 7 + 1, 0, 15 - q % 3, q * 2 % 16, 1, q * 7 % 16, q * 11 % 16, q * 5 % 64, q % 2,
            (q >> 1) % 2, (q >> 2) % 2, 0,
        ];
        return [0, 0, .. modulator.Select(static v => (byte)v), .. carrier.Select(static v => (byte)v), (byte)(q % 4),
            (byte)((q + 1) % 4)];
    }

    public static byte[] BankBytes(bool drum)
    {
        var recordBase = drum ? 55 : 5;
        var b = new byte[0x61C + 128 * 30];
        "ADLIB-"u8.CopyTo(b.AsSpan(2));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(8), 127);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(10), 127);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), 0x1C);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16), 0x61C);
        for (var k = 0; k < 128; k++)
        {
            var o = 0x1C + 12 * k;
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(o), (ushort)k);
            b[o + 2] = (byte)(drum ? Pitch(k) : 1);
            var name = (drum ? "D" : "M") + k.ToString("D3", CultureInfo.InvariantCulture);
            Encoding.ASCII.GetBytes(name).CopyTo(b, o + 3);
        }

        for (var p = 0; p < 128; p++)
        {
            RawRecord(p, recordBase).CopyTo(b, 0x61C + 30 * p);
        }

        return b;
    }

    public static HmiDriverImage Image(bool hot = false)
    {
        return HmiDriverImage.FromImage(ImageBytes(hot));
    }

    public static AdlibBank Melodic()
    {
        return AdlibBank.Parse(BankBytes(false));
    }

    public static AdlibBank Drum()
    {
        return AdlibBank.Parse(BankBytes(true));
    }

    public static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>
    ///     The Init phase FALL.EXE's music start sends (HmiPlayer's 45 messages): Bc 7B 00, Bc 07 00, Bc 79 00 on every
    ///     channel but 9, at tick 0.
    /// </summary>
    public static List<HmiPlayedMessage> InitPhase()
    {
        var messages = new List<HmiPlayedMessage>();
        foreach (var channel in Enumerable.Range(0, 16).Where(static c => c != 9))
        {
            foreach (var controller in new byte[] { 0x7B, 0x07, 0x79 })
            {
                messages.Add(new HmiPlayedMessage(0, HmiPlayer.InitPhase, messages.Count, 0,
                    [(byte)(0xB0 | channel), controller, 0]));
            }
        }

        return messages;
    }

    /// <summary>A driver from the made-up data, booted with the Init phase (A1), then sent the messages.</summary>
    public static HmiOpl2Driver Run(IEnumerable<(long Tick, byte[] Bytes)> messages, bool hot = false)
    {
        var driver = new HmiOpl2Driver(Image(hot), Melodic(), Drum());
        driver.Boot(InitPhase());
        foreach (var (tick, bytes) in messages)
        {
            driver.Send(tick, bytes);
        }

        return driver;
    }

    /// <summary>A message at a tick.</summary>
    public static (long Tick, byte[] Bytes) M(long tick, params byte[] bytes)
    {
        return (tick, bytes);
    }

    /// <summary>The song's writes (after boot) as "tick:index RR=VV".</summary>
    public static List<string> SongWrites(HmiOpl2Driver driver)
    {
        return driver.Writes.Where(static w => w.Tick >= 0).Select(Format).ToList();
    }

    /// <summary>"tick:index RR=VV".</summary>
    public static string Format(OplWrite write)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{write.Tick}:{write.IndexInTick} {write.Register:X2}={write.Value:X2}");
    }

    /// <summary>The writes of one tick as "RR=VV".</summary>
    public static List<string> RegisterValues(HmiOpl2Driver driver, long tick)
    {
        return driver.Writes.Where(w => w.Tick == tick)
            .Select(static w => string.Create(CultureInfo.InvariantCulture, $"{w.Register:X2}={w.Value:X2}")).ToList();
    }

    // the OPL2 operator layout (ymfm's fixed map, OplRegisters.OperatorMap and OperatorOffset), as any OPL2 driver
    // has it: no driver byte is read or copied
    private static byte[] HardwareSlots()
    {
        var map = OplRegisters.OperatorMap();
        var slots = new byte[2 * OplRegisters.Channels];
        for (var voice = 0; voice < OplRegisters.Channels; voice++)
        {
            slots[2 * voice] = (byte)OplRegisters.OperatorOffset(map[voice] & 0xFF);
            slots[2 * voice + 1] = (byte)OplRegisters.OperatorOffset((map[voice] >> 8) & 0xFF);
        }

        return slots;
    }
}
