using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

public sealed class NpcFaceAssetCollectorTests
{
    [Fact]
    public void Collect_MasterOverlays_RebasesMaleAndFemaleSidecarsToOutputPlugin()
    {
        var records = new RecordCollection
        {
            Npcs =
            [
                new NpcRecord { FormId = 0x00104F09, Stats = Stats(0) },
                new NpcRecord { FormId = 0x00104E84, Stats = Stats(1) }
            ]
        };

        var result = NpcFaceAssetCollector.Collect(records, new Dictionary<uint, uint>(), "xex21.v124.esm");

        Assert.Equal(4, result.SourcePaths.Count);
        Assert.Equal(
            "textures\\characters\\facemods\\xex21.v124.esm\\00104f09_0.dds",
            result.PackPathRenames[
                "textures\\characters\\facemods\\falloutnv.esm\\00104f09_0.dds"]);
        Assert.Equal(
            "textures\\characters\\bodymods\\xex21.v124.esm\\00104f09modbodymale.dds",
            result.PackPathRenames[
                "textures\\characters\\bodymods\\falloutnv.esm\\00104f09modbodymale.dds"]);
        Assert.Equal(
            "textures\\characters\\bodymods\\xex21.v124.esm\\00104e84modbodyfemale.dds",
            result.PackPathRenames[
                "textures\\characters\\bodymods\\falloutnv.esm\\00104e84modbodyfemale.dds"]);
    }

    [Fact]
    public void Collect_AllocatedNpc_UsesSourceIdentityAndTargetLocalFormId()
    {
        var records = new RecordCollection
        {
            Npcs = [new NpcRecord { FormId = 0x010030AB, Stats = Stats(0) }]
        };
        var aliases = new Dictionary<uint, uint> { [0x00125126] = 0x010030AB };

        var result = NpcFaceAssetCollector.Collect(records, aliases, "Example.ESM");

        Assert.Equal(
            "textures\\characters\\facemods\\example.esm\\000030ab_0.dds",
            result.PackPathRenames[
                "textures\\characters\\facemods\\falloutnv.esm\\00125126_0.dds"]);
        Assert.Equal(
            "textures\\characters\\bodymods\\example.esm\\000030abmodbodymale.dds",
            result.PackPathRenames[
                "textures\\characters\\bodymods\\falloutnv.esm\\00125126modbodymale.dds"]);
    }

    [Fact]
    public void Collect_AllRacesPreset_NamesSexAndRaceBeforeTheNpc()
    {
        var records = new RecordCollection
        {
            Npcs =
            [
                new NpcRecord { FormId = 0x0013D6A2, Stats = Stats(0x00400001), Race = 0x00000019 },
                new NpcRecord { FormId = 0x010030AC, Stats = Stats(0x00400000), Race = 0x010030AD }
            ]
        };
        var aliases = new Dictionary<uint, uint> { [0x00019CEF] = 0x010030AC, [0x000042BF] = 0x010030AD };

        var result = NpcFaceAssetCollector.Collect(records, aliases, "Example.esm");

        // Retail ships falloutnv.esm\f00000019_0013d6a2_0.dds: F or M, the race, then the NPC.
        Assert.Equal(
            "textures\\characters\\facemods\\example.esm\\f00000019_0013d6a2_0.dds",
            result.PackPathRenames[
                "textures\\characters\\facemods\\falloutnv.esm\\f00000019_0013d6a2_0.dds"]);
        Assert.Equal(
            "textures\\characters\\facemods\\example.esm\\m000030ad_000030ac_0.dds",
            result.PackPathRenames[
                "textures\\characters\\facemods\\falloutnv.esm\\m000042bf_00019cef_0.dds"]);
    }

    [Fact]
    public void Collect_RecordFromAnotherFile_HasNoBaselineFacemodCandidate()
    {
        var records = new RecordCollection
        {
            Npcs = [new NpcRecord { FormId = 0x02001234, Stats = Stats(0) }]
        };

        var result = NpcFaceAssetCollector.Collect(records, new Dictionary<uint, uint>(), "output.esm");

        Assert.DoesNotContain(result.SourcePaths, path => path.Contains("\\facemods\\", StringComparison.Ordinal));
        Assert.Contains(
            "textures\\characters\\bodymods\\falloutnv.esm\\02001234modbodymale.dds",
            result.SourcePaths);
    }

    [Fact]
    public void Collect_ZeroFormId_IsIgnored()
    {
        var records = new RecordCollection { Npcs = [new NpcRecord()] };

        var result = NpcFaceAssetCollector.Collect(records, new Dictionary<uint, uint>(), "output.esm");

        Assert.Empty(result.SourcePaths);
        Assert.Empty(result.PackPathRenames);
    }

    private static ActorBaseSubrecord Stats(uint flags)
    {
        return new ActorBaseSubrecord(flags, 0, 0, 1, 0, 0, 100, 0, 0, 0, 0, false);
    }
}