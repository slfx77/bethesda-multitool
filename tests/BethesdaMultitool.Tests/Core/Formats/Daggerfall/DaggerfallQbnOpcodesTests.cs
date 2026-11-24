using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The operand-count table (COUNT.DAT, with the exe's table length) and the opcode names. Expected digits come from the
///     retail files, copied into <see cref="DaggerfallQbnFixture.SteamCountDat" /> and
///     <see cref="DaggerfallQbnFixture.CdCountDat" />.
/// </summary>
public class DaggerfallQbnOpcodesTests
{
    [Fact]
    public void BakedTables_HaveTheExesLength_NotTheDigitCount()
    {
        var release107 = DaggerfallQbnOpcodes.ForBuild();
        var release10 = DaggerfallQbnOpcodes.ForBuild(DaggerfallQbnBuild.Release10);

        // The Steam COUNT.DAT holds 89 digits and the CD's 88, but the dispatchers have 88 and 87 entries.
        Assert.Equal(88, release107.OpcodeCount);
        Assert.Equal(87, release10.OpcodeCount);
        Assert.Empty(release107.Diagnostics);
        Assert.Equal("baked 1.07 table", release107.Source);

        Assert.True(release107.TryGetOperandCount(87, out var send));
        Assert.Equal(5, send);
        Assert.False(release10.TryGetOperandCount(87, out _));
        Assert.False(release107.TryGetOperandCount(88, out _));
        Assert.False(release107.TryGetOperandCount(-1, out _));

        // Spot values against the retail digits: op 6 end quest 1, op 7 clear 5, op 29 prompt 4, op 51 say 1.
        Assert.Equal((1, 5, 4, 1),
            (release107.OperandCounts[6], release107.OperandCounts[7], release107.OperandCounts[29],
                release107.OperandCounts[51]));
        Assert.Equal(release107.OperandCounts.Take(87), release10.OperandCounts);
    }

    [Fact]
    public void FromCountDat_TheRetailFiles_MatchTheirOwnBuild_AndTheCdFileFlagsOp87Against107()
    {
        var steam = DaggerfallQbnOpcodes.FromCountDat(Encoding.Latin1.GetBytes(DaggerfallQbnFixture.SteamCountDat));
        Assert.Empty(steam.Diagnostics);
        Assert.Equal(DaggerfallQbnOpcodes.ForBuild().OperandCounts, steam.OperandCounts);

        var cdBytes = Encoding.Latin1.GetBytes(DaggerfallQbnFixture.CdCountDat);
        Assert.Empty(DaggerfallQbnOpcodes.FromCountDat(cdBytes, DaggerfallQbnBuild.Release10).Diagnostics);

        // Read as 1.07, the CD file's op 87 digit is '0' where the baked table has 5: the override is reported.
        var crossed = DaggerfallQbnOpcodes.FromCountDat(cdBytes);
        var differs = Assert.Single(crossed.Diagnostics);
        Assert.Equal(DaggerfallQbnDiagnosticKind.CountTableDiffers, differs.Kind);
        Assert.Contains("op 87 0 operand(s); the baked 1.07 table gives 5", differs.Message, StringComparison.Ordinal);
        Assert.Equal(0, crossed.OperandCounts[87]);
    }

    [Fact]
    public void FromCountDat_AnOverrideIsUsed_AnInvalidByteOrAShortFileKeepsTheBakedCount()
    {
        var bytes = Encoding.Latin1.GetBytes(DaggerfallQbnFixture.SteamCountDat);
        bytes[7] = (byte)'3';
        bytes[4] = (byte)'9';
        var table = DaggerfallQbnOpcodes.FromCountDat(bytes, source: "X/COUNT.DAT");

        Assert.Equal(3, table.OperandCounts[7]);
        Assert.Equal(5, table.OperandCounts[4]);
        Assert.Equal("X/COUNT.DAT", table.Source);
        Assert.Equal(
            [DaggerfallQbnDiagnosticKind.CountTableEntryInvalid, DaggerfallQbnDiagnosticKind.CountTableDiffers],
            table.Diagnostics.Select(d => d.Kind));

        var shortFile = DaggerfallQbnOpcodes.FromCountDat("3332531535"u8);
        Assert.Equal(DaggerfallQbnDiagnosticKind.CountTableShort, Assert.Single(shortFile.Diagnostics).Kind);
        Assert.Equal(DaggerfallQbnOpcodes.ForBuild().OperandCounts, shortFile.OperandCounts);
    }

    [Fact]
    public void ForDataRoot_ReadsCountDatIgnoringCase_ElseTheBakedTable()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-qbn-count-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Assert.Equal("baked 1.07 table", DaggerfallQbnOpcodes.ForDataRoot(directory).Source);
            Assert.Equal("baked 1.0 table",
                DaggerfallQbnOpcodes.ForDataRoot(directory, DaggerfallQbnBuild.Release10).Source);

            var bytes = Encoding.Latin1.GetBytes(DaggerfallQbnFixture.SteamCountDat);
            bytes[7] = (byte)'2';
            File.WriteAllBytes(Path.Combine(directory, "count.dat"), bytes);

            var table = DaggerfallQbnOpcodes.ForDataRoot(directory);
            Assert.Equal(2, table.OperandCounts[7]);

            // The data root's own folder name and the file's name, never the path on this computer: the source is
            // shown on the quest page, in the listing and in the diagnostics. Case is ignored because the name's
            // spelling follows the host: Windows' exact probe gives COUNT.DAT, a case-sensitive host gives count.dat.
            Assert.Equal(Path.GetFileName(directory) + "\\count.dat", table.Source, ignoreCase: true);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Names_UnnamedOpcodesAreOpN()
    {
        Assert.Equal("when and", DaggerfallQbnOpcodes.NameOf(52));
        Assert.Equal("send foe every", DaggerfallQbnOpcodes.NameOf(87));
        Assert.Equal("place item at", DaggerfallQbnOpcodes.NameOf(0));
        Assert.Equal("op17", DaggerfallQbnOpcodes.NameOf(17));
        Assert.Equal("op88", DaggerfallQbnOpcodes.NameOf(88));
        Assert.Equal("op-1", DaggerfallQbnOpcodes.NameOf(-1));

        // Ops 60 and 63, read from their handlers and verified 2026-10-14: 60 makes op 84's play call without its gates
        // (the name is BMT's; no source names it), 63 is op 55's add-face worker given a foe.
        Assert.Equal("play sound", DaggerfallQbnOpcodes.NameOf(60));
        Assert.Equal("add foe face", DaggerfallQbnOpcodes.NameOf(63));

        // 20 of the 88 opcodes are named by no source (17 occurs in retail in both builds, 42 on the CD only). The near
        // miss: op 62 sits between the two, was never read, and stays op62.
        Assert.Equal(68, Enumerable.Range(0, 88).Count(DaggerfallQbnOpcodes.IsNamed));
        Assert.False(DaggerfallQbnOpcodes.IsNamed(62));
        Assert.Equal("op62", DaggerfallQbnOpcodes.NameOf(62));
    }

    [Fact]
    public void UnitOf_NamesOnlyTheSlotsTheHandlersRead()
    {
        Assert.Equal(DaggerfallQbnOperandUnit.SoundId, DaggerfallQbnOpcodes.UnitOf(60, 1));
        Assert.Equal(DaggerfallQbnOperandUnit.SoundId, DaggerfallQbnOpcodes.UnitOf(84, 1));
        Assert.Equal(DaggerfallQbnOperandUnit.IntervalMinutes, DaggerfallQbnOpcodes.UnitOf(84, 2));
        Assert.Equal(DaggerfallQbnOperandUnit.MovieNumber, DaggerfallQbnOpcodes.UnitOf(50, 1));
        Assert.Equal(DaggerfallQbnOperandUnit.QuestFirst, DaggerfallQbnOpcodes.UnitOf(8, 1));
        Assert.Equal(DaggerfallQbnOperandUnit.QuestLast, DaggerfallQbnOpcodes.UnitOf(8, 2));

        // Near misses: the owner slot; op 84's slot 3, its chance (TryGetChance), not a unit; op 63's foe and op 55's NPC
        // slot 1, which are references; op 9's slot 2, an interval no handler read here names.
        Assert.Equal(DaggerfallQbnOperandUnit.None, DaggerfallQbnOpcodes.UnitOf(60, 0));
        Assert.Equal(DaggerfallQbnOperandUnit.None, DaggerfallQbnOpcodes.UnitOf(84, 3));
        Assert.Equal(DaggerfallQbnOperandUnit.None, DaggerfallQbnOpcodes.UnitOf(63, 1));
        Assert.Equal(DaggerfallQbnOperandUnit.None, DaggerfallQbnOpcodes.UnitOf(55, 1));
        Assert.Equal(DaggerfallQbnOperandUnit.None, DaggerfallQbnOpcodes.UnitOf(9, 2));
    }

    [Fact]
    public void Dispatch_EventOpcodesAndTheUnhandledOnes()
    {
        var release107 = DaggerfallQbnOpcodes.ForBuild();

        Assert.Equal(DaggerfallQbnDispatch.Event, release107.DispatchOf(28));
        Assert.Equal(DaggerfallQbnDispatch.Event, release107.DispatchOf(78));
        Assert.Equal(DaggerfallQbnDispatch.None, release107.DispatchOf(14));
        Assert.Equal(DaggerfallQbnDispatch.Tick, release107.DispatchOf(52));
        Assert.Equal(DaggerfallQbnDispatch.Tick, release107.DispatchOf(87));
        Assert.Equal(DaggerfallQbnDispatch.None,
            DaggerfallQbnOpcodes.ForBuild(DaggerfallQbnBuild.Release10).DispatchOf(87));
        Assert.Equal(15, Enumerable.Range(0, 88).Count(op => release107.DispatchOf(op) != DaggerfallQbnDispatch.Tick));
    }
}
