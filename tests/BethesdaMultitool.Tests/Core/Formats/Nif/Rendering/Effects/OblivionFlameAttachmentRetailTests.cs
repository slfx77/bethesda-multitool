using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Effects;

/// <summary>
///     OB-FIRE2 retail pins over the 2022-6-18 Steam build's Oblivion.esm and Oblivion - Meshes.bsa. Expected values are
///     the binding verifier's own measurements (verify/census.json, verify/esm.json; walkers vnif.py, s8_esm.py), with
///     the CandleSkinny01 palette false positive corrected by block ownership below, and the design review's
///     twelve-entry table, made independently of BMT's C#. Pinned NIFs are checked
///     against their SHA-256 first, so another build skips instead of failing.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OblivionFlameAttachmentRetailTests
{
    private const string TorchTall01Sha256 = "DD69CF765F563C1128A936038ADFDE19E2CFD01809DF080B7FC5B674D7AE5947";
    private const string ForgeOpen01Sha256 = "12B225544566FDC30D63C79274C9EFA2C11B35A12A465AA3A991818404DFCCC0";
    private const string CandleSkinny01Sha256 = "7A2D92DA25645CF589513AFFE52F9584EBA88DAC8654DA94B0EB1F8517090889";
    private const string Torch02Sha256 = "4EE48ECC57589B10A564FFD466CB1213C152E9D73E3699DA2F61D6217A939725";
    private const string FireTorchSmallSha256 = "C7661274A37EC8B34F7B70DDFDAE57CD651A3D83A0580244830210122B16B1EC";
    private const string FireCandleFlameSha256 = "B48AC885CC1C4427D5E7FB00912719034465248D07551293DFBD299674DFDD4D";

    private static readonly string? OblivionMeshes =
        RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Meshes.bsa");

    // Oblivion.esm's STAT 0x1E..0x27 (FlameNode0..9), verifier F2 and both readers.
    private static readonly (uint FormId, string Model)[] FireStatics =
    [
        (0x1E, @"meshes\fire\firecandleflame.nif"),
        (0x1F, @"meshes\fire\firetorchsmall.nif"),
        (0x20, @"meshes\fire\firetorchlarge.nif"),
        (0x21, @"meshes\fire\firetorchlargesmoke.nif"),
        (0x22, @"meshes\fire\fireopensmall.nif"),
        (0x23, @"meshes\fire\fireopensmallsmoke.nif"),
        (0x24, @"meshes\fire\fireopenmedium.nif"),
        (0x25, @"meshes\fire\fireopenmediumsmoke.nif"),
        (0x26, @"meshes\fire\fireopenlarge.nif"),
        (0x27, @"meshes\fire\fireopenlargesmoke.nif")
    ];

    private static readonly OblivionFlameForms RetailForms =
        new(FireStatics.ToDictionary(static entry => entry.FormId, static entry => entry.Model));

    public OblivionFlameAttachmentRetailTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
    }

    // Design review DR-10a: the table holds 12 entries, the ten fire statics, 0x34 XMarkerHeading ('m') and
    // 0x3B XMarker ('t'); the built-ins 0x28..0x32 have no model.
    [Fact]
    public async Task FlameForms_AreTheTenFireStaticsAndTwoMarkers()
    {
        var esm = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        var loaded = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);

        var forms = Assert.IsType<OblivionFlameForms>(OblivionFlameForms.Build(loaded.Records));

        Assert.Equal(12, forms.Count);
        foreach (var (formId, model) in FireStatics)
        {
            Assert.True(forms.TryGetModel(formId, out var path), $"0x{formId:X2}");
            Assert.Equal(model, path, ignoreCase: true);
        }

        Assert.True(forms.TryGetModel(0x34, out var heading));
        Assert.EndsWith("markerxheading.nif", heading, StringComparison.OrdinalIgnoreCase);
        Assert.True(forms.TryGetModel(0x3B, out var marker));
        Assert.EndsWith("markerx.nif", marker, StringComparison.OrdinalIgnoreCase);
        for (uint id = 0x28; id <= 0x33; id++)
        {
            Assert.False(forms.TryGetModel(id, out _), $"0x{id:X2}");
        }
    }

    // F1/F9 census with the CandleSkinny01 palette entry excluded (see its block-ownership test below):
    // 108 hosts, all BSX bit 4, 201 FlameNode NiNodes all reached through exact
    // NiNode children (so the IsKindOf near miss is not discriminated here: stated), forms by character 9, and 72 names
    // an exact "FlameNode<d>" compare would reject.
    [Fact]
    public void HostCensus_EveryFlameNodeOfTheMeshesArchive()
    {
        Assert.SkipWhen(OblivionMeshes is null, RealAssetPaths.SkipMessage("The Oblivion meshes BSA"));
        using var archive = ArchiveReader.Open(OblivionMeshes);
        var hosts = 0;
        var reached = 0;
        var anyNodeType = 0;
        var prefixOnly = 0;
        var byForm = new SortedDictionary<uint, int>();
        var failures = new List<string>();
        foreach (var path in archive.EnumerateFilePaths())
        {
            if (!path.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) || archive.ReadFile(path) is not { } data ||
                !ContainsAsciiIgnoreCase(data, "flamenode"))
            {
                continue;
            }

            if (NifParser.Parse(data) is not { } nif)
            {
                failures.Add(path + ": parse failed");
                continue;
            }

            var named = nif.Blocks.Count(block => NifSceneGraphWalker.NodeTypes.Contains(block.TypeName) &&
                                                  OblivionFlameNodeName.IsFlameNode(NifBlockParsers.ReadBlockName(data, block, nif)));
            if (named == 0)
            {
                continue; // a palette string only (86 of the 287 "FlameNode" strings)
            }

            anyNodeType += named;
            var plan = OblivionFlameAttachment.Plan(data, nif, RetailForms, OblivionFlameMode.Attach);
            if (plan is null || plan.FlameNodesReached == 0)
            {
                failures.Add(path + ": no FlameNode reached");
                continue;
            }

            hosts++;
            reached += plan.FlameNodesReached;
            foreach (var site in plan.Attachments)
            {
                byForm[site.FormId] = byForm.GetValueOrDefault(site.FormId) + 1;
                prefixOnly += Regex.IsMatch(site.NodeName, "^FlameNode[0-9]$") ? 0 : 1;
            }
        }

        Assert.Empty(failures);
        Assert.Equal(108, hosts);
        Assert.Equal(201, reached);
        Assert.Equal(201, anyNodeType);
        Assert.Equal(72, prefixOnly);
        Assert.Equal(
            new SortedDictionary<uint, int> { [0x1E] = 177, [0x1F] = 2, [0x20] = 18, [0x21] = 1, [0x22] = 3 },
            byForm);
    }

    [Fact]
    public void TorchTall01_AttachesFireTorchSmallAtFlameNode1()
    {
        var (host, hostNif) = ReadNif(@"meshes\lights\torchtall01.nif", TorchTall01Sha256);
        var (flame, flameNif) = ReadNif(@"meshes\fire\firetorchsmall.nif", FireTorchSmallSha256);
        var plan = OblivionFlameAttachment.Plan(host, hostNif, RetailForms, OblivionFlameMode.Attach)!;

        var site = Assert.Single(plan.Attachments);
        Assert.Equal("FlameNode1", site.NodeName);
        Assert.Equal(0x1Fu, site.FormId);
        var nodeLocal = Local(host, hostNif, site.NodeBlock);
        VectorAssert.Equal(new Vector3(0f, 23.68744f, 0f), nodeLocal.Translation, 1e-3f);
        Assert.Equal(1.0392303f, new Vector3(nodeLocal.M11, nodeLocal.M12, nodeLocal.M13).Length(), 5);
        var f = ComposeToRoot(host, hostNif, site.NodeBlock);
        MatrixAssert.Equal(f, site.NodeModelSpace, 1e-5f);

        AssertCarried(host, hostNif, flame, flameNif, plan, f, expectedFlipSources: 20);
    }

    // forgeopen01's FlameNode07 names 0x1E FireCandleFlame (the parse-the-number near miss names 0x25), at scale
    // 2.4358692 under a rotation [1,0,0] [0,0,-1] [0,1,0] (DR-05: the transposed near miss is checked).
    [Fact]
    public void ForgeOpen01_AttachesTheCandleFlameUnderItsRotatedFlameNode07()
    {
        var (host, hostNif) = ReadNif(@"meshes\clutter\metalsmith\forgeopen01.nif", ForgeOpen01Sha256);
        var (flame, flameNif) = ReadNif(@"meshes\fire\firecandleflame.nif", FireCandleFlameSha256);
        var plan = OblivionFlameAttachment.Plan(host, hostNif, RetailForms, OblivionFlameMode.Attach)!;

        var site = Assert.Single(plan.Attachments);
        Assert.Equal("FlameNode07", site.NodeName);
        Assert.Equal(0x1Eu, site.FormId);
        Assert.NotEqual(0x1Eu + 7u, site.FormId);
        var nodeLocal = Local(host, hostNif, site.NodeBlock);
        var probe = new Vector3(1f, 2f, 3f);
        var engine = new Vector3(probe.X, -probe.Z, probe.Y) * 2.4358692f + nodeLocal.Translation;
        var transposed = new Vector3(probe.X, probe.Z, -probe.Y) * 2.4358692f + nodeLocal.Translation;
        VectorAssert.Equal(engine, Vector3.Transform(probe, nodeLocal), 1e-3f);
        Assert.False(VectorAssert.NearlyEqual(transposed, Vector3.Transform(probe, nodeLocal), 1e-1f));

        AssertCarried(host, hostNif, flame, flameNif, plan, ComposeToRoot(host, hostNif, site.NodeBlock),
            expectedFlipSources: 16);
    }

    // The palette also names FlameNode0, but only the scene node attaches. Detach must keep the body under NonAccum.
    [Fact]
    public void CandleSkinny01_AttachesOnlyTheSceneNodeAndPreservesItsBodyOnDetach()
    {
        var (host, hostNif) = ReadNif(@"meshes\lights\candleskinny01.nif", CandleSkinny01Sha256);
        var attach = OblivionFlameAttachment.Plan(host, hostNif, RetailForms, OblivionFlameMode.Attach)!;
        var detach = OblivionFlameAttachment.Plan(host, hostNif, RetailForms, OblivionFlameMode.Detach)!;

        // The independent string scan's apparent first FlameNode0 (offset 1930) belongs to palette block 14.
        // Its target 21 was mistaken for an Extra Data count, consuming palette bytes until the scan landed in
        // block 15's valid NiAVObject. The four children belong to "CandleSkinny01 NonAccum", not a FlameNode.
        var palette = hostNif.Blocks[14];
        Assert.Equal("NiDefaultAVObjectPalette", palette.TypeName);
        Assert.Equal(1855, palette.DataOffset);
        Assert.Equal(2001, palette.DataOffset + palette.Size);
        Assert.Equal(10, BinaryPrimitives.ReadInt32LittleEndian(host.AsSpan(1930, 4)));
        Assert.Equal("FlameNode0", Encoding.ASCII.GetString(host, 1934, 10));
        Assert.Equal(21, BinaryPrimitives.ReadInt32LittleEndian(host.AsSpan(1944, 4)));
        Assert.Equal("NiNode", hostNif.Blocks[15].TypeName);
        Assert.Equal(2001, hostNif.Blocks[15].DataOffset);
        Assert.Equal("CandleSkinny01 NonAccum", NifBlockParsers.ReadBlockName(host, hostNif.Blocks[15], hostNif));

        var nodeChildren = NodeChildren(host, hostNif);
        Assert.Equal([19, 21, 23, 29], nodeChildren[15]);
        Assert.Equal([23, 29], ShapesBelow(hostNif, nodeChildren, 15).Order());
        var site = Assert.Single(attach.Attachments);
        Assert.Equal(21, site.NodeBlock);
        Assert.Equal("FlameNode0", site.NodeName);
        Assert.Equal("NiNode", hostNif.Blocks[site.NodeBlock].TypeName);
        Assert.Equal(2533, hostNif.Blocks[site.NodeBlock].DataOffset);
        Assert.Empty(nodeChildren[site.NodeBlock]);
        Assert.Equal(1, attach.FlameNodesReached);
        Assert.Equal(1, detach.FlameNodesReached);
        Assert.Empty(attach.DroppedShapeBlocks);
        Assert.Empty(detach.DroppedShapeBlocks);
        Assert.Empty(detach.Attachments);
    }

    // Torch02 (the one retail FlameCap): its Turn Off Fire reference hides the cap; an attach keeps it.
    [Fact]
    public void Torch02_DetachHidesTheFlameCap()
    {
        var (host, hostNif) = ReadNif(@"meshes\lights\torch02.nif", Torch02Sha256);
        var nodeChildren = NodeChildren(host, hostNif);
        var cap = Assert.Single(Enumerable.Range(0, hostNif.Blocks.Count), block =>
            NifSceneGraphWalker.NodeTypes.Contains(hostNif.Blocks[block].TypeName) &&
            OblivionFlameNodeName.IsFlameCap(NifBlockParsers.ReadBlockName(host, hostNif.Blocks[block], hostNif)));
        var capShapes = ShapesBelow(hostNif, nodeChildren, cap);

        var detach = OblivionFlameAttachment.Plan(host, hostNif, RetailForms, OblivionFlameMode.Detach)!;
        var attach = OblivionFlameAttachment.Plan(host, hostNif, RetailForms, OblivionFlameMode.Attach)!;

        Assert.NotEmpty(capShapes);
        Assert.Superset(capShapes.ToHashSet(), detach.DroppedShapeBlocks.ToHashSet());
        Assert.DoesNotContain(attach.DroppedShapeBlocks, capShapes.Contains);
    }

    // F5/F9 (verifier, esm.json): 17 references carry header bit 7, by base; TorchTall01 0x0007505D is placed 363 times
    // and TorchTall01NOSCRIPT 0x00079AA5 116 times; 303 bases (LIGH 203, STAT 88, ACTI 11, MISC 1) whose model holds a
    // FlameNode are placed by 8,841 references (3,484 / 4,804 / 552 / 1). References are counted once by FormID.
    [Fact]
    public async Task References_TurnOffFireAndFlameHostPlacements()
    {
        var esm = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        Assert.SkipWhen(OblivionMeshes is null, RealAssetPaths.SkipMessage("The Oblivion meshes BSA"));
        var records = (await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken)).Records;
        var refrs = new Dictionary<uint, BethesdaMultitool.Core.Formats.Esm.Models.World.PlacedReference>();
        foreach (var cell in records.Cells.Concat(records.Worldspaces.SelectMany(static world => world.Cells)))
        {
            foreach (var placed in cell.PlacedObjects)
            {
                if (placed.RecordType == "REFR")
                {
                    refrs.TryAdd(placed.FormId, placed);
                }
            }
        }

        var flagged = refrs.Values.Where(static refr => refr.TurnOffFire)
            .GroupBy(static refr => refr.BaseEditorId ?? "?")
            .ToDictionary(static group => group.Key, static group => group.Count());
        Assert.Equal(17, flagged.Values.Sum());
        Assert.Equal(
            new Dictionary<string, int>
            {
                ["EmberPile01Fake"] = 7, ["EmberPile01Off"] = 3, ["CathedralCryptLightFAKE"] = 2, ["TestToddTorch"] = 2,
                ["ActivatorFlameNode3"] = 1, ["SE11c2aTorchWidget"] = 1, ["Torch02"] = 1
            },
            flagged);
        Assert.Equal(363, refrs.Values.Count(static refr => refr.BaseFormId == 0x0007505D));
        Assert.Equal(116, refrs.Values.Count(static refr => refr.BaseFormId == 0x00079AA5));

        var hostModels = FlameHostModels();
        var bases = new Dictionary<uint, string>();
        Collect(bases, "LIGH", records.Lights.Select(static r => (r.FormId, r.ModelPath)), hostModels);
        Collect(bases, "STAT", records.Statics.Select(static r => (r.FormId, r.ModelPath)), hostModels);
        Collect(bases, "ACTI", records.Activators.Select(static r => (r.FormId, r.ModelPath)), hostModels);
        Collect(bases, "MISC", records.MiscItems.Select(static r => (r.FormId, r.ModelPath)), hostModels);
        // Oblivion's schema-primary parse retains MISC identities as generic records. Use the same
        // eagerly retained model index as the world viewer, rather than requiring a typed item list.
        Collect(bases, "MISC", records.GenericRecords.Where(static r => r.RecordType == "MISC")
            .Select(r => (r.FormId, records.ModelPathIndex.GetValueOrDefault(r.FormId))), hostModels);
        Assert.Equal("meshes\\lights\\torch02.nif", ReferenceModelPath.Normalize(records.ModelPathIndex[0x00018D97]),
            ignoreCase: true);
        Assert.Equal("MISC", bases[0x00018D97]);
        var ritualTorch = Assert.Single(refrs.Values, static refr => refr.BaseFormId == 0x00018D97);
        Assert.True(ritualTorch.TurnOffFire);
        Assert.Equal("SE11c2aTorchWidget", ritualTorch.BaseEditorId);
        Assert.Equal(
            new Dictionary<string, int> { ["LIGH"] = 203, ["STAT"] = 88, ["ACTI"] = 11, ["MISC"] = 1 },
            bases.Values.GroupBy(static type => type).ToDictionary(static g => g.Key, static g => g.Count()));
        var placements = refrs.Values.Where(refr => bases.ContainsKey(refr.BaseFormId))
            .GroupBy(refr => bases[refr.BaseFormId])
            .ToDictionary(static g => g.Key, static g => g.Count());
        Assert.Equal(
            new Dictionary<string, int> { ["LIGH"] = 3484, ["STAT"] = 4804, ["ACTI"] = 552, ["MISC"] = 1 },
            placements);
    }

    private static void AssertCarried(
        byte[] host, NifInfo hostNif, byte[] flame, NifInfo flameNif, OblivionFlameAttachmentPlan plan, Matrix4x4 f,
        int expectedFlipSources)
    {
        var flameModel = Assert.IsType<OblivionFlameModel>(
            OblivionFlameModel.FromExtracted(flame, flameNif, Extract(flame, flameNif)));
        // The ten retail flame roots are the identity (verifier F3), so the carrier is F itself.
        MatrixAssert.Equal(Matrix4x4.Identity, flameModel.RootLocalTransform, 1e-6f);
        var result = OblivionFlameAttachment.Apply(Extract(host, hostNif), plan, _ => flameModel);

        Assert.Empty(result.Diagnostics);
        Assert.NotEmpty(result.Flames);
        foreach (var carried in result.Flames)
        {
            var source = Assert.Single(flameModel.Model.Submeshes, sub => sub.SourceBlockIndex == carried.FlameShapeBlock);
            for (var i = 0; i < source.Positions.Length; i += 3)
            {
                var expected = Vector3.Transform(
                    new Vector3(source.Positions[i], source.Positions[i + 1], source.Positions[i + 2]), f);
                VectorAssert.Equal(expected,
                    new Vector3(carried.Submesh.Positions[i], carried.Submesh.Positions[i + 1],
                        carried.Submesh.Positions[i + 2]),
                    1e-4f);
            }

            if (source.BillboardNodeFrame is { } frame)
            {
                Assert.True(carried.Submesh.BillboardNodeFrame.HasValue);
                MatrixAssert.Equal(frame * f, carried.Submesh.BillboardNodeFrame.Value, 1e-4f);
            }
        }

        Assert.Contains(result.Flames, flameSubmesh => flameSubmesh.Flipbook?.Playback.SourceCount == expectedFlipSources);
    }

    private static void Collect(Dictionary<uint, string> bases, string type,
        IEnumerable<(uint FormId, string? ModelPath)> records, HashSet<string> hostModels)
    {
        foreach (var (formId, model) in records)
        {
            if (model is { Length: > 0 } && hostModels.Contains(ReferenceModelPath.Normalize(model)))
            {
                bases[formId] = type;
            }
        }
    }

    private static HashSet<string> FlameHostModels()
    {
        using var archive = ArchiveReader.Open(OblivionMeshes!);
        var models = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in archive.EnumerateFilePaths())
        {
            if (path.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) && archive.ReadFile(path) is { } data &&
                ContainsAsciiIgnoreCase(data, "flamenode") && NifParser.Parse(data) is { } nif &&
                OblivionFlameAttachment.Plan(data, nif, RetailForms, OblivionFlameMode.Attach) is { FlameNodesReached: > 0 })
            {
                models.Add(path);
            }
        }

        Assert.Equal(108, models.Count);
        return models;
    }

    private static (byte[] Data, NifInfo Nif) ReadNif(string meshPath, string sha256)
    {
        Assert.SkipWhen(OblivionMeshes is null, RealAssetPaths.SkipMessage("The Oblivion meshes BSA"));
        using var archive = ArchiveReader.Open(OblivionMeshes);
        var data = Assert.IsType<byte[]>(archive.ReadFile(meshPath));
        Assert.SkipUnless(
            string.Equals(Convert.ToHexString(SHA256.HashData(data)), sha256, StringComparison.Ordinal),
            $"{meshPath} is not the pinned retail file; another build is installed.");
        return (data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
    }

    /// <summary>The world view's extraction (ReferenceMeshDecoder12's options).</summary>
    private static NifRenderableModel Extract(byte[] data, NifInfo nif)
    {
        return Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            data, nif, skipSkinning: true, treatRootsAsIdentity: true, collectBillboards: true,
            dropBoneAttachedShapes: true));
    }

    private static Matrix4x4 Local(byte[] data, NifInfo nif, int block)
    {
        return NifBlockParsers.ParseNiAVObjectTransform(
            data, nif.Blocks[block], nif.BsVersion, nif.BinaryVersion, nif.IsBigEndian, nif.HasInlineStrings);
    }

    /// <summary>The node's model space composed here up its parent chain (local x parent x ... x root, row vectors).</summary>
    private static Matrix4x4 ComposeToRoot(byte[] data, NifInfo nif, int block)
    {
        var parents = new Dictionary<int, int>();
        foreach (var (parent, children) in NodeChildren(data, nif))
        {
            foreach (var child in children)
            {
                parents.TryAdd(child, parent);
            }
        }

        var world = Local(data, nif, block);
        var current = block;
        while (parents.TryGetValue(current, out var parent))
        {
            world *= Local(data, nif, parent);
            current = parent;
        }

        return world;
    }

    private static Dictionary<int, List<int>> NodeChildren(byte[] data, NifInfo nif)
    {
        var nodeChildren = new Dictionary<int, List<int>>();
        NifSceneGraphWalker.ClassifyBlocks(data, nif, nodeChildren, new Dictionary<int, int>());
        return nodeChildren;
    }

    private static List<int> ShapesBelow(NifInfo nif, Dictionary<int, List<int>> nodeChildren, int node)
    {
        var shapes = new List<int>();
        var pending = new Stack<int>(nodeChildren.GetValueOrDefault(node) ?? []);
        while (pending.Count > 0)
        {
            var block = pending.Pop();
            if (block < 0 || block >= nif.Blocks.Count)
            {
                continue;
            }

            if (NifSceneGraphWalker.ShapeTypes.Contains(nif.Blocks[block].TypeName))
            {
                shapes.Add(block);
            }

            foreach (var child in nodeChildren.GetValueOrDefault(block) ?? [])
            {
                pending.Push(child);
            }
        }

        return shapes;
    }

    private static bool ContainsAsciiIgnoreCase(byte[] data, string lowerNeedle)
    {
        for (var i = 0; i + lowerNeedle.Length <= data.Length; i++)
        {
            var match = true;
            for (var j = 0; j < lowerNeedle.Length; j++)
            {
                var b = data[i + j];
                if ((b is >= (byte)'A' and <= (byte)'Z' ? b + 0x20 : b) != lowerNeedle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return true;
            }
        }

        return false;
    }
}
