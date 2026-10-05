using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in cut-2 slice K1 cover manifest and its expectations against their contract, without any real asset:
///     the 39 pins (role, entry, SHA-256) are exactly the measured ones, transcribed here from the extraction that measured
///     the bound (TestOutput/cut2-nif-k1-20261003, independently of the manifest, so a regenerated manifest that drops,
///     re-pins or re-roles a file fails); the 34 skeletons' block types are exactly the reader's 69-type bound and the
///     five cover files alone reach it; every <c>.kf</c> row pins a skeleton row of its own folder; and every file has one
///     record generated at probe scope <c>cut2</c>, of the shape its role implies.
/// </summary>
public sealed class Cut2NifK1CoverManifestTests
{
    private const string SceneGraphKey = "20.0.0.4/uv11/bs11/LE";
    private const string CollisionBoxEntry = "meshes/triggers/collisionboxstatic.nif";

    /// <summary>The measured pins: (role, entry, SHA-256), from the K1 extraction's index and .kf scan.</summary>
    private static readonly (string Role, string Entry, string Sha256)[] Pins =
    [
        ("cover", "meshes/creatures/clannfear/skeleton.nif",
            "dcbeea4d94bccea8eae9a4456007b07c4bce600e1f20afe947bc0849dd73e2c0"),
        ("cover", "meshes/creatures/ghost/skeleton.nif",
            "7981804aee0a823dd3af1b3840afc20a3e2fde8997448b3a627df4fa905f3af2"),
        ("cover", "meshes/creatures/stormatronach/skeleton.nif",
            "bfd41fdcc70b9435d6893f011fe585b106b170b6b3446d1ddd03295db0966385"),
        ("cover", "meshes/creatures/willothewisp/skeleton.nif",
            "0b1c33cd62e4d74fea1a16837a67dade643ad84a972be25a839b5cfe58a264c1"),
        ("cover", "meshes/creatures/wraith/skeleton.nif",
            "3c0715ce518f4fb82a1c4d6b3d16d30540d9c2f5213e3a03ec019b5480107a3d"),
        ("cover", "meshes/triggers/collisionboxstatic.nif",
            "c2cf45ddec22991fa627bd84b9a3da0b44ddb05ea03c8fdc50f97af80d5fc39d"),
        ("declined-control", "meshes/characters/_1stperson/skeleton.nif",
            "dafcd911371f5622f8119c8503e1316b1262893415d0ac9fa8cb96d30f85903e"),
        ("declined-control", "meshes/creatures/boxtest/skeleton.nif",
            "4399bc67fffcb055049a859eeb8dca7e22669d47376d537a41d34cc1ceb39202"),
        ("kf", "meshes/characters/_male/idleanims/onfire.kf",
            "3251f6c0c8deaaa78001ee4e382621154b1b90195c360809a791f166df748627"),
        ("kf", "meshes/creatures/deer/recoil.kf",
            "5c1d47c1127147fba40475ef8e4a87e03bd77eb2365f33545ef6a3923326ac0e"),
        ("skeleton", "meshes/characters/_male/skeleton.nif",
            "43de349062d2f57b1e581353f1907f8f70bcd3c92b4fe3bd049989b93572d435"),
        ("skeleton", "meshes/characters/_male/skeletonbeast.nif",
            "f7c889f6a0c42b493c312fbd8dc0e0e84d74a6710647190dae15f9408783d92c"),
        ("skeleton", "meshes/creatures/bear/skeleton.nif",
            "16cd824550aad91ae0b88e19d9e0945d4c49248b1971f250ed530188cc5df58a"),
        ("skeleton", "meshes/creatures/boar/skeleton.nif",
            "8adf0df255cc926a01e68fcec51766a789df05a1e7758edd674f23076f65b77f"),
        ("skeleton", "meshes/creatures/daedroth/skeleton.nif",
            "5aa706a5384049dd4822b3ecb291373f5da6c54ca554f7bf7c914ee875b19702"),
        ("skeleton", "meshes/creatures/deer/skeleton.nif",
            "bdabbfbccd28afa5224c226aef7400e3c81810470df0048fde70b3a9cee22f48"),
        ("skeleton", "meshes/creatures/dog/skeleton.nif",
            "2ab0b0a6aa6cb63253d8d2c2557fc831de138ab162088c736b5c4aebac76d1e7"),
        ("skeleton", "meshes/creatures/flameatronach/skeleton.nif",
            "37f615fc0409daa2eced9971cdd870882e08fd743ea2c804cd422bd03641d225"),
        ("skeleton", "meshes/creatures/frostatronach/skeleton.nif",
            "287c2c3a3ba544c583c00cecec035ffdfff38d9f3ea0a2ad3a8938b74f4e639c"),
        ("skeleton", "meshes/creatures/goblin/skeleton.nif",
            "41c8b569d90b0cdc5d4b74c3c9837f57466ce7377edfff9ed0844b3ea5414cc8"),
        ("skeleton", "meshes/creatures/horse/skeleton.nif",
            "343bfbb82e1450caf821fe42c32741a04353ba1987b135f6c44e6ef51e86236c"),
        ("skeleton", "meshes/creatures/imp/skeleton.nif",
            "210448bc163eeb120639dc9db975c9202b6e1d6b3df56d1ff66f32fcf372f685"),
        ("skeleton", "meshes/creatures/landdreugh/skeleton.nif",
            "82ab7ae8b7bf0159812c6f14e08d4fbff8249f2a5bbfba44c2b72dcdb1360332"),
        ("skeleton", "meshes/creatures/lich/skeleton.nif",
            "b46f45dec5e75808b10f0b2f663d8e03868b695aa60775f1f699a496217f6f9f"),
        ("skeleton", "meshes/creatures/mehrunesdagon/skeleton.nif",
            "4b48a44626279f66ccb72565dc7fef8d36ebd1c3bc384cb8d76257d062b736c7"),
        ("skeleton", "meshes/creatures/minotaur/skeleton.nif",
            "600e3482ac9c3cf79f88da67c348d2dcced6311e9b62408b251c781ee7b15fc9"),
        ("skeleton", "meshes/creatures/mountainlion/skeleton.nif",
            "9095d8f13357e0b9d3c5d44ff6d6951869975c90d3471d6ed19d2180af2beb9a"),
        ("skeleton", "meshes/creatures/mudcrab/skeleton.nif",
            "6586543e8149c7db597e017a0bccdbf5c122ef99a417761c041c74540394df10"),
        ("skeleton", "meshes/creatures/ogre/skeleton.nif",
            "81b7ebe4c736f709ae92a970b560f6bf35cf2f1b035f5ca91b5fa8c541361656"),
        ("skeleton", "meshes/creatures/rat/skeleton.nif",
            "e2223dded41f72792387f2c42163a5318d5f005b02851bd55de65a00df77d0fc"),
        ("skeleton", "meshes/creatures/scamp/skeleton.nif",
            "1569f1b6007cc2e26706710fbec2c4ec74a82a72545e1786614eb455b1f34883"),
        ("skeleton", "meshes/creatures/sheep/skeleton.nif",
            "d6ddba8f2d6fc403334c44171918774d85215c28b476752759a37f5f33d5cc27"),
        ("skeleton", "meshes/creatures/skeleton/skeleton.nif",
            "2b20eb7c173d3b8cf20c22f4952f93f2fdb8769768f9546dd35fde8a9b6f2abc"),
        ("skeleton", "meshes/creatures/slaughterfish/skeleton.nif",
            "acbbcfdedbe2771975e554e0acef51e40a4d399b26a6ef62d30621106f7b9fc7"),
        ("skeleton", "meshes/creatures/spiderdaedra/skeleton.nif",
            "b45be966ebf2241086d27da0577334bd4ae2ea639e6f1b2c45eb656f71eca705"),
        ("skeleton", "meshes/creatures/spriggan/skeleton.nif",
            "baae26eea2ff43d9391ca611b059e1b9f5c04432468c4f9703c9d65bd74fad10"),
        ("skeleton", "meshes/creatures/troll/skeleton.nif",
            "71228ee04643294d0124128271048ec437e74be8fe68a007d51f2234b60e1485"),
        ("skeleton", "meshes/creatures/xivilai/skeleton.nif",
            "b7ab61beef19435deeede29caf2a100419850d3a4e6ef5304ecdff87bfd597eb"),
        ("skeleton", "meshes/creatures/zombie/skeleton.nif",
            "73caa872746742e8ce747e4d4a4f67377be161dff0aa8feb17e5841d3efb0aed")
    ];

    /// <summary>
    ///     The manifest pins exactly the 39 measured files with their roles, every scene graph at the K1 key. Controls: the
    ///     pin comparison reports a manifest that lost one file, and one whose first file changed role.
    /// </summary>
    [Fact]
    public void Manifest_PinsTheMeasuredFiles()
    {
        var files = Cut2NifK1CoverManifest.Files;
        Assert.SkipWhen(files.Count == 0, $"{Cut2NifK1CoverManifest.RelativePath} is not present.");
        var rows = files.Select(static f => (f.Role, f.Entry, f.Sha256)).ToList();
        Assert.Empty(PinDifferences(rows));
        Assert.All(files.Where(Cut2NifK1CoverManifest.IsSceneGraph),
            static file => Assert.Equal(SceneGraphKey, file.Key));
        Assert.All(files.Where(static f => f.IsAnimationStream),
            static file => Assert.StartsWith("20.0.0.4/uv1", file.Key, StringComparison.Ordinal));

        Assert.NotEmpty(PinDifferences(rows.Skip(1).ToList()));
        var reroled = rows.Select((row, i) => i == 0 ? (Role: OtherRole(row.Role), row.Entry, row.Sha256) : row)
            .ToList();
        Assert.NotEmpty(PinDifferences(reroled));
    }

    /// <summary>
    ///     The 34 Oblivion skeletons use exactly the reader's bound (<see cref="NifModelProbe.LegacySceneGraphBlockTypes" />),
    ///     the five cover skeletons alone reach all of it, collisionboxstatic.nif's nine types lie inside it, and the
    ///     manifest's universe is the bound. Control: without any one of the five cover files the union falls short, so
    ///     the equality is not vacuous (and the cover is minimal by inclusion).
    /// </summary>
    [Fact]
    public void Manifest_SkeletonTypesAreTheReaderBound_AndTheFiveCoverFilesReachIt()
    {
        var path = Cut1aCoverManifest.RepoFile(Cut2NifK1CoverManifest.RelativePath);
        Assert.SkipWhen(path is null || !File.Exists(path), $"{Cut2NifK1CoverManifest.RelativePath} is not present.");
        var manifest = JsonNode.Parse(File.ReadAllText(path!))!.AsObject();
        var rows = manifest["keys"]!.AsArray().SelectMany(static key => key!["files"]!.AsArray())
            .Select(static row => row!.AsObject()).ToList();
        var bound = NifModelProbe.LegacySceneGraphBlockTypes.ToHashSet(StringComparer.Ordinal);
        Assert.Equal(69, bound.Count);

        var skeletons = rows.Where(static row => IsSceneGraphRole(row) &&
                                                 Text(row, "source").Contains("Oblivion", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(34, skeletons.Count);
        Assert.True(bound.SetEquals(skeletons.SelectMany(Types)), "the 34 skeletons' types are not the bound");
        var cover = skeletons.Where(static row => Text(row, "role") == Cut2NifK1CoverManifest.CoverRole).ToList();
        Assert.Equal(5, cover.Count);
        Assert.True(bound.SetEquals(cover.SelectMany(Types)), "the five cover skeletons do not reach the bound");
        foreach (var row in cover)
        {
            Assert.False(bound.SetEquals(cover.Where(other => !ReferenceEquals(other, row)).SelectMany(Types)),
                $"{Text(row, "entry")}: the cover reaches the bound without it.");
        }

        var box = Assert.Single(rows, static row => Text(row, "entry") == CollisionBoxEntry);
        var boxTypes = Types(box).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(9, boxTypes.Count);
        Assert.Subset(bound, boxTypes);
        Assert.Equal(bound.Order(StringComparer.Ordinal),
            manifest["blockTypeUniverse"]!.AsArray().Select(static t => t!.GetValue<string>()));
        Assert.True(manifest["totals"]!["typeCoverProvedMinimal"]!.GetValue<bool>());
    }

    /// <summary>
    ///     Each <c>.kf</c> row pins a scene-graph row of the manifest by entry and SHA-256, in the <c>.kf</c>'s own folder
    ///     or an ancestor. Control: a pin with one digit of its SHA-256 changed names no manifest row.
    /// </summary>
    [Fact]
    public void Manifest_EveryKfPinsASkeletonRowOfItsFolder()
    {
        var files = Cut2NifK1CoverManifest.Files;
        Assert.SkipWhen(files.Count == 0, $"{Cut2NifK1CoverManifest.RelativePath} is not present.");
        var kfs = files.Where(static f => f.Role == Cut2NifK1CoverManifest.KfRole).ToList();
        Assert.Equal(2, kfs.Count);
        foreach (var kf in kfs)
        {
            var pin = Cut2NifK1CoverManifest.RequireSkeleton(kf);
            var skeleton = Cut2NifK1CoverManifest.Require(pin.Sha256);
            Assert.Equal(pin.Entry, skeleton.Entry);
            Assert.True(Cut2NifK1CoverManifest.IsSceneGraph(skeleton), $"{kf}: the pinned skeleton is a {skeleton.Role} row.");
            var folder = pin.Entry[..(pin.Entry.LastIndexOf('/') + 1)];
            Assert.StartsWith(folder, kf.Entry, StringComparison.Ordinal);
        }

        var pin0 = Cut2NifK1CoverManifest.RequireSkeleton(kfs[0]).Sha256;
        var changed = (pin0[0] == '0' ? "1" : "0") + pin0[1..];
        Assert.Throws<InvalidOperationException>(() => Cut2NifK1CoverManifest.Require(changed));
    }

    /// <summary>
    ///     Every manifest file has one resolved record generated at probe scope <c>cut2</c>: a decline control declined by
    ///     its own version (not the 20.0.0.4 key); a scene graph walked without error or unparsed type, every parsed
    ///     NiAVObject in its node graph and the footer naming block 0; a <c>.kf</c> walked with one sequence and no node.
    ///     Control: a SHA-256 outside the manifest has no record.
    /// </summary>
    [Fact]
    public void Expectations_HoldOneScopeCut2RecordPerFile()
    {
        var files = Cut2NifK1CoverManifest.Files;
        Assert.SkipWhen(files.Count == 0 || Cut2NifK1Expectations.Records.Count == 0,
            "The K1 cover manifest or its expectations are not present.");
        Assert.Equal(files.Count, Cut2NifK1Expectations.Records.Count);
        foreach (var file in files)
        {
            Assert.True(Cut2NifK1Expectations.Records.TryGetValue(file.Sha256, out var record), $"{file}: no record");
            Assert.Null(record!["unresolved"]);
            Assert.Equal(Cut2NifK1Expectations.Scope, record["probeScope"]!.GetValue<string>());
            if (file.IsDeclinedControl)
            {
                var declined = record["declined"]!.GetValue<string>();
                Assert.StartsWith("version 10.", declined, StringComparison.Ordinal);
                Assert.Null(record["nodeGraph"]);
                continue;
            }

            Assert.Null(record["declined"]);
            Assert.Empty(record["errors"]!.AsArray());
            Assert.Empty(record["unparsedTypes"]!.AsArray());
            if (file.IsAnimationStream)
            {
                Assert.Single(record["sequences"]!.AsObject());
                Assert.Null(record["nodeGraph"]);
                continue;
            }

            var graph = record["nodeGraph"]!.AsObject();
            Assert.NotEmpty(graph);
            Assert.Equal(record["avObjects"]!.AsObject().Count, graph.Count);
            Assert.Equal(new[] { 0 }, record["footerRoots"]!.AsArray().Select(static r => r!.GetValue<int>()));
        }

        Assert.False(Cut2NifK1Expectations.Records.ContainsKey(new string('0', 64)));
    }

    /// <summary>Every difference between the manifest's (role, entry, SHA-256) list and the pins, in either direction.</summary>
    private static List<string> PinDifferences(IReadOnlyList<(string Role, string Entry, string Sha256)> rows)
    {
        var differences = new List<string>();
        var actual = rows.ToHashSet();
        foreach (var pin in Pins)
        {
            if (!actual.Contains(pin))
            {
                differences.Add($"missing {pin}");
            }
        }

        foreach (var row in actual)
        {
            if (!Pins.Contains(row))
            {
                differences.Add($"unexpected {row}");
            }
        }

        if (rows.Count != Pins.Length)
        {
            differences.Add($"{rows.Count} rows for {Pins.Length} pins");
        }

        return differences;
    }

    /// <summary>A role other than <paramref name="role" />, for the re-role control.</summary>
    private static string OtherRole(string role)
    {
        return role == Cut2NifK1CoverManifest.SkeletonRole
            ? Cut2NifK1CoverManifest.CoverRole
            : Cut2NifK1CoverManifest.SkeletonRole;
    }

    private static bool IsSceneGraphRole(JsonObject row)
    {
        return Text(row, "role") is Cut2NifK1CoverManifest.CoverRole or Cut2NifK1CoverManifest.SkeletonRole;
    }

    private static IEnumerable<string> Types(JsonObject row)
    {
        return row["blockTypes"]!.AsArray().Select(static t => t!.GetValue<string>());
    }

    private static string Text(JsonObject row, string name)
    {
        return row[name]!.GetValue<string>();
    }
}
