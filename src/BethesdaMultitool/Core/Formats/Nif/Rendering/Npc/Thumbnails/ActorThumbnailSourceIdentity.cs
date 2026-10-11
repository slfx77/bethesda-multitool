using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The stated identity of everything an actor tile is composed from apart from its FormID and recipe: the record
///     sources in order, each by full path, length and last write time, and the mesh and texture source plans by their
///     <see cref="AssetSourcePlan.Identity" /> (which states each archive's path, length and write time).
///     <para>
///         This is the repository's stat-based admission rule for in-memory caches (<see cref="AssetCacheIdentity" />,
///         "payload hashes belong to actual-read receipts"). It is sound for one running session and never reads a
///         master's bytes. It is NOT a persistence identity: the disk cache (plan slice A4) keys tiles by the records'
///         full content (<see cref="ActorSourceContent" />) and by every input the composition stated
///         (<see cref="ActorTileDependencySet" />), through <see cref="ActorTilePersistentKeys" />.
///     </para>
///     <para>
///         ⚠ A loose-directory mount carries no length or write time in its plan identity, so an edited loose file is not
///         seen here until the source is reopened. The actor service caches the same composition inputs for its own
///         lifetime, so the tile and the 3D view still agree. The disk cache persists such a mount only through read
///         receipts: each loose file a composition read is stated by the SHA-256 of its bytes and verified again before
///         its tile is served.
///     </para>
/// </summary>
internal sealed record ActorThumbnailSourceIdentity
{
    /// <summary>Versions the canonical description; a change to what is described needs a new rule.</summary>
    private const string Rule = "actor-thumbnail-source/v1";

    private ActorThumbnailSourceIdentity(ActorThumbnailSourceKind kind, string digest)
    {
        Kind = kind;
        Digest = digest;
    }

    /// <summary>What the actors were composed from.</summary>
    internal ActorThumbnailSourceKind Kind { get; }

    /// <summary>Lowercase hexadecimal SHA-256 of the canonical, length-prefixed description.</summary>
    internal string Digest { get; }

    /// <summary>States the sources, or refuses when any of them cannot be stated exactly.</summary>
    /// <param name="kind">What the actors were composed from.</param>
    /// <param name="recordSources">The record files in the order the service read them; for a dump, the dump first.</param>
    /// <param name="meshes">The mesh source plan the actor service opened.</param>
    /// <param name="textures">The texture source plan the actor service opened, or null when it opened none.</param>
    /// <returns>
    ///     The identity, or null when no record source is listed, one is null, blank, not fully qualified or missing, or
    ///     the mesh plan declares no mount. A refusal means no tile is drawn; the list itself stays usable.
    /// </returns>
    internal static ActorThumbnailSourceIdentity? TryCreate(ActorThumbnailSourceKind kind,
        IReadOnlyList<string?> recordSources, AssetSourcePlan meshes, AssetSourcePlan? textures)
    {
        ArgumentNullException.ThrowIfNull(recordSources);
        ArgumentNullException.ThrowIfNull(meshes);
        if (recordSources.Count == 0 || meshes.Mounts.Length == 0)
        {
            return null;
        }

        var description = new StringBuilder();
        Append(description, Rule);
        Append(description, kind.ToString());
        foreach (var path in recordSources)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            {
                return null;
            }

            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return null;
            }

            Append(description, file.FullName);
            Append(description, file.Length.ToString(CultureInfo.InvariantCulture));
            Append(description, file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture));
        }

        Append(description, meshes.Identity);
        Append(description, textures?.Identity ?? string.Empty);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(description.ToString())));
        return new ActorThumbnailSourceIdentity(kind, digest);
    }

    /// <summary>Appends one length-prefixed field, so no field's content can be read as a separator.</summary>
    /// <param name="description">The canonical description being built.</param>
    /// <param name="value">The field.</param>
    private static void Append(StringBuilder description, string value)
    {
        description.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append('\n');
    }
}
