namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The reference one actor tile hands to Shared's thumbnail loader.
///     <para>
///         Shared keys its byte-bounded in-memory cache by this reference's equality (ThumbnailSession's
///         BoundedLruCache&lt;TReference, ...&gt;), and equality here is the <see cref="Key" /> alone, so that cache is keyed
///         by the full tile identity rather than by a list row's object identity. The <see cref="Actor" /> row it came
///         from is carried for the producer and the captions and is never compared.
///     </para>
/// </summary>
internal sealed class ActorThumbnailRequest : IEquatable<ActorThumbnailRequest>
{
    /// <summary>Pairs one key with the list row it describes.</summary>
    /// <param name="key">The full tile identity.</param>
    /// <param name="actor">The list row; its FormID must be the key's.</param>
    internal ActorThumbnailRequest(ActorThumbnailKey key, NpcListItem actor)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(actor);
        if (key.FormId != actor.FormId)
        {
            throw new ArgumentException(
                $"The key names FormID 0x{key.FormId:X8} but the row is 0x{actor.FormId:X8}.", nameof(actor));
        }

        if (key.Preview is { } preview && !ReferenceEquals(actor, preview.Actor))
        {
            throw new ArgumentException("The preview was captured for another row.", nameof(actor));
        }

        Key = key;
        Actor = actor;
    }

    /// <summary>The full tile identity; the only thing equality compares.</summary>
    internal ActorThumbnailKey Key { get; }

    /// <summary>The list row the tile shows.</summary>
    internal NpcListItem Actor { get; }

    /// <summary>Equal exactly when the keys are equal.</summary>
    /// <param name="other">Another request.</param>
    /// <returns>Whether both requests name the same tile.</returns>
    public bool Equals(ActorThumbnailRequest? other)
    {
        return other is not null && Key.Equals(other.Key);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as ActorThumbnailRequest);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return Key.GetHashCode();
    }
}
