using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.CLI.Shared;
using DDXConv;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The persistent identities of an actor tile (plan slice A4), under the repository's full-identity rule: never a
///     head or tail hash, never a stat-only identity.
///     <list type="bullet">
///         <item>
///             The manifest identity: the composing code, every recipe field, the records' content identity (every
///             record file by full path, length and the SHA-256 of all of its bytes), the list FormID and the record kind
///             (NPC_ or CREA). It is known before anything is composed; the dependency manifest a composition leaves is
///             stored under it.
///         </item>
///         <item>
///             The tile identity: the manifest identity plus every dependency the composition stated, each by its
///             content. Tile pixels are stored and served only under it, so a tile is reused exactly when its records
///             and every input its composition read are byte-identical, and a manifest can only ever point at a tile its
///             verified dependencies describe.
///         </item>
///     </list>
///     Both open with an actor-only rule in the length-prefixed field encoding PersistentThumbnailKey uses for DDS
///     thumbnails and movie posters, whose first field is their own recipe, so an actor identity can never equal a
///     texture or poster identity in the shared thumbnail cache. No write time enters either identity: touching a file
///     without changing its bytes keeps its tiles.
/// </summary>
internal static class ActorTilePersistentKeys
{
    /// <summary>The first field of every manifest identity; raised when the manifest identity's fields change.</summary>
    internal const string ManifestRule = "bmt-actor-tile-manifest/v1";

    /// <summary>The first field of every tile identity; raised when the tile identity's fields or the pixel format change.</summary>
    internal const string TileRule = "bmt-actor-tile/v1;rgba8-straight-alpha";

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>
    ///     The composing code: the module version ids of the assemblies a CPU tile's pixels come from, hashed together:
    ///     this one (composition and rasterizer), DDXConv (Xbox 360 texture conversion) and Shared's core (the pixel
    ///     container). A project reference keeps its assembly version when its code changes, so this assembly's own id
    ///     would not move with theirs; ConvertedPcmAudioInput names two assemblies for the same reason. Builds are
    ///     deterministic, so the same sources give the same ids and a rebuild of unchanged code still hits; any change to
    ///     any of them misses, which is what keeps a stored tile from outliving the code that drew it.
    ///     The Windows executable compiles the native renderer that draws GPU tiles (CORE-SPLIT), so there the
    ///     registered <see cref="WindowsNativeCapture.Backend" />'s assembly is hashed too (see
    ///     <see cref="ComposeCodeIdentity" />); the portable executable and the test host have neither.
    /// </summary>
    internal static Guid CodeIdentity { get; } =
        ComposeCodeIdentity(WindowsNativeCapture.Backend?.GetType().Assembly);

    /// <summary>
    ///     The code identity over this library, DDXConv and Shared's core, in that order, then
    ///     <paramref name="host" /> when given: the assembly that holds the native renderer.
    /// </summary>
    /// <param name="host">The registered backend's assembly, or null where there is none.</param>
    /// <returns>The first 16 bytes of the SHA-256 of the assemblies' module version ids.</returns>
    internal static Guid ComposeCodeIdentity(System.Reflection.Assembly? host)
    {
        System.Reflection.Assembly[] composing =
            [typeof(ActorTilePersistentKeys).Assembly, typeof(DdxParser).Assembly, typeof(ThumbnailCacheKey).Assembly];
        return HashModuleVersionIds(host is null ? composing : [.. composing, host]);
    }

    /// <summary>Encodes the manifest identity of one actor's tile.</summary>
    /// <param name="code">The composing code's identity (<see cref="CodeIdentity" /> in production).</param>
    /// <param name="recipe">How the tile is drawn; every field is encoded.</param>
    /// <param name="content">The records' content identity for this open.</param>
    /// <param name="formId">The FormID the actor list shows.</param>
    /// <param name="creature">Whether the actor is a CREA record rather than an NPC_ record.</param>
    /// <returns>
    ///     The identity bytes, or null when a record file carries no hash, a field cannot be encoded as strict UTF-8, or the
    ///     identity exceeds <see cref="ThumbnailCacheKey.MaximumIdentityBytes" />.
    /// </returns>
    internal static byte[]? TryManifestIdentity(Guid code, ActorThumbnailRecipe recipe, ActorSourceContent content,
        uint formId, bool creature)
    {
        ArgumentNullException.ThrowIfNull(content);
        try
        {
            using var identity = new MemoryStream();
            using (var writer = new BinaryWriter(identity, StrictUtf8, leaveOpen: true))
            {
                WriteText(writer, ManifestRule);
                writer.Write(code.ToByteArray());
                WriteText(writer, recipe.Renderer);
                writer.Write(recipe.Revision);
                writer.Write(recipe.HeadOnly);
                writer.Write(recipe.NoEquip);
                writer.Write(recipe.NoWeapon);
                writer.Write(BitConverter.SingleToInt32Bits(recipe.Azimuth));
                writer.Write(BitConverter.SingleToInt32Bits(recipe.Elevation));
                writer.Write(recipe.CellPixels);
                writer.Write(BitConverter.DoubleToInt64Bits(recipe.DeviceScale));
                writer.Write(recipe.PreviewPlayerLevel.HasValue);
                writer.Write(recipe.PreviewPlayerLevel.GetValueOrDefault());
                writer.Write((int)content.Kind);
                writer.Write(content.Files.Count);
                foreach (var file in content.Files)
                {
                    if (file.Sha256 is not { Length: 64 } sha256)
                    {
                        return null;
                    }

                    WriteText(writer, file.FullPath);
                    writer.Write(file.Length);
                    writer.Write(Convert.FromHexString(sha256));
                }

                writer.Write(formId);
                WriteText(writer, creature ? "CREA" : "NPC_");
            }

            return identity.Length <= ThumbnailCacheKey.MaximumIdentityBytes ? identity.ToArray() : null;
        }
        catch (Exception error) when (error is EncoderFallbackException or FormatException)
        {
            return null;
        }
    }

    /// <summary>The text key the dependency manifest is stored under: the rule and the SHA-256 of the manifest identity.</summary>
    /// <param name="manifestIdentity">An identity from <see cref="TryManifestIdentity" />.</param>
    /// <returns>A short, culture-invariant key.</returns>
    internal static string ManifestKeyText(ReadOnlySpan<byte> manifestIdentity)
    {
        if (manifestIdentity.IsEmpty)
        {
            throw new ArgumentException("A manifest identity is never empty.", nameof(manifestIdentity));
        }

        return ManifestRule + ";" + Convert.ToHexStringLower(SHA256.HashData(manifestIdentity));
    }

    /// <summary>Encodes the tile identity: the manifest identity and every stated dependency in canonical order.</summary>
    /// <param name="manifestIdentity">An identity from <see cref="TryManifestIdentity" />.</param>
    /// <param name="dependencies">The composition's stated inputs.</param>
    /// <returns>The key, or null when a path cannot be encoded or the identity exceeds the cache's bound.</returns>
    internal static ThumbnailCacheKey? TryTileKey(ReadOnlySpan<byte> manifestIdentity,
        ActorTileDependencySet dependencies)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        if (manifestIdentity.IsEmpty)
        {
            throw new ArgumentException("A manifest identity is never empty.", nameof(manifestIdentity));
        }

        try
        {
            using var identity = new MemoryStream();
            using (var writer = new BinaryWriter(identity, StrictUtf8, leaveOpen: true))
            {
                WriteText(writer, TileRule);
                writer.Write(manifestIdentity.Length);
                writer.Write(manifestIdentity);
                writer.Write(dependencies.Items.Count);
                foreach (var dependency in dependencies.Items)
                {
                    writer.Write((int)dependency.Kind);
                    WriteText(writer, dependency.RequestedPath);
                    writer.Write(dependency.MaximumBytes);
                    writer.Write((int)dependency.Outcome);
                    writer.Write(dependency.PayloadSha256 is not null);
                    if (dependency.PayloadSha256 is { } sha256)
                    {
                        writer.Write(Convert.FromHexString(sha256));
                    }
                }
            }

            return identity.Length <= ThumbnailCacheKey.MaximumIdentityBytes
                ? new ThumbnailCacheKey(identity.GetBuffer().AsSpan(0, checked((int)identity.Length)))
                : null;
        }
        catch (Exception error) when (error is EncoderFallbackException or FormatException)
        {
            return null;
        }
    }

    /// <summary>The first 16 bytes of the SHA-256 of the assemblies' module version ids, in the order given.</summary>
    private static Guid HashModuleVersionIds(params System.Reflection.Assembly[] assemblies)
    {
        var ids = new byte[assemblies.Length * 16];
        for (var index = 0; index < assemblies.Length; index++)
        {
            assemblies[index].ManifestModule.ModuleVersionId.ToByteArray().CopyTo(ids, index * 16);
        }

        return new Guid(SHA256.HashData(ids).AsSpan(0, 16));
    }

    /// <summary>Writes one field as a four-byte length and strict UTF-8, so no field's content can read as a separator.</summary>
    private static void WriteText(BinaryWriter writer, string value)
    {
        var bytes = StrictUtf8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }
}
