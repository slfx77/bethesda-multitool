using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class NpcAppearanceSelectionTests
{
    /// <summary>The male list after the rebase: the plugin-owned TXST mapped, the zero kept.</summary>
    private static readonly AlternateTextureEntry[] ExpectedRebasedMaleList =
    [
        new("UpperBody", 0x02000300u, 5),
        new("Arms", 0u, 1)
    ];

    /// <summary>The female list after the rebase.</summary>
    private static readonly AlternateTextureEntry[] ExpectedRebasedFemaleList =
    [
        new("Arms", 0x02000301u, 0)
    ];

    /// <summary>
    ///     A Fallout armor's MODS and MO3S lists survive the load-order rebase: each non-zero TXST is mapped, zero is
    ///     kept, and a TXST whose owner is unavailable is reported on its own sex's issues.
    /// </summary>
    [Fact]
    public void Append_RebasesFalloutArmorListsAndReportsClampedTextureSets()
    {
        var source = new NpcAppearanceIndex { Game = BethesdaGame.FalloutNewVegas };
        source.Armors[0x00000010] = new ArmoScanEntry
        {
            BipedFlags = 0x04,
            MaleBipedModelPath = "m.nif",
            MaleBipedAlternateTextures = [new("UpperBody", 0x00000300u, 5), new("Arms", 0u, 1)],
            FemaleBipedAlternateTextures = [new("Arms", 0x00000301u, 0)]
        };
        var target = new NpcAppearanceIndex { Game = BethesdaGame.FalloutNewVegas };

        NpcAppearanceSelection.Append(target, source, id => id + 0x02000000, id => id != 0x00000301);

        var armor = target.Armors[0x02000010];
        Assert.Equal(ExpectedRebasedMaleList, armor.MaleBipedAlternateTextures);
        Assert.Equal(ExpectedRebasedFemaleList, armor.FemaleBipedAlternateTextures);
        Assert.Contains("clamped", Assert.Single(armor.FemaleBipedAlternateTextureIssues));
        Assert.Empty(armor.MaleBipedAlternateTextureIssues);
    }

    /// <summary>The appearance index reads TXST for Fallout 3, New Vegas and Skyrim only.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.Skyrim, true)]
    [InlineData(BethesdaGame.Oblivion, false)]
    [InlineData(BethesdaGame.Unknown, false)]
    internal void IsAppearanceRecord_ReadsTextureSetsForFalloutAndSkyrimOnly(BethesdaGame game, bool expected)
    {
        Assert.Equal(expected, NpcAppearanceIndexBuilder.IsAppearanceRecord("TXST", game));
    }

    [Fact]
    public void Ammunition_rebases_only_plugin_owned_swaps_and_keeps_unavailable_reference_issues()
    {
        var source = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        source.Ammunition[0x01000800] = new()
        {
            FormId = 0x01000800, ModelPath = "arrow.nif", PreparationIssues = ["source issue"],
            AlternateTextures = [new("ignored", 0, 0), new("hidden", 0x28, 1), new("arrow", 0x01000900, 2)]
        };
        source.QuiverSettings[0x01000801] = new() { FormId = 0x01000801, MaximumArrows = 20 };
        var target = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(target, source, id => id + 0x02000000, _ => false);

        var ammunition = target.Ammunition[0x03000800];
        Assert.Equal(0x03000800u, ammunition.FormId);
        Assert.Equal([0u, 0x28u, 0x03000900u], ammunition.AlternateTextures.Select(entry => entry.TextureSetFormId));
        Assert.Equal([0, 1, 2], ammunition.AlternateTextures.Select(entry => entry.Index));
        Assert.Equal(2, ammunition.PreparationIssues.Count);
        Assert.Equal("source issue", ammunition.PreparationIssues[0]);
        Assert.Contains("unavailable", ammunition.PreparationIssues[1]);
        Assert.Equal(0x03000801u, target.QuiverSettings[0x03000801].FormId);
        Assert.Equal(20, target.QuiverSettings[0x03000801].MaximumArrows);
        Assert.Equal(0x01000900u, source.Ammunition[0x01000800].AlternateTextures[2].TextureSetFormId);
    }

    [Theory]
    [InlineData("selected")]
    [InlineData("deleted")]
    [InlineData("ambiguous")]
    [InlineData("conflicting")]
    [InlineData("clamped")]
    [InlineData("unknown-setting")]
    public void Ammunition_and_quiver_settings_retain_unusable_selected_identities(string scenario)
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-ammunition-selection-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "Skyrim.esm");
            var hedr = new byte[12];
            BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.7f);
            var header = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("TES4", 0, ("HEDR", hedr));
            var ammo = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("AMMO", 0x800,
                ("MODL", Encoding.ASCII.GetBytes("weapons\\arrow.nif\0")));
            var limit = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(limit, 20);
            var setting = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("GMST", 0x801,
                ("EDID", Encoding.ASCII.GetBytes("iMaxArrowsInQuiver\0")), ("DATA", limit));
            File.WriteAllBytes(path, [..header, ..ammo, ..setting]);
            var order = PluginLoadOrder.Create([path], false, _ => []);
            var ammoVersion = new LoadOrderRecordVersion("Skyrim.esm", path, 0x800, 0x800, "AMMO", "Arrow", 0, header.Length);
            var settingVersion = new LoadOrderRecordVersion("Skyrim.esm", path, 0x801, 0x801, "GMST",
                scenario == "unknown-setting" ? null : "iMaxArrowsInQuiver", 0, header.Length + ammo.Length);
            var versions = new List<LoadOrderRecordVersion>();
            foreach (var version in new[] { ammoVersion, settingVersion })
            {
                if (scenario == "conflicting") versions.Add(version with { Plugin = "Earlier.esm", Signature = "MISC" });
                versions.Add(version with { Flags = scenario is "deleted" or "unknown-setting" ? 0x20u : 0, WasClamped = scenario == "clamped" });
                if (scenario == "ambiguous") versions.Add(version with { Offset = 500 });
            }
            var selected = NpcAppearanceSelection.Build(order, LoadOrderRecordIndex.Create(order, versions), TestContext.Current.CancellationToken);
            var selectedAmmo = selected.Ammunition[0x800];
            var selectedSetting = selected.QuiverSettings[0x801];
            if (scenario == "selected")
            {
                Assert.Empty(selectedAmmo.PreparationIssues);
                Assert.Empty(selectedSetting.PreparationIssues);
                Assert.Equal(20, selectedSetting.MaximumArrows);
                Assert.Equal(path, selected.Sources[0x800].FilePath);
                Assert.Equal(header.Length, selected.Sources[0x800].Offset);
            }
            else
            {
                Assert.NotEmpty(selectedAmmo.PreparationIssues);
                Assert.NotEmpty(selectedSetting.PreparationIssues);
                Assert.Null(selectedAmmo.ModelPath);
                Assert.Null(selectedSetting.MaximumArrows);
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void Selected_appearance_maps_references_preserves_color_and_combines_idle_children()
    {
        var original = new NpcAppearanceIndex { Game = BethesdaGame.FalloutNewVegas };
        original.Npcs[0x01000800] = new NpcScanEntry
        {
            RaceFormId = 0x01000900, HairColor = 0x01020304, TemplateFormId = 0,
            InventoryItems = [new InventoryItem(0x01000A00, 3)], PackageFormIds = [0x01000B00]
        };
        original.LeveledItemRecords[0x01000A00] = new() { Entries = [new(7, 0x01000C00, 2)] };
        original.Idles[0x01000D00] = new() { ParentIdleFormId = 0x800 };
        var selected = new NpcAppearanceIndex();
        selected.Idles[0x900] = new() { ParentIdleFormId = 0x800 };
        NpcAppearanceSelection.Append(selected, original, id => (id >> 24) == 1 ? id + 0x02000000 : id);

        var npc = selected.Npcs[0x03000800];
        Assert.Equal(0x03000900u, npc.RaceFormId);
        Assert.Equal(0x01020304u, npc.HairColor);
        Assert.Equal(0u, npc.TemplateFormId);
        Assert.Equal(new InventoryItem(0x03000A00, 3), Assert.Single(npc.InventoryItems!));
        Assert.Equal(0x03000B00u, Assert.Single(npc.PackageFormIds!));
        Assert.Equal(new LeveledEntry(7, 0x03000C00, 2), Assert.Single(selected.LeveledItemRecords[0x03000A00].Entries));
        Assert.Equal([0x900u, 0x03000D00u], selected.IdleChildrenByParent[0x800].Order());
        Assert.Equal(0x01000900u, original.Npcs[0x01000800].RaceFormId);
    }

    [Theory]
    [InlineData("selected", true)]
    [InlineData("deleted", false)]
    [InlineData("ambiguous", false)]
    public void Physical_winner_drives_appearance_and_preserves_asset_local_identity(string scenario, bool included)
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-appearance-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var basePath = Path.Combine(directory, "FalloutNV.esm");
            var otherPath = Path.Combine(directory, "Other.esm");
            var dlcPath = Path.Combine(directory, "Dlc.esm");
            var hedr = new byte[12];
            BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.34f);
            var header = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("TES4", 0, ("HEDR", hedr));
            var npc = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("NPC_", 0x01000800,
                ("EDID", Encoding.ASCII.GetBytes("SelectedActor\0")));
            File.WriteAllBytes(basePath, header);
            File.WriteAllBytes(otherPath, header);
            File.WriteAllBytes(dlcPath, [..header, ..npc]);
            var order = PluginLoadOrder.Create([basePath, otherPath, dlcPath], false,
                path => Path.GetFileName(path) == "Dlc.esm" ? ["FalloutNV.esm"] : []);
            var version = new LoadOrderRecordVersion("Dlc.esm", dlcPath, 0x01000800, 0x02000800,
                "NPC_", "SelectedActor", scenario == "deleted" ? 0x20u : 0, header.Length);
            var index = LoadOrderRecordIndex.Create(order, scenario == "ambiguous"
                ? [version, version with { Offset = 500 }] : [version]);
            var resolver = NpcAppearanceResolver.Build(order, index, TestContext.Current.CancellationToken);
            var appearance = resolver.ResolveHeadOnly(0x02000800, "Wrong.esm");
            Assert.Equal(included, appearance != null);
            if (appearance is null) return;
            Assert.Equal(0x02000800u, appearance.NpcFormId);
            Assert.Equal("SelectedActor", appearance.EditorId);
            Assert.Equal(@"meshes\characters\facegendata\facegeom\Dlc.esm\01000800.nif", appearance.FaceGenNifPath);
            Assert.Equal(header.Length, resolver.Sources[0x02000800].Offset);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
