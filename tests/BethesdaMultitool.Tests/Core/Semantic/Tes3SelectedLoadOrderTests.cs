using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

public sealed class Tes3SelectedLoadOrderTests
{
    [Theory]
    [InlineData("Master.esm", new[] { "Expansion.esm", "Patch.esp" })]
    [InlineData("Expansion.esm", new[] { "Patch.esp", "Master.esm" })]
    [InlineData("Patch.esp", new[] { "Expansion.esm", "Master.esm" })]
    public async Task ASelectedMastersDefinitionNeverOverridesItsDependent(string primary, string[] supplementary)
    {
        var plugins = new Dictionary<string, (RecordCollection Records, string[] Masters)>
        {
            ["Master.esm"] = (Plugin("Base"), []),
            ["Expansion.esm"] = (Plugin("Expansion"), ["master.ESM"]),
            ["Patch.esp"] = (Plugin("Patched"), ["Missing.esm", "Expansion.esm"])
        };
        using var order = new global::BethesdaMultitool.LoadOrder();
        foreach (var name in supplementary)
        {
            var (records, masters) = plugins[name];
            order.Entries.Add(new LoadOrderEntry
            {
                FilePath = name,
                FileType = AnalysisFileType.EsmFile,
                Records = records,
                MountedAnalysis = new AnalysisResult { MountedPluginMasters = masters }
            });
        }

        var (primaryRecords, primaryMasters) = plugins[primary];
        await order.PrepareTes3ViewAsync(primary, AnalysisFileType.EsmFile, primaryRecords, primaryMasters);
        var (merged, resolver) = order.Tes3View!.Value;

        var pluginNames = Assert.IsType<string[]>(Tes3PluginNames.Get(merged));
        Assert.Equal(["Master.esm", "Expansion.esm", "Patch.esp"], pluginNames);
        var actor = Tes3IdIndex.For(merged).Resolve("local_actor", ["NPC_"]);
        var winner = Assert.IsType<uint>(actor.FormId);
        Assert.Equal(0x02000001u, winner);
        Assert.Equal(3, actor.Definitions);
        Assert.Equal("Patched", resolver.DisplayNames[winner]);
        Assert.Equal("Expansion", resolver.DisplayNames[0x01000001]);
        Assert.Equal("Base", resolver.DisplayNames[0x00000001]);
        Assert.Equal(1u, Assert.Single(primaryRecords.GenericRecords).FormId);

        order.Dispose();
        Assert.Null(order.Tes3View);
    }

    private static RecordCollection Plugin(string name) => new()
    {
        IsTes3 = true,
        Game = BethesdaGame.Morrowind,
        FormIdToDisplayName = new Dictionary<uint, string> { [1] = name },
        GenericRecords = [new() { FormId = 1, RecordType = "NPC_", EditorId = "local_actor", FullName = name }]
    };
}
