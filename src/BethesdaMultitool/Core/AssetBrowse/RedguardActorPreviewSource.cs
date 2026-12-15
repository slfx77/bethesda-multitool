using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The scene of one placed actor. Its map's software ROB is used when the install has one, else the 3dfx ROB of the
///     map (<see cref="RedguardFxArtDirectory" />), the order the level scene follows: the 1998 demo ships 3dfx art
///     only.
/// </summary>
internal static class RedguardActorPreviewSource
{
    /// <summary>Resolves only the selected actor and its map's palette, as the level viewer draws it.</summary>
    internal static BethesdaViewerScene Load(string installPath, RedguardActorModel actor, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (stem, frame) = Rest(actor);
        var (root, archive, hardware) = Locate(installPath, actor.Map);
        using var meshes = Open(root, archive, hardware, token);
        var mesh = meshes.Resolve(stem, frame);
        var notes = new List<string>();
        if (hardware)
        {
            token.ThrowIfCancellationRequested();
            return ClassicMeshPreviewSource.CreateRedguardFxScene(mesh, stem, archive, notes, token);
        }

        var palette = ClassicMeshPreviewSource.TryChoosePalette(
            () => RedguardLevelLoader.ResolveArchivePalette(root, archive), notes);
        token.ThrowIfCancellationRequested();
        var scene = ClassicMeshPreviewSource.CreateRedguardScene(mesh, stem, root, palette, notes, token);
        token.ThrowIfCancellationRequested();
        return scene;
    }

    internal static BethesdaViewerScene LoadGroup(string installPath, RedguardActorModel actor,
        RedguardActorGroupSequence sequence, int ticksPerSecond, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (stem, frame) = Rest(actor);
        var (root, archive, hardware) = Locate(installPath, actor.Map);
        // This viewer library keeps the ROB in memory. Keep a shared read handle across its open.
        using var input = File.OpenRead(archive);
        if (input.Length > RedguardActorGroupScene.MaximumArchiveBytes)
            throw new NotSupportedException("The selected Redguard archive is too large for actor playback.");
        using var meshes = Open(root, archive, hardware, token);
        return RedguardActorGroupScene.Build(meshes, stem, frame, sequence, ticksPerSecond, token);
    }

    private static (string Stem, int Frame) Rest(RedguardActorModel actor) =>
        actor.Mesh is { } stem && actor.Frame is int frame && frame >= 0 ? (stem, frame) :
            throw new InvalidDataException(actor.UnavailableReason ?? "No authored rest frame.");

    /// <summary>The ROB a map's actors are drawn from, and whether it is the 3dfx one; null with neither.</summary>
    /// <param name="root">The data root.</param>
    /// <param name="map">The map's name, without an extension.</param>
    /// <returns>The software ROB when the install has one, else the 3dfx one.</returns>
    internal static (string Path, bool Hardware)? FindArchive(string root, string map)
    {
        if (RedguardMeshLibrary.FindArchive(root, map) is { } software)
        {
            return (software, false);
        }

        return RedguardFxArtDirectory.Find(root) is { } art &&
               HostPath.TryResolveExisting(art, map + ".ROB") is { } hardware
            ? (hardware, true)
            : null;
    }

    private static (string Root, string Archive, bool Hardware) Locate(string installPath, string map)
    {
        var root = RedguardLevelLoader.ResolveActorDataRoot(installPath);
        var (archive, hardware) = FindArchive(root, map) ??
                                  throw new FileNotFoundException($"{map}.ROB is unavailable.");
        return (root, archive, hardware);
    }

    private static IRedguardActorMeshes Open(string root, string archive, bool hardware, CancellationToken token) =>
        hardware ? new RedguardFxActorMeshes(archive, token) : new RedguardSoftwareActorMeshes(root, archive, token);
}
