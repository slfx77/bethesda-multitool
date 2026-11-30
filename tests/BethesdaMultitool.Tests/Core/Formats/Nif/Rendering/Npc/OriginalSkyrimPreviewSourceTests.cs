// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Exercises detached CLI and indexed GUI setting evidence through the actual actor service factories.</summary>
public sealed class OriginalSkyrimPreviewSourceTests
{
    [Theory]
    [InlineData("override", 0.375f)]
    [InlineData("absent", 0.25f)]
    [InlineData("malformed", null)]
    [InlineData("missing-master", null)]
    public void StandaloneSettingProofSurvivesClosedSourceWithoutInventingMissingValues(string scenario, float? expected)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = WritePlugin(directory.Path, scenario);
        var token = TestContext.Current.CancellationToken;
        var prepared = NpcOriginalSkyrimSources.Load(path, token);
        Assert.Equal(BethesdaGame.Skyrim, prepared.Resolver.Game);
        Assert.Equal(Path.GetFullPath(path), Assert.Single(prepared.Selection.GameSettingSources).Name);
        AssertSettingEvidence(prepared.Selection, scenario);
        File.Delete(path); // The CLI preparation must already have released its only plugin mapping.

        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(
            prepared.Resolver, path, Assets(directory.Path), cancellationToken: token, selectedSources: prepared.Selection));
        var plan = Plan();
        var biped = plan.OriginalSkyrimBiped;
        var result = service.ResolveOriginalSkyrimPreviewContext(plan, token);
        Assert.Same(biped, plan.OriginalSkyrimBiped);
        if (expected is { } value)
        {
            var context = Assert.IsType<OriginalSkyrimPreviewContext>(result.Context);
            Assert.Equal(value, context.WeaponAdjustment);
            Assert.Equal(scenario == "absent", context.Multiplier.UsesNativeDefault);
            if (scenario == "override")
            {
                Assert.Equal(Path.GetFullPath(path), context.Multiplier.Winner!.SourcePath);
            }
            Assert.Null(result.UnavailableReason);
        }
        else
        {
            Assert.Null(result.Context);
            Assert.NotNull(result.UnavailableReason);
        }
    }

    [Fact]
    public async Task IndexedFactoryRetainsProofBeforeItsBorrowedMappingIsDisposed()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = WritePlugin(directory.Path, "override");
        var token = TestContext.Current.CancellationToken;
        NpcBrowserService? service;
        using (var loaded = await SemanticFileLoader.LoadAsync(path, cancellationToken: token))
        {
            var selected = NpcOriginalSkyrimSources.FromParsedSource(loaded, token);
            AssertSettingEvidence(selected, "override");
            // The actor evidence must coexist with the original schema row used by Records.
            var generic = Assert.Single(loaded.Records.GenericRecords, record => record.RecordType == "GMST");
            Assert.Equal(0x900u, generic.FormId);
            Assert.Equal(OriginalSkyrimWeaponAdjustmentMultiplierResolver.EditorId, generic.EditorId);
            var detail = Assert.IsAssignableFrom<IReadOnlyList<BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding.DecodedNode>>(
                generic.DecodedTree);
            Assert.Equal(OriginalSkyrimWeaponAdjustmentMultiplierResolver.EditorId,
                Assert.Single(detail, field => field.Signature == "EDID").RawValue);
            // The Records row decodes DATA by the setting's type: an 'f' setting reads as its float, the bytes
            // 00 00 40 3F (0.75); the resolver reads the GMST inventory's own raw evidence, not this row.
            Assert.Equal(0.75f,
                Assert.IsType<float>(Assert.Single(detail, field => field.Signature == "DATA").RawValue));
            var scan = Assert.IsType<BethesdaMultitool.Core.Formats.Esm.Records.EsmRecordScanResult>(loaded.RawResult.EsmRecords);
            service = NpcBrowserService.TryCreateFromAnalyzedEsm(new MmfMemoryAccessor(loaded.Accessor!),
                loaded.RawResult.FileSize, scan, false, path, Assets(directory.Path),
                cancellationToken: token, selectedSources: selected);
        }
        using var owner = Assert.IsType<NpcBrowserService>(service);
        File.Delete(path);
        var result = owner.ResolveOriginalSkyrimPreviewContext(Plan(), token);
        Assert.Null(result.UnavailableReason);
        Assert.Equal(0.375f, Assert.IsType<OriginalSkyrimPreviewContext>(result.Context).WeaponAdjustment);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => owner.ResolveOriginalSkyrimPreviewContext(Plan(), cancellation.Token));
    }

    [Fact]
    public void ResolverAloneCannotPromoteAnUnprovedNativeDefault()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = WritePlugin(directory.Path, "absent");
        var token = TestContext.Current.CancellationToken;
        var prepared = NpcOriginalSkyrimSources.Load(path, token);
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(
            prepared.Resolver, path, Assets(directory.Path), cancellationToken: token));

        var result = service.ResolveOriginalSkyrimPreviewContext(Plan(), token);

        Assert.Null(result.Context);
        Assert.Contains("GMST evidence", result.UnavailableReason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("override", 0.375f)]
    [InlineData("absent", 0.25f)]
    [InlineData("malformed", null)]
    [InlineData("missing-master", null)]
    public void WorldCatalogRetainsSelectedSettingProofAfterPluginRetirement(string scenario, float? expected)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = WritePlugin(directory.Path, scenario);
        var token = TestContext.Current.CancellationToken;
        var prepared = NpcOriginalSkyrimSources.Load(path, token);
        var catalog = new WorldActorCatalog(prepared.Resolver, prepared.Selection, token);
        AssertSettingEvidence(prepared.Selection, scenario);
        var snapshot = Assert.IsType<OriginalSkyrimWeaponAdjustmentMultiplierResolution>(catalog.OriginalSkyrimMultiplier);
        File.Delete(path);

        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(
            catalog.OpenAppearance(token), path, Assets(directory.Path), cancellationToken: token,
            originalSkyrimMultiplier: snapshot));
        var result = service.ResolveOriginalSkyrimPreviewContext(Plan(), token);
        if (expected is { } value)
        {
            var context = Assert.IsType<OriginalSkyrimPreviewContext>(result.Context);
            Assert.Equal(value, context.WeaponAdjustment);
            Assert.Same(snapshot, context.Multiplier);
            Assert.Equal(scenario == "absent", context.Multiplier.UsesNativeDefault);
        }
        else
        {
            Assert.Null(result.Context);
            Assert.Null(snapshot.Value);
            Assert.NotNull(result.UnavailableReason);
        }
    }

    [Fact]
    public void DetachedWorldSettingProofCannotMixGamesOrCompeteWithAnotherSourceView()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = WritePlugin(directory.Path, "override");
        var token = TestContext.Current.CancellationToken;
        var prepared = NpcOriginalSkyrimSources.Load(path, token);
        var snapshot = new WorldActorCatalog(prepared.Resolver, prepared.Selection, token).OriginalSkyrimMultiplier;
        Assert.NotNull(snapshot);
        Assert.Throws<ArgumentException>(() => NpcBrowserService.TryCreateFromResolver(prepared.Resolver,
            path, Assets(directory.Path), cancellationToken: token, selectedSources: prepared.Selection,
            originalSkyrimMultiplier: snapshot));

        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.34f);
        var fallout = NpcAppearanceResolver.Build(BuildRecordWithSubrecordsLE("TES4", 0, ("HEDR", hedr)),
            false, Path.Combine(directory.Path, "FalloutNV.esm"));
        Assert.Equal(BethesdaGame.FalloutNewVegas, fallout.Game);
        Assert.Throws<ArgumentException>(() => NpcBrowserService.TryCreateFromResolver(fallout,
            path, Assets(directory.Path), cancellationToken: token, originalSkyrimMultiplier: snapshot));
        Assert.Throws<ArgumentException>(() => new WorldActorCatalog(fallout, prepared.Selection, token));
        Assert.Throws<OperationCanceledException>(() =>
            new WorldActorCatalog(prepared.Resolver, prepared.Selection, new CancellationToken(true)));
    }

    private static NpcCompositionPlan Plan() => new()
    {
        Appearance = new NpcAppearance { Game = BethesdaGame.Skyrim, NpcFormId = 0x800, Weight = 50f },
        Options = new NpcCompositionOptions(), Head = new NpcHeadCompositionPlan()
    };

    /// <summary>Checks the complete semantic bridge retained the original parsed field evidence before source disposal.</summary>
    private static void AssertSettingEvidence(LoadOrderSelectionView selection, string scenario)
    {
        Assert.Equal(scenario != "missing-master", selection.HasCompleteGameSettingSources);
        var settings = Assert.Single(selection.GameSettingSources).Settings;
        if (scenario == "absent")
        {
            Assert.Empty(settings);
            return;
        }
        var setting = Assert.Single(settings);
        Assert.Equal(OriginalSkyrimWeaponAdjustmentMultiplierResolver.EditorId, setting.EditorId);
        Assert.NotNull(setting.RawEvidence);
        Assert.True(setting.RawEvidence.HasUnambiguousEditorId);
        Assert.Equal(scenario != "malformed", setting.RawEvidence.HasExactFloatData);
        Assert.Equal(scenario == "malformed" ? null : (float?)0.75f, setting.FloatValue);
    }

    private static BsaDiscoveryResult Assets(string directory) => new([], [], false)
    {
        MeshPlan = AssetSourcePlan.FromPaths([directory]), TexturePlan = AssetSourcePlan.FromPaths([])
    };

    private static string WritePlugin(string directory, string scenario)
    {
        var path = Path.Combine(directory, "Skyrim.esm");
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.7f);
        var header = scenario == "missing-master"
            ? BuildRecordWithSubrecordsLE("TES4", 0, ("HEDR", hedr), ("MAST", NullTermString("Missing.esm")), ("DATA", new byte[8]))
            : BuildRecordWithSubrecordsLE("TES4", 0, ("HEDR", hedr));
        var data = scenario == "malformed" ? new byte[] { 0, 0, 0 } : new byte[] { 0, 0, 0x40, 0x3F }; // 0.75f.
        var setting = BuildRecordWithSubrecordsLE("GMST", 0x900,
            ("EDID", NullTermString(OriginalSkyrimWeaponAdjustmentMultiplierResolver.EditorId)), ("DATA", data));
        var group = new byte[24 + (scenario == "absent" ? 0 : setting.Length)];
        Encoding.ASCII.GetBytes("GRUP", group);
        BinaryPrimitives.WriteUInt32LittleEndian(group.AsSpan(4), (uint)group.Length);
        Encoding.ASCII.GetBytes("GMST", group.AsSpan(8));
        if (scenario != "absent") setting.CopyTo(group, 24);
        File.WriteAllBytes(path, [.. header, .. group]);
        return path;
    }
}
