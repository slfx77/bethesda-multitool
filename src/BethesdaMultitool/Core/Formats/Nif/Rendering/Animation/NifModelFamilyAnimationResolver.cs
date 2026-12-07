using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>The outcome of resolving the external animation family for one NIF model.</summary>
internal enum NifModelFamilyAnimationResolutionStatus
{
    Resolved,
    InvalidModelPath,
    InvalidModel,
    NoSkinBinding,
    NoCompatibleCanonicalSkeleton
}

/// <summary>One canonical external skeleton selected for a skinned NIF.</summary>
internal sealed record NifModelFamilySkeletonAsset(
    string VirtualPath,
    long Size,
    string Source);

/// <summary>One external KF in the selected skeleton's bounded model family.</summary>
internal sealed record NifModelFamilyAnimationAsset(
    string VirtualPath,
    string RelativePath,
    long Size,
    string Source)
{
    /// <summary>The exact companion packfile for a Skyrim clip.</summary>
    internal NifModelFamilySkeletonAsset? HavokRig { get; init; }

    internal IReadOnlyList<string> SequenceNames { get; init; } = [];
    internal DateTime? LastWriteTimeUtc { get; init; }
}

/// <summary>
///     Deterministic external-animation catalog for a selected model. The catalog contains paths and
///     provenance only; consumers re-read payloads through the same <see cref="IGameFileSystem" />
///     when they assemble a scene.
/// </summary>
internal sealed record NifModelFamilyAnimationCatalog(
    string ModelPath,
    NifModelFamilyAnimationResolutionStatus Status,
    string? FamilyRoot,
    NifModelFamilySkeletonAsset? Skeleton,
    IReadOnlyList<NifModelFamilyAnimationAsset> Animations,
    bool IsEnumerationTruncated,
    string? Diagnostic)
{
    /// <summary>The preview successfully installed an original Skyrim BS83 skin rig.</summary>
    internal bool HasOriginalSkyrimRig { get; init; }
    internal bool SearchedOriginalSkyrimClips { get; init; }
    internal bool CanDiscoverOriginalSkyrimClips => HasOriginalSkyrimRig && Skeleton is not null &&
        !IsEnumerationTruncated && !SearchedOriginalSkyrimClips;
    internal bool OriginalSkyrimBigEndian { get; init; }
}

/// <summary>The skin-node names read from the selected model.</summary>
internal sealed record NifModelFamilyModelRig(IReadOnlyList<string> SkinBoneNames);

/// <summary>All named node occurrences read from a candidate skeleton.</summary>
internal sealed record NifModelFamilySkeletonRig(IReadOnlyList<string> NodeNames);

/// <summary>
///     Narrow NIF-inspection boundary. The production implementation reads real NIF structures; the
///     boundary also lets path/family policy be tested without manufacturing fragile binary NIFs.
/// </summary>
internal interface INifModelFamilyRigInspector
{
    NifModelFamilyModelRig? InspectModel(byte[] data);

    NifModelFamilySkeletonRig? InspectSkeleton(byte[] data);
}

/// <summary>
///     Resolves classic external-skeleton/KF families. Resolution is deliberately conservative:
///     only an ancestor's exact <c>skeleton.nif</c> is eligible, the nearest candidate must contain
///     every model skin-bone name, and a descendant canonical skeleton cuts off its whole
///     subtree from the parent's KF catalog.
/// </summary>
internal static class NifModelFamilyAnimationResolver
{
    // These are UI discovery budgets, not statements about valid game data. If the bounded prefix
    // page cannot prove the family complete, no partial KF list is returned because an unseen
    // descendant skeleton could invalidate an already-seen animation. The selected model still
    // publishes immediately with an explicit truncated catalog. A completed page may safely return
    // the first deterministic animation page.
    internal const int MaximumEnumeratedFamilyEntries = 8_192;

    // The animation page must hold the largest original family whole. New Vegas keeps 2,024 KFs under
    // meshes\characters\_male in its base archive, and its update and add-on archives hold 232 more. The list is
    // ordered by folder depth, so a page of 2,048 dropped exactly the locomotion cycles (the deepest paths).
    internal const int MaximumAnimationAssets = 4_096;
    internal const long MaximumSkeletonPayloadBytes = 16L * 1024L * 1024L;

    private const int MaximumVirtualPathLength = 4096;
    private const int MaximumVirtualPathSegments = 256;
    private const string CanonicalSkeletonFileName = "skeleton.nif";
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;
    private static readonly INifModelFamilyRigInspector DefaultRigInspector = new NifModelFamilyRigInspector();

    internal static NifModelFamilyAnimationCatalog Resolve(
        IGameFileSystem files,
        string modelPath,
        byte[] modelData)
    {
        return Resolve(files, modelPath, modelData, DefaultRigInspector);
    }

    internal static NifModelFamilyAnimationCatalog Resolve(
        IGameFileSystem files,
        string modelPath,
        byte[] modelData,
        INifModelFamilyRigInspector rigInspector)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(modelData);
        ArgumentNullException.ThrowIfNull(rigInspector);

        if (!TryNormalizeVirtualPath(modelPath, out var normalizedModelPath))
        {
            return Empty(
                modelPath ?? string.Empty,
                NifModelFamilyAnimationResolutionStatus.InvalidModelPath,
                "The model path is not a bounded Data-relative virtual path.");
        }

        var modelRig = rigInspector.InspectModel(modelData);
        if (modelRig is null)
        {
            return Empty(
                normalizedModelPath,
                NifModelFamilyAnimationResolutionStatus.InvalidModel,
                "The selected model could not be inspected as a NIF.");
        }

        var requiredBoneNames = modelRig.SkinBoneNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(PathComparer)
            .ToArray();
        if (requiredBoneNames.Length == 0)
        {
            return Empty(
                normalizedModelPath,
                NifModelFamilyAnimationResolutionStatus.NoSkinBinding,
                "The selected model has no named skin bones, so an external rig would be speculative.");
        }

        var modelDirectory = GetDirectory(normalizedModelPath);
        foreach (var candidateDirectory in EnumerateAncestorDirectories(modelDirectory))
        {
            var candidatePath = Combine(candidateDirectory, CanonicalSkeletonFileName);
            var candidate = files.TryReadAllBytesBounded(
                candidatePath,
                MaximumSkeletonPayloadBytes);
            if (candidate is null)
            {
                continue;
            }

            var skeletonRig = rigInspector.InspectSkeleton(candidate.Data);
            if (skeletonRig is null || !IsCompatible(requiredBoneNames, skeletonRig.NodeNames))
            {
                continue;
            }

            var skeleton = new NifModelFamilySkeletonAsset(
                candidatePath,
                candidate.Entry.Size,
                candidate.Entry.Source);
            return BuildCatalog(files, normalizedModelPath, candidateDirectory, skeleton);
        }

        return Empty(
            normalizedModelPath,
            NifModelFamilyAnimationResolutionStatus.NoCompatibleCanonicalSkeleton,
            "No ancestor contained a readable exact canonical skeleton.nif no larger than " +
            $"{MaximumSkeletonPayloadBytes / (1024 * 1024)} MiB and covering every skin-bone name.");
    }

    /// <summary>Discovers the family of the skeleton already used to assemble an actor, including nonstandard filenames.</summary>
    internal static NifModelFamilyAnimationCatalog? ResolveForSkeleton(IGameFileSystem files, string path,
        CancellationToken token, string? fallbackDirectory = null)
    {
        token.ThrowIfCancellationRequested();
        if (!TryNormalizeVirtualPath(path, out var skeletonPath) || !HasExtension(skeletonPath, ".nif") ||
            files.TryStat(skeletonPath) is not { } entry) return null;
        var skeleton = new NifModelFamilySkeletonAsset(skeletonPath, entry.Size, entry.Source);
        var own = BuildCatalog(files, skeletonPath, GetDirectory(skeletonPath), skeleton, token);
        if (own.IsEnumerationTruncated || !TryNormalizeVirtualPath(fallbackDirectory, out var otherDirectory) ||
            PathComparer.Equals(own.FamilyRoot, otherDirectory))
            return own;

        // An actor may use a sibling family's KFs. Compare relative paths so its own animation always wins,
        // even if the fallback file came from a higher-priority mount. The assembled skeleton stays the same.
        var fallback = BuildCatalog(files, skeletonPath, otherDirectory, skeleton, token);
        var merged = own.Animations.Concat(fallback.Animations)
            .DistinctBy(animation => animation.RelativePath, PathComparer)
            .Take(MaximumAnimationAssets + 1).ToArray();
        var truncated = merged.Length > MaximumAnimationAssets;
        return own with
        {
            Animations = truncated ? merged[..MaximumAnimationAssets] : merged,
            IsEnumerationTruncated = truncated || fallback.IsEnumerationTruncated,
            Diagnostic = truncated ? $"The animation list is limited to {MaximumAnimationAssets:N0} KFs."
                : fallback.Diagnostic
        };
    }

    private static NifModelFamilyAnimationCatalog BuildCatalog(
        IGameFileSystem files,
        string modelPath,
        string familyRoot,
        NifModelFamilySkeletonAsset skeleton,
        CancellationToken token = default)
    {
        var animationEntries = new List<GameFileEntry>();
        var nestedFamilyRoots = new HashSet<string>(PathComparer);
        var seenPaths = new HashSet<string>(PathComparer);
        var prefix = familyRoot.Length == 0 ? null : familyRoot + "\\";

        try
        {
            var page = files.EnumerateFilesBounded(
                prefix,
                MaximumEnumeratedFamilyEntries, token);
            if (page.IsTruncated)
            {
                // We cannot prove that an unseen entry is not a nested skeleton declaration.
                return new NifModelFamilyAnimationCatalog(
                    modelPath,
                    NifModelFamilyAnimationResolutionStatus.Resolved,
                    familyRoot,
                    skeleton,
                    [],
                    true,
                    $"Automatic family discovery exceeded its {MaximumEnumeratedFamilyEntries:N0}-entry " +
                    $"bounded prefix budget ({prefix ?? "<root>"}); the KF list was withheld " +
                    "to prevent cross-family leakage. The model remains viewable.");
            }

            foreach (var entry in page.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (!TryNormalizeVirtualPath(entry.Path, out var entryPath) ||
                    !IsStrictDescendant(entryPath, familyRoot) ||
                    !seenPaths.Add(entryPath))
                {
                    continue;
                }

                if (IsCanonicalSkeleton(entryPath))
                {
                    var nestedRoot = GetDirectory(entryPath);
                    if (!PathComparer.Equals(nestedRoot, familyRoot))
                    {
                        nestedFamilyRoots.Add(nestedRoot);
                    }
                }
                else if (HasExtension(entryPath, ".kf"))
                {
                    // Irrelevant meshes/textures never enter the retained discovery set.
                    animationEntries.Add(entry with { Path = entryPath });
                }
            }
        }
        catch (Exception exception) when (IsExpectedFileSystemFailure(exception))
        {
            return new NifModelFamilyAnimationCatalog(
                modelPath,
                NifModelFamilyAnimationResolutionStatus.Resolved,
                familyRoot,
                skeleton,
                [],
                true,
                $"Family enumeration failed ({exception.GetType().Name}); the KF list was withheld.");
        }

        var animations = animationEntries
            .Where(entry => !IsInsideNestedFamily(entry.Path, familyRoot, nestedFamilyRoots))
            .Select(entry => ToAnimationAsset(files, entry, familyRoot, token))
            .OrderBy(asset => RelativeDirectoryDepth(asset.RelativePath))
            .ThenBy(asset => asset.VirtualPath, PathComparer)
            .ThenBy(asset => asset.VirtualPath, StringComparer.Ordinal)
            .ToArray();

        var animationLimitExceeded = animations.Length > MaximumAnimationAssets;
        IReadOnlyList<NifModelFamilyAnimationAsset> boundedAnimations = animationLimitExceeded
            ? animations[..MaximumAnimationAssets]
            : animations;

        return new NifModelFamilyAnimationCatalog(
            modelPath,
            NifModelFamilyAnimationResolutionStatus.Resolved,
            familyRoot,
            skeleton,
            boundedAnimations,
            animationLimitExceeded,
            animationLimitExceeded
                ? $"The family contains more than {MaximumAnimationAssets:N0} KFs; the deterministic first page was returned."
                : null);
    }

    private static NifModelFamilyAnimationAsset ToAnimationAsset(
        IGameFileSystem files,
        GameFileEntry enumeratedEntry,
        string familyRoot, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // TryStat is authoritative for a layered VFS and therefore preserves the winning source's
        // provenance even if a custom provider's enumeration metadata is stale.
        var winningEntry = files.TryStat(enumeratedEntry.Path) ?? enumeratedEntry;
        return new NifModelFamilyAnimationAsset(
            enumeratedEntry.Path,
            GetRelativePath(enumeratedEntry.Path, familyRoot),
            winningEntry.Size,
            winningEntry.Source) { LastWriteTimeUtc = winningEntry.LastWriteTimeUtc };
    }

    private static bool IsCompatible(
        IReadOnlyList<string> requiredBoneNames,
        IReadOnlyList<string> candidateNodeNames)
    {
        var candidateNames = candidateNodeNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToHashSet(PathComparer);
        return requiredBoneNames.All(candidateNames.Contains);
    }

    private static bool IsInsideNestedFamily(
        string animationPath,
        string familyRoot,
        HashSet<string> nestedFamilyRoots)
    {
        var directory = GetDirectory(animationPath);
        while (directory.Length > familyRoot.Length)
        {
            if (nestedFamilyRoots.Contains(directory))
            {
                return true;
            }

            directory = GetDirectory(directory);
        }

        return false;
    }

    private static IEnumerable<string> EnumerateAncestorDirectories(string directory)
    {
        while (true)
        {
            yield return directory;
            if (directory.Length == 0)
            {
                yield break;
            }

            directory = GetDirectory(directory);
        }
    }

    private static NifModelFamilyAnimationCatalog Empty(
        string modelPath,
        NifModelFamilyAnimationResolutionStatus status,
        string diagnostic)
    {
        return new NifModelFamilyAnimationCatalog(
            modelPath,
            status,
            null,
            null,
            [],
            false,
            diagnostic);
    }

    private static bool TryNormalizeVirtualPath(string? path, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(path) || path.Length > MaximumVirtualPathLength)
        {
            return false;
        }

        var segments = path.Replace('/', '\\')
            .Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length is 0 or > MaximumVirtualPathSegments ||
            segments.Any(segment => segment is "." or ".." || segment.Contains(':') || segment.Contains('\0')))
        {
            return false;
        }

        normalized = string.Join('\\', segments);
        return normalized.Length <= MaximumVirtualPathLength;
    }

    private static string GetDirectory(string path)
    {
        var separator = path.LastIndexOf('\\');
        return separator < 0 ? string.Empty : path[..separator];
    }

    private static string Combine(string directory, string fileName)
    {
        return directory.Length == 0 ? fileName : directory + "\\" + fileName;
    }

    private static string GetRelativePath(string path, string familyRoot)
    {
        return familyRoot.Length == 0 ? path : path[(familyRoot.Length + 1)..];
    }

    private static bool IsStrictDescendant(string path, string directory)
    {
        return directory.Length == 0 ||
               (path.Length > directory.Length &&
                path.StartsWith(directory, StringComparison.OrdinalIgnoreCase) &&
                path[directory.Length] == '\\');
    }

    private static bool IsCanonicalSkeleton(string path)
    {
        var fileNameStart = path.LastIndexOf('\\') + 1;
        return path.AsSpan(fileNameStart).Equals(CanonicalSkeletonFileName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasExtension(string path, string extension)
    {
        return path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
    }

    private static int RelativeDirectoryDepth(string relativePath)
    {
        return relativePath.Count(character => character == '\\');
    }

    private static bool IsExpectedFileSystemFailure(Exception exception)
    {
        return exception is IOException or UnauthorizedAccessException or InvalidDataException;
    }
}
