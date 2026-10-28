using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Resources;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The application's one persistent thumbnail storage, owned here rather than by either browser (plan slice A4;
///     moved out of the asset browser's thumbnail loader). The asset browser's DDS/model thumbnails and movie posters and the
///     Actors tab's tiles store their pixels in the same Shared <see cref="ApplicationThumbnailCache" />, one limit for
///     the application (512 MiB by default; Settings > Thumbnail cache sets Off or 16 MiB steps up to 16 GiB, and a full
///     store saves nothing new instead of evicting), each under identities that open with its own recipe or rule, so
///     none can alias another; actor/model dependency manifests live beside it in <see cref="ActorTileManifestStore" />,
///     and the movie posters' descriptions in <see cref="VideoPosterDescriptionStore" />. Both are registered as the
///     owner's companions: the Settings section's Clear and Off, and the Assets filter menu's Clear, empty them with the
///     pixels. They are not counted against the limit (each keeps its own cap).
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
    /// <remarks>Its companions resolve the two record stores only when the cache is cleared or turned off.</remarks>
    internal static ApplicationThumbnailCache Thumbnails { get; } = CreateOwner(ApplicationId, null,
        static () => Manifests.Value, static () => Descriptions.Value);

    /// <summary>Dependency manifests for actors and static models, under disjoint keys; null if storage is unavailable.</summary>
    internal static ActorTileManifestStore? ActorTileManifests => Manifests.Value;

    /// <summary>The movie posters' descriptions, or null when the per-user cache directory cannot be resolved.</summary>
    internal static VideoPosterDescriptionStore? VideoPosterDescriptions => Descriptions.Value;

    /// <summary>Clears every stored thumbnail, poster, poster description and actor/model dependency manifest.</summary>
    /// <param name="cancellationToken">Cancels between storage operations.</param>
    /// <returns>Whether every store was cleared; previews and in-memory caches are untouched either way.</returns>
    /// <remarks>The Assets filter menu's Clear; it runs the same owner action as the Settings section's Clear.</remarks>
    internal static bool Clear(CancellationToken cancellationToken)
    {
        return Clear(Thumbnails, cancellationToken);
    }

    /// <summary>The clearing rule over an explicit owner, so it can be exercised on a test's own directories.</summary>
    /// <param name="thumbnails">The pixel store and its registered companions.</param>
    /// <param name="cancellationToken">Cancels between storage operations.</param>
    /// <returns>Whether the pixels and every companion were cleared.</returns>
    internal static bool Clear(ApplicationThumbnailCache thumbnails, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(thumbnails);
        var result = thumbnails.Clear(null, cancellationToken);
        if (result.CompanionError is { } companionError)
        {
            Logger.Instance.Warn("[ThumbnailStorage] A thumbnail record store could not be cleared: {0}",
                companionError);
        }

        return result.Succeeded && result.CompanionError is null;
    }

    /// <summary>
    ///     Creates a pixel store owner with the manifest and poster description stores registered as its companions.
    /// </summary>
    /// <param name="applicationId">The owner's application identity.</param>
    /// <param name="directory">An explicit directory, or null for the per-user cache location.</param>
    /// <param name="manifests">Resolves the manifest store when it is cleared; it may return null.</param>
    /// <param name="descriptions">Resolves the poster description store when it is cleared; it may return null.</param>
    /// <returns>The owner; nothing is opened or created.</returns>
    internal static ApplicationThumbnailCache CreateOwner(string applicationId, string? directory,
        Func<ActorTileManifestStore?> manifests, Func<VideoPosterDescriptionStore?> descriptions)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(descriptions);
        var owner = new ApplicationThumbnailCache(applicationId, directory);
        owner.AddCompanion(new ThumbnailCacheCompanion(
            cancellationToken => manifests()?.Clear(cancellationToken) ?? true));
        owner.AddCompanion(new ThumbnailCacheCompanion(
            cancellationToken => descriptions()?.Clear(cancellationToken) ?? true));
        return owner;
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
