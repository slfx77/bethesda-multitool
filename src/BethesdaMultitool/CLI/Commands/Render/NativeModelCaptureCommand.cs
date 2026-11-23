// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
#if WINDOWS_GUI
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Rendering.Npc;
#endif

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     Captures NIF models and Starfield geometry through the Assets gallery's native preparation and renderer.
/// </summary>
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
        var animation = new Option<string?>("--animation") { Description = CliText.Get("Cli_ModelNative_Animation") };
        var time = new Option<float>("--time") { Description = CliText.Get("Cli_ModelNative_Time") };
        var clip = new Option<int>("--clip") { Description = CliText.Get("Cli_ModelNative_Clip") };
        command.Arguments.Add(source);
        command.Options.Add(asset);
        command.Options.Add(output);
        command.Options.Add(size);
        command.Options.Add(animation);
        command.Options.Add(time);
        command.Options.Add(clip);
        command.SetAction(async (parsed, token) =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var selector = parsed.GetValue(asset)!;
                var destination = parsed.GetValue(output)!;
                var pixels = parsed.GetValue(size);
                ValidateOptions(selector, destination, pixels);
                var animationPath = parsed.GetValue(animation);
                var seconds = parsed.GetValue(time);
                var clipIndex = parsed.GetValue(clip);
                ValidateAnimationOptions(animationPath, seconds, clipIndex, selector);
#if WINDOWS_GUI
                return await RunAsync(parsed.GetValue(source)!, selector, destination, pixels, animationPath, seconds, clipIndex, token);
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
            catch (Exception failure) when (failure is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
            {
                Console.Error.WriteLine(CliText.Format("Cli_ModelNative_Failure", failure.Message));
                return 1;
            }
        });
        return command;
    }

    /// <summary>Validates the material clock and optional family animation selection before source access.</summary>
    internal static void ValidateAnimationOptions(string? animation, float time, int clip = 0, string? modelPath = null)
    {
        if ((animation is not null || time != 0 || clip != 0) &&
            string.Equals(Path.GetExtension(modelPath), ".mesh", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(CliText.Get("Cli_ModelNative_StaticGeometry"));
        if (animation is not null) AssetNifModelAnimation.ValidateSelector(animation);
        if (!float.IsFinite(time) || time < 0 || clip < 0 || (animation is null && clip != 0))
            throw new ArgumentException(CliText.Get("Cli_ModelNative_InvalidTime"), nameof(time));
    }

    /// <summary>Refuses material samples whose existing native float arithmetic cannot retain a finite clock.</summary>
    /// <param name="scene">The prepared source scene, before native capture allocation.</param>
    /// <param name="time">Finite nonnegative material-controller sample time.</param>
    /// <param name="token">Cancellation checked before each mesh part.</param>
    /// <exception cref="ArgumentException">Time is invalid or overflows a prepared material controller's arithmetic.</exception>
    internal static void ValidateMaterialClockForScene(BethesdaViewerScene scene, float time,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ValidateAnimationOptions(null, time);
        token.ThrowIfCancellationRequested();
        foreach (var part in scene.MeshParts)
        {
            token.ThrowIfCancellationRequested();
            var submesh = part.Submesh;
            var velocity = submesh.UvScrollVelocity;
            if (!float.IsFinite(velocity.X * time) || !float.IsFinite(velocity.Y * time))
                throw new ArgumentException(CliText.Get("Cli_ModelNative_MaterialTimeOverflow"), nameof(time));
            if (submesh.MaterialAlphaController is { } alpha &&
                (!TryMapFiniteAlphaClock(alpha.SequenceClock, time, out var sequenceTime) ||
                 !TryMapFiniteAlphaClock(alpha.ControllerClock, sequenceTime, out _)))
                throw new ArgumentException(CliText.Get("Cli_ModelNative_MaterialTimeOverflow"), nameof(time));
            // The existing static poster does not sample a flipbook at zero; preserve that distinction.
            if (time > 0 && submesh.Flipbook?.Playback is { } flip)
            {
                var weighted = flip.Frequency * time;
                var scaled = weighted + flip.Phase;
                if (!float.IsFinite(weighted) || !float.IsFinite(scaled) ||
                    !float.IsFinite(flip.ScaledTime(time, phaseOverride: null)))
                    throw new ArgumentException(CliText.Get("Cli_ModelNative_MaterialTimeOverflow"), nameof(time));
            }
        }

        // <summary>Checks each effective alpha-clock affine operation before reusing its existing window mapping.</summary>
        static bool TryMapFiniteAlphaClock(NifAlphaControllerClock clock, float input, out float mapped)
        {
            var frequency = float.IsFinite(clock.Frequency) ? clock.Frequency : 1f;
            var phase = float.IsFinite(clock.Phase) ? clock.Phase : 0f;
            var weighted = input * frequency;
            var scaled = weighted + phase;
            mapped = clock.Map(input);
            return float.IsFinite(weighted) && float.IsFinite(scaled) && float.IsFinite(mapped);
        }
    }

    /// <summary>Preserves the selected family's inclusive presentation endpoint for explicit animation captures.</summary>
    /// <param name="time">Previously validated finite nonnegative capture time.</param>
    /// <param name="duration">Selected clip's presentation duration.</param>
    /// <exception cref="ArgumentException">The requested sample lies beyond the selected clip.</exception>
    internal static void ValidateAnimationTimeWithinClip(float time, float duration)
    {
        if (time > duration)
            throw new ArgumentException(CliText.Get("Cli_ModelNative_TimeOutsideClip"), nameof(time));
    }

    /// <summary>Validates exact relative selection and bounded PNG dimensions without probing either path.</summary>
    /// <param name="selector">Full virtual model path beneath the chosen source.</param>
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
    /// <param name="selector">Full relative model path, accepting either directory separator.</param>
    /// <param name="token">Cancellation before each tree level.</param>
    /// <returns>The selected model node belonging to the original tree.</returns>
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
        if (!AssetNifPreviewSource.IsCandidate(current) && !StarfieldMeshPreviewSource.IsCandidate(current))
            throw new InvalidDataException(CliText.Format("Cli_ModelNative_NotFound", selector));
        return current;
    }

    /// <summary>Rejects absolute paths, traversal and empty components consistently on Windows and Linux.</summary>
    private static string[] SelectorParts(string selector)
    {
        if (string.IsNullOrWhiteSpace(selector))
            throw new ArgumentException(CliText.Get("Cli_ModelNative_InvalidAsset"), nameof(selector));
        var parts = selector.Replace('/', '\\').Split('\\');
        var extension = Path.GetExtension(parts[^1]);
        if (selector.Contains(':') || parts.Any(part => part.Length == 0 || part is "." or "..") ||
            !(extension.Equals(".nif", StringComparison.OrdinalIgnoreCase) ||
              extension.Equals(".mesh", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException(CliText.Get("Cli_ModelNative_InvalidAsset"), nameof(selector));
        return parts;
    }

#if WINDOWS_GUI
    /// <summary>Retains source ownership through capture and retires graphics on the capture thread before saving.</summary>
    private static async Task<int> RunAsync(string source, string selector, string output, int size,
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

        if (animation is not null)
        {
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
#endif
}
