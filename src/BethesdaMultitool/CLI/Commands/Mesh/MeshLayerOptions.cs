using System.CommandLine;
using System.CommandLine.Parsing;
using Slfx77.Multitool.Core.Models.Export;

namespace BethesdaMultitool.CLI.Commands.Mesh;

/// <summary>Parses the layer policy shared by conversion and resolved fidelity without inspecting writer output.</summary>
internal static class MeshLayerOptions
{
    /// <summary>Creates a single-value option whose omitted value keeps the source default layers.</summary>
    internal static Option<ModelLayerSelection> Create()
    {
        return new Option<ModelLayerSelection>("--layers")
        {
            Description = "Layer selection: default (source defaults), all, or comma-separated exact, case-sensitive " +
                          "layer IDs. IDs retain their order and are not trimmed; blank or duplicate IDs are invalid",
            HelpName = "default|all|id,...",
            DefaultValueFactory = _ => new ModelLayerSelection(),
            Arity = ArgumentArity.ExactlyOne,
            AllowMultipleArgumentsPerToken = false,
            CustomParser = Parse
        };
    }

    /// <summary>Uses Shared's bounded ordinal ID validation and reports malformed input as a CLI usage error.</summary>
    private static ModelLayerSelection Parse(ArgumentResult result)
    {
        if (result.Tokens.Count == 1)
        {
            var value = result.Tokens[0].Value;
            try
            {
                return value switch
                {
                    "default" => new ModelLayerSelection(),
                    "all" => new ModelLayerSelection(ModelLayerSelectionMode.All),
                    _ => new ModelLayerSelection(ModelLayerSelectionMode.Explicit, value.Split(','))
                };
            }
            catch (ArgumentException)
            {
                // The constructor owns bounds and ordinal uniqueness; no source ID is normalized here.
            }
        }

        result.AddError("--layers requires one value: default, all, or comma-separated nonblank, bounded, unique layer IDs.");
        return new ModelLayerSelection();
    }
}
