using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Fallout;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     A prototype's script word (+0x1C) is a type byte over a 0-BASED <c>SCRIPTS.LST</c> line in its low 24 bits, -1
///     for none (VERIFY.md V9b: the loader compares with -1, then masks; FALLOUTW 0x489c04, FALLOUT2 0x499f74). Built
///     on a 36-byte wall record by hand. Near misses: the whole word as a line (67,108,910, outside any list), and the
///     1-based reading (line 45, Jain, for Killian Darkwater's 0x0400002E).
/// </summary>
public sealed class FalloutProScriptWordTests
{
    private static byte[] Wall(uint script)
    {
        var bytes = new byte[36];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, 0x03000001);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(28), script);
        return bytes;
    }

    [Fact]
    public void TheWordIsATypeOverAZeroBasedLine()
    {
        var pro = FalloutProFile.Parse(Wall(0x0400002E), "00000079.PRO");

        Assert.True(pro.HasScript);
        Assert.Equal(4, pro.ScriptType);
        Assert.Equal(46, pro.ScriptLine);
        Assert.Equal(0x0400002Eu, pro.ScriptId);
    }

    [Fact]
    public void MinusOneIsNone()
    {
        var pro = FalloutProFile.Parse(Wall(0xFFFFFFFF), "W.PRO");

        Assert.False(pro.HasScript);
        Assert.Null(pro.ScriptType);
        Assert.Null(pro.ScriptLine);
    }

    [Fact]
    public void LineZeroIsAScript()
    {
        // The edge a 1-based reading gets wrong: the low bits 0 name SCRIPTS.LST's first line, obj_dude.int.
        var pro = FalloutProFile.Parse(Wall(0x03000000), "W.PRO");

        Assert.True(pro.HasScript);
        Assert.Equal(0, pro.ScriptLine);
        Assert.Equal(3, pro.ScriptType);
    }
}
