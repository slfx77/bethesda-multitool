using BethesdaMultitool.CLI.Rendering.Gltf;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using Slfx77.Multitool.Media.Validation;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Rendering.Nif;

internal static class NifExportPipeline
{
    internal static void Run(NifExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        Directory.CreateDirectory(Path.GetDirectoryName(settings.OutputPath) ?? ".");

        var rawData = File.ReadAllBytes(settings.InputPath);
        if (!NifExportSceneAssembly.TryParseForExport(rawData, out var nifData, out var nif, out var error))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] {0}", error);
            return;
        }

        using var textureResolver = settings.TextureSourcePaths is { Length: > 0 }
            ? new NifTextureResolver(settings.TextureSourcePaths)
            : new NifTextureResolver();

        var scene = NifExportSceneAssembly.BuildForExport(nifData, nif, settings.InputPath, textureResolver);
        if (scene == null || scene.MeshParts.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]Skipped:[/] {0} (no exportable geometry)",
                Path.GetFileName(settings.InputPath));
            return;
        }

        GlbWriter.Write(scene, textureResolver, settings.OutputPath);

        // Validate the written GLB through Shared's Khronos validator; a failed GLB stays on disk.
        var validator = GltfExportValidation.Locate(CancellationToken.None);
        if (validator.Status == GltfValidatorLookupStatus.Found && validator.Location is { } location)
        {
            AnsiConsole.MarkupLine(Markup.Escape(GltfExportValidation.ValidatorLine(location)));
        }

        var validation = GltfExportValidation.Validate(validator, settings.OutputPath, CancellationToken.None);
        if (validation.ExportFails)
        {
            throw new GltfExportValidationException(validation, settings.OutputPath);
        }

        if (validation.Kind == GltfExportValidationKind.NotValidated)
        {
            AnsiConsole.MarkupLine("[yellow]{0}[/]", Markup.Escape(validation.Summary));
            AnsiConsole.MarkupLine("  {0}", Markup.Escape(validation.Detail ?? string.Empty));
        }

        var suffix = validation.Kind == GltfExportValidationKind.Validated
            ? Markup.Escape(validation.Summary)
            : "[yellow]" + Markup.Escape(GltfExportValidation.NotValidatedText) + "[/]";
        AnsiConsole.MarkupLine(
            "[green]OK:[/] {0} -> {1}; {2}",
            Markup.Escape(Path.GetFileName(settings.InputPath)),
            Markup.Escape(Path.GetFileName(settings.OutputPath)),
            suffix);
    }
}
