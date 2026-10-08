using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Compares real C# scene documents against the retained independent Python source walker. Set
///     BMT_BS6_SCENE_ORACLE to the reviewed oracle_all.json of <c>tools/scripts/bs6_scene_oracle.py</c> (version 3); it
///     contains all matrices and wrong-reading controls, not C# output. The source fixture still resolves through the
///     shared retail helpers.
/// </summary>
/// <remarks>
///     The oracle's truth is GAME.EXE's placement rule (RE-27) in the XnGine reader's half-turn frame, [Q R Q | 256 Q P]
///     with R = Rz(Z) Rx(X) Ry(-Y) and Q = diag(1, -1, -1). Each control is a wrong reading the documents must NOT match,
///     with the number of resolved placements it moves (what it rejects): "negated" (all three angles negated),
///     "turn360" (360 units per turn), "orderXY" (X applied before Y), "yRotationUnnegated" (the raw Y sign, Rz Rx Ry(+Y):
///     it moves exactly the placements whose Y is not a multiple of 1,024, which L8's 7volc ring, all ANGS (512, 0, 0),
///     cannot see), "frameF" (the true rotation in the reader's former (X, -Y, Z) frame, [F R F | 256 F P] with
///     F = diag(1, -1, 1): the mirror image; it coincides with the truth only where F R F = Q R Q and POSI z is 0, ten
///     retail placements) and "placementMirror" ([Q R F | 256 Q P], determinant -1: a reflection in every placement; it
///     moves every one). A flat's one control is "frameF", [I | 256 F P], equal to the truth only where POSI z is 0 (two
///     retail flats, both markers). Every placed object's linear part must also have determinant +1. Since version 3 the
///     oracle also applies GAME.EXE's nine marker tests on its own (2026-10-07): a marker FLAD must have no node and a
///     marker row of the same kind, and only the drawn flats (90 of 2,272; L8 17 of 112) are placed.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Bs6SceneRetailTests
{
    /// <summary>
    ///     L8 and the complete 45-level set pin separate source, valid, resolved, drawn-flat and marker counts, and the
    ///     number of resolved placements (and drawn flats) each control reading moves.
    /// </summary>
    [Theory]
    [InlineData(true, 1, 248, 248, 248, 17, 95, new[] { 142, 151, 16, 34, 248, 248 }, 17)]
    [InlineData(false, 45, 7428, 7426, 7265, 90, 2182, new[] { 4296, 4646, 1432, 1704, 7255, 7265 }, 90)]
    public async Task Documents_MatchIndependentPlacementOracle(bool onlyL8, int expectedLevels, int expectedObjects,
        int expectedValid, int expectedResolved, int expectedFlats, int expectedMarkers, int[] controls,
        int flatFrameControl)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Battlespire GAMEDATA"));
        var oraclePath = Environment.GetEnvironmentVariable("BMT_BS6_SCENE_ORACLE");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(oraclePath) || !File.Exists(oraclePath),
            "Set BMT_BS6_SCENE_ORACLE to the reviewed independent oracle_all.json receipt.");
        var archivePath = Path.Combine(root, "BS6.BSA");
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage("BS6.BSA"));
        using var oracle = JsonDocument.Parse(await File.ReadAllBytesAsync(oraclePath,
            TestContext.Current.CancellationToken));
        Assert.Equal("bs6_scene_oracle/3", oracle.RootElement.GetProperty("oracle").GetString());
        Assert.Equal(45, oracle.RootElement.GetProperty("levels").GetArrayLength());
        using var archive = ArchiveReader.Open(archivePath);
        await using var companions = ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);
        var levels = 0;
        var objects = 0;
        var valid = 0;
        var resolved = 0;
        var flats = 0;
        var markers = 0;
        string[] readings = ["negated", "turn360", "orderXY", "yRotationUnnegated", "frameF", "placementMirror"];
        var controlDifferences = new int[readings.Length];
        var flatControlDifferences = 0;
        var spy = new XnGineTextureTestSupport.SpyCodec();
        foreach (var expected in oracle.RootElement.GetProperty("levels").EnumerateArray())
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var name = expected.GetProperty("name").GetString()!;
            if (onlyL8 && !string.Equals(name, "L8.BS6", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var entry = Assert.Single(archive.ListFiles(), candidate =>
                string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
            var bytes = archive.ExtractBounded(entry, Bs6SceneModelReader.MaximumSourceBytes);
            Assert.Equal(expected.GetProperty("length").GetInt32(), bytes.Length);
            var document = Bs6SceneTestSupport.Read(bytes, codec: spy, resolver: companions.ResolveAsync,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), document.SourceProvenance!.Sha256);
            var placed = document.Nodes.Where(static node =>
                node.Name.StartsWith("object:", StringComparison.Ordinal) ||
                node.Name.StartsWith("flat:", StringComparison.Ordinal)).ToDictionary(static node => node.Name,
                StringComparer.Ordinal);
            using var nativeObjects = JsonDocument.Parse(Assert.Single(document.NativeStates,
                static row => row.Kind == Bs6SceneNativeState.PlacementsKind).PayloadJson);
            var objectRows = nativeObjects.RootElement.GetProperty("placements");
            Assert.Equal(expected.GetProperty("objects").GetInt32(), objectRows.GetArrayLength());
            var levelResolved = 0;
            var levelFlats = 0;
            foreach (var row in expected.GetProperty("placements").EnumerateArray())
            {
                var ordinal = row.GetProperty("ordinal").GetInt32();
                var native = objectRows[ordinal];
                foreach (var field in new[] { "idnb", "idfi" })
                {
                    Assert.Equal(row.GetProperty(field).GetInt32(), native.GetProperty(field).GetInt32());
                }

                foreach (var field in new[] { "posi", "angs" })
                {
                    Assert.Equal(row.GetProperty(field).EnumerateArray().Select(static value => value.GetInt32()),
                        native.GetProperty(field).EnumerateArray().Select(static value => value.GetInt32()));
                }

                objects++;
                if (row.GetProperty("placed").GetBoolean())
                {
                    valid++;
                }

                var identity = "object:" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!row.GetProperty("resolved").GetBoolean())
                {
                    Assert.False(placed.ContainsKey(identity));
                    Assert.Equal(JsonValueKind.Null, native.GetProperty("identity").ValueKind);
                    continue;
                }

                Assert.Equal(identity, native.GetProperty("identity").GetString());
                Assert.True(placed.TryGetValue(identity, out var node), name + ": " + identity);
                Assert.NotNull(node);
                var matrices = row.GetProperty("matrix");
                Bs6SceneTestSupport.MatrixMatches(node.LocalTransform, Numbers(matrices.GetProperty("true")));
                var determinant = Bs6SceneTestSupport.LinearDeterminant(node.LocalTransform);
                Assert.True(Math.Abs(determinant - 1) <= 0.00001, $"{name}: {identity} determinant {determinant:R}");
                for (var control = 0; control < readings.Length; control++)
                {
                    var wrong = Numbers(matrices.GetProperty(readings[control]));
                    if (Bs6SceneTestSupport.MaxLaneDifference(node.LocalTransform, wrong) > 0.0001)
                    {
                        controlDifferences[control]++;
                    }
                }

                levelResolved++;
            }

            using var nativeFlats = JsonDocument.Parse(Assert.Single(document.NativeStates,
                static row => row.Kind == Bs6SceneNativeState.FlatsKind).PayloadJson);
            var flatRows = nativeFlats.RootElement.GetProperty("flats");
            var levelMarkers = 0;
            foreach (var flat in expected.GetProperty("flats").EnumerateArray())
            {
                var ordinal = flat.GetProperty("ordinal").GetInt32();
                var identity = "flat:" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (flat.GetProperty("marker").GetString() is { } kind)
                {
                    Assert.False(placed.ContainsKey(identity), name + ": marker " + identity + " is drawn");
                    Assert.Equal(kind, flatRows[ordinal].GetProperty("marker").GetString());
                    Assert.Equal(0x22, flatRows[ordinal].GetProperty("objectType").GetInt32());
                    levelMarkers++;
                    continue;
                }

                Assert.True(flat.GetProperty("drawn").GetBoolean());
                Assert.True(placed.TryGetValue(identity, out var node), name + ": " + identity);
                Assert.NotNull(node);
                Bs6SceneTestSupport.MatrixMatches(node.LocalTransform, Numbers(flat.GetProperty("matrix")));
                var mirrored = Numbers(flat.GetProperty("controls").GetProperty("frameF"));
                if (Bs6SceneTestSupport.MaxLaneDifference(node.LocalTransform, mirrored) > 0.0001)
                {
                    flatControlDifferences++;
                }

                Assert.NotNull(document.Nodes[Assert.Single(node.Children)].Billboard);
                levelFlats++;
            }

            Assert.Equal(expected.GetProperty("resolved").GetInt32(), levelResolved);
            Assert.Equal(expected.GetProperty("flatsDrawn").GetInt32(), levelFlats);
            Assert.Equal(expected.GetProperty("flatMarkers").GetInt32(), levelMarkers);
            using var nativeMarkers = JsonDocument.Parse(Assert.Single(document.NativeStates,
                static row => row.Kind == Bs6SceneNativeState.MarkersKind).PayloadJson);
            Assert.Equal(levelMarkers, nativeMarkers.RootElement.GetProperty("markers").GetArrayLength());
            Assert.Equal(levelResolved + levelFlats, placed.Count);
            levels++;
            resolved += levelResolved;
            flats += levelFlats;
            markers += levelMarkers;
        }

        Assert.Equal((expectedLevels, expectedObjects, expectedValid, expectedResolved, expectedFlats, expectedMarkers),
            (levels, objects, valid, resolved, flats, markers));
        Assert.Equal(controls, controlDifferences);
        Assert.Equal(flatFrameControl, flatControlDifferences);
        Assert.Equal(0, spy.Calls);
    }

    /// <summary>Reads the independent oracle's complete matrix without applying production transform rules.</summary>
    private static double[] Numbers(JsonElement matrix)
    {
        return matrix.EnumerateArray().Select(static value => value.GetDouble()).ToArray();
    }
}
