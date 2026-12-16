using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Original-LE source geometry composed with a body, clothing and baked FaceGen through the real full-actor path.</summary>
public sealed class SkyrimActorCompositionTests
{
    [Fact]
    public void FullActorUsesBakedFaceOnceAndKeepsOriginalRestSkinAndMaterial()
    {
        using var files = new ActorFiles();
        using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([files.Directory]));
        using var textures = new NifTextureResolver();
        var caches = new NpcCompositionCaches();
        var plan = NpcCompositionPlanner.CreatePlan(Appearance(), meshes, textures, caches,
            new NpcCompositionOptions { IncludeWeapon = false });
        Assert.False(plan.Options.HeadOnly);
        Assert.Null(plan.Head.HeadPreSkinMorphDeltas);
        Assert.Null(plan.Head.HeadPreSkinMorphTarget);
        Assert.Empty(caches.EgmFiles);
        Assert.Empty(caches.EgtFiles);
        var scene = NpcCompositionExportAdapter.BuildNpc(plan, meshes, textures, caches);
        Assert.NotNull(scene);
        Assert.Collection(scene.MeshParts,
            body => Assert.Equal("meshes/body.nif", body.Submesh.SourceNifPath),
            clothing => Assert.Equal("meshes/clothing.nif", clothing.Submesh.SourceNifPath),
            face => Assert.Equal("meshes/baked.nif", face.Submesh.SourceNifPath));
        var baked = scene.MeshParts[2];
        float[] expectedRest = [0, 0, 0, 2, 0, 0, 0, 3, 0];
        ushort[] expectedTriangles = [0, 1, 2];
        Assert.Equal(expectedRest, baked.Submesh.Positions);
        Assert.Equal(expectedTriangles, baked.Submesh.Triangles);
        Assert.Equal(2, baked.Submesh.SourceBlockIndex);
        Assert.Equal(@"textures\k4\base.dds", baked.Submesh.DiffuseTexturePath);
        Assert.NotNull(baked.Skin);
        var joint = Assert.Single(baked.Skin.JointNodeIndices);
        Assert.Equal("Bone_1", scene.Nodes[joint].Name);
        Assert.Equal(1, scene.Nodes[joint].SourceBlockIndex);
        Assert.Equal(-1f, Assert.Single(baked.Skin.InverseBindMatrices).M43);
        Assert.All(baked.Skin.PerVertexInfluences, influences => Assert.Single(influences));
        Assert.DoesNotContain(scene.MeshParts, part => part.Submesh.SourceNifPath == "meshes/base-decoy.nif");
        Assert.Throws<NotSupportedException>(() => NpcCompositionRenderAdapter.BuildNpc(plan, meshes,
            textures, caches, new NpcRenderModelCache()));
    }

    /// <summary>A head that cannot be prepared is left out with a note and the rest is drawn; without any piece there is no person.</summary>
    /// <param name="scenario">What is wrong with the files.</param>
    /// <param name="reason">A word of the note's reason.</param>
    [Theory]
    [InlineData("missing", "baked.nif")]
    [InlineData("rigid", "skin")]
    [InlineData("all", "baked.nif")]
    [InlineData("profile", "profile")]
    public void AHeadThatFailsIsLeftOutWithANote(string scenario, string reason)
    {
        using var files = new ActorFiles();
        switch (scenario)
        {
            case "missing":
                File.Delete(Path.Combine(files.Directory, "meshes", "baked.nif"));
                break;
            case "rigid":
                files.Write("baked.nif", NifK4SkyrimFixtures.Scene());
                break;
            case "all":
                foreach (var name in new[] { "body.nif", "clothing.nif", "baked.nif" })
                {
                    File.Delete(Path.Combine(files.Directory, "meshes", name));
                }
                break;
            case "profile":
                files.Write("baked.nif", NifK4SkyrimFixtures.SceneAtUserVersion(11));
                break;
            default:
                throw new InvalidOperationException("Unknown original source control.");
        }

        using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([files.Directory]));
        using var textures = new NifTextureResolver();
        var caches = new NpcCompositionCaches();
        var plan = NpcCompositionPlanner.CreatePlan(Appearance(), meshes, textures, caches,
            new NpcCompositionOptions { IncludeWeapon = false });
        if (scenario == "all")
        {
            var error = Assert.Throws<NotSupportedException>(() =>
                NpcCompositionExportAdapter.BuildNpc(plan, meshes, textures, caches));
            Assert.Contains(reason, error.Message, StringComparison.OrdinalIgnoreCase);
            return;
        }

        var scene = Assert.IsType<GlbScene>(NpcCompositionExportAdapter.BuildNpc(plan, meshes, textures, caches));
        Assert.Equal(["meshes/body.nif", "meshes/clothing.nif"],
            scene.MeshParts.Select(static part => part.Submesh.SourceNifPath));
        Assert.Contains(scene.SourceNotes, note => note.Contains("baked.nif", StringComparison.Ordinal) &&
            note.Contains(reason, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void PartiallyCoveredSkinRetainsItsSourceUntilExactPartitionSelection()
    {
        var appearance = new NpcAppearance
        {
            Game = BethesdaGame.Skyrim,
            SkinParts = [new EquippedItem { BipedFlags = 0x0C, MeshPath = "meshes/body-and-hands.nif" }]
        };
        var planned = Assert.Single(NpcCompositionPlanner.BuildBodyParts(appearance,
            new NpcCompositionOptions(), 0x04, null, null));
        Assert.Equal("meshes/body-and-hands.nif", planned.MeshPath);
        Assert.Same(appearance.SkinParts[0], planned.SkyrimSource);
    }

    private static NpcAppearance Appearance() => new()
    {
        Game = BethesdaGame.Skyrim,
        NpcFormId = 0x800,
        SkeletonNifPath = "meshes/skeleton.nif",
        FaceGenNifPath = "meshes/baked.nif",
        BaseHeadNifPath = "meshes/base-decoy.nif",
        BaseHeadTriPath = "meshes/not-an-authored-expression.tri",
        HeadPartNifPaths = ["meshes/base-decoy.nif"],
        FaceGenSymmetricCoeffs = [1000],
        FaceGenTextureCoeffs = [1000],
        SkinParts = [new EquippedItem
        {
            BipedFlags = 0x08, MeshPath = "meshes/body.nif",
            SkyrimArmature = new OriginalSkyrimArmature(1, 2, 0x08, 0x08, 0, 1,
                "meshes/body.nif", null, true, false, null)
        }],
        EquippedItems = [new EquippedItem
        {
            BipedFlags = 0x04, MeshPath = "meshes/clothing.nif",
            SkyrimArmature = new OriginalSkyrimArmature(3, 4, 0x04, 0x04, 1, 1,
                "meshes/clothing.nif", null, false, false, null)
        }]
    };

    internal sealed class ActorFiles : IDisposable
    {
        internal string Directory { get; } = Path.Combine(Path.GetTempPath(), "bmt-skyrim-source-" + Guid.NewGuid().ToString("N"));

        internal ActorFiles()
        {
            System.IO.Directory.CreateDirectory(Path.Combine(Directory, "meshes"));
            Write("skeleton.nif", NifK4SkyrimFixtures.SkinnedScene());
            Write("body.nif", NifK4SkyrimFixtures.SkinnedScene(133)); // Original TESV alias, not FO3 gore.
            Write("clothing.nif", NifK4SkyrimFixtures.SkinnedScene());
            Write("baked.nif", NifK4SkyrimFixtures.SkinnedScene());
            Write("base-decoy.nif", NifK4SkyrimFixtures.Scene());
        }

        internal void Write(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(Directory, "meshes", name), bytes);

        public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
    }
}
