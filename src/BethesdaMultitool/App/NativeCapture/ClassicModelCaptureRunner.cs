// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.Core.AssetBrowse;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Rendering.Npc;
using static BethesdaMultitool.CLI.Commands.Render.ClassicModelCaptureCommand;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     The native branch of <c>render classic-model</c> (CORE-SPLIT): the text that was
///     <see cref="ClassicModelCaptureCommand" />'s <c>#if WINDOWS_GUI</c> RunAsync, moved whole into the Windows
///     executable, which reaches it through <c>IWindowsNativeCapture</c>.
/// </summary>
internal static class ClassicModelCaptureRunner
{
    /// <summary>Retains the source through capture and retires graphics on the capture thread before saving.</summary>
    internal static async Task<int> RunAsync(string source, string selector, string output, int size,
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
        // This synchronous call owns initialization, settlement, readback and fenced retirement on this thread. The eye
        // is the tile's own (ClassicMeshThumbnailEye's octant), so the PNG is the tile.
        var capture = NpcNativeCapture12.CapturePreparedModel(scene, size, token, eyeDirection: prepared.Eye);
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
}
