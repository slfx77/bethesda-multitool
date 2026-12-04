// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Rendering.Npc;
using static BethesdaMultitool.CLI.Commands.Render.NativeModelCaptureCommand;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     The native branch of <c>render model</c> (CORE-SPLIT): the text that was
///     <see cref="NativeModelCaptureCommand" />'s <c>#if WINDOWS_GUI</c> RunAsync and PrepareNifScene, moved whole
///     into the Windows executable, which reaches it through <c>IWindowsNativeCapture</c>.
/// </summary>
internal static class NativeModelCaptureRunner
{
    /// <summary>Retains source ownership through capture and retires graphics on the capture thread before saving.</summary>
    internal static async Task<int> RunAsync(string source, string selector, string output, int size,
        string? animation, float time, int clipIndex, CancellationToken token)
    {
        WorldPreviewCommand.ValidateDestination(output);
        using var session = Directory.Exists(source)
            ? AssetBrowseSession.OpenFolder(source)
            : AssetBrowseSession.OpenArchive(source, cancellationToken: token);
        var node = SelectAsset(session.Root, selector, token);
        string? provenance = null;
        var scene = StarfieldMeshPreviewSource.IsCandidate(node)
            ? StarfieldMeshPreviewSource.Load(session, node, token)
            : PrepareNifScene(session, node, animation, time, clipIndex, token, out provenance);
        // This synchronous call owns initialization, texture settlement, readback and fenced retirement.
        // No asynchronous continuation may move that lifetime to another thread.
        var capture = NpcNativeCapture12.CapturePreparedModel(scene, size, token,
            animation is null ? null : time, materialTime: time);
        var image = capture.Sprite;
        token.ThrowIfCancellationRequested();
        await WorldPreviewCommand.SaveRgbaAsync(image.Pixels, image.Width, image.Height, output, token);
        Console.WriteLine(CliText.Format(animation is null && time == 0 ? "Cli_ModelNative_Complete" : "Cli_ModelNative_AnimatedComplete",
            Path.GetFullPath(output), image.Width, image.Height));
        if (capture.StatedBackdrop) Console.WriteLine(CliText.Get("Cli_ModelNative_StatedBackdrop"));
        if (provenance is not null)
        {
            Console.WriteLine(CliText.Format("Cli_ModelNative_MaterialCapture", time));
            Console.WriteLine(provenance);
        }
        return 0;
    }

    private static BethesdaViewerScene PrepareNifScene(AssetBrowseSession session, AssetNode node,
        string? animation, float time, int clipIndex, CancellationToken token, out string provenance)
    {
        var prepared = AssetNifPreviewSource.Load(session, node, token, out var primaryHash, out var winningSource);
        if (!prepared.ExternalGeometry.IsComplete)
            throw new NotSupportedException(prepared.ExternalGeometry.IncompleteWarningMessage);
        if (prepared.Scene is not { MeshParts.Count: > 0 } scene)
            throw new InvalidDataException(CliText.Get("AssetPreview_NoModelGeometry"));
        if (prepared.ConversionWarning is { } warning)
        {
            Console.WriteLine(warning);
        }

        if (animation is not null)
        {
            if (animation.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase) &&
                AssetNifModelAnimation.Discover(scene, winningSource, token) is { } discovered)
                scene.SetModelFamilyAnimations(discovered);
            var asset = AssetNifModelAnimation.Select(scene, animation);
            var binding = AssetNifModelAnimation.Load(scene, winningSource, asset, token);
            if (!binding.HasAcceptedClips) throw new NotSupportedException(binding.Summary);
            if ((uint)clipIndex >= (uint)binding.AcceptedClips.Count)
                throw new ArgumentException(CliText.Get("Cli_ModelNative_InvalidClip"), nameof(clipIndex));
            var selected = binding.AcceptedClips[clipIndex];
            ValidateAnimationTimeWithinClip(time,
                BethesdaViewerAnimationClockPolicy.Resolve(selected).PresentationDurationSeconds);
            // Capture selects clip zero; do not accidentally sample an embedded idle instead of the requested KF.
            scene.AnimationClips.Clear();
            scene.AnimationClips.Add(selected);
            Console.WriteLine(binding.Summary);
            Console.WriteLine(CliText.Format("Cli_ModelNative_AnimationCapture", asset.VirtualPath, selected.Name, time));
        }

        ValidateMaterialClockForScene(scene, time, token);
        provenance = CliText.Format("Cli_ModelNative_Provenance", winningSource, node.VirtualPath, primaryHash, scene.MeshParts.Count);
        return scene;
    }
}
