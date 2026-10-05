using System.CommandLine;
using System.CommandLine.Parsing;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Modeling;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>Controls the shared layer CLI grammar, usage mapping and independent Blender option bag.</summary>
public sealed class MeshLayerOptionTests
{
    /// <summary>Both writer-facing commands accept identical layer syntax.</summary>
    public static TheoryData<string[]> Commands => new()
    {
        new[] { "mesh", "convert", "a.nif", "out" },
        new[] { "mesh", "fidelity", "a.nif", "--format", "glb" }
    };

    /// <summary>Omitted and explicit defaults differ from All; explicit IDs preserve ordinal spelling and order.</summary>
    [Theory]
    [MemberData(nameof(Commands))]
    public void ModesAndIdsKeepTheirExactMeaning(string[] command)
    {
        var root = CreateRoot();
        AssertSelection(root.Parse(command), ModelLayerSelectionMode.Default, []);
        AssertSelection(root.Parse([.. command, "--layers", "default"]), ModelLayerSelectionMode.Default, []);
        AssertSelection(root.Parse([.. command, "--layers", "all"]), ModelLayerSelectionMode.All, []);
        AssertSelection(root.Parse([.. command, "--layers", "hidden:3,Hidden:3, switch:1:0 "]),
            ModelLayerSelectionMode.Explicit, ["hidden:3", "Hidden:3", " switch:1:0 "]);
        AssertSelection(root.Parse([.. command, "--layers", "All"]), ModelLayerSelectionMode.Explicit, ["All"]);
    }

    /// <summary>Empty fields, blank IDs and ordinal duplicates must not be silently removed or normalized.</summary>
    [Theory]
    [MemberData(nameof(Commands))]
    public void EmptyBlankAndDuplicateIdsAreUsageErrors(string[] command)
    {
        var root = CreateRoot();
        string[] invalid = ["", " ", ",", ",hidden:3", "hidden:3,", "hidden:3,,hidden:4", "hidden:3, ,hidden:4", "hidden:3,hidden:3"];
        foreach (var value in invalid)
        {
            AssertUsageError(root.Parse([.. command, "--layers", value]));
        }

        AssertSelection(root.Parse([.. command, "--layers", "hidden:3,Hidden:3"]),
            ModelLayerSelectionMode.Explicit, ["hidden:3", "Hidden:3"]);
    }

    /// <summary>The Shared ID-length and collection bounds remain inclusive through the CLI.</summary>
    [Theory]
    [MemberData(nameof(Commands))]
    public void SharedBoundsRemainInclusive(string[] command)
    {
        var root = CreateRoot();
        var longest = new string('a', 1024);
        AssertSelection(root.Parse([.. command, "--layers", longest]), ModelLayerSelectionMode.Explicit, [longest]);
        AssertUsageError(root.Parse([.. command, "--layers", longest + "a"]));
        var ids = Enumerable.Range(0, ModelDocument.MaximumLayerSets)
            .Select(index => "id:" + index.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        AssertSelection(root.Parse([.. command, "--layers", string.Join(',', ids)]), ModelLayerSelectionMode.Explicit, ids);
        AssertUsageError(root.Parse([.. command, "--layers", string.Join(',', ids) + ",overflow"]));
    }

    /// <summary>Missing values, extra tokens and repeated options are usage errors, not execution failures.</summary>
    [Theory]
    [MemberData(nameof(Commands))]
    public void BadArityIsUsageExitTwo(string[] command)
    {
        var root = CreateRoot();
        AssertUsageError(root.Parse([.. command, "--layers"]));
        AssertUsageError(root.Parse([.. command, "--layers", "--scale", "1"]));
        AssertUsageError(root.Parse([.. command, "--layers", "all", "extra"]));
        AssertUsageError(root.Parse([.. command, "--layers", "all", "--layers", "default"]));
        AssertSelection(root.Parse([.. command, "--layers", "all", "--scale", "2"]), ModelLayerSelectionMode.All, []);
    }

    /// <summary>Layers coexist with A4 options, which still require the Blender writer and valid values.</summary>
    [Fact]
    public void BlenderOptionsKeepTheirOwnUsageRules()
    {
        var root = CreateRoot();
        string[] command = ["mesh", "convert", "a.nif", "out", "--layers", "all"];
        AssertSelection(root.Parse([.. command, "--format", "blend", "--blender-memory", "2.5",
            "--blender-timeout", "30"]), ModelLayerSelectionMode.All, []);
        AssertUsageError(root.Parse([.. command, "--format", "glb", "--blender-memory", "2.5"]));
        AssertUsageError(root.Parse([.. command, "--format", "blend", "--blender-memory", "0"]));
        AssertUsageError(root.Parse([.. command, "--format", "blend", "--blender-timeout"]));
    }

    /// <summary>The same layer object reaches writer options without entering or replacing the Blender bag.</summary>
    [Fact]
    public void ConvertOptionsKeepLayersIndependentOfBlenderOptions()
    {
        var layers = new ModelLayerSelection(ModelLayerSelectionMode.Explicit, ["hidden:3", "switch:1:0"]);
        var blend = MeshCommand.CreateConvertOptions("blend", 2, true, null, "2.5", "30", layers);
        Assert.Same(layers, blend.Layers);
        Assert.Equal(2, blend.Scale);
        Assert.True(blend.Overwrite);
        Assert.Equal(2, blend.WriterOptions.Count);
        Assert.Equal("2.5", blend.WriterOptions[BethesdaModelWorkflow.BlenderMemoryOptionKey]);
        Assert.Equal("30", blend.WriterOptions[BethesdaModelWorkflow.BlenderTimeoutOptionKey]);
        var glb = MeshCommand.CreateConvertOptions("glb", 1, false, null, null, null, layers);
        Assert.Same(layers, glb.Layers);
        Assert.Empty(glb.WriterOptions);
        var defaults = MeshCommand.CreateConvertOptions("glb", 1, false, null, null, null);
        Assert.Equal(ModelLayerSelectionMode.Default, defaults.Layers.Mode);
        Assert.Empty(defaults.Layers.Ids);
    }

    private static RootCommand CreateRoot()
    {
        var root = new RootCommand();
        root.Subcommands.Add(MeshCommand.Create());
        return root;
    }

    private static void AssertSelection(ParseResult parse, ModelLayerSelectionMode mode, string[] ids)
    {
        Assert.Empty(parse.Errors);
        var option = Assert.IsType<Option<ModelLayerSelection>>(
            Assert.Single(parse.CommandResult.Command.Options, candidate => candidate.Name == "--layers"));
        var selection = Assert.IsType<ModelLayerSelection>(parse.GetValue(option));
        Assert.Equal(mode, selection.Mode);
        Assert.Equal(ids, selection.Ids);
        Assert.Equal(0, MeshCommand.MapUsageExitCode(parse, 0));
    }

    private static void AssertUsageError(ParseResult parse)
    {
        Assert.NotEmpty(parse.Errors);
        Assert.Equal(MeshCommand.UsageExitCode, MeshCommand.MapUsageExitCode(parse, 1));
    }
}
