using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Checked-in K2 pins and independent coverage vocabulary; no retail data is required.</summary>
public sealed class Cut2NifK2CoverManifestTests
{
    private static readonly (string Role, string Entry, string Sha256)[] Pins =
    [
        ("declined-control", "meshes/creatures/dog/idleanims/specialidle_sandup.kf", "fdcea4a613fe097cbc86300efe863b0444d2db337258b1176ffb58c173cbda8e"),
        ("kf", "meshes/creatures/ghost/death.kf", "24923bba77a0046c0e219ae506ca568dfe8413c956fea357d3b84c8696e50877"),
        ("kf", "meshes/creatures/wraith/death.kf", "25b0f80fcf8f5b58cf9199fa6f116a09937b74dd434f33f1b2fbbd3d5914619b"),
        ("kf", "meshes/characters/_male/idleanims/ascension.kf", "8245c6daede08b3f1323d18465ec6b15128333a42e7120ac362ea5b3199bb9c0"),
        ("kf", "meshes/creatures/ghost/unequip.kf", "c22d3f4b3e83a944fad70d5d9d63b41c59a268d4d0a968fa0ebf6b91dc6698bc"),
        ("kf", "meshes/creatures/willothewisp/handtohandequip.kf", "7d60fac547cbd7cad318623f60f221162cdcc0356632b892955194eccf00b794"),
        ("kf", "meshes/creatures/baliwog/swimhandtohandattackbackpower.kf", "98b406224ed0797b4a749121964350fe124980b644c6ed7de68490b258357cfc"),
        ("skeleton", "meshes/characters/_male/skeleton.nif", "43de349062d2f57b1e581353f1907f8f70bcd3c92b4fe3bd049989b93572d435"),
        ("skeleton", "meshes/creatures/ghost/skeleton.nif", "7981804aee0a823dd3af1b3840afc20a3e2fde8997448b3a627df4fa905f3af2"),
        ("skeleton", "meshes/creatures/willothewisp/skeleton.nif", "0b1c33cd62e4d74fea1a16837a67dade643ad84a972be25a839b5cfe58a264c1"),
        ("skeleton", "meshes/creatures/wraith/skeleton.nif", "3c0715ce518f4fb82a1c4d6b3d16d30540d9c2f5213e3a03ec019b5480107a3d"),
        ("skeleton", "meshes/creatures/baliwog/skeleton.nif", "35770262db08af739f834c9f9570957ce73f3668e113bb3a9c296403f0d3853a")
    ];

    private static readonly string[] Universe =
    [
        "key:NiBoolData/CONST_KEY",
        "key:NiFloatData/QUADRATIC_KEY",
        "key:NiPosData/QUADRATIC_KEY",
        "target:NiBSplineCompFloatInterpolator/NiGeomMorpherController",
        "target:NiBSplineCompFloatInterpolator/NiPSysEmitterInitialRadiusCtlr",
        "target:NiBSplineCompFloatInterpolator/NiPSysEmitterSpeedCtlr",
        "target:NiBSplineTransformInterpolator/NiTransformController",
        "target:NiBoolInterpolator/NiPSysEmitterCtlr",
        "target:NiBoolInterpolator/NiVisController",
        "target:NiFloatInterpolator/NiAlphaController",
        "target:NiFloatInterpolator/NiFlipController",
        "target:NiFloatInterpolator/NiGeomMorpherController",
        "target:NiFloatInterpolator/NiPSysEmitterCtlr",
        "target:NiFloatInterpolator/NiPSysEmitterDeclinationCtlr",
        "target:NiFloatInterpolator/NiPSysEmitterInitialRadiusCtlr",
        "target:NiFloatInterpolator/NiPSysEmitterLifeSpanCtlr",
        "target:NiFloatInterpolator/NiPSysEmitterSpeedCtlr",
        "target:NiFloatInterpolator/NiTextureTransformController",
        "target:NiPoint3Interpolator/NiMaterialColorController",
        "type:NiBSplineCompFloatInterpolator",
        "type:NiBSplineTransformInterpolator",
        "type:NiBoolData",
        "type:NiBoolInterpolator",
        "type:NiFloatData",
        "type:NiFloatInterpolator",
        "type:NiPoint3Interpolator",
        "type:NiPosData"
    ];

    /// <summary>The twelve measured source identities and roles cannot disappear, be reassigned or be re-pinned.</summary>
    [Fact]
    public void Manifest_PinsTheMeasuredFiles_AndRejectsMissingOrChangedRows()
    {
        var files = Cut2NifK2CoverManifest.Files;
        Assert.SkipWhen(files.Count == 0, $"{Cut2NifK2CoverManifest.RelativePath} is absent.");
        var rows = files.Select(static file => (file.Role, file.Entry, file.Sha256)).ToArray();
        Assert.Equal(Pins, rows);
        Assert.NotEqual(Pins, rows[1..]);
        var changed = rows.ToArray();
        changed[0] = (changed[0].Role, changed[0].Entry, new string('0', 64));
        Assert.NotEqual(Pins, changed);
        Assert.Equal(6, files.Count(static file => file.Role == Cut2NifK2CoverManifest.KfRole));
        Assert.Equal(5, files.Count(static file => file.Role == Cut2NifK2CoverManifest.SkeletonRole));
        Assert.Single(files, static file => file.IsDeclinedControl);
        foreach (var file in files.Where(static file => file.Role == Cut2NifK2CoverManifest.KfRole))
        {
            var pin = Cut2NifK2CoverManifest.RequireSkeleton(file);
            var skeleton = Cut2NifK2CoverManifest.Require(pin.Sha256);
            Assert.Equal(pin.Entry, skeleton.Entry);
            Assert.Equal(Cut2NifK2CoverManifest.SkeletonRole, skeleton.Role);
            Assert.StartsWith(pin.Entry[..(pin.Entry.LastIndexOf('/') + 1)], file.Entry, StringComparison.Ordinal);
        }
    }

    /// <summary>All 27 measured type/key/target elements are covered; removing or corrupting one is detected.</summary>
    [Fact]
    public void Manifest_CoversTheMeasuredVocabulary_WithDiscriminatingControls()
    {
        var path = Cut1aCoverManifest.RepoFile(Cut2NifK2CoverManifest.RelativePath);
        Assert.SkipWhen(path is null || !File.Exists(path), "The K2 manifest is absent.");
        var manifest = JsonNode.Parse(File.ReadAllText(path!))!.AsObject();
        var declared = manifest["universe"]!.AsArray().Select(static node => node!.GetValue<string>()).ToArray();
        Assert.Equal(Universe, declared);
        var rows = manifest["keys"]!.AsArray().SelectMany(static key => key!["files"]!.AsArray())
            .Where(static row => row!["role"]!.GetValue<string>() == Cut2NifK2CoverManifest.KfRole).ToList();
        var actual = rows.SelectMany(static row => row!["elements"]!.AsArray())
            .Select(static node => node!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(27, actual.Count);
        Assert.True(actual.SetEquals(Universe));
        var missing = new HashSet<string>(actual, StringComparer.Ordinal);
        Assert.True(missing.Remove(Universe[0]));
        Assert.False(missing.SetEquals(Universe));
        Assert.True(missing.Add("key:NiBoolData/LINEAR_KEY"));
        Assert.Equal(actual.Count, missing.Count);
        Assert.False(missing.SetEquals(Universe));
        foreach (var row in rows)
        {
            var without = rows.Where(other => !ReferenceEquals(row, other))
                .SelectMany(static other => other!["elements"]!.AsArray())
                .Select(static element => element!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
            Assert.False(without.SetEquals(Universe), $"{row!["entry"]}: redundant cover row.");
        }
    }

    /// <summary>Every pin has the correct oracle shape, including the deliberately unsupported 20.0.0.5 skeleton.</summary>
    [Fact]
    public void Expectations_AreCompletePayloadRecords_WithTheSkeletonBoundaryExplicit()
    {
        var files = Cut2NifK2CoverManifest.Files;
        Assert.SkipWhen(files.Count == 0, "The K2 manifest is absent.");
        Assert.Equal(files.Count, Cut2NifK2Expectations.Records.Count);
        foreach (var file in files)
        {
            var expected = Cut2NifK2Expectations.Require(file);
            Assert.Equal(file.Entry, expected["entry"]!.GetValue<string>());
            Assert.Equal(file.Key, expected["key"]!.GetValue<string>());
            Assert.True(expected["probePayloads"]!.GetValue<bool>());
            Assert.Empty(expected["errors"]!.AsArray());
            if (file.IsDeclinedControl || file.Key.StartsWith("20.0.0.5/", StringComparison.Ordinal))
            {
                Assert.NotNull(expected["declined"]);
                Assert.Null(expected["blockLayout"]);
            }
            else
            {
                Assert.Null(expected["declined"]);
                Assert.Equal(expected["header"]!["blockCount"]!.GetValue<int>(), expected["blockLayout"]!.AsArray().Count);
                if (file.Role == Cut2NifK2CoverManifest.KfRole)
                {
                    Assert.NotEmpty(expected["payloads"]!.AsArray());
                    Assert.Single(expected["sequences"]!.AsObject());
                }
            }
        }

        var unsupported = Assert.Single(files, static file => file.Key.StartsWith("20.0.0.5/", StringComparison.Ordinal));
        Assert.Equal("meshes/creatures/baliwog/skeleton.nif", unsupported.Entry);
        Assert.Single(Cut2NifK2CoverManifest.Skeletons.Values, pin => pin.Sha256 == unsupported.Sha256);
    }
}
