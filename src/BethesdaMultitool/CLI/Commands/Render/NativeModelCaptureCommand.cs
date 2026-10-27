// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.Core.AssetBrowse;
#if WINDOWS_GUI
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Rendering.Npc;
#endif

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>Exposes the Assets gallery's native NIF preparation and transparent prop capture to the CLI.</summary>
internal static class NativeModelCaptureCommand
{
    /// <summary>Creates identical syntax on all platforms; portable execution refuses before file access.</summary>
    internal static Command Create()
    {
        var command = new Command("model", CliText.Get("Cli_ModelNative_Help"));
        var source = new Argument<string>("source") { Description = CliText.Get("Cli_ModelNative_Source") };
        var asset = new Option<string>("--asset") { Required = true, Description = CliText.Get("Cli_ModelNative_Asset") };
        var output = new Option<string>("-o", "--output") { Required = true, Description = CliText.Get("Cli_ModelNative_Output") };
        var size = new Option<int>("--size") { DefaultValueFactory = _ => 512, Description = CliText.Get("Cli_ModelNative_Size") };
        command.Arguments.Add(source);
        command.Options.Add(asset);
        command.Options.Add(output);
        command.Options.Add(size);
        command.SetAction(async (parsed, token) =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var selector = parsed.GetValue(asset)!;
                var destination = parsed.GetValue(output)!;
                var pixels = parsed.GetValue(size);
                ValidateOptions(selector, destination, pixels);
#if WINDOWS_GUI
                return await RunAsync(parsed.GetValue(source)!, selector, destination, pixels, token);
#else
                await Task.CompletedTask;
                Console.Error.WriteLine(CliText.Get("Cli_ModelNative_Unavailable"));
                return 2;
#endif
            }
            catch (OperationCanceledException) { return 130; }
            catch (NotSupportedException failure)
            {
                Console.Error.WriteLine(CliText.Format("Cli_ModelNative_Failure", failure.Message));
                return 2;
            }
            catch (Exception failure) when (failure is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Console.Error.WriteLine(CliText.Format("Cli_ModelNative_Failure", failure.Message));
                return 1;
            }
        });
        return command;
    }

    /// <summary>Validates exact relative selection and bounded PNG dimensions without probing either path.</summary>
    /// <param name="selector">Full virtual NIF path beneath the chosen source.</param>
    /// <param name="output">New PNG destination spelling.</param>
    /// <param name="size">Square pixel extent, from 64 through 4096.</param>
    /// <exception cref="ArgumentException">Selection or output spelling is invalid, or the extent is out of bounds.</exception>
    internal static void ValidateOptions(string selector, string output, int size)
    {
        _ = SelectorParts(selector);
        if (size is < 64 or > 4096)
            throw new ArgumentOutOfRangeException(nameof(size), CliText.Get("Cli_ModelNative_InvalidSize"));
        if (string.IsNullOrWhiteSpace(output) || !Path.GetExtension(output).Equals(".png", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(CliText.Get("Cli_ModelNative_InvalidOutput"), nameof(output));
    }

    /// <summary>Selects one exact virtual occurrence; duplicate leaf names elsewhere never become a fallback.</summary>
    /// <param name="root">The caller-owned browse tree root.</param>
    /// <param name="selector">Full relative NIF path, accepting either directory separator.</param>
    /// <param name="token">Cancellation before each tree level.</param>
    /// <returns>The selected NIF node belonging to the original tree.</returns>
    /// <exception cref="InvalidDataException">The occurrence is absent, ambiguous or is not a model.</exception>
    internal static AssetNode SelectAsset(AssetNode root, string selector, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(root);
        token.ThrowIfCancellationRequested();
        var current = root;
        foreach (var part in SelectorParts(selector))
        {
            token.ThrowIfCancellationRequested();
            AssetNode? match = null;
            foreach (var child in current.Children)
            {
                token.ThrowIfCancellationRequested();
                if (!child.Name.Equals(part, StringComparison.OrdinalIgnoreCase)) continue;
                if (match is not null)
                    throw new InvalidDataException(CliText.Format("Cli_ModelNative_Ambiguous", selector));
                match = child;
            }
            current = match ?? throw new InvalidDataException(CliText.Format("Cli_ModelNative_NotFound", selector));
        }
        if (!AssetNifPreviewSource.IsCandidate(current))
            throw new InvalidDataException(CliText.Format("Cli_ModelNative_NotFound", selector));
        return current;
    }

    /// <summary>Rejects absolute paths, traversal and empty components consistently on Windows and Linux.</summary>
    private static string[] SelectorParts(string selector)
    {
        if (string.IsNullOrWhiteSpace(selector))
            throw new ArgumentException(CliText.Get("Cli_ModelNative_InvalidAsset"), nameof(selector));
        var parts = selector.Replace('/', '\\').Split('\\');
        if (selector.Contains(':') || parts.Any(part => part.Length == 0 || part is "." or "..") ||
            !Path.GetExtension(parts[^1]).Equals(".nif", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(CliText.Get("Cli_ModelNative_InvalidAsset"), nameof(selector));
        return parts;
    }

#if WINDOWS_GUI
    /// <summary>Retains source ownership through capture and retires graphics on the capture thread before saving.</summary>
    private static async Task<int> RunAsync(string source, string selector, string output, int size, CancellationToken token)
    {
        WorldPreviewCommand.ValidateDestination(output);
        using var session = Directory.Exists(source)
            ? AssetBrowseSession.OpenFolder(source)
            : AssetBrowseSession.OpenArchive(source, cancellationToken: token);
        var node = SelectAsset(session.Root, selector, token);
        var prepared = AssetNifPreviewSource.Load(session, node, token, out var primaryHash, out var winningSource);
        if (!prepared.ExternalGeometry.IsComplete)
            throw new NotSupportedException(prepared.ExternalGeometry.IncompleteWarningMessage);
        if (prepared.Scene is not { MeshParts.Count: > 0 } scene)
            throw new InvalidDataException(CliText.Get("AssetPreview_NoModelGeometry"));

        // This synchronous call owns initialization, texture settlement, readback and fenced retirement.
        // No asynchronous continuation may move that lifetime to another thread.
        var image = NpcNativeCapture12.CapturePreparedModel(scene, size, token);
        token.ThrowIfCancellationRequested();
        await WorldPreviewCommand.SaveRgbaAsync(image.Pixels, image.Width, image.Height, output, token);
        Console.WriteLine(CliText.Format("Cli_ModelNative_Complete", Path.GetFullPath(output), image.Width, image.Height));
        Console.WriteLine(CliText.Format("Cli_ModelNative_Provenance", winningSource, node.VirtualPath, primaryHash, scene.MeshParts.Count));
        return 0;
    }
#endif
}
