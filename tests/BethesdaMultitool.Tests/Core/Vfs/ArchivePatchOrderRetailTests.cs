using System.Security.Cryptography;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the installed Starfield's Data folder serves the patched copy of a
///     file its archives hold twice. The hashes come from a Python reader written apart from the app
///     (ARCHIVE-PATCH-ORDER oracle/pins.py, December 15, 2026, Starfield.exe 1.16.244.0).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArchivePatchOrderRetailTests
{
    /// <summary>
    ///     One file from each pair of archives, whose two copies differ. <c>Starfield.ini</c> lists the patch last.
    ///     Near miss: the copy a plain name order serves, from <c>Meshes01</c> and the rest, or the German recording.
    /// </summary>
    /// <param name="path">The file's path.</param>
    /// <param name="archive">The archive that should serve it.</param>
    /// <param name="sha256">The hash of that archive's copy.</param>
    /// <param name="other">The hash of the other copy.</param>
    [Theory]
    [InlineData("meshes/actors/ballisticturret/mesh/mining_turret_01/miningturret01.nif",
        "Starfield - MeshesPatch.ba2", "8ce33d15050d1d8dde8a21eec383baac8f5860462fee5ab5742606b39ac5df8d",
        "b15676dd0a6ac1c28b3a37f19acd97f8df756391be7c296cb2a8128b0e42c130")]
    [InlineData("distantlod/lodruntimedb.bgsdb",
        "Starfield - LODMeshesPatch.ba2", "d34aad05442dd4863a2fda31f2a216df9319ec9d1df4ff0d1025f36adee7ae14",
        "4da0bf4b9f2052d364faaf73e545c7e46e4713e928ba6f1a8286dfdbaeb61ae8")]
    [InlineData("sound/voice/starfield.esm/crimsonfleetfemale01/00ea450b.wem",
        "Starfield - VoicesPatch.ba2", "fb137efaadf812f450c7a762c497194d7693e72576387966bfaead59194079d9",
        "2cad1cdda40f7ce7eb8738bbd06171ef8b7ed4db947280b33fd914acc953b97c")]
    [InlineData("terrain/oeaf015world.btd",
        "Starfield - TerrainPatch.ba2", "bf5672b7de9c8a04ca11c73ba62640698383dadb70d1b82924e6ebd6c29747ab",
        "c6f6f3c1b6ff16fa9e754006c09c4f2f61ca07bd6ecbc0ff04a6f693dcc2c1d3")]
    [InlineData("sound/voice/sfbgs003.esm/genericfemale10/0004487f.wem",
        "SFBGS003 - Voices_en.ba2", "31361389ff4bbea6abc4f2252c708a1b04c4fe7b0b646ab6cf6e0f7f96bf5063",
        "db11404901ea4eba6df2fdbe967bad96d3de5c7e43d7942f72a8ac48e7d8eefc")]
    public void StarfieldServesThePatchedCopy(string path, string archive, string sha256, string other)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Starfield();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Starfield"));
        var data = Path.GetDirectoryName(master!)!;
        Assert.SkipUnless(File.Exists(Path.Combine(data, archive)), $"{archive} is not installed.");
        using var files = GameFileSystem.OpenDataFolder(data, includeLooseFiles: false);

        var served = files.TryStat(path);
        var bytes = files.TryReadAllBytes(path);

        Assert.NotNull(served);
        Assert.NotNull(bytes);
        Assert.EndsWith(archive, served.Source, StringComparison.OrdinalIgnoreCase);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Assert.NotEqual(other, hash);
        Assert.Equal(sha256, hash);
    }
}
