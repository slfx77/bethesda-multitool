// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Original Skyrim's actor mesh and animation archives are separate. Retain both winning identities.</summary>
internal static class AssetSkyrimHavokAnimations
{
    internal static NifModelFamilyAnimationCatalog Discover(IGameFileSystem files,
        NifModelFamilyAnimationCatalog catalog, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!catalog.CanDiscoverOriginalSkyrimClips || catalog.Skeleton is not { } skeleton) return catalog;
        if (files.TryReadAllBytesBounded(skeleton.VirtualPath, NifModelFamilyAnimationResolver.MaximumSkeletonPayloadBytes)?.Entry is not { } currentSkeleton ||
            currentSkeleton.Size != skeleton.Size || !string.Equals(currentSkeleton.Source, skeleton.Source, StringComparison.OrdinalIgnoreCase))
            return catalog;
        catalog = catalog with { SearchedOriginalSkyrimClips = true };

        // The retail bear and character rigs pair skeleton.nif with skeleton.hkx in Character Assets.
        // Only this layout is qualified here. Project and behavior HKXs are outside the animations subtree.
        var parts = skeleton.VirtualPath.Split('\\');
        if (parts.Length != 5 || !parts[0].Equals("meshes", StringComparison.OrdinalIgnoreCase) ||
            !parts[1].Equals("actors", StringComparison.OrdinalIgnoreCase) ||
            !parts[3].Equals("character assets", StringComparison.OrdinalIgnoreCase) ||
            !parts[4].Equals("skeleton.nif", StringComparison.OrdinalIgnoreCase)) return catalog;

        token.ThrowIfCancellationRequested();
        var rigPath = Path.ChangeExtension(skeleton.VirtualPath, ".hkx");
        if (files.TryStat(rigPath) is not { } rigEntry) return catalog;
        var rig = new NifModelFamilySkeletonAsset(rigEntry.Path, rigEntry.Size, rigEntry.Source);
        var prefix = string.Join("\\", parts.Take(3)) + @"\animations\";
        var page = files.EnumerateFilesBounded(prefix, NifModelFamilyAnimationResolver.MaximumEnumeratedFamilyEntries, token);
        if (page.IsTruncated) return catalog with { IsEnumerationTruncated = true };
        var clips = new List<NifModelFamilyAnimationAsset>();
        foreach (var entry in page.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (!entry.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !entry.Path.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase) ||
                files.TryStat(entry.Path) is not { } current) continue;
            clips.Add(new NifModelFamilyAnimationAsset(current.Path, @"animations\" + current.Path[prefix.Length..],
                current.Size, current.Source)
            { HavokRig = rig });
        }

        var remaining = NifModelFamilyAnimationResolver.MaximumAnimationAssets - catalog.Animations.Count;
        return catalog with
        {
            Animations = catalog.Animations.Concat(clips.OrderBy(clip => clip.VirtualPath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(clip => clip.VirtualPath, StringComparer.Ordinal).Take(remaining)).ToArray(),
            IsEnumerationTruncated = catalog.IsEnumerationTruncated || clips.Count > remaining
        };
    }

    internal static BethesdaViewerKfBindingResult Bind(BethesdaViewerScene scene, NifModelFamilyAnimationAsset asset,
        byte[] animation, NifBrowserService browser, NifModelFamilySkeletonAsset rig, CancellationToken token)
    {
        var rigAsset = new NifModelFamilyAnimationAsset(rig.VirtualPath, rig.VirtualPath, rig.Size, rig.Source);
        var rigBytes = browser.ReadModelFamilyAnimationData(rigAsset, token);
        var xbox = scene.ModelFamilyAnimations?.OriginalSkyrimBigEndian == true;
        var binding = BethesdaViewerHavokAnimation.Create(Havok2010PackfileReader.ReadAssetAnimation(animation, xbox, token),
            Havok2010PackfileReader.ReadAssetAnimation(rigBytes, xbox, token), scene.Nodes, token);
        var clip = new BethesdaViewerAnimationClip(asset.RelativePath, 0, binding.Duration, false,
            [], [], [], HavokAnimation: binding);
        return new BethesdaViewerKfBindingResult(asset.RelativePath, 1, [clip], [], asset.RelativePath);
    }
}
