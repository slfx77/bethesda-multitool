using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of <see cref="TravelsWallGenerator" /> on the retail JARs: every one of the
///     36 dungeons of each game, its door codes read from the JAR's own <c>geomin.dat</c> by BMT's parse, against the
///     game's own grid.
/// </summary>
/// <remarks>
///     <para>
///         Digests (index id - 2): Confirmed against the game's own generator (run of 2026-11-15): Dawnstar 36 of 36
///         (the game's grid with its monster and chest bits cleared), Stormhold 36 of 36. Retained record:
///         docs/formats/reference/travels-mobile.md, section 'Stormhold and Dawnstar: generated interiors'. Copied from
///         the <c>sha256=</c> field of the <c>id=</c> lines of TRAVELS-3D/mirror/out-stormhold.txt and out-dawnstar.txt
///         (line 4 + 36 x (id - 2)), dated pointer, 2026-11-15.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsWallGeneratorRetailTests
{
    /// <summary>Stormhold's 36 dungeon digests, maps 2 to 37.</summary>
    internal static readonly IReadOnlyList<string> StormholdDigests =
    [
        "f0f651638ac1755266559bc9c8162701aff0e42ad9b48494bb404a8ab4ff497a",
        "2af1bdf1a6380b67e4dd15018b2d8c162c72ae237bac975204395724254a46f1",
        "462bac0c6fb22c7bb5eff2dea2a2d2473f2b0106aaf02c9304a4170160cee498",
        "c8b3ab1c866425007700576aaab07a65323c86c41f0618d17bef816dd1187885",
        "1aebdd0d0aa46700947064ec92718aebe9964c20a5afcdd260a273e15e762722",
        "02e6c86255ea03e7483d4fbe9aae6b31d8bfb59d56a824acef619dee6a25b281",
        "c4949d55f2834d7e9036559372508ea3f59248f2376211db0db7814d668d2a8e",
        "15b213d20bbd92e6c4c180ee20deb474a4427e183594c66cde82cf98fe30f78d",
        "f8719a455c6fb0515507b05de7c9b9dbed702a56bde60592fdc73582483aba3b",
        "5a29f9c121e52aa90f3ac3fabc4fcee2d7096fc5d2e6d42573ec5279ef7dd724",
        "24a4b4a6a78a020c52e6e9444f13beace2631df6b377e76bb349bdb9f39b5300",
        "44bae97e07008a7d763cf45c2211a5fa249f4a7146a42bb74cbd030502fc0366",
        "fdc6edfefcb3c2e8862857e3f831b8c0569b4af103d333322e8874fc0c693519",
        "3c18af40d01e1bee2049587fe9ce2376e4669dcbf78bd92305d9116d4b98256d",
        "e85040e39b8ff1a571eba2bf3f3915201ef3abe467a3371cde1add2ccf13e13d",
        "338f57de6eb25716d95d159735850298b61c685f01904c54985327c42a22741c",
        "c1b480ed23e55aa6e6adbfc45a6535873926426dd5c7403218f12c754bc72086",
        "0a9c6130d6eda0c0798920792387abe3ff1ab8d3ddf32a1e1340c41356fec736",
        "084bb5ae4535f4352147723f54ffea0198e46f6aa45730b4538850f5d8d96a94",
        "46fd78e827e14d3fbe13ada079e4a9cd85c93c3af6c0661ed01a623da737d5ee",
        "6d57ec12274431d65b51f9c2c5d39426164ae2d3e39c5c1a13bc7cddb42a1c69",
        "9bef6974f961b3079d2eeef9252b9f29cef326f5ce20e8c5594398a63ba9e325",
        "00e5a6e4e051a302eb3930d7c6ae589883b8ee30a1003ed6ce8b1ae3c8d261ba",
        "7916ab2dd6c7a09904d679a3a11a7f7038aa8966c3eeea2987f3f9b7e8ead066",
        "8376be3409853cc82d8669085832713fa750bbef6550b2277918ce90b535d509",
        "35b52fad4360026c5cc846298e18ea106d22b7299f160ba05000962533dbd849",
        "a9c8afe9b656e6b4ce470045a92a61ee6aefefdc2c28563822e83452b0b3de6a",
        "4b84232d254b2aca1552cf2e7c76a0415decd544a0c047248cce79a6d56ff99f",
        "2f432eea668f18ac891a1a60072a68f3ef0bececcd83b030009a4ad582dad22d",
        "067645af09386e515d7fc445896e3ed34fa5dab43aa66d2a335019c5b13456b2",
        "1d5e3931081eca6d2e7add0680a357f1321a484b1f1766c9c0a62be219596cad",
        "bbaafa089888299275fd7bc228eb52eb0718ec82632f38a362e91d5cca3ff713",
        "9ee161e7a01fc647aaf29a5b58a59d357e0d656d983cc6c53bb7ec7410a5299f",
        "1df4ec4eb7c6e6b26753a3ffeb29ef0d4b2c5925190282fdff90468f257642d6",
        "a31295007e7142152673972ae95980f18d27e7371ac76b3225b546b336d9f71d",
        "aa7515a7f42d224aa62ef4eadd324dc2d1e21ee302cc7bc8ad267d98abbbae3d"
    ];

    /// <summary>Dawnstar's 36 dungeon digests, maps 2 to 37.</summary>
    internal static readonly IReadOnlyList<string> DawnstarDigests =
    [
        "cce360a764850319d29619ab51fd1d358f9941604e6e5a7aa92239074e08308b",
        "92122aedbc1f8b4d905ae551952215d4ded4f847daa0395e3e811e272e9c6e86",
        "c4865a4e63c3ae789103bdb9ec2ec16e4d8ed50a4026f381493e7ca034277bea",
        "a85636c2c31d5c89d71951b1d776bf88a585cd4bb1cb37ca9e79d63da7d967ce",
        "afac6878d647bc655edf151896a7632e88d6d6218f272a3f4fd487da8c224bdf",
        "afc1cfebc4edca894c5ddfffecdca91cd53415a97ae7cb6993ef00c50c99ea62",
        "62245c3ab9c0a8c0e4328a545be998e7a70b9774aa8af6c38ae7e0cc3b7b0179",
        "e036f03406ccdd2ff1edd04d61e0e358a787344781031f5bce82b7a108ce3f00",
        "37de52c33d67704c94f849ffa83cb624ba813f2c73246cdd4e0dc1122aadd8db",
        "9dd28113c4d70932f6904e06c8fd07e2feba28b8ab716385120db0c8a67bfde0",
        "63ab011c9cf5805ebb84a51afd0deab3f472a9e0f2aecaa0c3dd4179f7491b41",
        "baef7415f48c3f44977185ab5727f92644792475dbb76e838c3f7bec5e8b169f",
        "fb6f6aafd6a9bdb3d2732c3ebfc05e97bbef6969e25c267cfc47e6acdcf4c619",
        "feaeac10353efc1815835938a67cd2227296e28187f8955ab4a4512d229c9f39",
        "3c4af3a99f93d84a5b819459f387d82116d5d46df83711843e4126b664f2dd1e",
        "c82f3171a13be3fef09be699cc8801e302ae67ce599e92456f3887a482e5570c",
        "c75940c96923ba18ea481b5db3a2a74d44570a28166d027d9626bc07729ff714",
        "29931e5ec404185b06c23011f6506fe61c8f8297bde650c454d582ece073101e",
        "e7c46915fcda575ec0f776fb5e57d8a5db188116beaf910ff54656ae693fa443",
        "e43971fb4e4e14b17c05dc23f668498aa127a7e3f81e622c9c55d2b5b587e445",
        "2f05ff4719b4c4a2908be89d09adc3e00b76a7fafd0ebfc7af7ccbd69a968600",
        "078f7859cb5fdc219af9beec52eca82d89612d7c38d0d8c8f53918ef5bdc66d1",
        "d15a82bf89ce4f4addb8558410723895036b4448a320a943c63a1d6b2ec458e0",
        "50db51fc43fe7815b4e246e74bbdc6d85f48534da2632813ae5f8d30b4347300",
        "8b46ba9dc9931b6642b95c4c19361f78bc0469f70d28e2613f35126a4ac57bf9",
        "c6ad9cf20bb506bafbb259972bc485a63a2f7a3b42e23fd71522190f537a59d0",
        "77aaed3d226684e923aa5e1f59444498059d7a199c4f97909137e9677b0ad029",
        "aa1bc1a3ab573a1ef89738e535f3631a85cde6fb212f39de7af8723f6b326f49",
        "b7d74cc54139d615764d8825a187726133ad1456a953e99a435180724398fbe6",
        "8bab558756eeeeb2d8e94f4085ec5659fc03cf20b88451bd4216fd34b1aa8325",
        "d70dcd859721866873bf4b4ac5e4a366a20ec396bc04c7c2fb49dccd16cf4c6e",
        "eb069c84699b8bb4af166d81a202c23f16807e941776d952e7f6dc65c82fda14",
        "03e3411ea5a094ae058c248d649a1fe5d30b2c1d152223fd4201640a846a4515",
        "424286ac7acc8e35552749173adcc52c5e73d6f07a9bd4e9077b2233a29c051d",
        "f1040afe17372b94e0709e068c41aee2c6fb7771e4b555937975d05900e99897",
        "7d43b7c47c219e72706bb94f2619dbde27c1fdd11ad362a9911f81f060dc03a1"
    ];

    /// <summary>
    ///     Every dungeon of a game, generated from its JAR's own rows (exit code first, then return code), has the
    ///     game's grid, and no map is refused; the door codes of every <see cref="TravelsWallGeneratorTests" /> line of
    ///     that game equal the JAR's row. Control: byte 5 taken before byte 4; a row off by one (row N - 1 is map N).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryShippedMap_HasTheGamesGrid(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = dawnstar ? RealAssetPaths.Travels.DawnstarJar() : RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null,
            RealAssetPaths.SkipMessage(dawnstar ? "TES Travels: Dawnstar" : "TES Travels: Stormhold"));
        var data = TravelsWorldInstall.Read(dawnstar ? TravelsWorldGame.Dawnstar : TravelsWorldGame.Stormhold, jar,
            TestContext.Current.CancellationToken);
        Assert.NotNull(data.Graph);
        var profile = dawnstar ? TravelsGeneratorProfile.Dawnstar : TravelsGeneratorProfile.Stormhold;
        var digests = dawnstar ? DawnstarDigests : StormholdDigests;

        for (var index = 1; index < data.Graph.Dungeons.Length; index++)
        {
            var row = data.Graph.Dungeons[index];
            var interior = TravelsWallGenerator.Generate(profile, row.Id, row.ExitDirection, row.ReturnDirection);
            Assert.Null(interior.Provenance.Refusal);
            Assert.NotNull(interior.Grid);
            Assert.Equal(digests[row.Id - 2], interior.Grid.Sha256);
        }

        var lines = TravelsWallGeneratorTests.ShippedMapLines.Select(TravelsWallGeneratorTests.Parse)
            .Where(shipped => shipped.Dawnstar == dawnstar).ToList();
        Assert.Equal(13, lines.Count);
        foreach (var map in lines)
        {
            var row = data.Graph.Dungeons[map.Id - 1];
            Assert.Equal(map.Id, row.Id);
            Assert.Equal(map.Door1, row.ExitDirection);
            Assert.Equal(map.Door2, row.ReturnDirection);
        }
    }

    /// <summary>
    ///     Both games ship the same 37 rows of <c>geomin.dat</c> (Dawnstar's read out of its lump). Control: a reader
    ///     that finds Dawnstar's rows elsewhere than its lump.
    /// </summary>
    [Fact]
    public void BothGamesShipTheSameRows()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var stormholdJar = RealAssetPaths.Travels.StormholdJar();
        var dawnstarJar = RealAssetPaths.Travels.DawnstarJar();
        Assert.SkipWhen(stormholdJar is null, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        Assert.SkipWhen(dawnstarJar is null, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));

        var token = TestContext.Current.CancellationToken;
        var stormhold = TravelsWorldInstall.Read(TravelsWorldGame.Stormhold, stormholdJar, token);
        var dawnstar = TravelsWorldInstall.Read(TravelsWorldGame.Dawnstar, dawnstarJar, token);

        Assert.NotNull(stormhold.Graph);
        Assert.NotNull(dawnstar.Graph);
        Assert.Equal(37, stormhold.Graph.Dungeons.Length);
        Assert.Equal(stormhold.Graph.Dungeons.ToArray(), dawnstar.Graph.Dungeons.ToArray());
    }
}
