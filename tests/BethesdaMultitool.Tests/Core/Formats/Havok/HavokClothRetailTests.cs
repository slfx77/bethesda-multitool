// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Havok.Cloth;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>
///     Retail Fallout 4 and 76 cloths, each run in its Animate state on its own skeleton's reference pose, put every cloth
///     bone on its reference transform, as closely as the cloth's stored pose matches its skinned mesh.
/// </summary>
/// <param name="output">Receives each cloth's worst difference.</param>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class HavokClothRetailTests(ITestOutputHelper output)
{
    private static readonly string[] Fallout4Archives = ["Fallout4 - Meshes.ba2", "DLCCoast - Main.ba2"];

    private static readonly string[] Fallout76Archives =
        ["SeventySix - Meshes.ba2", "SeventySix - 00UpdateMain.ba2", "SeventySix - 01UpdateMain.ba2"];

    /// <summary>Mrs. Claus's dress (Fallout 76, a 2015.1 tag file) skins in object space; the skirt gathers 474 of its 508 vertices.</summary>
    [Fact]
    public void TheMrsClausDressPlacesItsApronAndSkirt() => Check(false, @"meshes\atx\clothes\mrsclaus\mrsclausm.nif",
        [("MrsClausM_Apron", 12, 0.01f), ("MrsClausM_Skirt", 50, 0.1f)]);

    /// <summary>
    ///     Nick Valentine's coat (Fallout 4, a 2014.1 packfile): the duster lands on its rest pose; the belt's stored pose
    ///     sits a unit off its skinned mesh, and so do its three bones.
    /// </summary>
    [Fact]
    public void NickValentinesCoatPlacesItsDusterAndBelt() => Check(true, @"meshes\clothes\valentine\mcoat.nif",
        [("Duster", 40, 0.01f), ("Belt", 3, 1f)]);

    /// <summary>The Institute lab coat (Fallout 4) skins two buffers, gathers part of one and then the rest of the other.</summary>
    [Fact]
    public void TheInstituteLabCoatGathersSomeVerticesThenTheRest() => Check(true,
        @"meshes\clothes\instituteuniform\mlabcoat.nif", [("Character Bone Deforming Clothing", 41, 0.01f)]);

    /// <summary>Long hair (Fallout 76) skins in bone space.</summary>
    [Fact]
    public void LongHairSkinsInBoneSpace() => Check(false,
        @"meshes\actors\character\characterassets\hair\female\femalehair04.nif",
        [("Character Bone Deforming Clothing", 9, 0.01f)]);

    /// <summary>The Valorous Alistair outfit (Fallout 76) sets its bones before it copies their buffer.</summary>
    [Fact]
    public void TheValorousAlistairOutfitSetsItsBonesFromThePreviousCopy() => Check(false,
        @"meshes\atx\clothes\valorousalistair\atx_valorousalistair_outfit_f.nif", [("ValorousAlistair_Outfit_F", 5, 0.01f)]);

    /// <summary>A cloth whose Animate state simulates, or that has none, is returned with the reason and not run.</summary>
    [Fact]
    public void ClothsThatOnlySimulateAreRefused()
    {
        foreach (var (fallout4, path, reason) in new[]
                 {
                     (false, @"meshes\atx\clothes\july4thflagdress\july4thflagdress_f.nif", "whose Animate state simulates"),
                     (true, @"meshes\dlc03\armor\trapperhunter\foutfit.nif", "which has no Animate state")
                 })
        {
            var (cloths, _) = Read(fallout4, path);
            Assert.NotEmpty(cloths);
            Assert.All(cloths, cloth =>
            {
                Assert.Equal(reason, cloth.Unsupported);
                Assert.Empty(cloth.Operators);
            });
        }
    }

    private void Check(bool fallout4, string path, (string Name, int Bones, float Tolerance)[] expected)
    {
        var (cloths, reference) = Read(fallout4, path);
        Assert.Equal(expected.Select(static cloth => cloth.Name), cloths.Select(static cloth => cloth.Name));
        foreach (var (cloth, (name, bones, tolerance)) in cloths.Zip(expected))
        {
            Assert.Null(cloth.Unsupported);
            var placed = HavokClothPose.Place(cloth, bone => reference.TryGetValue(bone, out var world) ? world : null);
            Assert.Equal(bones, placed.Count);
            var worst = placed.Max(pair => Difference(pair.Value, reference[pair.Key]));
            output.WriteLine($"{name}: {placed.Count} bones, worst difference {worst:F5}");
            Assert.True(worst <= tolerance, $"{name} places a bone {worst} from its reference transform.");
        }
    }

    private static (IReadOnlyList<HavokCloth> Cloths, Dictionary<string, Matrix4x4> Reference) Read(bool fallout4, string path)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = fallout4 ? RealAssetPaths.Masters.Fallout4() : RealAssetPaths.Masters.SeventySix();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(fallout4 ? "Installed Fallout4.esm" : "Installed SeventySix.esm"));
        var data = Path.GetDirectoryName(master)!;
        var archives = (fallout4 ? Fallout4Archives : Fallout76Archives).Select(name => Path.Combine(data, name)).ToArray();
        using var meshes = MeshArchiveSet.Open(archives[0], archives[1..]);
        var (bytes, nif) = Assert.NotNull(NpcMeshHelpers.LoadNifRawFromBsa(path, meshes));
        var file = Havok2010PackfileReader.ReadModern(Assert.Single(FalloutClothBones.Read(bytes, nif)),
            TestContext.Current.CancellationToken);
        var skeleton = Assert.Single(file.Skeletons);
        var worlds = new Matrix4x4[skeleton.Bones.Length];
        var reference = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase);
        for (var bone = 0; bone < worlds.Length; bone++)
        {
            var transform = skeleton.ReferencePose[bone];
            var local = Matrix4x4.CreateScale(transform.Scale) * Matrix4x4.CreateFromQuaternion(transform.Rotation)
                * Matrix4x4.CreateTranslation(transform.Translation);
            var parent = skeleton.ParentIndices[bone];
            Assert.True(parent < bone);
            worlds[bone] = parent < 0 ? local : local * worlds[parent];
            reference[skeleton.Bones[bone].Name!] = worlds[bone];
        }
        return (file.Cloths, reference);
    }

    private static float Difference(Matrix4x4 a, Matrix4x4 b)
    {
        var worst = 0f;
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                worst = MathF.Max(worst, MathF.Abs(a[row, column] - b[row, column]));
            }
        }
        return worst;
    }
}
