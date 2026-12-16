using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Every model of a Morrowind expansion's own archive, read in place from the CD's installer cabinets as Explore's
///     Assets shows it, against counts read outside the app (TestOutput/matrix-plan-20261116/MW-EXP-MODELS/oracle, a
///     reader of the cabinets, the archives and the texture names in the models' bytes).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class InstallerExpansionModelsRetailTests
{
    /// <summary>
    ///     The models with nothing to draw as a mesh. Tribunal: three particle effects, whose only shapes are a hidden
    ///     box and two editor markers, and an editor marker. Bloodmoon: two particle effects and an empty node.
    /// </summary>
    private static readonly Dictionary<string, string[]> WithoutMesh = new()
    {
        ["Tribunal.bsa"] =
        [
            @"meshes\amalexia_summon.nif", @"meshes\i\act_poison_steam.nif", @"meshes\x\editormarker_box_02.nif",
            @"meshes\x\ex_mh_pav_water_spray.nif"
        ],
        ["Bloodmoon.bsa"] = [@"meshes\blizzard.nif", @"meshes\snow.nif", @"meshes\wolf\hair.nif"]
    };

    /// <summary>
    ///     Each model's bytes are the archive's, each that holds a mesh prepares one, and each texture its parts are
    ///     drawn with is found, but for the names no archive on the disc holds. Near miss: the expansion's archive
    ///     alone, where 67 of Tribunal's 515 names and 76 of Bloodmoon's 492 have no file.
    /// </summary>
    /// <param name="build">The disc.</param>
    /// <param name="archive">The expansion's archive.</param>
    /// <param name="models">Its models.</param>
    /// <param name="digest">The digest of every model's path and SHA-256, by path.</param>
    /// <param name="missing">Each model and the texture its parts name that no archive on the disc holds.</param>
    [Theory]
    [InlineData("The Elder Scrolls III - Tribunal (2002-10-30, PC - Final)", "Tribunal.bsa", 621, "e252b4309ad780f9",
        @"meshes\i\in_om_wall_pillar.nif tx_stone_base04.dds")]
    [InlineData("The Elder Scrolls III - Tribunal (2003-9-12, PC - Final)", "Tribunal.bsa", 621, "e252b4309ad780f9",
        @"meshes\i\in_om_wall_pillar.nif tx_stone_base04.dds")]
    [InlineData("The Elder Scrolls III - Bloodmoon (2003-5-1, PC - Final)", "Bloodmoon.bsa", 901, "94a34fe04a94d0cd",
        @"meshes\f\terrain_rock_bm_55.nif tx_bm_snowrock_01.dds",
        @"meshes\f\terrain_rock_bm_58.nif tx_bm_snowrock_01.dds",
        @"meshes\i\bm_colony_stoneoven_02.nif tx_s_stone_edges.dds")]
    public void EveryModelOfTheExpansion_PreparesWithTheDiscsTextures(string build, string archive, int models,
        string digest, params string[] missing)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile($@"Builds\{build}\data1.hdr");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(build));
        var token = TestContext.Current.CancellationToken;

        using var session = AssetBrowseSession.OpenArchive(path, cancellationToken: token);
        var nodes = Models(session.Root)
            .Where(node => node.Source.EndsWith(archive, StringComparison.OrdinalIgnoreCase))
            .Select(node => (Node: node, Path: ModelPath(node))).OrderBy(model => model.Path, StringComparer.Ordinal)
            .ToList();
        var lines = new List<string>();
        var unprepared = new List<string>();
        var absent = new List<string>();
        var found = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        NifGpuTextureResolver? textures = null;
        try
        {
            foreach (var (node, name) in nodes)
            {
                token.ThrowIfCancellationRequested();
                var result = AssetNifPreviewSource.Load(session, node, token, out var hash, out _);
                lines.Add($"{name} {hash}");
                if (result.Scene is not { } scene || scene.MeshParts.Count == 0)
                {
                    unprepared.Add(name);
                    continue;
                }

                textures ??= new NifGpuTextureResolver(Assert.IsType<AssetSourcePlan>(scene.TexturePlan));
                foreach (var texture in scene.MeshParts.Select(static part => part.Submesh.DiffuseTexturePath)
                             .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!found.TryGetValue(texture, out var read))
                    {
                        found[texture] = read = textures.GetTexture(texture) is not null;
                        textures.Release(texture);
                    }

                    if (!read)
                    {
                        absent.Add($"{name} {Path.GetFileName(texture).ToLowerInvariant()}");
                    }
                }
            }
        }
        finally
        {
            textures?.Dispose();
        }

        Assert.Equal(models, nodes.Count);
        Assert.Equal(digest, Digest(lines));
        Assert.Equal(WithoutMesh[archive], unprepared);
        Assert.Equal(missing, absent);
        Assert.InRange(found.Count, 300, 515);
    }

    private static IEnumerable<AssetNode> Models(AssetNode node)
    {
        return AssetNifPreviewSource.IsCandidate(node) ? [node] : node.Children.SelectMany(Models);
    }

    private static string ModelPath(AssetNode node)
    {
        var path = node.VirtualPath.Replace('/', '\\').ToLowerInvariant();
        return path[path.IndexOf(@"meshes\", StringComparison.Ordinal)..];
    }

    private static string Digest(IEnumerable<string> lines)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..16];
    }
}
