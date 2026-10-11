using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The application's one persistent thumbnail storage, owned here rather than by either browser (plan slice A4;
///     moved out of the asset browser's thumbnail loader). The asset browser's DDS thumbnails and movie posters and the
///     Actors tab's tiles store their pixels in the same Shared <see cref="ApplicationThumbnailCache" />, one 512 MiB
///     budget for the application, each under identities that open with its own recipe or rule, so none can alias
///     another; the actor tiles' dependency manifests live beside it in <see cref="ActorTileManifestStore" />.
///     Constructing this owner touches no file: storage is opened on the workers that use it.
/// </summary>
internal static class ApplicationThumbnailStorage
{
    /// <summary>
    ///     The application identity of the shared cache: the one the asset browser's former owner used, so every
    ///     thumbnail and poster stored before the move is still found in the same per-user directory.
    /// </summary>
    internal const string ApplicationId = "BethesdaMultitool";

    private static readonly Lazy<ActorTileManifestStore?> Manifests =
        new(CreateManifestStore, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The shared pixel store for DDS thumbnails, movie posters and actor tiles.</summary>
    internal static ApplicationThumbnailCache Thumbnails { get; } = new(ApplicationId);

    /// <summary>The actor tile manifests, or null when the per-user cache directory cannot be resolved.</summary>
    internal static ActorTileManifestStore? ActorTileManifests => Manifests.Value;

    /// <summary>Clears every stored thumbnail, poster, actor tile and actor tile manifest.</summary>
    /// <param name="cancellationToken">Cancels between storage operations.</param>
    /// <returns>Whether both stores were cleared; previews and in-memory caches are untouched either way.</returns>
    internal static bool Clear(CancellationToken cancellationToken)
    {
        return Clear(Thumbnails, ActorTileManifests, cancellationToken);
    }

    /// <summary>The clearing rule over explicit stores, so it can be exercised on a test's own directories.</summary>
    /// <param name="thumbnails">The pixel store.</param>
    /// <param name="manifests">The manifest store, or null when there is none.</param>
    /// <param name="cancellationToken">Cancels between storage operations.</param>
    /// <returns>Whether both stores were cleared.</returns>
    internal static bool Clear(ApplicationThumbnailCache thumbnails, ActorTileManifestStore? manifests,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(thumbnails);
        var pixelsCleared = thumbnails.Clear(cancellationToken);
        var manifestsCleared = manifests?.Clear(cancellationToken) ?? true;
        return pixelsCleared && manifestsCleared;
    }

    /// <summary>Resolves the per-user manifest directory beside the thumbnail cache and registers the store.</summary>
    /// <returns>The store, or null when no per-user cache directory is available.</returns>
    private static ActorTileManifestStore? CreateManifestStore()
    {
        try
        {
            var store = new ActorTileManifestStore(
                ApplicationCacheLocation.GetDirectory(ApplicationId, ActorTileManifestStore.CategoryName));
            store.RegisterWith(ResourceRegistry.Instance);
            store.SchedulePrune();
            return store;
        }
        catch (Exception error) when (error is IOException or ArgumentException)
        {
            Logger.Instance.Warn("[ThumbnailStorage] actor tile manifests are unavailable: {0}", error.Message);
            return null;
        }
    }
}
