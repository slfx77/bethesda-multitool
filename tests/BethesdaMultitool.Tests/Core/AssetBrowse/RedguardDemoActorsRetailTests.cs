using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Every placed actor of the 1998 Redguard demo, drawn from the 3dfx art, the only art it ships (opt-in:
///     RUN_BUCKET_B=1). The actors, the mesh and frame each one rests on and that frame's geometry are read outside the
///     app by a Python reader of ISLAND.RGM and the art folder
///     (TestOutput/matrix-plan-20261116/RG-DEMO-ACTORS/oracle/actors.py): 44 actors, 40 of them resting on a frame
///     other than 0.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class RedguardDemoActorsRetailTests
{
    private const string Build = @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)";

    /// <summary>One line per actor: its label, mesh, frame, triangles, corners and the digest of the corners.</summary>
    [Fact]
    public void EveryPlacedActorRestsOnTheGeometryTheOracleReads()
    {
        var root = RequireGame();
        var token = TestContext.Current.CancellationToken;
        using var meshes = new RedguardFxActorMeshes(
            Path.Combine(root, "..", "3DFX_Art", "fxart", "ISLAND.ROB"), token);
        var lines = new List<string>();
        foreach (var actor in Actors(root, token))
        {
            var mesh = meshes.Resolve(actor.Mesh!, actor.Frame!.Value);
            var corners = mesh.SubMeshes.SelectMany(static part => part.Vertices).ToList();
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{actor.Label}\t{actor.Mesh!.ToUpperInvariant()}\t{actor.Frame}\t") +
                string.Create(CultureInfo.InvariantCulture, $"{Triangles(mesh)}\t{corners.Count}\t{Digest(corners)}"));
        }

        Assert.Equal(44, lines.Count);
        Assert.Equal("87e692f00de5abacab654dad87af385426dbfb853b6f475018814f171ba62755", Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines.Order(StringComparer.Ordinal))))));
    }

    /// <summary>Each actor's picture has its parts and textures, and each of its groups plays.</summary>
    [Fact]
    public void EveryPlacedActorIsDrawnTexturedAndEachGroupPlays()
    {
        var root = RequireGame();
        var token = TestContext.Current.CancellationToken;
        var groups = 0;
        foreach (var actor in Actors(root, token))
        {
            token.ThrowIfCancellationRequested();
            var still = RedguardActorPreviewSource.Load(root, actor, token);
            Assert.NotEmpty(still.MeshParts);
            Assert.All(still.MeshParts, part => Assert.True(
                part.Submesh.DiffuseTexturePath is { } path && still.TryGetGeneratedTexture(path, out _), actor.Label));
            Assert.Contains("ISLAND.ROB uses FXART island.COL from WORLD.INI world 1 (world_palette).",
                still.SourceNotes);

            var catalog = RedguardActorAnimationCatalog.Load(root, actor, token);
            foreach (var group in catalog.Groups)
            {
                var scene = RedguardActorPreviewSource.LoadGroup(root, actor, group, catalog.TicksPerSecond, token);
                var clip = Assert.Single(scene.AnimationClips);
                Assert.IsType<BethesdaViewerMeshFrameSequence>(clip.MeshFrames);
                Assert.Equal(still.MeshParts.Count, scene.RestMeshPartCount);
                groups++;
            }
        }

        Assert.True(groups > 44, groups.ToString(CultureInfo.InvariantCulture));
    }

    private static string RequireGame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.SampleDirectory(Build);
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Redguard demo"));
        return Path.Combine(build, "Game", "Common_Files");
    }

    private static List<RedguardActorModel> Actors(string root, CancellationToken token)
    {
        return
        [
            .. RedguardActors.Build(RedguardMapRecordSource.ReadPlacedActors(root, token)).Actors
                .Select(static actor => actor.RedguardModel!)
        ];
    }

    private static int Triangles(XnGineTriangleMesh mesh)
    {
        return mesh.SubMeshes.Sum(static part => part.Indices.Count) / 3;
    }

    /// <summary>The first 16 digits of the SHA-256 over the corners as stored integers, 256 to a world unit.</summary>
    private static string Digest(List<XnGineVertex> corners)
    {
        var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        foreach (var corner in corners)
        {
            writer.Write((int)MathF.Round(corner.Position.X * 256f));
            writer.Write((int)MathF.Round(corner.Position.Y * 256f));
            writer.Write((int)MathF.Round(corner.Position.Z * 256f));
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes.ToArray()))[..16];
    }
}
