using System.Globalization;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     Every model a placed object of the two Morrowind Xbox discs names, asked of the disc's own archive as the world
///     view asks (opt-in: RUN_BUCKET_B=1). The counts are read outside the app, by a Python reader of a master's cells
///     and of the archive's hash table (TestOutput/matrix-plan-20261116/MW-XBOX-NAMES-X/oracle/placed.py): the objects
///     whose plain file the disc lacks while both X files are there. Asked by the plain name alone, all of them are
///     missing from the world.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class MorrowindXboxWorldModelsRetailTests
{
    /// <summary>
    ///     The base records (distinct models) and placed objects that an X file answers, by record type, and each such
    ///     model reads as a NIF. On the Steam master no model needs one, so nothing changes there.
    /// </summary>
    [Theory]
    [InlineData("2002", "ACTI 38/159, CREA 50/857, NPC_ 2/242")]
    [InlineData("goty", "ACTI 56/201, CREA 82/1324, DOOR 1/2, LIGH 1/1, NPC_ 2/305")]
    [InlineData("steam", "")]
    public async Task EveryPlacedObjectWithoutItsPlainModelDrawsItsXFile(string build, string expected)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = build switch
        {
            "2002" => Master(RealAssetPaths.Consoles.MorrowindXboxBuild()),
            "goty" => Master(RealAssetPaths.Consoles.MorrowindXboxGotyBuild()),
            _ => RealAssetPaths.Masters.Morrowind()
        };
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind (" + build + ")"));
        var token = TestContext.Current.CancellationToken;
        var records = (await RealAssetEsmCache.LoadAsync(esm, token)).Records;
        var discovery = AssetSourceDiscovery.Discover(esm, includeLooseFiles: true, cancellationToken: token);
        using var archives = MeshArchiveSet.Open(Assert.IsType<AssetSourcePlan>(discovery.MeshPlan));
        // By id and not by the base's number: a dialogue topic can have a creature's id ("mudcrab") and has no model.
        var types = records.GenericRecords
            .Where(static record => record is { EditorId: not null, ModelPath: not null, RecordType: not "BODY" })
            .GroupBy(static record => record.EditorId!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, static group => group.First().RecordType,
                StringComparer.OrdinalIgnoreCase);
        var found = new SortedDictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        var asked = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var placed in records.Cells.SelectMany(static cell => cell.PlacedObjects))
        {
            token.ThrowIfCancellationRequested();
            if (!records.ModelPathIndex.TryGetValue(placed.BaseFormId, out var stored) || stored.Length == 0)
            {
                continue;
            }

            var request = @"meshes\" + stored.Replace('/', '\\').ToLowerInvariant();
            if (!asked.TryGetValue(request, out var answer))
            {
                answer = archives.TryResolvePath(request, out _, out var resolved) && resolved != request
                    ? resolved
                    : null;
                asked[request] = answer;
            }

            if (answer is null)
            {
                continue;
            }

            var type = types.GetValueOrDefault(placed.BaseEditorId ?? "", "?");
            if (!found.TryGetValue(type, out var models))
            {
                found[type] = models = new Dictionary<string, int>(StringComparer.Ordinal);
            }

            models[request] = models.GetValueOrDefault(request) + 1;
        }

        Assert.Equal(expected, string.Join(", ", found.Select(static type => string.Create(
            CultureInfo.InvariantCulture, $"{type.Key} {type.Value.Count}/{type.Value.Values.Sum()}"))));
        foreach (var request in found.Values.SelectMany(static models => models.Keys))
        {
            Assert.True(archives.TryExtractFile(request, out var bytes, out _, out var read), request);
            Assert.StartsWith("x", Path.GetFileName(read), StringComparison.Ordinal);
            Assert.NotNull(NifParser.Parse(bytes));
        }
    }

    private static string? Master(string? build) =>
        build is null ? null : Path.Combine(build, "Data Files", "Morrowind.esm");
}
