using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The Arena library over a disc image of the synthetic install (<see cref="ArenaDiscTestData" />) is the library over
///     the directory: the same listing with the same residencies, the same bytes from the same place for every name, the
///     root's GLOBAL.BSA and never the one two folders down, and the root's top level only. A GLOBAL.BSA that is no Arena
///     BSA fails the open from the image as it fails it from a directory.
/// </summary>
public sealed class ArenaLevelLibraryImageTests
{
    private static readonly string[] Extensions = [".MIF", ".RMD", ".INF", ".IMG", ".COL", ".DAT", ".BSA", ".00"];

    private static readonly string[] Names =
    [
        "START.MIF", "MAGE1.MIF", "BSBD01A.MIF", "WILD001.RMD", "TEST.INF", "FLOOR.IMG", "PAL.COL", "TEMPLATE.DAT",
        "CITYDATA.00", "DECOY.MIF", "DECOY.INF", "EXTRA.MIF", "NOPE.MIF"
    ];

    /// <summary>
    ///     Every listing and every read agrees: names and residencies per extension (MAGE1.MIF loose shadowing the
    ///     archive), and each name's bytes and whether they came from the archive, the decoys read by neither.
    /// </summary>
    [Fact]
    public void ListingAndReads_FromTheImage_AreTheDirectorys()
    {
        using var disc = ArenaDiscTestData.Create();
        using var directory = ArenaLevelLibrary.Open(ArchiveReader.Opener, disc.Install.Root);
        using var image = ArenaLevelLibrary.Open(ArchiveReader.Opener, disc.Image);

        Assert.False(directory.IsImage);
        Assert.True(image.IsImage);
        Assert.True(image.HasArchive);
        foreach (var extension in Extensions)
        {
            Assert.Equal(directory.ListFiles(extension), image.ListFiles(extension));
        }

        Assert.Contains(new ArenaDataFile("MAGE1.MIF", ArenaDataFileResidency.LooseShadowingArchive),
            image.ListFiles(".MIF"));
        Assert.DoesNotContain(image.ListFiles(".MIF"), static file => file.Name is "EXTRA.MIF" or "DECOY.MIF");
        foreach (var name in Names)
        {
            var fromDirectory = directory.ReadFile(name, out var archivedInDirectory);
            var fromImage = image.ReadFile(name, out var archivedInImage);
            Assert.Equal(fromDirectory, fromImage);
            Assert.Equal(archivedInDirectory, archivedInImage);
            Assert.Equal(directory.ReadLooseFile(name), image.ReadLooseFile(name));
        }

        Assert.Null(image.ReadFile("DECOY.MIF", out _));
        Assert.NotNull(image.ReadFile("TEST.INF", out var archived));
        Assert.True(archived);
    }

    /// <summary>
    ///     A loose name with a folder in it reads that folder's file from the image as from the directory, so the root's
    ///     top level is the default, not a limit on what a caller may name.
    /// </summary>
    [Fact]
    public void ANameWithAFolder_ReadsThatFolder_FromTheImageAsFromTheDirectory()
    {
        using var disc = ArenaDiscTestData.Create();
        using var directory = ArenaLevelLibrary.Open(ArchiveReader.Opener, disc.Install.Root);
        using var image = ArenaLevelLibrary.Open(ArchiveReader.Opener, disc.Image);
        var name = ArenaDiscTestData.NestedMap.Replace('/', Path.DirectorySeparatorChar);

        Assert.NotNull(image.ReadLooseFile(name));
        Assert.Equal(directory.ReadLooseFile(name), image.ReadLooseFile(name));
    }

    /// <summary>A GLOBAL.BSA that is no Arena BSA fails the open from the image, as it does from the directory.</summary>
    [Fact]
    public void AnUnreadableGlobalBsa_FailsTheOpen_FromTheImageAsFromTheDirectory()
    {
        var folder = Directory.CreateTempSubdirectory("bmt-arena-bad-bsa-").FullName;
        try
        {
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["GLOBAL.BSA"] = "NOT AN ARENA ARCHIVE"u8.ToArray(),
                ["TEMPLATE.DAT"] = "#0000\r\none&\r\n"u8.ToArray()
            };
            foreach (var (name, bytes) in files)
            {
                File.WriteAllBytes(Path.Combine(folder, name), bytes);
            }

            var image = Path.Combine(Path.GetTempPath(), "bmt-arena-bad-bsa-" + Guid.NewGuid().ToString("N") + ".iso");
            File.WriteAllBytes(image, BosLevelSceneDiscFixture.Build(files));
            try
            {
                Assert.Throws<InvalidDataException>(() => ArenaLevelLibrary.Open(ArchiveReader.Opener, folder));
                Assert.Throws<InvalidDataException>(() => ArenaLevelLibrary.Open(ArchiveReader.Opener, image));
            }
            finally
            {
                File.Delete(image);
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
