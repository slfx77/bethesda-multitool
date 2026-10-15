using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Mesh;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     ARCH3D.BSA in both of its forms: the retail number-record XnGine BSA and the 1995 demos' Arena-form archive,
///     whose records are named five decimal digits, three characters and <c>.3D</c> (<c>55004DOR.3D</c>), the id
///     being the first five characters.
/// </summary>
public sealed class DaggerfallArch3DFileTests : IDisposable
{
    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
        }
    }

    private string WriteTemp(byte[] bytes)
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-arch3d-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        var path = Path.Combine(directory, DaggerfallArch3DFile.FileName);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>
    ///     The id is the first five characters. ⚠ The near miss is the leading run of digits: 17 and 16 of the two
    ///     demos' names end in three digits (<c>70506012.3D</c>), which that reading turns into 70,506,012. A repeated
    ///     id (the November demo's 99800, twice) resolves to its first record, as on retail.
    /// </summary>
    [Fact]
    public void Open_ReadsThe1995ArenaFormArchive_WithFiveDigitIdsFromTheNames()
    {
        var quad = XnGineMeshFixture.Quad();
        var path = WriteTemp(DaggerfallSoundFileTests.ArenaFormArchive(
            ("55004DOR.3D", quad, 0),
            ("70506012.3D", [1, 2, 3, 4], 0),
            ("99800XXX.3D", [5], 0),
            ("99800ARW.3D", [6], 0)));

        var archive = DaggerfallArch3DFile.Open(path);

        Assert.Equal(4, archive.Count);
        Assert.Equal(3, archive.DistinctIdCount);
        Assert.Equal(55004u, archive.RecordId(0));
        Assert.Equal(70506u, archive.RecordId(1));
        Assert.Equal(1, archive.IndexOf(70506));
        Assert.Equal(-1, archive.IndexOf(70506012));
        Assert.Equal(2, archive.IndexOf(99800));
        Assert.Equal(4, archive.RecordBytes(1).Length);

        var mesh = archive.Parse(0);
        Assert.Equal(55004u, mesh.ObjectId);
        Assert.Equal(4, mesh.Points.Count);
        Assert.Single(mesh.Planes);
    }

    /// <summary>
    ///     A name outside the shape refuses the archive, naming the entry: Arena's own GLOBAL.BSA, also this container,
    ///     names its entries in 8.3, and numbering those by position would hand out ids no file declares.
    /// </summary>
    [Fact]
    public void Open_RefusesAnArenaFormArchiveWhoseNamesAreNotMeshIds()
    {
        var path = WriteTemp(DaggerfallSoundFileTests.ArenaFormArchive(
            ("55004DOR.3D", [1], 0),
            ("TAVERN.INF", [2], 0)));

        var error = Assert.Throws<InvalidDataException>(() => DaggerfallArch3DFile.Open(path));
        Assert.Contains("TAVERN.INF", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The control: the retail number-record XnGine BSA still opens with its stored ids.</summary>
    [Fact]
    public void Open_StillReadsTheRetailNumberRecordArchive()
    {
        var path = WriteTemp(DaggerfallSoundFileTests.Archive((44005, XnGineMeshFixture.Quad()), (220, [9])));

        var archive = DaggerfallArch3DFile.Open(path);

        Assert.Equal(2, archive.Count);
        Assert.Equal(44005u, archive.RecordId(0));
        Assert.Equal(44005u, archive.Parse(0).ObjectId);
    }
}
