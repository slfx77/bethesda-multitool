using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     A Daggerfall data root whose PACKED.DAT serves nothing does not read silently empty: the record source reports
///     the container on the log, which the console shows, once per cause, in the text of that cause. In the Logger
///     collection because the log's level and output are process-wide.
/// </summary>
[Collection("Logger")]
public sealed class DaggerfallRecordSourcePackedWarningTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-df-records-packed-warn-").FullName;
    private readonly StringWriter _output = new();

    /// <inheritdoc />
    public void Dispose()
    {
        Logger.Instance.Reset();
        _output.Dispose();
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     Three junk bytes named PACKED.DAT: ARCH3D.BSA and DAGGER.SND both find the container and neither opens it,
    ///     so ONE warning names it and says no archive reader opens it. Near misses: no warning (the records read
    ///     silently empty), two lines (one per file), or "it holds no ..." for a container nobody opened.
    /// </summary>
    [Fact]
    public void Populate_WarnsOnceOfAContainerNoReaderOpens()
    {
        var arena2 = Arena2([0x56, 0x49, 0x44]);

        var warnings = Populate(arena2);

        Assert.Equal(
            ["[WRN] Daggerfall records: " + Path.Combine(arena2, "PACKED.DAT") +
             " does not read: no archive reader opens it."],
            warnings);
    }

    /// <summary>
    ///     A PACKED.DAT that opens and holds DAGGER.SND but no ARCH3D.BSA: one warning, naming the missing file; the
    ///     sounds still load. Near miss: "no archive reader opens it", the other cause's text.
    /// </summary>
    [Fact]
    public void Populate_WarnsOfAContainerThatHoldsNoArch3D()
    {
        var arena2 = Arena2(DaggerfallPackedArchiveTests.BuildContainer("ARENA2",
            [("DAGGER.SND", DaggerfallSoundFileTests.Archive((19, new byte[11025])))]));

        var warnings = Populate(arena2);

        Assert.Equal(
            ["[WRN] Daggerfall records: " + Path.Combine(arena2, "PACKED.DAT") +
             " does not read: it holds no ARCH3D.BSA."],
            warnings);
    }

    /// <summary>The record source's warnings, with the log at its default level and written to this test.</summary>
    private string[] Populate(string arena2)
    {
        Logger.Instance.Reset();
        Logger.SetOutput(_output);
        var records = new RecordCollection { Game = BethesdaGame.Daggerfall };

        DaggerfallRecordSource.Populate(arena2, records, TestContext.Current.CancellationToken);

        return
        [
            .. _output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                .Where(static line => line.StartsWith("[WRN]", StringComparison.Ordinal))
        ];
    }

    private string Arena2(byte[] packedDat)
    {
        var arena2 = Path.Combine(_folder, "ARENA2");
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "PACKED.DAT"), packedDat);
        return arena2;
    }
}
