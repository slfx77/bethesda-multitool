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
///     BMT_BS6_SCENE_ORACLE to the reviewed oracle_all.json; it contains all matrices and wrong-reading controls,
///     not C# output. The source fixture still resolves through the shared retail helpers.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Bs6SceneRetailTests
{
    /// <summary>L8 and the complete 45-level set pin separate source, valid, resolved and flat counts.</summary>
    [Theory]
    [InlineData(true, 1, 248, 248, 248, 112, 142, 151, 16)]
    [InlineData(false, 45, 7428, 7426, 7265, 2272, 4296, 4646, 1432)]
    public async Task Documents_MatchIndependentPlacementOracle(bool onlyL8, int expectedLevels, int expectedObjects,
        int expectedValid, int expectedResolved, int expectedFlats, int negated, int turn360, int swapped)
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
        Assert.Equal("bs6_scene_oracle/1", oracle.RootElement.GetProperty("oracle").GetString());
        Assert.Equal(45, oracle.RootElement.GetProperty("levels").GetArrayLength());
        using var archive = ArchiveReader.Open(archivePath);
        await using var companions = ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);
        var levels = 0;
        var objects = 0;
        var valid = 0;
        var resolved = 0;
        var flats = 0;
        string[] readings = ["negated", "turn360", "orderXY"];
        int[] controlDifferences = [0, 0, 0];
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
                var actual = Bs6SceneTestSupport.ColumnRows(node.LocalTransform);
                for (var control = 0; control < readings.Length; control++)
                {
                    var wrong = Numbers(matrices.GetProperty(readings[control]));
                    if (actual.Zip(wrong, static (a, b) => Math.Abs(a - b)).Max() > 0.0001)
                    {
                        controlDifferences[control]++;
                    }
                }

                levelResolved++;
            }

            foreach (var flat in expected.GetProperty("flats").EnumerateArray())
            {
                var identity = "flat:" + flat.GetProperty("ordinal").GetInt32()
                    .ToString(System.Globalization.CultureInfo.InvariantCulture);
                Assert.True(flat.GetProperty("spriteResolves").GetBoolean());
                Assert.True(placed.TryGetValue(identity, out var node), name + ": " + identity);
                Assert.NotNull(node);
                Bs6SceneTestSupport.MatrixMatches(node.LocalTransform, Numbers(flat.GetProperty("matrix")));
                Assert.NotNull(document.Nodes[Assert.Single(node.Children)].Billboard);
                levelFlats++;
            }

            Assert.Equal(expected.GetProperty("resolved").GetInt32(), levelResolved);
            Assert.Equal(expected.GetProperty("flatCount").GetInt32(), levelFlats);
            Assert.Equal(levelResolved + levelFlats, placed.Count);
            levels++;
            resolved += levelResolved;
            flats += levelFlats;
        }

        Assert.Equal((expectedLevels, expectedObjects, expectedValid, expectedResolved, expectedFlats),
            (levels, objects, valid, resolved, flats));
        Assert.Equal(new[] { negated, turn360, swapped }, controlDifferences);
        Assert.Equal(0, spy.Calls);
    }

    /// <summary>Reads the independent oracle's complete matrix without applying production transform rules.</summary>
    private static double[] Numbers(JsonElement matrix)
    {
        return matrix.EnumerateArray().Select(static value => value.GetDouble()).ToArray();
    }
}
