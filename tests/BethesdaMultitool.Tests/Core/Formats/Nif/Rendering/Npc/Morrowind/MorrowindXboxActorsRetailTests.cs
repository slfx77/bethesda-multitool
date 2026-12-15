using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Every actor of the two Morrowind Xbox discs, built from the disc's own master and nameless archive (opt-in:
///     RUN_BUCKET_B=1). The counts, and which file each creature loads, are read outside the app by a Python reader of
///     the master and of the archive's hash table (TestOutput/matrix-plan-20261116/MW-XBOX-ACTORS/oracle/census.py).
///     The discs hold only the x file of every animated creature, which Morrowind.exe loads when its KF is there
///     (<see cref="MorrowindActorComposer.XMeshPath" />): by the plain name alone 257 and 387 creatures are refused.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class MorrowindXboxActorsRetailTests
{
    /// <summary>
    ///     No actor is refused, none loses a part, a shape or a bone, and every texture they name is in the archive.
    ///     The digest is over the sorted lines "creature id, tab, the file it loads", in lower case; two ids of Game
    ///     of the Year are stored with a blank at their end ("skeleton nord "), which the app leaves out.
    /// </summary>
    [Theory]
    [InlineData(false, 2_675, 260, "46b1eda53d52827293ee535d3573404c6c071fbc09f85d0f79561d0bee62058c")]
    [InlineData(true, 3_031, 396, "396a7f7f452207f6d91ac87ad47fa6bad96846c7864eaa1a1905ddf0e72c4200")]
    public async Task EveryActorOfTheDiscBuildsFromItsOwnArchive(bool gameOfTheYear, int npcs, int creatures,
        string creatureFiles)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = gameOfTheYear
            ? RealAssetPaths.Consoles.MorrowindXboxGotyBuild()
            : RealAssetPaths.Consoles.MorrowindXboxBuild();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Morrowind (Xbox)"));
        var token = TestContext.Current.CancellationToken;
        var esm = Path.Combine(build, "Data Files", "Morrowind.esm");
        var records = (await RealAssetEsmCache.LoadAsync(esm, token)).Records;
        var discovery = AssetSourceDiscovery.Discover(esm, includeLooseFiles: true, cancellationToken: token);
        using var archives = MeshArchiveSet.Open(Assert.IsType<AssetSourcePlan>(discovery.MeshPlan));
        var textures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        var problems = new List<string>();
        var people = 0;
        foreach (var record in records.GenericRecords.Where(static record =>
                     record.Tes3 is { Deleted: false, Actor: not null }))
        {
            token.ThrowIfCancellationRequested();
            var plan = MorrowindActorComposer.Compose(records, record.FormId);
            if (plan.IsCreature)
            {
                var file = plan.SkeletonFiles.FirstOrDefault(path => archives.TryResolvePath(path, out _, out _));
                files.Add($"{plan.ActorId}\t{file}".ToLowerInvariant());
            }
            else
            {
                people++;
            }

            var built = MorrowindActorSceneBuilder.Build(plan, archives);
            if (built.Scene is not { } scene)
            {
                problems.Add($"{plan.ActorId}: refused {built.Refusal} {built.RefusalSubject}");
                continue;
            }

            problems.AddRange(built.Skips
                .Where(static skip => skip.Kind is not MorrowindSceneSkipKind.LightNotPlaced)
                .Select(skip => $"{plan.ActorId}: {skip.Kind} {skip.Subject}"));
            textures.UnionWith(scene.MeshParts.Select(static part => part.Submesh.DiffuseTexturePath)
                .OfType<string>().Where(static path => path.Length > 0));
        }

        Assert.Equal((npcs, creatures), (people, files.Count));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
        var lines = string.Join('\n', files.Order(StringComparer.Ordinal));
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lines)));
        Assert.True(string.Equals(creatureFiles, digest, StringComparison.Ordinal),
            digest + Environment.NewLine + lines);

        Assert.NotEmpty(textures);
        using var resolver = new NifTextureResolver(Assert.IsType<AssetSourcePlan>(discovery.TexturePlan));
        var missing = textures.Where(path => resolver.GetTexture(path) is null).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Not loaded: " + string.Join("; ", missing.Take(20)));
    }
}
