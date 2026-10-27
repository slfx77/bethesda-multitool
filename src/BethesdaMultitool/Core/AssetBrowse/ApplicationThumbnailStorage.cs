using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Resources;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The application's one persistent thumbnail storage, owned here rather than by either browser (plan slice A4;
///     moved out of the asset browser's thumbnail loader). The asset browser's DDS/model thumbnails and movie posters and the
///     Actors tab's tiles store their pixels in the same Shared <see cref="ApplicationThumbnailCache" />, one 512 MiB
///     budget for the application, each under identities that open with its own recipe or rule, so none can alias
///     another; actor/model dependency manifests live beside it in <see cref="ActorTileManifestStore" />, and the
///     movie posters' descriptions in <see cref="VideoPosterDescriptionStore" />.
///     Constructing this owner touches no file: storage is opened on the workers that use it.
/// </summary>
internal static class ApplicationThumbnailStorage
{
    /// <summary>
    ///     The application identity of the shared cache: the one the asset browser's former owner used, so every
    ///     thumbnail and poster stored before the move is still found in the same per-user directory.
    /// </summary>
    internal const string ApplicationId = "BethesdaMultitool";

    private static readonly Lazy<ActorTileManifestStore?> Manifests = new(
        static () => CreateStore(ActorTileManifestStore.CategoryName,
            static directory => new ActorTileManifestStore(directory), "actor tile manifests"),
        LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<VideoPosterDescriptionStore?> Descriptions = new(
        static () => CreateStore(VideoPosterDescriptionStore.CategoryName,
            static directory => new VideoPosterDescriptionStore(directory), "video poster descriptions"),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The shared pixel store for DDS thumbnails, movie posters, actor tiles and model tiles.</summary>
    internal static ApplicationThumbnailCache Thumbnails { get; } = new(ApplicationId);

    /// <summary>Dependency manifests for actors and static models, under disjoint keys; null if storage is unavailable.</summary>
    internal static ActorTileManifestStore? ActorTileManifests => Manifests.Value;

    /// <summary>The movie posters' descriptions, or null when the per-user cache directory cannot be resolved.</summary>
    internal static VideoPosterDescriptionStore? VideoPosterDescriptions => Descriptions.Value;

    /// <summary>Clears every stored thumbnail, poster, poster description and actor/model dependency manifest.</summary>
    /// <param name="cancellationToken">Cancels between storage operations.</param>
    /// <returns>Whether every store was cleared; previews and in-memory caches are untouched either way.</returns>
    internal static bool Clear(CancellationToken cancellationToken)
    {
        return Clear(Thumbnails, ActorTileManifests, VideoPosterDescriptions, cancellationToken);
    }

    /// <summary>The clearing rule over explicit stores, so it can be exercised on a test's own directories.</summary>
    /// <param name="thumbnails">The pixel store.</param>
    /// <param name="manifests">The manifest store, or null when there is none.</param>
    /// <param name="descriptions">The poster description store, or null when there is none.</param>
    /// <param name="cancellationToken">Cancels between storage operations.</param>
    /// <returns>Whether every store was cleared.</returns>
    internal static bool Clear(ApplicationThumbnailCache thumbnails, ActorTileManifestStore? manifests,
        VideoPosterDescriptionStore? descriptions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(thumbnails);
        var pixelsCleared = thumbnails.Clear(cancellationToken);
        var manifestsCleared = manifests?.Clear(cancellationToken) ?? true;
        var descriptionsCleared = descriptions?.Clear(cancellationToken) ?? true;
        return pixelsCleared && manifestsCleared && descriptionsCleared;
    }

    /// <summary>Resolves a store's per-user directory beside the thumbnail cache and registers the store.</summary>
    /// <param name="category">The store's directory name under the application's cache root.</param>
    /// <param name="create">Constructs the store over its directory without touching it.</param>
    /// <param name="what">The store's name in the warning logged when it is unavailable.</param>
    /// <returns>The store, or null when no per-user cache directory is available.</returns>
    private static T? CreateStore<T>(string category, Func<string, T> create, string what)
        where T : DiskBlobCache
    {
        try
        {
            var store = create(ApplicationCacheLocation.GetDirectory(ApplicationId, category));
            store.RegisterWith(ResourceRegistry.Instance);
            store.SchedulePrune();
            return store;
        }
        catch (Exception error) when (error is IOException or ArgumentException)
        {
            Logger.Instance.Warn("[ThumbnailStorage] {0} are unavailable: {1}", what, error.Message);
            return null;
        }
    }
}
