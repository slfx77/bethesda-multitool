// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

/// <summary>Discovers KFs in an assembled actor's mesh mounts. A selected KF is read only on request.</summary>
internal sealed class NpcModelFamilyAnimations
{
    // Accessed under the owning NPC service's operation gate. Most original actors share a skeleton.
    // A loose mount can acquire new KFs between selections, so only reuse an archive-only catalog.
    private (AssetSourcePlan Plan, NifModelFamilyAnimationCatalog Catalog, string? FallbackDirectory)? _lastArchiveCatalog;
    // The listing includes the loose timestamp and winning mount. Retain only the previous family's metadata.
    private Dictionary<NifModelFamilyAnimationAsset, IReadOnlyList<string>> _sequenceNames = [];

    internal NifModelFamilyAnimationCatalog? Discover(BethesdaViewerScene scene, string skeletonPath, AssetSelectionSession selection,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var path = CreatureAssetPath.NormalizeMeshPath(skeletonPath);
        var fallback = FallbackDirectory(scene, path);
        var catalog = _lastArchiveCatalog?.Catalog;
        var mounts = selection.Plan.Mounts;
        if (catalog is null || _lastArchiveCatalog?.Plan != selection.Plan ||
            !string.Equals(catalog.Skeleton?.VirtualPath, path, StringComparison.OrdinalIgnoreCase) ||
            _lastArchiveCatalog?.FallbackDirectory != fallback)
        {
            var layers = mounts.Select(mount => mount.Kind == AssetMountKind.LooseDirectory
                ? (IGameFileSystem)new LooseFileSystem(mount.Path)
                : ArchiveFileSystem.CreateLazy(mount.Path, ArchiveHandleRegistry.Shared)).ToArray();
            using var files = new LayeredGameFileSystem(layers);
            catalog = NifModelFamilyAnimationResolver.ResolveForSkeleton(files, path, token, fallback);
            if (catalog is not null) catalog = ReadSequenceNames(files, catalog, token);
        }
        token.ThrowIfCancellationRequested();
        if (catalog?.Skeleton is not { } skeleton || !MatchesComposedSkeleton(scene, selection, skeleton, token))
            return null;
        if (mounts.All(mount => mount.Kind == AssetMountKind.Archive))
            _lastArchiveCatalog = (selection.Plan, catalog, fallback);
        return catalog;
    }

    private NifModelFamilyAnimationCatalog ReadSequenceNames(IGameFileSystem files,
        NifModelFamilyAnimationCatalog catalog, CancellationToken token)
    {
        var names = new Dictionary<NifModelFamilyAnimationAsset, IReadOnlyList<string>>(catalog.Animations.Count);
        var animations = new NifModelFamilyAnimationAsset[catalog.Animations.Count];
        for (var i = 0; i < animations.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var asset = catalog.Animations[i];
            if (!_sequenceNames.TryGetValue(asset, out var sequences))
            {
                // Most KFs place one sequence directly after a small header. Multi-sequence files can put
                // later names past the first block's keyframes. Never decode tracks while building the menu.
                foreach (var limit in HeaderPrefixLengths)
                {
                    token.ThrowIfCancellationRequested();
                    var prefix = files.TryReadPrefix(asset.VirtualPath, limit);
                    if (prefix is null || prefix.Entry.Size != asset.Size ||
                        !string.Equals(prefix.Entry.Source, asset.Source, StringComparison.OrdinalIgnoreCase)) break;
                    var found = NifFormat.ReadSequenceNames(prefix.Data);
                    sequences = found.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    if (prefix.Data.Length < limit || (found.Count != 0 && !found.Contains(null))) break;
                }
            }
            names[asset] = sequences ?? [];
            animations[i] = asset with { SequenceNames = names[asset] };
        }
        _sequenceNames = names;
        return catalog with { Animations = animations };
    }

    private static readonly int[] HeaderPrefixLengths = [4096, 65536, 262144];

    private static bool MatchesComposedSkeleton(BethesdaViewerScene scene, AssetSelectionSession selection,
        NifModelFamilySkeletonAsset skeleton, CancellationToken token)
    {
        var found = false;
        foreach (var read in scene.AssetReadReceipts)
        {
            if (read.PlanIdentity != selection.Plan.Identity || read.Status != AssetSelectionStatus.Selected ||
                read.Selected is not { } composed || read.Sequence == 0 ||
                !string.Equals(read.RequestedPath, skeleton.VirtualPath, StringComparison.OrdinalIgnoreCase)) continue;

            // A higher-ranked candidate could be present yet unreadable during composition. Compare the
            // successful physical read to the current winner, using the spelling from that read.
            if (!Matches(selection, composed, skeleton.Size, skeleton.Source) ||
                selection.Probe(read.RequestedPath, token).Selected != composed) return false;
            found = true;
        }
        return found;
    }

    private static string? FallbackDirectory(BethesdaViewerScene scene, string path)
    {
        if (scene.Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) ||
            scene.Purpose != BethesdaViewerScenePurpose.NpcAppearance) return null;
        var separator = path.LastIndexOf('\\');
        return separator >= 0 && path.AsSpan(0, separator).Equals(@"meshes\characters\_female", StringComparison.OrdinalIgnoreCase)
            ? @"meshes\characters\_male" : null;
    }

    internal static BethesdaViewerKfBindingResult Load(BethesdaViewerScene scene, NifModelFamilyAnimationAsset asset,
        AssetSelectionSession selection, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (scene.ModelFamilyAnimations is not { Skeleton: { } skeleton } catalog || !catalog.Animations.Contains(asset))
            throw new ArgumentException("The selected animation is absent from this actor's catalog.", nameof(asset));
        if (!MatchesComposedSkeleton(scene, selection, skeleton, token))
            throw new InvalidDataException("The actor's skeleton source changed. Reload the actor.");
        if (asset.Size is < 0 or > BethesdaViewerKfAnimationBinder.MaximumPayloadBytes)
            throw new InvalidDataException("The selected KF exceeds the 64 MiB viewer limit.");

        var current = selection.Probe(asset.VirtualPath, token).Selected;
        if (!Matches(selection, current, asset.Size, asset.Source))
            throw new InvalidDataException("The selected KF's size or winning source changed. Reload the actor.");
        var read = selection.Read(asset.VirtualPath, BethesdaViewerKfAnimationBinder.MaximumPayloadBytes, token);
        if (read.Value is null || read.Receipt.Selected != current)
            throw new InvalidDataException("The selected KF could not be read from its winning source.");

        token.ThrowIfCancellationRequested();
        var result = BethesdaViewerKfAnimationBinder.ParseAndBind(read.Value, scene, asset.RelativePath);
        token.ThrowIfCancellationRequested();
        return result;
    }

    private static bool Matches(AssetSelectionSession selection, AssetCandidate? candidate, long size, string source) =>
        candidate is not null && candidate.Size == size &&
        string.Equals(selection.Plan.Mounts[candidate.MountIndex].Path, source, StringComparison.OrdinalIgnoreCase);
}
