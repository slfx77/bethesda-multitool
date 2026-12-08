using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Retail seam check of the Fallout 3 and New Vegas race face parts on the installed masters. The engine adds a
///     part's EGM delta in its geometry-data frame and adds no offset of its own, so under any FaceGen shape the mouth
///     edge stays where it sits against the head in the unmorphed assembly. Boone (New Vegas 0x00092BD2, mean |FGGS|
///     2.8) and Paul Hannon (Fallout 3 0x0001CE28, mean |FGGS| 2.1) are built head-only twice through the CLI head
///     assembler: once with all FaceGen geometry coefficients zero and once with the actor's own.
///     <para>
///         Measured on the installed archives with an independent Python reader of the NIF and EGM data: 9 of the 27
///         mouth vertices sit 0.012 to 0.025 units from the nearest head vertex, and in the engine's order each of
///         those mouth and head pairs moves apart or together by at most 0.0051 units under the actor's coefficients.
///         BMT's earlier order (the EGM after the root rotation, the inverse root rotation last, then an inward push
///         of 0.15 per unit of mean |FGGS|) moved them by 0.37 to 0.60 units.
///     </para>
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NpcFacePartSeamRetailTests(ITestOutputHelper output)
{
    private const uint BooneFormId = 0x00092BD2;
    private const uint PaulHannonFormId = 0x0001CE28;

    /// <summary>A mouth vertex this close to a head vertex in the unmorphed assembly is an edge vertex.</summary>
    private const float EdgeDistance = 0.05f;

    /// <summary>How far an edge pair may move apart or together under the actor's FaceGen coefficients.</summary>
    private const float SeamTolerance = 0.03f;

    /// <summary>The measured edge holds 9 pairs; fewer than this means the pairing itself is wrong.</summary>
    private const int MinimumEdgePairs = 6;

    /// <summary>The engine's shared teeth alpha threshold (FalloutFacePartAlphaPolicy, F8).</summary>
    private const byte TeethAlphaThreshold = 100;

    /// <summary>NiAlphaProperty test function GREATER.</summary>
    private const byte AlphaTestGreater = 4;

    [Fact]
    public async Task Boone_NewVegas_MouthEdgeStaysOnTheHeadUnderFaceGen()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        await AssertSeamAsync(
            RealAssetPaths.Masters.FalloutNv(),
            "Installed FalloutNV.esm",
            BooneFormId,
            "CraigBoone",
            BethesdaGame.FalloutNewVegas);
    }

    [Fact]
    public async Task PaulHannon_Fallout3_MouthEdgeStaysOnTheHeadUnderFaceGen()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        await AssertSeamAsync(
            RealAssetPaths.Masters.Fallout3(),
            "Installed Fallout3.esm",
            PaulHannonFormId,
            "CG03PaulHannon",
            BethesdaGame.Fallout3);
    }

    private async Task AssertSeamAsync(string? master, string label, uint formId, string editorId, BethesdaGame game)
    {
        var token = TestContext.Current.CancellationToken;
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(label));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage(label + " meshes archive"));
        Assert.SkipWhen(archives.TexturesBsaPaths.Length == 0, RealAssetPaths.SkipMessage(label + " textures archive"));

        var appearance = await LoadAppearanceAsync(master!, formId, token);
        Assert.Equal(editorId, appearance.EditorId);
        Assert.Equal(game, appearance.Game);
        Assert.NotNull(appearance.FaceGenSymmetricCoeffs);
        Assert.NotNull(appearance.MouthNifPath);
        Assert.NotNull(appearance.LowerTeethNifPath);
        Assert.NotNull(appearance.UpperTeethNifPath);
        Assert.NotNull(appearance.TongueNifPath);
        // Every human race names the human mouth, teeth and tongue textures (RACE INDX 2 to 5 ICON).
        Assert.Equal(@"textures\Characters\Mouth\MouthHuman.dds", appearance.MouthTexturePath, true);
        Assert.Equal(@"textures\Characters\Mouth\TeethLowerHuman.dds", appearance.LowerTeethTexturePath, true);
        Assert.Equal(@"textures\Characters\Mouth\TeethUpperHuman.dds", appearance.UpperTeethTexturePath, true);
        Assert.Equal(@"textures\Characters\Mouth\TongueHuman.dds", appearance.TongueTexturePath, true);

        using var meshArchives = MeshArchiveSet.Open(
            archives.MeshesBsaPaths[0],
            archives.MeshesBsaPaths.Length > 1 ? archives.MeshesBsaPaths[1..] : null);
        using var textures = new NifTextureResolver(archives.TexturesBsaPaths);
        var mouthShapes = ShapeNames(appearance.MouthNifPath!, meshArchives);
        var lowerTeethShapes = ShapeNames(appearance.LowerTeethNifPath!, meshArchives);
        var upperTeethShapes = ShapeNames(appearance.UpperTeethNifPath!, meshArchives);
        var tongueShapes = ShapeNames(appearance.TongueNifPath!, meshArchives);
        var faceParts = mouthShapes.Concat(lowerTeethShapes).Concat(upperTeethShapes).Concat(tongueShapes)
            .ToHashSet(StringComparer.Ordinal);

        var neutral = BuildHead(FacePartsOnly(appearance, true), meshArchives, textures, archives, master!);
        var shaped = BuildHead(FacePartsOnly(appearance, false), meshArchives, textures, archives, master!);
        var neutralHead = Points(neutral, submesh => !faceParts.Contains(submesh.ShapeName!));
        var shapedHead = Points(shaped, submesh => !faceParts.Contains(submesh.ShapeName!));
        var neutralMouth = Points(neutral, submesh => mouthShapes.Contains(submesh.ShapeName!));
        var shapedMouth = Points(shaped, submesh => mouthShapes.Contains(submesh.ShapeName!));
        Assert.NotEmpty(neutralHead);
        Assert.NotEmpty(neutralMouth);
        Assert.Equal(neutralHead.Length, shapedHead.Length);
        Assert.Equal(neutralMouth.Length, shapedMouth.Length);

        var pairs = new List<(int Mouth, int Head, float Distance)>();
        for (var mouth = 0; mouth < neutralMouth.Length; mouth++)
        {
            var nearest = -1;
            var nearestDistance = float.MaxValue;
            for (var head = 0; head < neutralHead.Length; head++)
            {
                var distance = Vector3.Distance(neutralMouth[mouth], neutralHead[head]);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = head;
                }
            }

            if (nearestDistance <= EdgeDistance)
            {
                pairs.Add((mouth, nearest, nearestDistance));
            }
        }

        Assert.True(pairs.Count >= MinimumEdgePairs,
            $"{editorId}: only {pairs.Count} mouth vertices lie within {EdgeDistance} of the unmorphed head.");
        var largestMouthMove = 0f;
        foreach (var (mouth, head, distance) in pairs)
        {
            var neutralOffset = neutralMouth[mouth] - neutralHead[head];
            var shapedOffset = shapedMouth[mouth] - shapedHead[head];
            var drift = Vector3.Distance(neutralOffset, shapedOffset);
            largestMouthMove = MathF.Max(largestMouthMove, Vector3.Distance(neutralMouth[mouth], shapedMouth[mouth]));
            output.WriteLine($"{editorId}: mouth {mouth} head {head} neutral {distance:F4} " +
                             $"shaped {shapedOffset.Length():F4} drift {drift:F4}");
            Assert.True(drift <= SeamTolerance,
                $"{editorId}: mouth vertex {mouth} left head vertex {head} by {drift:F4} under FaceGen.");
        }

        // The coefficients must really move the mouth, or the seam check above would pass on an unmorphed part.
        Assert.True(largestMouthMove > 0.1f,
            $"{editorId}: FaceGen moved the mouth edge by only {largestMouthMove:F4}.");

        AssertFacePartMaterial(shaped, mouthShapes, appearance.MouthTexturePath!, false);
        AssertFacePartMaterial(shaped, lowerTeethShapes, appearance.LowerTeethTexturePath!, true);
        AssertFacePartMaterial(shaped, upperTeethShapes, appearance.UpperTeethTexturePath!, true);
        AssertFacePartMaterial(shaped, tongueShapes, appearance.TongueTexturePath!, false);
    }

    /// <summary>
    ///     Each part carries its RACE texture in slot 0, and the teeth carry the engine's shared alpha property: test
    ///     GREATER 100 with blending off (h). The NIFs author 0x10ED with threshold 0, so a kept NIF alpha fails.
    /// </summary>
    private static void AssertFacePartMaterial(
        NifRenderableModel model,
        HashSet<string> shapes,
        string raceTexturePath,
        bool teeth)
    {
        var submeshes = model.Submeshes.Where(submesh => shapes.Contains(submesh.ShapeName!)).ToArray();
        Assert.NotEmpty(submeshes);
        foreach (var submesh in submeshes)
        {
            Assert.Equal(raceTexturePath, submesh.DiffuseTexturePath, true);
            if (teeth)
            {
                Assert.False(submesh.HasAlphaBlend);
                Assert.True(submesh.HasAlphaTest);
                Assert.Equal(AlphaTestGreater, submesh.AlphaTestFunction);
                Assert.Equal(TeethAlphaThreshold, submesh.AlphaTestThreshold);
            }
        }
    }

    /// <summary>
    ///     The actor's head, mouth, teeth and tongue only, so every other submesh of the built model is the head. The
    ///     neutral copy keeps the coefficient arrays but zeroes them, so both builds take the same morph path.
    /// </summary>
    private static NpcAppearance FacePartsOnly(NpcAppearance source, bool neutral)
    {
        return new NpcAppearance
        {
            Game = source.Game,
            NpcFormId = source.NpcFormId,
            EditorId = source.EditorId,
            FullName = source.FullName,
            IsFemale = source.IsFemale,
            BaseHeadNifPath = source.BaseHeadNifPath,
            BaseHeadTriPath = source.BaseHeadTriPath,
            HeadDiffuseOverride = source.HeadDiffuseOverride,
            SkeletonNifPath = source.SkeletonNifPath,
            FaceGenSymmetricCoeffs = neutral
                ? new float[source.FaceGenSymmetricCoeffs!.Length]
                : source.FaceGenSymmetricCoeffs,
            FaceGenAsymmetricCoeffs = neutral && source.FaceGenAsymmetricCoeffs != null
                ? new float[source.FaceGenAsymmetricCoeffs.Length]
                : source.FaceGenAsymmetricCoeffs,
            MouthNifPath = source.MouthNifPath,
            MouthTexturePath = source.MouthTexturePath,
            LowerTeethNifPath = source.LowerTeethNifPath,
            LowerTeethTexturePath = source.LowerTeethTexturePath,
            UpperTeethNifPath = source.UpperTeethNifPath,
            UpperTeethTexturePath = source.UpperTeethTexturePath,
            TongueNifPath = source.TongueNifPath,
            TongueTexturePath = source.TongueTexturePath
        };
    }

    private static NifRenderableModel BuildHead(
        NpcAppearance appearance,
        MeshArchiveSet meshArchives,
        NifTextureResolver textures,
        BsaDiscoveryResult archives,
        string master)
    {
        var settings = new NpcRenderSettings
        {
            MeshesBsaPath = archives.MeshesBsaPaths[0],
            EsmPath = master,
            OutputDir = Path.GetTempPath(),
            HeadOnly = true,
            ForceCpu = true,
            NoEgt = true,
            NoEgm = false
        };
        // The head builder deep-clones the cached head, so the cache can go once the build returns.
        using var headMeshCache = NpcRenderModelCache.CreateHeadMeshCache();
        var model = NpcHeadBuilder.Build(
            appearance,
            meshArchives,
            textures,
            headMeshCache,
            new Dictionary<string, EgmRenderSource>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, EgtRenderSource>(StringComparer.OrdinalIgnoreCase),
            settings);
        Assert.NotNull(model);
        Assert.All(model.Submeshes, submesh => Assert.False(string.IsNullOrEmpty(submesh.ShapeName)));
        return model;
    }

    private static HashSet<string> ShapeNames(string nifPath, MeshArchiveSet meshArchives)
    {
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(nifPath, meshArchives);
        Assert.True(raw.HasValue, $"{nifPath} is not in any discovered mesh archive.");
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(raw.Value.Data, raw.Value.Info));
        var names = model.Submeshes.Select(submesh => Assert.IsType<string>(submesh.ShapeName))
            .ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(names);
        return names;
    }

    private static Vector3[] Points(NifRenderableModel model, Func<RenderableSubmesh, bool> select)
    {
        var points = new List<Vector3>();
        foreach (var submesh in model.Submeshes.Where(select))
        {
            for (var i = 0; i < submesh.Positions.Length; i += 3)
            {
                points.Add(new Vector3(submesh.Positions[i], submesh.Positions[i + 1], submesh.Positions[i + 2]));
            }
        }

        return points.ToArray();
    }

    private static async Task<NpcAppearance> LoadAppearanceAsync(string master, uint formId, CancellationToken token)
    {
        var loaded = await RealAssetEsmCache.LoadAsync(master, token);
        var accessor = loaded.Accessor ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var index = NpcAppearanceIndexBuilder.Build(
            new MmfMemoryAccessor(accessor),
            loaded.RawResult.FileSize,
            scan.MainRecords,
            scan.BigEndianRecords > 0,
            scan.Game,
            cancellationToken: token);
        var npc = Assert.Contains(formId, index.Npcs);
        return new NpcAppearanceFactory(index).Build(formId, npc, Path.GetFileName(master));
    }
}
