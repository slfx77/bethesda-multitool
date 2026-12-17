using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     A monster script walked as FALL.EXE's runner steps it: the record base, frames (0xFF - b), a flag, a hold of one
///     more step and a hold forever, a goto back to the state's first op (a loop), a random branch followed both ways
///     (its jump first), a branch and a goto into another state's first op, and a branch that draws nothing. The
///     expected lines are what the independent reader (DF-MONSTERS/oracle/anc_walk.py) prints for the same 350 bytes.
/// </summary>
public sealed class DaggerfallMonsterScriptTests
{
    private const string Expected =
        "X.ANC 0 0: 0.0 0.1 -> loop 0\n" +
        "X.ANC 8 0: 5.2 5.3 -> state 48\n" +
        "X.ANC 8 1: 5.0 5.1!1 -> state 48\n" +
        "X.ANC 16 0: 10.2 10.2 10.0 -> loop 0\n" +
        "X.ANC 24 0: - -> state 0\n" +
        "X.ANC 24 1: 15.0 15.1 -> hold\n" +
        "X.ANC 48 0: 5.0 -> hold\n";

    [Fact]
    public void WalksEveryWayEachStatePlays()
    {
        var script = DaggerfallMonsterScript.Parse(Script(), "X.ANC");

        Assert.Equal([0, 8, 16, 24, 48], script.States.Select(static state => state.Number));
        Assert.Equal(Expected, DaggerfallMonsterScriptText.Lines(script));
    }

    [Fact]
    public void ReadsAScriptFromMonsterBsaByNumber()
    {
        var archive = Archive(("ENEMY000.CFG", new byte[74]), ("ASCR0003.ANC", Script()));

        var script = DaggerfallMonsterScript.TryRead(archive, 3);

        Assert.NotNull(script);
        Assert.Equal("ASCR0003.ANC", script.Name);
        Assert.Equal(Expected.Replace("X.ANC", "ASCR0003.ANC", StringComparison.Ordinal),
            DaggerfallMonsterScriptText.Lines(script));
        Assert.Null(DaggerfallMonsterScript.TryRead(archive, 4));
        Assert.Throws<InvalidDataException>(() => DaggerfallMonsterScript.TryRead(new byte[40], 3));
    }

    [Theory]
    [InlineData(0, "does not fit")]
    [InlineData(1, "op 6")]
    [InlineData(2, "before it sets its record base")]
    [InlineData(3, "past its")]
    public void RefusesWhatTheRetailScriptsNeverHold(int fault, string reason)
    {
        var bytes = Script();
        switch (fault)
        {
            case 0:
                BinaryPrimitives.WriteUInt16LittleEndian(bytes, 351);
                break;
            case 1:
                bytes[349] = 6;
                bytes[348] = 0xFF;
                bytes[347] = 0xFF;
                break;
            case 2:
                bytes[300] = 0xFF;
                bytes[301] = 0xFF;
                break;
            default:
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(305), 350);
                break;
        }

        var error = Assert.Throws<InvalidDataException>(() => DaggerfallMonsterScript.Parse(bytes, "X.ANC"));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     49 states, programs from 300: state 0 at 300, 8 at 307 (a 50 branch to 321), 48 at 326, 16 at 331, 24 at
    ///     340 (a 20 branch to state 0's first op).
    /// </summary>
    internal static byte[] Script()
    {
        var bytes = new byte[350];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, 350);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 300);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 98);
        for (var state = 0; state < 49; state++)
        {
            var at = state switch { 0 => 300, 8 => 307, 16 => 331, 24 => 340, 48 => 326, _ => 0x8000 };
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6 + 2 * state), (ushort)at);
        }

        byte[] programs =
        [
            0x0B, 0, 0xFF, 0xFE, 0x04, 0x2C, 0x01,
            0x0B, 5, 0x07, 50, 0x41, 0x01, 0xFF, 0x02, 1, 0, 0xFE, 0x04, 0x46, 0x01,
            0xFD, 0xFC, 0x04, 0x46, 0x01,
            0x0B, 5, 0x03, 0, 0,
            0x0B, 10, 0x03, 2, 1, 0xFF, 0x04, 0x4B, 0x01,
            0x07, 20, 0x2C, 0x01, 0x0B, 15, 0xFF, 0x03, 1, 0
        ];
        programs.CopyTo(bytes, 300);
        return bytes;
    }

    /// <summary>A named BSA: the entries from offset 4, then 18 bytes each (12-byte name, 0, u32 size).</summary>
    internal static byte[] Archive(params (string Name, byte[] Bytes)[] entries)
    {
        var data = entries.SelectMany(static entry => entry.Bytes).ToArray();
        var archive = new byte[4 + data.Length + 18 * entries.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(archive, (ushort)entries.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(archive.AsSpan(2), 0x0100);
        data.CopyTo(archive, 4);
        for (var i = 0; i < entries.Length; i++)
        {
            var record = archive.AsSpan(4 + data.Length + 18 * i, 18);
            Encoding.ASCII.GetBytes(entries[i].Name).CopyTo(record);
            BinaryPrimitives.WriteInt32LittleEndian(record[14..], entries[i].Bytes.Length);
        }

        return archive;
    }
}
