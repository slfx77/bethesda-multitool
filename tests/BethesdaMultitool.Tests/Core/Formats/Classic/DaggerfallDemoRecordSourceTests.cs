using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Mesh;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     DF-DEMO-DETECT S1 and S9 through <see cref="ClassicGameAnalyzer.LoadAsync" /> on a synthetic install shaped like
///     the 1995 demos: FALL.EXE beside an ARENA2 holding an Arena-form ARCH3D.BSA (one record, 55004DOR.3D), an
///     Arena-form DAGGER.SND (two sounds), a TEXT.RSC (two strings), no MAPS.BSA, no BLOCKS.BSA and three loose RDB
///     files, one of them three bytes long. Written by the readers' test fixtures, never by a production writer.
/// </summary>
public sealed class DaggerfallDemoRecordSourceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-df-1995-records-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     The install is Daggerfall's and its records are synthesized: 2 DTXT, 1 DMSH, 2 DSND and 3 DBLK, no DREG or
    ///     DLOC (no MAPS.BSA). The loose blocks are listed in name order, each marked "loose": B0000000.RDB and
    ///     N0000001.RDB with their census, the three-byte N0000002.RDB with its size and the reason it does not decode
    ///     (the install still loads). Near misses: before DF-DEMO-DETECT the folder was nobody's install (the control
    ///     below); a loose block that failed the install would throw here.
    /// </summary>
    [Fact]
    public async Task A1995ShapedInstall_LoadsItsRecords_AndListsTheLooseBlocks()
    {
        Write1995Install(fallExe: true);

        using var result = await ClassicGameAnalyzer.LoadAsync(_root, TestContext.Current.CancellationToken);

        Assert.Equal(AnalysisFileType.ClassicGameData, result.FileType);
        var records = result.Records.GenericRecords;
        var byType = records.GroupBy(static record => record.RecordType, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.Ordinal);
        Assert.Equal(2, byType[DaggerfallRecordSource.TextRecordType]);
        Assert.Equal(1, byType[DaggerfallRecordSource.MeshRecordType]);
        Assert.Equal(2, byType[DaggerfallRecordSource.SoundRecordType]);
        Assert.Equal(3, byType[DaggerfallRecordSource.BlockRecordType]);
        Assert.False(byType.ContainsKey(DaggerfallRecordSource.LocationRecordType));
        Assert.False(byType.ContainsKey(DaggerfallRecordSource.RegionRecordType));
        Assert.Equal(records.Count, records.Select(static record => record.FormId).Distinct().Count());

        var blocks = records.Where(static record => record.RecordType == DaggerfallRecordSource.BlockRecordType)
            .ToList();
        Assert.Equal(["B0000000_RDB", "N0000001_RDB", "N0000002_RDB"], blocks.Select(static block => block.EditorId));
        Assert.All(blocks, static block => Assert.Equal("loose", block.Fields["Source"]));
        Assert.All(blocks, static block => Assert.Equal("RDB", block.Fields["Kind"]));
        Assert.Equal("Border", blocks[0].Fields["DungeonType"]);
        Assert.Equal(1, blocks[1].Fields["Objects"]);
        Assert.False(blocks[1].Fields.ContainsKey("DecodeError"));
        Assert.Equal(3, blocks[2].Fields["Bytes"]);
        Assert.Contains("shorter than", (string)blocks[2].Fields["DecodeError"]!, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Control: the same ARENA2 without FALL.EXE beside it is nobody's install, as every 1995-shaped folder was
    ///     before DF-DEMO-DETECT, so the load is refused with the analyzer's reason.
    /// </summary>
    [Fact]
    public async Task WithoutFallExe_TheFolderIsNobodysInstall()
    {
        Write1995Install(fallExe: false);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await ClassicGameAnalyzer.LoadAsync(_root, TestContext.Current.CancellationToken));

        Assert.Contains("not inside a recognizable classic game install", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Writes the install (see the type remarks), with or without FALL.EXE.</summary>
    private void Write1995Install(bool fallExe)
    {
        var arena2 = Directory.CreateDirectory(Path.Combine(_root, "ARENA2")).FullName;
        File.WriteAllBytes(Path.Combine(arena2, "ARCH3D.BSA"),
            DaggerfallSoundFileTests.ArenaFormArchive(("55004DOR.3D", XnGineMeshFixture.Quad(), 0)));
        File.WriteAllBytes(Path.Combine(arena2, "DAGGER.SND"),
            DaggerfallSoundFileTests.ArenaFormArchive(("001", [0x7F, 0x7F, 0x80, 0x80], 0), ("002", [128], 0)));
        File.WriteAllBytes(Path.Combine(arena2, "TEXT.RSC"), DaggerfallTextFixture.TextRsc(
            (0, DaggerfallTextFixture.Bytes("zero")),
            (1, DaggerfallTextFixture.Bytes("one"))));
        var rdb = DaggerfallBlockFixture.Rdb(1, 1, [("72100", "DOR")],
            new Dictionary<int, IReadOnlyList<DaggerfallBlockFixture.RdbObject>>
            {
                [0] = [new DaggerfallBlockFixture.RdbObject(1, 0, 0, 0)]
            });
        File.WriteAllBytes(Path.Combine(arena2, "N0000001.RDB"), rdb);
        File.WriteAllBytes(Path.Combine(arena2, "B0000000.RDB"), rdb);
        File.WriteAllBytes(Path.Combine(arena2, "N0000002.RDB"), [1, 2, 3]);
        if (fallExe)
        {
            File.WriteAllBytes(Path.Combine(_root, "FALL.EXE"), "MZ"u8.ToArray());
        }
    }
}
