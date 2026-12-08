using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     The Fallout 3 and New Vegas facemod name and owner rules of TESNPC::BuildHeadPartModTexturePath
///     (facegen_textures_decompiled2.txt:2330-2376), on synthetic records. The expected names follow files that ship in
///     the retail texture archives, for example <c>falloutnv.esm\f00000019_0013d6a2_0.dds</c> and
///     <c>brokensteel.esm\00027f65_0.dds</c>; archive lookups ignore case.
/// </summary>
public sealed class FalloutFaceModPathResolverTests
{
    private const string FaceModRoot = @"textures\characters\facemods\";

    [Theory]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.Oblivion, false)]
    [InlineData(BethesdaGame.Skyrim, false)]
    [InlineData(BethesdaGame.Fallout4, false)]
    public void AppliesTo_OnlyFallout3AndNewVegas(BethesdaGame game, bool expected)
    {
        Assert.Equal(expected, FalloutFaceModPathResolver.AppliesTo(game));
    }

    [Fact]
    public void BuildPath_NamesTheOwnerFileInLowerCaseAndMasksTheLoadOrderByte()
    {
        Assert.Equal(
            FaceModRoot + @"falloutnv.esm\00092BD2_0.dds",
            FalloutFaceModPathResolver.BuildPath("FalloutNV.esm", 0x00092BD2));
        Assert.Equal(
            FaceModRoot + @"brokensteel.esm\00027F65_0.dds",
            FalloutFaceModPathResolver.BuildPath(@"C:\Games\Fallout 3\Data\BrokenSteel.esm", 0x05027F65));
    }

    [Fact]
    public void BuildPath_AllRacesPresetPutsSexAndRaceBeforeTheNpc()
    {
        Assert.Equal(
            FaceModRoot + @"falloutnv.esm\F00000019_0013D6A2_0.dds",
            FalloutFaceModPathResolver.BuildPath("FalloutNV.esm", 0x0013D6A2, true, true, 0x00000019));
        Assert.Equal(
            FaceModRoot + @"fallout3.esm\M000042BF_00019CEF_0.dds",
            FalloutFaceModPathResolver.BuildPath("Fallout3.esm", 0x00019CEF, true, false, 0x000042BF));
    }

    [Fact]
    public void ResolveCandidate_TakesTheLastMasterFlaggedFileThatContainsTheRecord()
    {
        var request = Request(0x00027F65,
        [
            new FalloutFaceModSourceFile("Fallout3.esm", true),
            new FalloutFaceModSourceFile("BrokenSteel.esm", true),
            new FalloutFaceModSourceFile("Tweaks.esp", false)
        ]);

        var resolution = FalloutFaceModPathResolver.ResolveCandidate(request);

        Assert.Equal(FalloutFaceModOutcome.Authored, resolution.Outcome);
        Assert.Equal(FaceModRoot + @"brokensteel.esm\00027F65_0.dds", resolution.Path);
    }

    [Fact]
    public void ResolveCandidate_AllRacesPresetUsesTheOwnerSexAndRace()
    {
        var request = Request(0x0013D6A2, [new FalloutFaceModSourceFile("FalloutNV.esm", true)]) with
        {
            FaceOwnerAcbsFlags = FalloutFaceModPathResolver.AllRacesPresetFlag | 0x1,
            FaceOwnerIsFemale = true,
            FaceOwnerRaceFormId = 0x00000019
        };

        var resolution = FalloutFaceModPathResolver.ResolveCandidate(request);

        Assert.Equal(FalloutFaceModOutcome.Authored, resolution.Outcome);
        Assert.Equal(FaceModRoot + @"falloutnv.esm\F00000019_0013D6A2_0.dds", resolution.Path);
    }

    [Fact]
    public void ResolveCandidate_GeneratesWhenTheEngineBuildsNoPath()
    {
        var files = new[] { new FalloutFaceModSourceFile("FalloutNV.esm", true) };
        FalloutFaceModRequest[] requests =
        [
            Request(FalloutFaceModPathResolver.PlayerBaseFormId, files),
            Request(0x00092BD2, files) with { IsRuntimeOnly = true },
            Request(0x00092BD2, files) with { RenderVariantLabel = "npc_plus_race" },
            Request(0x00092BD2, files) with { FaceOwnerIssue = "Use Traits template 0x00012345 is a leveled list" },
            Request(0x00092BD2, [new FalloutFaceModSourceFile("Tweaks.esp", false)]),
            Request(0x00092BD2, []),
            Request(0x00092BD2, files) with { FaceOwnerAcbsFlags = FalloutFaceModPathResolver.AllRacesPresetFlag }
        ];

        foreach (var request in requests)
        {
            var resolution = FalloutFaceModPathResolver.ResolveCandidate(request);
            Assert.Equal(FalloutFaceModOutcome.Generate, resolution.Outcome);
            Assert.Null(resolution.Path);
            Assert.False(string.IsNullOrWhiteSpace(resolution.Reason));
        }
    }

    [Fact]
    public void Resolve_ReportsAMissingFileWithThePathTheEngineOpens()
    {
        var request = Request(0x00092BD2, [new FalloutFaceModSourceFile("FalloutNV.esm", true)]);
        var expectedPath = FaceModRoot + @"falloutnv.esm\00092BD2_0.dds";
        string? probed = null;

        var missing = FalloutFaceModPathResolver.Resolve(request, path =>
        {
            probed = path;
            return false;
        });
        var present = FalloutFaceModPathResolver.Resolve(request, _ => true);

        Assert.Equal(expectedPath, probed);
        Assert.Equal(FalloutFaceModOutcome.MissingFile, missing.Outcome);
        Assert.Equal(expectedPath, missing.Path);
        Assert.Equal(FalloutFaceModOutcome.Authored, present.Outcome);
        Assert.Equal(expectedPath, present.Path);
    }

    [Fact]
    public void Resolve_DoesNotProbeWhenTheEngineGenerates()
    {
        var request = Request(FalloutFaceModPathResolver.PlayerBaseFormId,
            [new FalloutFaceModSourceFile("FalloutNV.esm", true)]);

        var resolution = FalloutFaceModPathResolver.Resolve(
            request,
            _ => throw new InvalidOperationException("A generated face must not probe for a facemod."));

        Assert.Equal(FalloutFaceModOutcome.Generate, resolution.Outcome);
    }

    [Fact]
    public void ResolveForAppearance_FollowsUseTraitsTemplatesToTheFaceOwner()
    {
        var index = SinglePluginIndex(true);
        index.Npcs[0x00001000] = new NpcScanEntry
        {
            TemplateFormId = 0x00002000,
            TemplateFlags = FalloutFaceModPathResolver.UseTraitsTemplateFlag
        };
        index.Npcs[0x00002000] = new NpcScanEntry
        {
            TemplateFormId = 0x00003000,
            TemplateFlags = FalloutFaceModPathResolver.UseTraitsTemplateFlag | 0x0002
        };
        index.Npcs[0x00003000] = new NpcScanEntry { IsFemale = true, AcbsFlags = 0x1, RaceFormId = 0x00000019 };

        var request = FalloutFaceModPathResolver.BuildRequest(index, 0x00001000, "FalloutNV.esm");
        var resolution = FalloutFaceModPathResolver.ResolveForAppearance(index, 0x00001000, "FalloutNV.esm");

        Assert.Equal(0x00003000u, request.FaceOwnerFormId);
        Assert.True(request.FaceOwnerIsFemale);
        Assert.Equal(FalloutFaceModOutcome.Authored, resolution.Outcome);
        Assert.Equal(FaceModRoot + @"falloutnv.esm\00003000_0.dds", resolution.Path);
    }

    [Fact]
    public void ResolveForAppearance_TemplateWithoutUseTraitsKeepsTheNpcOwnFace()
    {
        var index = SinglePluginIndex(true);
        index.Npcs[0x00001000] = new NpcScanEntry { TemplateFormId = 0x00002000, TemplateFlags = 0x0002 };
        index.Npcs[0x00002000] = new NpcScanEntry();

        var resolution = FalloutFaceModPathResolver.ResolveForAppearance(index, 0x00001000, "FalloutNV.esm");

        Assert.Equal(FaceModRoot + @"falloutnv.esm\00001000_0.dds", resolution.Path);
    }

    [Fact]
    public void ResolveForAppearance_GeneratesForLeveledLoopedOrMissingTemplates()
    {
        var index = SinglePluginIndex(true);
        index.LeveledNpcs[0x00009000] = [0x00002000];
        index.Npcs[0x00001000] = UseTraits(0x00009000);
        index.Npcs[0x00002000] = UseTraits(0x00003000);
        index.Npcs[0x00003000] = UseTraits(0x00002000);
        index.Npcs[0x00004000] = UseTraits(0x00008000);

        var leveled = FalloutFaceModPathResolver.ResolveForAppearance(index, 0x00001000, "FalloutNV.esm");
        var looped = FalloutFaceModPathResolver.ResolveForAppearance(index, 0x00002000, "FalloutNV.esm");
        var missing = FalloutFaceModPathResolver.ResolveForAppearance(index, 0x00004000, "FalloutNV.esm");

        Assert.Equal(FalloutFaceModOutcome.Generate, leveled.Outcome);
        Assert.Contains("leveled", leveled.Reason, StringComparison.Ordinal);
        Assert.Equal(FalloutFaceModOutcome.Generate, looped.Outcome);
        Assert.Contains("loops", looped.Reason, StringComparison.Ordinal);
        Assert.Equal(FalloutFaceModOutcome.Generate, missing.Outcome);
        Assert.Contains("not a loaded NPC_ record", missing.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveForAppearance_SinglePluginNeedsItsMasterFlag()
    {
        var plugin = SinglePluginIndex(false);
        plugin.Npcs[0x00001000] = new NpcScanEntry();

        var resolution = FalloutFaceModPathResolver.ResolveForAppearance(plugin, 0x00001000, "Tweaks.esp");

        Assert.Equal(FalloutFaceModOutcome.Generate, resolution.Outcome);
    }

    [Fact]
    public void ResolveForAppearance_LoadOrderFileListNamesTheOwner()
    {
        var index = SinglePluginIndex(false);
        index.Npcs[0x00027F65] = new NpcScanEntry();
        index.NpcSourceFiles[0x00027F65] =
        [
            new FalloutFaceModSourceFile("Fallout3.esm", true),
            new FalloutFaceModSourceFile("BrokenSteel.esm", true)
        ];

        var resolution = FalloutFaceModPathResolver.ResolveForAppearance(index, 0x00027F65, "Fallout3.esm");

        Assert.Equal(FaceModRoot + @"brokensteel.esm\00027F65_0.dds", resolution.Path);
    }

    [Fact]
    public void ResolveForAppearance_UnknownOrRuntimeOnlyFormsGenerate()
    {
        var index = SinglePluginIndex(true);
        index.Npcs[0x00001000] = new NpcScanEntry();

        var unknown = FalloutFaceModPathResolver.ResolveForAppearance(index, 0x00005000, "FalloutNV.esm");
        var runtimeOnly = FalloutFaceModPathResolver.ResolveForAppearance(
            index, 0x00001000, "FalloutNV.esm", isRuntimeOnly: true);

        Assert.Equal(FalloutFaceModOutcome.Generate, unknown.Outcome);
        Assert.Equal(FalloutFaceModOutcome.Generate, runtimeOnly.Outcome);
    }

    [Fact]
    public void LoadOrderSelection_KeepsEveryFileOfEachNpcWithItsMasterFlag()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-facemod-owner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var basePlugin = WritePlugin(directory, "Base.esm", true, 0x00000800, 0x00000801);
            var patch = WritePlugin(directory, "Patch.esm", true, 0x00000800);
            var tweaks = WritePlugin(directory, "Tweaks.esp", false, 0x00000800);
            var order = PluginLoadOrder.Create([basePlugin, patch, tweaks], false,
                path => path == basePlugin ? [] : ["Base.esm"]);
            var selection = LoadOrderRecordIndex.Build(order, TestContext.Current.CancellationToken);

            var index = NpcAppearanceSelection.Build(order, selection, TestContext.Current.CancellationToken);

            FalloutFaceModSourceFile[] expectedFiles =
            [
                new("Base.esm", true),
                new("Patch.esm", true),
                new("Tweaks.esp", false)
            ];
            Assert.Equal(BethesdaGame.FalloutNewVegas, index.Game);
            Assert.Equal(expectedFiles, index.NpcSourceFiles[0x00000800].ToArray());
            // The engine names the facemod after the last master-flagged file, not the winning plugin.
            Assert.Equal(
                FaceModRoot + @"patch.esm\00000800_0.dds",
                FalloutFaceModPathResolver.ResolveForAppearance(index, 0x00000800, "Base.esm").Path);
            Assert.Equal(
                FaceModRoot + @"base.esm\00000801_0.dds",
                FalloutFaceModPathResolver.ResolveForAppearance(index, 0x00000801, "Base.esm").Path);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Theory]
    [InlineData(new byte[] { 0x54, 0x45, 0x53, 0x34, 0, 0, 0, 0, 0x01, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 0x54, 0x45, 0x53, 0x34, 0, 0, 0, 0, 0x80, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x34, 0x53, 0x45, 0x54, 0, 0, 0, 0, 0, 0, 0, 0x01 }, true)]
    [InlineData(new byte[] { 0x34, 0x53, 0x45, 0x54, 0, 0, 0, 0, 0x01, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x54, 0x45, 0x53, 0x33, 0, 0, 0, 0, 0x01, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x54, 0x45, 0x53, 0x34, 0, 0, 0, 0 }, false)]
    public void IsMasterPlugin_ReadsBitOneOfTheTes4HeaderFlags(byte[] header, bool expected)
    {
        Assert.Equal(expected, NpcAppearanceIndexBuilder.IsMasterPlugin(header));
    }

    private static FalloutFaceModRequest Request(uint formId, FalloutFaceModSourceFile[] files)
    {
        return new FalloutFaceModRequest(formId, formId, 0, false, null, files);
    }

    private static NpcAppearanceIndex SinglePluginIndex(bool isMaster)
    {
        return new NpcAppearanceIndex { Game = BethesdaGame.FalloutNewVegas, SourcePluginIsMaster = isMaster };
    }

    private static NpcScanEntry UseTraits(uint templateFormId)
    {
        return new NpcScanEntry
        {
            TemplateFormId = templateFormId,
            TemplateFlags = FalloutFaceModPathResolver.UseTraitsTemplateFlag
        };
    }

    /// <summary>Writes a New Vegas plugin (HEDR 1.34), master flag set or clear, with one NPC_ per form ID.</summary>
    private static string WritePlugin(string directory, string name, bool isMaster, params uint[] npcFormIds)
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.34f);
        var header = EsmTestRecordBuilder.BuildRecordBytes(0, "TES4", false, ("HEDR", hedr));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), isMaster ? 1u : 0u);
        var bytes = header.Concat(npcFormIds.SelectMany(formId => EsmTestRecordBuilder.BuildRecordBytes(
            formId, "NPC_", false, ("EDID", "FaceOwner\0"u8.ToArray())))).ToArray();
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
