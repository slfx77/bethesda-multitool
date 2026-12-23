// SPDX-License-Identifier: 0BSD

using System.CommandLine;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;

namespace BethesdaMultitool.CLI.Commands.Diagnostics;

/// <summary>Build step: writes BMT's shader list with its sources, for Shared's pack tool to compile.</summary>
/// <remarks>The just-built assembly writes it, so the pack always comes from the list and the sources that the
/// application itself carries. The application holds no compiler.</remarks>
internal static class WriteShaderListCommand
{
    internal const string CommandName = "write-shader-list";

    internal static Command Create()
    {
        var outputArgument = new Argument<string>("output")
        {
            Description = CliText.Get("Cli_WriteShaderListCommand_Create_outputArgument_Help")
        };
        var command = new Command(CommandName, CliText.Get("Cli_WriteShaderListCommand_Create_command_Help"));
        command.Arguments.Add(outputArgument);
        command.SetAction((parseResult, cancellationToken) =>
            WriteAsync(parseResult.GetValue(outputArgument)!, cancellationToken));
        return command;
    }

    /// <summary>Writes the list, or leaves the file alone when it already holds the same list.</summary>
    /// <param name="outputPath">The file, named after the inventory: <c>bethesda.shaderwork</c>.</param>
    /// <param name="cancellationToken">Cancels before the file is replaced.</param>
    /// <returns>Zero.</returns>
    /// <remarks>The build compiles the pack again only when this file is newer than the pack, so an unchanged list
    /// must keep its time.</remarks>
    internal static async Task<int> WriteAsync(string outputPath, CancellationToken cancellationToken)
    {
        using var list = new MemoryStream();
        ShaderInventoryWorkList.Write(list, BethesdaShaders.Inventory);
        var bytes = list.ToArray();
        var fullPath = Path.GetFullPath(outputPath);
        if (File.Exists(fullPath) &&
            (await File.ReadAllBytesAsync(fullPath, cancellationToken).ConfigureAwait(false)).AsSpan()
            .SequenceEqual(bytes))
        {
            return 0;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await AtomicFileWriter.WriteAsync(fullPath,
                (temporaryPath, token) => File.WriteAllBytesAsync(temporaryPath, bytes, token),
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return 0;
    }
}
