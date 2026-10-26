using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Exercises public CLI parsing and concrete inventory preparation without archives or graphics.</summary>
public sealed class NpcRenderPreviewInventoryTests
{
    /// <summary>The ordinary render command does not invent a preview level or random seed.</summary>
    [Fact]
    public void DefaultCommandKeepsPreviewContextAbsent()
    {
        var command = RenderNpcCommand.Create();
        var parsed = command.Parse(["meshes.bsa", "--esm", "Oblivion.esm", "-o", "output"]);

        Assert.Empty(parsed.Errors);
        Assert.Null(parsed.GetValue(LevelOption(command)));
        Assert.Null(parsed.GetValue(SeedOption(command)));
    }

    /// <summary>Both unsigned boundaries survive parsing; zero is a valid seed and is never treated as absent.</summary>
    [Theory]
    [InlineData("1", "0", (ushort)1, 0u)]
    [InlineData("65535", "4294967295", ushort.MaxValue, uint.MaxValue)]
    public void ExplicitPreviewBoundariesAreAccepted(string level, string seed, ushort expectedLevel, uint expectedSeed)
    {
        var command = RenderNpcCommand.Create();
        var parsed = command.Parse(["meshes.bsa", "--esm", "Oblivion.esm", "-o", "output",
            "--npc", "0x00085969", "--level", level, "--seed", seed]);

        Assert.Empty(parsed.Errors);
        Assert.Equal(expectedLevel, parsed.GetValue(LevelOption(command)));
        Assert.Equal(expectedSeed, parsed.GetValue(SeedOption(command)));
    }

    /// <summary>Supplying only a level keeps legacy tier selection separate from seeded generation.</summary>
    [Fact]
    public void LevelOnlyDoesNotSupplyASeed()
    {
        var command = RenderNpcCommand.Create();
        var parsed = command.Parse(["meshes.bsa", "--esm", "Oblivion.esm", "-o", "output",
            "--npc", "0x00085969", "--level", "5"]);

        Assert.Empty(parsed.Errors);
        Assert.Equal((ushort)5, parsed.GetValue(LevelOption(command)));
        Assert.Null(parsed.GetValue(SeedOption(command)));
    }

    /// <summary>Invalid ranges and unsupported output/source routes fail at parsing before any file or graphics access.</summary>
    [Theory]
    [InlineData("--level 0")]
    [InlineData("--level -1")]
    [InlineData("--level 65536")]
    [InlineData("--seed 7")]
    [InlineData("--level 1 --seed -1")]
    [InlineData("--level 1 --seed 4294967296")]
    [InlineData("--level 1 --glb")]
    [InlineData("--level 1 --dmp capture.dmp")]
    [InlineData("--level 1 --dmp-equip")]
    public void InvalidPreviewRequestsAreRejected(string options)
    {
        var command = RenderNpcCommand.Create();
        var parsed = command.Parse("meshes.bsa --esm Oblivion.esm -o output --npc 0x00085969 " + options);

        Assert.NotEmpty(parsed.Errors);
    }

    /// <summary>Malformed existing options retain their own parse errors with and without a preview request.</summary>
    [Theory]
    [InlineData("--dmp", "--dmp", false)]
    [InlineData("--dmp", "--dmp", true)]
    [InlineData("--npc-file", "--npc-file", false)]
    [InlineData("--npc-file", "--npc-file", true)]
    [InlineData("--npc", "--npc", false)]
    [InlineData("--npc", "--npc", true)]
    [InlineData("--glb", "--glb true --glb false", false)]
    [InlineData("--glb", "--glb true --glb false", true)]
    [InlineData("--dmp-equip", "--dmp-equip true --dmp-equip false", false)]
    [InlineData("--dmp-equip", "--dmp-equip true --dmp-equip false", true)]
    public void MalformedPreviewRelatedOptionsRemainParseErrors(string optionName, string arguments, bool preview)
    {
        var command = RenderNpcCommand.Create();
        var previewOptions = preview ? "--level 20 --seed 42 " : string.Empty;
        var parsed = command.Parse("meshes.bsa --esm Oblivion.esm -o output " + previewOptions + arguments);
        var option = Assert.Single(command.Options, candidate => candidate.Name == optionName);
        var optionResult = parsed.GetResult(option);

        Assert.NotNull(optionResult);
        Assert.Contains(parsed.Errors, error => ReferenceEquals(error.SymbolResult, optionResult));
    }

    /// <summary>The CLI cannot silently apply one generated inventory to an unfiltered actor batch.</summary>
    [Fact]
    public void PreviewRequiresAnExplicitActorFilter()
    {
        var command = RenderNpcCommand.Create();
        var parsed = command.Parse(["meshes.bsa", "--esm", "Oblivion.esm", "-o", "output", "--level", "1"]);

        Assert.NotEmpty(parsed.Errors);
    }

    /// <summary>Actual filter results must identify one NPC and exclude creature or mixed batches.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void AmbiguousOrCreatureSelectionIsRefused(int npcCount, int creatureCount)
    {
        Assert.Throws<ArgumentException>(() => NpcPreviewInventory.ValidateSelection(npcCount, creatureCount));
    }

    /// <summary>Known seed-seven draws select concrete TES4 leaves; later source mutation cannot reroll the retained preview.</summary>
    [Fact]
    public void OblivionGenerationRetainsTheOncePreparedConcreteItems()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Oblivion,
            Npcs = [new NpcRecord { FormId = 1, Inventory = [new InventoryItem(100, 6)] }],
            MiscItems = [new MiscItemRecord { FormId = 201 }, new MiscItemRecord { FormId = 202 },
                new MiscItemRecord { FormId = 203 }],
            LeveledLists = [new LeveledListRecord { FormId = 100, Flags = 3,
                Entries = [new LeveledEntry(1, 201, 1), new LeveledEntry(1, 202, 1), new LeveledEntry(1, 203, 1)] }]
        };
        var generation = NpcPreviewInventory.Generate(new ActorInspector(records), 1, 5, 7,
            TestContext.Current.CancellationToken);
        records.Npcs[0].Inventory.Clear();
        records.LeveledLists[0].Entries.Clear();

        Assert.True(generation.Complete);
        Assert.Equal((uint)7, generation.Seed);
        Assert.Equal((ushort)5, generation.Level);
        Assert.Equal(new uint[] { 203, 201, 202, 203, 201, 201 }, generation.Items.Select(item => item.ItemFormId));
        Assert.All(generation.Items, item => Assert.Equal(1, item.Count));
    }

    /// <summary>A missing actor or cancellation cannot be converted into an empty successful preview.</summary>
    [Fact]
    public void MissingActorAndCancellationRemainFailures()
    {
        var inspector = new ActorInspector(new RecordCollection { Game = BethesdaGame.Oblivion });
        Assert.Throws<InvalidOperationException>(() => NpcPreviewInventory.Generate(inspector, 1, 5, 7,
            TestContext.Current.CancellationToken));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            NpcPreviewInventory.Generate(inspector, 1, 5, 7, cancellation.Token));
    }

    /// <summary>Locates the actual typed command option rather than a duplicate parser.</summary>
    private static Option<ushort?> LevelOption(Command command) =>
        Assert.IsType<Option<ushort?>>(Assert.Single(command.Options, option => option.Name == "--level"));

    /// <summary>Locates the actual unsigned seed option, including its maximum accepted value.</summary>
    private static Option<uint?> SeedOption(Command command) =>
        Assert.IsType<Option<uint?>>(Assert.Single(command.Options, option => option.Name == "--seed"));
}
