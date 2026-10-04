using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in cut-2 camera cover manifest and its expectations against their contract, without any real asset:
///     the 26 pins are exactly MEASURE.md section 8's (key, path and SHA-256, transcribed here independently of the
///     manifest, so a regenerated manifest that drops or re-pins a file fails), the 26 class tuples are distinct, the
///     edge items cover the twelve MEASURE.md lists, and every file has one resolved expectation record holding one
///     probed camera with its tags.
/// </summary>
public sealed class Cut2NifCameraCoverManifestTests
{
    /// <summary>MEASURE.md section 8: (key, path, SHA-256) of the 26-file cover.</summary>
    private static readonly (string Key, string Path, string Sha256)[] Pins =
    [
        ("bs21/LE", "meshes/vatscameras/stationary.nif", "42d18b56db312fed6ba111fc8abd293a093c384de45d09203da8cb1b206504e1"),
        ("bs34/BE", "meshes/armor/headgear/gambler/gambler_pillbox_03_go.nif", "735aa19326bc8ca9f1d071b4539ca74e9bd497befb5db78ec3202f1dc091e2f7"),
        ("bs34/BE", "meshes/characters/weaponwobbles/scopewobble.nif", "f9465cde9146638ae9ff1557a0b09516fef46e92f278e1cb82f124c8351cd19d"),
        ("bs34/BE", "meshes/terminals/nv_blackjack/nv_blackjack-table.nif", "2b68ed12dbf55c5fdd70db14df18ada91d5dc031a592f0ccfd8f9c70ab132df6"),
        ("bs34/BE", "meshes/terminals/nv_caravan/nv_caravan-table.nif", "2896331ae6ee4491ed413265b7189242c11a66c5a31a0d9b6fafa303055c3fd6"),
        ("bs34/BE", "meshes/terminals/nv_roulette/nv_roulette-table.nif", "041119f4ba2fbfd45cf64b6539ff836ae3cd14a526120b11cf92ef38f25135c5"),
        ("bs34/BE", "meshes/vatscameras/hittargetovershoulderleft.nif", "093ad5e85ee13b969fbfff79f9b34594d977cac08334ce94b950cdd18c9ac9ad"),
        ("bs34/BE", "meshes/vatscameras/l_trightfrontmove.nif", "f15cc03a0e7d4b92439efda2eaf20ecb3d2c35581fecf5b265eae241c242a804"),
        ("bs34/BE", "meshes/vatscameras/ninjacamplayer02.nif", "f469b862b83fd6f0aeb968dfc58a220ffdc5628a791cfc72046d8ecba7882f71"),
        ("bs34/BE", "meshes/vatscameras/rotate.nif", "10891af511d0643c055d2c68e210f1c5842a30a525de6180ef75ab1f65d7a557"),
        ("bs34/BE", "meshes/vatscameras/target-10_200_50.nif", "30a23e1327c243169304ff0f58ad94b8d3b26aa03cbad0dfc12317c375ae05e2"),
        ("bs34/BE", "meshes/vatscameras/target-10_75_-10.nif", "96579a326bdd6fbb6240b5689f084483e9da4e7a6c2a6c55a2e599d0c3324e16"),
        ("bs34/BE", "meshes/weapons/hand2hand/boxingtape_go.nif", "1c5be13b53d245649c3425ec93e9f26846c9d6ee6f6a6a7cbe836b3e50714b7c"),
        ("bs34/LE", "meshes/armor/headgear/gambler/gambler_pillbox_03_go.nif", "0c85454d18b6fcfc4351ae772a84798036326003c51bd2cb346a1a881161478b"),
        ("bs34/LE", "meshes/characters/weaponwobbles/scopewobble.nif", "8d0d281a3f10c6bf7766b08914f320e7d39c32d55223cb92858fb71eeea6009b"),
        ("bs34/LE", "meshes/cutscenecameras/introscene07bear.nif", "e57dff9ce11897ac554f4743296d3a22b36495f711562b0d5ecc22a4db32245b"),
        ("bs34/LE", "meshes/nvdlc01/terminals/nvdlc01_blackjack/nvdlc01_blackjack-table.nif", "49ff4c438ecdf8691e17787db131dd2fd8ce2ae82e73de83d0daae622e80e615"),
        ("bs34/LE", "meshes/nvdlc03/armor/nvdlc03ghosthoodless/nvdlc03hazmatsuitstatic.nif", "09fa0fb89f1b427e88be2d9f3fba872f2f75f3262d31cf93176fcf77ab75bc7a"),
        ("bs34/LE", "meshes/terminals/nv_caravan/nv_caravan-table.nif", "bb4fe62f4c141903fa654f66ec61ca5e9dc404909037fbf21c82b4a3a34f37fb"),
        ("bs34/LE", "meshes/vatscameras/l_trightfrontmove.nif", "2fd51af1cf7644c41273b7855a615f60f2c8f0d220f30288eb9d641d806544bb"),
        ("bs34/LE", "meshes/vatscameras/megatonnukedeathcam.nif", "b3b64b154834694ff2694bf8ebdcaf900663dbe4426db9223cd0448682023180"),
        ("bs34/LE", "meshes/vatscameras/rotate.nif", "1dd89de80d036f904da37a02a39424c97dbd188a5fcf95dd8d3a059040299730"),
        ("bs34/LE", "meshes/vatscameras/snipercamshoot02.nif", "99f7ed35b64f52689ae37463a6183a49802aa712e4d233f1ea1d843529e700fe"),
        ("bs34/LE", "meshes/vatscameras/target-10_75_-10.nif", "82f6f79bdeaf0d670fe7e3ad2e5b990f13186a48b2aac169ce853a92d2ad885a"),
        ("bs34/LE", "meshes/vatscameras/target-5_36_12.nif", "4391cda525d2ada7e197d68957455218b9bb786d9f05ca72b2e970b92866662d"),
        ("bs34/LE", "meshes/weapons/hand2hand/boxingtape_go.nif", "cb7de3e94a3e001ac199b847bb24a801e29c3b5d78b318ebb6c4eca29b677b4a")
    ];

    /// <summary>The twelve edge items MEASURE.md section 8 says the cover reaches.</summary>
    private static readonly string[] EdgeItems =
    [
        "edge:footer-root", "edge:camera-extra-data", "edge:palette-named", "edge:dlc-only", "edge:widest-fov",
        "edge:narrowest-fov", "edge:fov-controller", "edge:fov-controller-under-animated-parent", "edge:under-bip01",
        "edge:aspect-1.7778", "edge:aspect-1.6667", "edge:nifxml-default-top"
    ];

    /// <summary>
    ///     The manifest pins exactly MEASURE.md's 26 files (key, path, SHA-256), every key a 20.2.0.7 user-11 key, every
    ///     role cover. Control: the pin comparison reports a manifest that lost one file.
    /// </summary>
    [Fact]
    public void Manifest_PinsTheMeasuredCover()
    {
        var files = Cut2NifCameraCoverManifest.Files;
        Assert.SkipWhen(files.Count == 0, $"{Cut2NifCameraCoverManifest.RelativePath} is not present.");
        Assert.Empty(PinDifferences(files.Select(f => (f.Key, f.Entry, f.Sha256)).ToList()));
        Assert.All(files, file => Assert.Equal("cover", file.Role));
        Assert.All(files, file => Assert.StartsWith("20.2.0.7/uv11/", file.Key, StringComparison.Ordinal));

        var reduced = files.Skip(1).Select(f => (f.Key, f.Entry, f.Sha256)).ToList();
        Assert.NotEmpty(PinDifferences(reduced));
    }

    /// <summary>
    ///     The 26 class tuples are distinct and the edge items cover MEASURE.md's twelve. Control: a duplicated tuple is
    ///     reported by the same distinctness count.
    /// </summary>
    [Fact]
    public void Manifest_CoversEveryClassTupleAndEdgeItemOnce()
    {
        var path = Cut1aCoverManifest.RepoFile(Cut2NifCameraCoverManifest.RelativePath);
        Assert.SkipWhen(path is null || !File.Exists(path), $"{Cut2NifCameraCoverManifest.RelativePath} is not present.");
        var manifest = JsonNode.Parse(File.ReadAllText(path!))!.AsObject();
        var records = manifest["keys"]!.AsArray().SelectMany(key => key!["files"]!.AsArray()).ToList();
        var tuples = records.Select(record => record!["classTuple"]!.ToJsonString()).ToList();
        Assert.Equal(26, tuples.Count);
        Assert.Equal(26, tuples.Distinct(StringComparer.Ordinal).Count());
        var edges = records.SelectMany(record => record!["edgeItems"]!.AsArray().Select(e => e!.GetValue<string>()))
            .ToHashSet(StringComparer.Ordinal);
        Assert.All(EdgeItems, edge => Assert.Contains(edge, edges));

        List<string> duplicated = [.. tuples, tuples[0]];
        Assert.NotEqual(duplicated.Count, duplicated.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     Every manifest file has one resolved, undeclined expectation record with exactly one probed camera, its occurrences
    ///     and its camera tags. Control: a SHA-256 outside the manifest has no record.
    /// </summary>
    [Fact]
    public void Expectations_HoldOneProbedCameraPerFile()
    {
        var files = Cut2NifCameraCoverManifest.Files;
        Assert.SkipWhen(files.Count == 0 || Cut2NifCameraExpectations.Records.Count == 0,
            "The camera cover manifest or its expectations are not present.");
        Assert.Equal(files.Count, Cut2NifCameraExpectations.Records.Count);
        foreach (var file in files)
        {
            Assert.True(Cut2NifCameraExpectations.Records.TryGetValue(file.Sha256, out var record), $"{file}: no record");
            Assert.Null(record!["unresolved"]);
            Assert.Null(record["declined"]);
            var cameras = record["cameras"]!.AsObject();
            var camera = Assert.Single(cameras).Value!.AsObject();
            Assert.NotEmpty(camera["occurrences"]!.AsArray());
            Assert.True(NifModelOracleSupport.HasTag(record, "camera=perspective"), $"{file}: no camera tag");
        }

        Assert.False(Cut2NifCameraExpectations.Records.ContainsKey(new string('0', 64)));
    }

    /// <summary>Every difference between the manifest's (key, path, SHA-256) list and the pins, in either direction.</summary>
    private static List<string> PinDifferences(IReadOnlyList<(string Key, string Entry, string Sha256)> files)
    {
        var differences = new List<string>();
        var actual = files.Select(f => (Key: f.Key.Replace("20.2.0.7/uv11/", "", StringComparison.Ordinal), f.Entry, f.Sha256))
            .ToHashSet();
        foreach (var pin in Pins)
        {
            if (!actual.Contains(pin))
            {
                differences.Add($"missing {pin}");
            }
        }

        foreach (var file in actual)
        {
            if (!Pins.Contains(file))
            {
                differences.Add($"unexpected {file}");
            }
        }

        return differences;
    }
}
