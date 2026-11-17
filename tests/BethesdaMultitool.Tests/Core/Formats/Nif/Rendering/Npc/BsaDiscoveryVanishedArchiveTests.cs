using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     A listed archive that no longer exists when discovery reads its size and date is treated as not listed: it
///     is left out before the emptiness test, out of the returned lists and out of the cached identity alike, and
///     nothing throws. The file system cannot lose a file between the listing and the size read on a test's
///     request, so these tests hand discovery a listed name whose file was never made through
///     <see cref="BsaDiscovery.DiscoverListedArchives" />, the step that follows the listing. They do not reach the
///     window between the listing itself and the size read.
///     <para>
///         The class runs in a collection that runs alone (<see cref="TimingIsolationGroup" />, DisableParallelization:
///         xUnit v3 runs such a collection after the parallel ones, with no other test running beside it). The
///         discovery cache holds 32 folders and evicts one when full, so a test of another class discovering folders
///         in parallel could evict this class's slot between a test's two calls and fail its Assert.Same for no fault
///         of the code.
///     </para>
/// </summary>
[Collection(TimingIsolationGroup.Name)]
public sealed class BsaDiscoveryVanishedArchiveTests
{
    private static readonly byte[] ArchivePayload = [0x00, 0x01, 0x02, 0x03];

    /// <summary>
    ///     Near miss: the identity read as it was (<c>new FileInfo(path).Length</c> for every listed path) throws
    ///     FileNotFoundException on the vanished names, the failure of November 17, 2026. This test tells that throw
    ///     from the new code; it does not tell a vanished name dropped from the lists from one kept and classified as
    ///     nothing (the cache test carries that).
    /// </summary>
    [Fact]
    public void ListedArchivesThatNoLongerExistAreLeftOutWithoutThrowing()
    {
        var (outer, dir) = CreateIsolatedRoot("bsadisc_vanished_");
        try
        {
            var present = WriteBsa(dir, "Game - Textures.bsa", "textures\\a\\foo.dds");
            var vanishedBsa = Path.Combine(dir, "Gone - Meshes.bsa");
            var vanishedBa2 = Path.Combine(dir, "Gone - Main.ba2");

            var result = BsaDiscovery.DiscoverListedArchives(dir, [present, vanishedBsa], [vanishedBa2]);

            Assert.Equal([present], result.TexturesBsaPaths);
            Assert.Empty(result.MeshesBsaPaths);
        }
        finally
        {
            Directory.Delete(outer, true);
        }
    }

    /// <summary>
    ///     The result classified without the vanished name is the one a later listing of the same folder reuses:
    ///     its identity holds the present archive alone. Near miss: an identity that keeps the vanished name with a
    ///     stand-in size and date never equals the later listing's, so the second discovery classifies again and
    ///     returns a new result.
    /// </summary>
    [Fact]
    public void CachedIdentityAgreesWithTheListsWhenAListedArchiveVanished()
    {
        var (outer, dir) = CreateIsolatedRoot("bsadisc_vanished_cache_");
        try
        {
            var present = WriteBsa(dir, "Game - Textures.bsa", "textures\\a\\foo.dds");
            var vanished = Path.Combine(dir, "Gone - Textures.bsa");

            var first = BsaDiscovery.DiscoverListedArchives(dir, [present, vanished], []);
            var listed = BsaDiscovery.DiscoverInDirectory(dir);

            Assert.Same(first, listed);
            Assert.Equal([present], listed.TexturesBsaPaths);
        }
        finally
        {
            Directory.Delete(outer, true);
        }
    }

    /// <summary>
    ///     When every listed archive has vanished and the folder has no Data child and no Oblivion.ini (its parent is
    ///     the test's own empty folder), discovery finds nothing and does not throw. Near miss: the identity read as
    ///     it was throws on the first name.
    /// </summary>
    [Fact]
    public void OnlyVanishedArchivesFindNothing()
    {
        var (outer, dir) = CreateIsolatedRoot("bsadisc_vanished_all_");
        try
        {
            var result = BsaDiscovery.DiscoverListedArchives(
                dir,
                [Path.Combine(dir, "Gone - Meshes.bsa")],
                [Path.Combine(dir, "Gone - Textures.ba2")]);

            Assert.Empty(result.MeshesBsaPaths);
            Assert.Empty(result.TexturesBsaPaths);
            Assert.False(result.HasMeshes);
        }
        finally
        {
            Directory.Delete(outer, true);
        }
    }

    /// <summary>
    ///     A folder whose only listed archives vanished takes the fallbacks of an empty folder: its Data child's
    ///     archives are returned, with the Data child as the data directory. The vanished name is one never made, so
    ///     no race is built. Near miss: leaving the vanished names out only after the emptiness test classifies an
    ///     empty list and returns nothing.
    /// </summary>
    [Fact]
    public void OnlyVanishedArchivesFallBackToTheDataChild()
    {
        var (outer, dir) = CreateIsolatedRoot("bsadisc_vanished_data_");
        try
        {
            var dataDir = Directory.CreateDirectory(Path.Combine(dir, "Data")).FullName;
            var textures = WriteBsa(dataDir, "Game - Textures.bsa", "textures\\a\\foo.dds");

            var result = BsaDiscovery.DiscoverListedArchives(dir, [Path.Combine(dir, "Gone - Textures.bsa")], []);

            Assert.Equal([textures], result.TexturesBsaPaths);
            Assert.Empty(result.MeshesBsaPaths);
            Assert.Equal(dataDir, result.DataDirectory);
        }
        finally
        {
            Directory.Delete(outer, true);
        }
    }

    /// <summary>
    ///     A root one level below a folder of the test's own, so that the parent discovery's Oblivion.ini probe reads
    ///     is the test's own empty folder, never the machine's temporary folder. Deleting the outer folder removes
    ///     both.
    /// </summary>
    private static (string Outer, string Root) CreateIsolatedRoot(string prefix)
    {
        var outer = Directory.CreateTempSubdirectory(prefix).FullName;
        return (outer, Directory.CreateDirectory(Path.Combine(outer, "root")).FullName);
    }

    private static string WriteBsa(string dir, string fileName, params string[] virtualPaths)
    {
        using var writer = BsaWriter.CreateWithAutoFlags(virtualPaths);
        foreach (var path in virtualPaths)
        {
            writer.AddFile(path, ArchivePayload);
        }

        var fullPath = Path.Combine(dir, fileName);
        writer.Write(fullPath);
        return fullPath;
    }
}
