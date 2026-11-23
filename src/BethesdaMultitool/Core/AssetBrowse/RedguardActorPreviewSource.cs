using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.AssetBrowse;

internal static class RedguardActorPreviewSource
{
    /// <summary>Resolves only the selected actor and its map's palette, using the same geometry as the level viewer.</summary>
    internal static BethesdaViewerScene Load(string installPath, RedguardActorModel actor, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (stem, frame) = Rest(actor);
        var (root, archive) = Locate(installPath, actor.Map);
        using var library = RedguardMeshLibrary.Open(archive, root, token);
        var mesh = Resolve(library, stem, frame);
        var notes = new List<string>();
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
        var (root, archive) = Locate(installPath, actor.Map);
        // This viewer library keeps the ROB in memory. Keep a shared read handle across its open.
        using var input = File.OpenRead(archive);
        if (input.Length > RedguardActorGroupScene.MaximumArchiveBytes)
            throw new NotSupportedException("The selected Redguard archive is too large for actor playback.");
        using var library = RedguardMeshLibrary.Open(archive, root, token);
        return RedguardActorGroupScene.Build(root, archive, library, stem, frame, sequence, ticksPerSecond, token);
    }

    private static (string Stem, int Frame) Rest(RedguardActorModel actor) =>
        actor.Mesh is { } stem && actor.Frame is int frame && frame >= 0 ? (stem, frame) :
            throw new InvalidDataException(actor.UnavailableReason ?? "No authored rest frame.");

    private static (string Root, string Archive) Locate(string installPath, string map)
    {
        var root = RedguardLevelLoader.ResolveActorDataRoot(installPath);
        var archive = RedguardMeshLibrary.FindArchive(root, map) ?? throw new FileNotFoundException($"{map}.ROB is unavailable.");
        return (root, archive);
    }

    internal static XnGineTriangleMesh Resolve(RedguardMeshLibrary library,
        string stem, int frame)
    {
        var mesh = library.ResolveFrame(stem, frame);
        if (mesh is null)
        {
            if (library.Failures.TryGetValue($"{stem}@{frame}", out var failure) ||
                library.Failures.TryGetValue(stem, out failure))
                throw new InvalidDataException(failure);
            throw new FileNotFoundException($"Mesh {stem}, frame {frame} is unavailable.");
        }
        return mesh;
    }
}
