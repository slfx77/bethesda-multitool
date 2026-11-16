// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.Core.AssetBrowse;
#if WINDOWS_GUI
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Rendering.Npc;
#endif

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     `render classic-model`: a Daggerfall, Battlespire or Redguard mesh drawn as its Explore > Assets gallery tile
///     draws it (ClassicMeshThumbnailSource's preparation, NpcNativeCapture12's model frame), as a new PNG.
/// </summary>
internal static class ClassicModelCaptureCommand
{
    /// <summary>Creates identical syntax on all platforms; portable execution refuses before file access.</summary>
    internal static Command Create()
    {
        var command = new Command("classic-model", CliText.Get("Cli_ClassicModel_Help"));
        var source = new Argument<string>("source") { Description = CliText.Get("Cli_ClassicModel_Source") };
        var asset = new Option<string>("--asset")
        {
            Required = true,
            Description = CliText.Get("Cli_ClassicModel_Asset")
        };
        var output = new Option<string>("-o", "--output")
        {
            Required = true,
            Description = CliText.Get("Cli_ClassicModel_Output")
        };
        var size = new Option<int>("--size")
        {
            DefaultValueFactory = _ => 512,
            Description = CliText.Get("Cli_ClassicModel_Size")
        };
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
                await Console.Error.WriteLineAsync(CliText.Get("Cli_ClassicModel_Unavailable"));
                return 2;
#endif
            }
            catch (OperationCanceledException) { return 130; }
            catch (NotSupportedException failure)
            {
                await Console.Error.WriteLineAsync(CliText.Format("Cli_ClassicModel_Failure", failure.Message));
                return 2;
            }
            catch (Exception failure) when (failure is ArgumentException or IOException or InvalidDataException or
                                                UnauthorizedAccessException or InvalidOperationException)
            {
                await Console.Error.WriteLineAsync(CliText.Format("Cli_ClassicModel_Failure", failure.Message));
                return 1;
            }
        });
        return command;
    }

    /// <summary>Validates the selector, the size and the output spelling without probing either path.</summary>
    /// <param name="selector">A relative path inside the source (no root, traversal or empty part).</param>
    /// <param name="output">New PNG destination spelling.</param>
    /// <param name="size">Square pixel extent, from 64 through 4096.</param>
    /// <exception cref="ArgumentException">An invalid selector or output spelling, or a size out of bounds.</exception>
    internal static void ValidateOptions(string selector, string output, int size)
    {
        _ = SelectorParts(selector);
        if (size is < 64 or > 4096)
            throw new ArgumentOutOfRangeException(nameof(size), CliText.Get("Cli_ClassicModel_InvalidSize"));
        if (string.IsNullOrWhiteSpace(output) ||
            !Path.GetExtension(output).Equals(".png", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(CliText.Get("Cli_ClassicModel_InvalidOutput"), nameof(output));
    }

    /// <summary>One exact occurrence, matched part by part without case; a classic mesh candidate only.</summary>
    /// <param name="root">The caller-owned browse tree root.</param>
    /// <param name="selector">Full relative path, accepting either directory separator.</param>
    /// <param name="token">Cancellation before each tree level.</param>
    /// <returns>The selected node belonging to the original tree.</returns>
    /// <exception cref="InvalidDataException">The occurrence is absent, ambiguous or not a classic mesh.</exception>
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
                    throw new InvalidDataException(CliText.Format("Cli_ClassicModel_Ambiguous", selector));
                match = child;
            }

            current = match ?? throw new InvalidDataException(CliText.Format("Cli_ClassicModel_NotFound", selector));
        }

        if (!ClassicMeshThumbnailSource.IsCandidate(current))
            throw new InvalidDataException(CliText.Format("Cli_ClassicModel_NotFound", selector));
        return current;
    }

    /// <summary>Why a prepared mesh draws nothing, in the gallery's own words.</summary>
    /// <param name="prepared">A preparation without a scene.</param>
    /// <param name="selector">The selector, for the unreadable case.</param>
    /// <returns>The reason.</returns>
    internal static string Unprepared(ClassicMeshTilePreparation prepared, string selector)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        return prepared.Outcome switch
        {
            ClassicMeshTileOutcome.TooLarge => CliText.Format(ClassicMeshThumbnailSource.TooLargeKey,
                prepared.Bytes, prepared.Budget),
            ClassicMeshTileOutcome.Fxart => CliText.Format(ClassicMeshThumbnailSource.FxartDeclinedKey,
                prepared.Detail),
            ClassicMeshTileOutcome.NotAMesh => CliText.Get(ClassicMeshThumbnailSource.NotAMeshKey),
            ClassicMeshTileOutcome.Failed => prepared.Detail ?? CliText.Get("AssetPreview_NoModelGeometry"),
            _ => CliText.Format("Cli_ClassicModel_Unreadable", selector)
        };
    }

    /// <summary>Rejects absolute paths, traversal and empty components consistently on Windows and Linux.</summary>
    private static string[] SelectorParts(string selector)
    {
        if (string.IsNullOrWhiteSpace(selector))
            throw new ArgumentException(CliText.Get("Cli_ClassicModel_InvalidAsset"), nameof(selector));
        var parts = selector.Replace('/', '\\').Split('\\');
        if (selector.Contains(':') || parts.Any(part => part.Length == 0 || part is "." or ".."))
            throw new ArgumentException(CliText.Get("Cli_ClassicModel_InvalidAsset"), nameof(selector));
        return parts;
    }

#if WINDOWS_GUI
    /// <summary>Retains the source through capture and retires graphics on the capture thread before saving.</summary>
    private static async Task<int> RunAsync(string source, string selector, string output, int size,
        CancellationToken token)
    {
        WorldPreviewCommand.ValidateDestination(output);
        // The content sniff names ARCH3D.BSA's nameless records (Model by their v2.x head), as Explore's gallery does;
        // without it every numbered record is Raw and no object id selects.
        using var session = Directory.Exists(source)
            ? AssetBrowseSession.OpenFolder(source)
            : AssetBrowseSession.OpenArchive(source, sniffContent: true, cancellationToken: token);
        var node = SelectAsset(session.Root, selector, token);
        var prepared = ClassicMeshThumbnailSource.Prepare(session, node, token);
        // A reader failure or no drawable geometry exits 1, as render model's InvalidDataException does; a decline
        // (3dfx, not a mesh, over the budget, unreadable) exits 2.
        if (prepared.Outcome == ClassicMeshTileOutcome.Failed)
            throw new InvalidDataException(Unprepared(prepared, selector));
        if (prepared.Scene is not { MeshParts.Count: > 0 } scene)
            throw new NotSupportedException(Unprepared(prepared, selector));
        // This synchronous call owns initialization, settlement, readback and fenced retirement on this thread.
        var capture = NpcNativeCapture12.CapturePreparedModel(scene, size, token);
        var image = capture.Sprite;
        token.ThrowIfCancellationRequested();
        await WorldPreviewCommand.SaveRgbaAsync(image.Pixels, image.Width, image.Height, output, token);
        Console.WriteLine(CliText.Format("Cli_ClassicModel_Complete", Path.GetFullPath(output), image.Width,
            image.Height));
        if (capture.StatedBackdrop) Console.WriteLine(CliText.Get("Cli_ModelNative_StatedBackdrop"));
        foreach (var note in scene.SourceNotes) Console.WriteLine(CliText.Format("Cli_ClassicModel_Note", note));
        Console.WriteLine(CliText.Format("Cli_ClassicModel_Provenance", node.VirtualPath, scene.MeshParts.Count,
            scene.GeneratedTextures.Count, Convert.ToHexString(SHA256.HashData(prepared.Read!.Data))));
        return 0;
    }
#endif
}
