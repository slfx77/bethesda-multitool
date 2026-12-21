using BethesdaMultitool.Core.Actors;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
/// One inspector selection. Reference identity keeps even equal seeds from different resolutions separate.
/// Cached tile keys keep the identity, but release the inventory when the inspector moves on.
/// </summary>
internal sealed class ActorPortraitPreview
{
    private ActorInventoryGeneration? _generation;

    /// <summary>Captures the exact inspector result, never another draw of its leveled lists.</summary>
    internal ActorPortraitPreview(NpcListItem actor, ushort? level, ActorInventoryGeneration? generation,
        bool noEquip, bool noWeapon, bool blocked)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.IsCreature || generation is not null &&
            (generation.Level != level || generation.SourceActorFormId is { } id && id != actor.FormId))
        {
            throw new ArgumentException("The inventory must belong to this actor and level.", nameof(generation));
        }

        Actor = actor;
        Level = level;
        NoEquip = noEquip;
        NoWeapon = noWeapon;
        Blocked = blocked;
        Seed = generation?.Seed;
        _generation = generation;
    }

    /// <summary>The exact row in this source session.</summary>
    internal NpcListItem Actor { get; }
    /// <summary>The level also used for authored equipment resolution.</summary>
    internal ushort? Level { get; }
    /// <summary>Null for authored equipment, including authored equipment at a preview level.</summary>
    internal uint? Seed { get; }
    /// <summary>Whether armor is hidden in the inspector.</summary>
    internal bool NoEquip { get; }
    /// <summary>Whether weapons are hidden in the inspector.</summary>
    internal bool NoWeapon { get; }
    /// <summary>A pending or refused inventory must not be depicted as authored equipment.</summary>
    internal bool Blocked { get; }

    /// <summary>Repeated updates for the same resolved snapshot retain the thumbnail and its cache key.</summary>
    internal bool Matches(NpcListItem actor, ushort? level, ActorInventoryGeneration? generation,
        bool noEquip, bool noWeapon, bool blocked) =>
        ReferenceEquals(Actor, actor) && Level == level && Seed == generation?.Seed &&
        ReferenceEquals(Volatile.Read(ref _generation), generation) &&
        NoEquip == noEquip && NoWeapon == noWeapon && Blocked == blocked;

    /// <summary>Retains the inventory for one in-flight capture or rejects an obsolete request.</summary>
    internal ActorInventoryGeneration? CaptureInventory()
    {
        var generation = Volatile.Read(ref _generation);
        if (Blocked || Seed.HasValue && generation is null)
        {
            throw new InvalidOperationException("The requested actor inventory is unavailable.");
        }
        return generation;
    }

    /// <summary>Drop large inventory lists even when a pixel cache still holds the identity.</summary>
    internal void Retire() => Interlocked.Exchange(ref _generation, null);
}
