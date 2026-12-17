using BethesdaMultitool.Core.Formats.Papyrus;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Papyrus;

/// <summary>
///     Starfield's PEX (little-endian v3.12, game 4) on hand-built bytes (<see cref="PexParserTests.BuildFixture" />):
///     the guard list after an object's variables and the guard opcodes 48 to 50, read and shown.
/// </summary>
public sealed class PexStarfieldTests
{
    /// <summary>
    ///     An object's guards are read between its variables and its properties; LockGuards and UnlockGuards carry a
    ///     count and the guards, TryLockGuards a result first.
    /// </summary>
    [Fact]
    public void Parse_Starfield312_ReadsGuardsAndGuardOpcodes()
    {
        var bytes = PexParserTests.BuildFixture(PexGameId.Starfield, 12);

        var file = PexParser.Parse(bytes);

        Assert.Equal((PexGameId.Starfield, (byte)3, (byte)12, PexEndianness.Little),
            (file.Header.GameId, file.Header.MajorVersion, file.Header.MinorVersion, file.Header.Endianness));
        Assert.Equal(bytes.Length, file.BytesConsumed);
        var obj = Assert.Single(file.Objects);
        Assert.Equal(["MyGuard"], obj.Guards.Select(static guard => guard.Value));
        Assert.Equal("AutoProperty", Assert.Single(obj.Properties).Name.Value);
        var instructions = Assert.Single(Assert.Single(obj.States).Functions).Instructions;
        Assert.Equal([PexOpCode.LockGuards, PexOpCode.TryLockGuards, PexOpCode.UnlockGuards, PexOpCode.Return],
            instructions.Select(static instruction => instruction.OpCode));
        Assert.Empty(instructions[0].Arguments);
        Assert.Equal("Value", Assert.IsType<PexIdentifierValue>(Assert.Single(instructions[1].Arguments))
            .Identifier.Value);
        Assert.All(instructions.Take(3), static instruction => Assert.Equal("MyGuard",
            Assert.IsType<PexIdentifierValue>(Assert.Single(instruction.VariadicArguments)).Identifier.Value));
    }

    /// <summary>Only version 3.12 is Starfield's; the other games keep no guard list.</summary>
    [Fact]
    public void A_Starfield_version_other_than_312_is_refused()
    {
        var exception = Assert.Throws<PexParseException>(() =>
            PexParser.Parse(PexParserTests.BuildFixture(PexGameId.Starfield, 9)));

        Assert.Contains("unsupported Starfield PEX variant v3.9", exception.Message, StringComparison.Ordinal);
        Assert.Empty(Assert.Single(PexParser.Parse(PexParserTests.BuildFixture(PexGameId.Fallout4, 9)).Objects)
            .Guards);
    }

    /// <summary>A guard opcode is Starfield's alone: in a Fallout 4 script opcode 48 is refused.</summary>
    [Fact]
    public void A_guard_opcode_is_refused_in_a_Fallout_4_script()
    {
        var bytes = PexParserTests.BuildFixture(PexGameId.Fallout4, 9);
        // The Fallout 4 fixture's one instruction ends the file: ArrayClear, then the identifier ::temp.
        Assert.Equal((byte)PexOpCode.ArrayClear, bytes[^4]);
        bytes[^4] = (byte)PexOpCode.LockGuards;

        var exception = Assert.Throws<PexParseException>(() => PexParser.Parse(bytes));

        Assert.Contains("opcode 48 is invalid for Fallout4", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The listing names the guards and the opcodes as the assembler names them; the source declares the guards
    ///     and shows the lock and unlock as VM lines, the try-lock as its result.
    /// </summary>
    [Fact]
    public void The_listing_and_the_source_show_the_guards()
    {
        var file = PexParser.Parse(PexParserTests.BuildFixture(PexGameId.Starfield, 12));

        var listing = PexDisassembler.Disassemble(file);
        var source = PexDecompiler.Decompile(file);

        Assert.Contains("  .guard MyGuard", listing, StringComparison.Ordinal);
        Assert.Contains("LOCKGUARDS MyGuard ; 1 variable args", listing, StringComparison.Ordinal);
        Assert.Contains("TRYLOCKGUARDS Value MyGuard ; 1 variable args", listing, StringComparison.Ordinal);
        Assert.Contains("UNLOCKGUARDS MyGuard ; 1 variable args", listing, StringComparison.Ordinal);
        Assert.Contains("\nGuard MyGuard", source.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("; VM: LockGuards MyGuard", source, StringComparison.Ordinal);
        Assert.Contains("; VM: UnlockGuards MyGuard", source, StringComparison.Ordinal);
        Assert.Contains("Value = TryLockGuards(MyGuard)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Unsupported VM opcode", source, StringComparison.Ordinal);
    }
}
