using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Mesh;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The Daggerfall record synthesizer on a data root shaped like the 1.0 CD's, where ARCH3D.BSA and DAGGER.SND exist
///     only inside PACKED.DAT: both are read out of the container in memory, and a loose file still wins.
/// </summary>
public sealed class DaggerfallRecordSourcePackedTests : IDisposable
{
    private static readonly string[] PackedSoundIds = ["SOUND19", "SOUND386"];

    private static readonly double[] PackedSoundSeconds = [1.0, 2.0];

    private static readonly string[] LooseSoundIds = ["SOUND7"];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-df-records-packed-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     One DMSH for the packed ARCH3D.BSA's record (object id 44005) and one DSND for each packed DAGGER.SND
    ///     record: 11,025 and 22,050 samples at 11,025 Hz are 1.0 and 2.0 seconds. Near miss: the path-only reader,
    ///     which finds no loose file and makes no DMSH and no DSND.
    /// </summary>
    [Fact]
    public void Populate_ReadsMeshesAndSoundsOutOfPackedDat()
    {
        var arena2 = Arena2();

        var records = new RecordCollection { Game = BethesdaGame.Daggerfall };
        DaggerfallRecordSource.Populate(arena2, records, TestContext.Current.CancellationToken);

        var mesh = Assert.Single(records.GenericRecords,
            static r => r.RecordType == DaggerfallRecordSource.MeshRecordType);
        Assert.Equal("MESH44005", mesh.EditorId);
        var sounds = records.GenericRecords.Where(static r => r.RecordType == DaggerfallRecordSource.SoundRecordType)
            .ToList();
        Assert.Equal(PackedSoundIds, sounds.Select(static r => r.EditorId));
        Assert.Equal(PackedSoundSeconds, sounds.Select(static r => Assert.IsType<double>(r.Fields["Seconds"])));
    }

    /// <summary>
    ///     A loose DAGGER.SND beside the PACKED.DAT wins (the 1997 re-press ships both): one DSND, its record; the
    ///     ARCH3D.BSA, only packed, still comes out of the container.
    /// </summary>
    [Fact]
    public void Populate_PrefersTheLooseFiles()
    {
        var arena2 = Arena2();
        File.WriteAllBytes(Path.Combine(arena2, "DAGGER.SND"), DaggerfallSoundFileTests.Archive((7, new byte[11025])));

        var records = new RecordCollection { Game = BethesdaGame.Daggerfall };
        DaggerfallRecordSource.Populate(arena2, records, TestContext.Current.CancellationToken);

        Assert.Equal(LooseSoundIds, records.GenericRecords
            .Where(static r => r.RecordType == DaggerfallRecordSource.SoundRecordType)
            .Select(static r => r.EditorId));
        Assert.Single(records.GenericRecords, static r => r.RecordType == DaggerfallRecordSource.MeshRecordType);
    }

    private string Arena2()
    {
        var arena2 = Path.Combine(_folder, "ARENA2");
        Directory.CreateDirectory(arena2);
        var arch3D = DaggerfallSoundFileTests.Archive((44005, XnGineMeshFixture.Quad()));
        var sounds = DaggerfallSoundFileTests.Archive((19, new byte[11025]), (386, new byte[22050]));
        File.WriteAllBytes(Path.Combine(arena2, "PACKED.DAT"),
            DaggerfallPackedArchiveTests.BuildContainer("ARENA2", [("ARCH3D.BSA", arch3D), ("DAGGER.SND", sounds)]));
        return arena2;
    }
}
