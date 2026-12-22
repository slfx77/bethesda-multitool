using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP characters' preview scenes from the install to the scene,
///     against <c>p3-&lt;build&gt;.txt</c> of <c>psp_actors_p15.py</c>
///     (<c>TestOutput/mobile-20261111/PSP-ACTORS/measure/survey/</c>), which shares no code with the reader.
/// </summary>
/// <param name="output">Where each character's scene is written, so that a first run can be read.</param>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspActorPreviewRetailTests(ITestOutputHelper output)
{
    /// <summary>
    ///     Every character with a body makes a scene, and one that names a head is at least 2.0 high (the survey's
    ///     <c>HEADGEO</c>: every head part a character names reaches 2.05 or more, while the four villager bodies stop at
    ///     1.80), so a scene without its head fails on the villagers.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="scenes">The characters with a body.</param>
    /// <param name="heads">Those of them with a head.</param>
    [Theory]
    [InlineData("2006-6-9", 3, 0)]
    [InlineData("2006-11-21", 39, 19)]
    [InlineData("2007-1-31", 33, 12)]
    [InlineData("2007-4-27", 20, 0)]
    public async Task EveryCharacter_PreviewsWithItsHead(string build, int scenes, int heads)
    {
        var made = await ScenesAsync(build);

        Assert.Equal(scenes, made.Count);
        Assert.All(made.Values, static entry => Assert.NotEmpty(entry.Scene.MeshParts));
        var headed = made.Values.Where(static entry => entry.Model.Head is not null).ToList();
        Assert.Equal(heads, headed.Count);
        Assert.All(headed, static entry =>
        {
            Assert.InRange(Height(entry.Scene), 2.0f, 2.3f);
            Assert.Contains(entry.Scene.MeshParts, static part =>
                part.Submesh.DiffuseTexturePath?.StartsWith("psp/1/", StringComparison.Ordinal) == true);
        });
    }

    /// <summary>
    ///     Three characters draw the triangles the files store: the survey's <c>CL</c> lines of 2007-1-31 give MVillager
    ///     1,030 and FemaleVillager 460, Prison_Guard 745 and GuardHead 298, and Zurul_Body 1,239 with no head.
    /// </summary>
    [Fact]
    public async Task Characters_DrawTheStoredTriangles_20070131()
    {
        var made = await ScenesAsync("2007-1-31");

        Assert.Equal(1_030 + 460, Triangles(made["Template_CEnemyBehaviourLoot_MVillager"].Scene));
        Assert.Equal(745 + 298, Triangles(made["Template_CEnemyBehaviourLoot_PrisonGuard"].Scene));
        Assert.Equal(1_239, Triangles(made["Template_CEnemyBehaviourLoot_Zurul"].Scene));
    }

    private static int Triangles(BethesdaViewerScene scene) =>
        scene.MeshParts.Sum(static part => part.Submesh.Triangles.Length / 3);

    /// <summary>The scene's top, in the viewer's frame (Z up); the feet stand at 0.</summary>
    private static float Height(BethesdaViewerScene scene) => scene.Bounds!.Value.Maximum.Z;

    /// <summary>The scenes of a build's characters with a body by EditorID, from the records the app loads.</summary>
    private async Task<Dictionary<string, (OblivionPspActorModel Model, BethesdaViewerScene Scene)>> ScenesAsync(
        string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        var token = TestContext.Current.CancellationToken;
        using var loaded = await ClassicGameAnalyzer.LoadAsync(root, token);
        var list = ClassicActorLists.For(BethesdaGame.OblivionPsp, loaded.Records.GenericRecords);
        Assert.NotNull(list);
        var source = OblivionPspMemberSource.TryOpen(root);
        Assert.NotNull(source);
        await using (source)
        {
            var scenes = new Dictionary<string, (OblivionPspActorModel, BethesdaViewerScene)>(StringComparer.Ordinal);
            foreach (var actor in list.Actors)
            {
                if (actor.OblivionPspModel is not { Body: not null } model)
                {
                    continue;
                }

                var scene = OblivionPspActorPreviewSource.Compose(source, actor.Name, model, token);
                scenes.Add(actor.EditorId, (model, scene));
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{actor.EditorId}: {Triangles(scene)} triangles, top {Height(scene):F3}, {scene.SourceNotes[0]}"));
            }

            return scenes;
        }
    }
}
