using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>How a placed actor is drawn (BoS level plan, slice S9c).</summary>
internal enum BosLevelSceneActorPoseKind
{
    /// <summary>At frame 0 of its rest animation (<see cref="BosLevelSceneFormat.ActorPoseRuleId" />).</summary>
    Posed,

    /// <summary>
    ///     In the bind pose because the engine pushes no channel: the rest slot's tag is 0, or in no resident clump (the
    ///     slot then stays 0); with no channel 0x0012A6E8 draws the 64 identity bones (read, S9b).
    /// </summary>
    NoChannel,

    /// <summary>In the bind pose as a fallback the scene states (<see cref="BosLevelSceneActorPose.Reason" />).</summary>
    BindPose
}

/// <summary>
///     One placed actor's rest pose (BoS level plan, slice S9c): the record's animation sets, the weapons it spawns (the
///     first sets the stance), the set and slot the game rests in, and the animation drawn, or why the bind pose is drawn
///     instead.
/// </summary>
internal sealed record BosLevelSceneActorPose
{
    /// <summary>How the actor is drawn.</summary>
    public required BosLevelSceneActorPoseKind Kind { get; init; }

    /// <summary>Why the actor is not posed, or null.</summary>
    public string? Reason { get; init; }

    /// <summary>The record's animation sets, or null when the walk is refused.</summary>
    public BosActorAnimationSets? Sets { get; init; }

    /// <summary>
    ///     Every weapon the actor spawns, in slot order (<see cref="BosActorRestAnimation.SpawnedWeapons" />); empty when
    ///     no slot's hash names a record. The game draws each one (<see cref="BosLevelSceneFormat.ActorWeaponRuleId" />).
    /// </summary>
    public IReadOnlyList<BosActorWeaponChoice> Weapons { get; init; } = [];

    /// <summary>The first weapon spawned (the stance weapon), or null when none names a record.</summary>
    public BosActorWeaponChoice? Weapon => Weapons.Count > 0 ? Weapons[0] : null;

    /// <summary>The stance: the stance weapon record's signed byte at <c>+0x100</c>, else 0.</summary>
    public int Stance { get; init; }

    /// <summary>The set the stance maps to (-1 when none), or null when the sets do not read.</summary>
    public int? Set { get; init; }

    /// <summary>The AI's initial state (atoi of the first <c>idle=</c> property, default 0).</summary>
    public int IdleState { get; init; }

    /// <summary>The slot the initial state plays (0, or 55 for state 3), or null.</summary>
    public int? Slot { get; init; }

    /// <summary>The slot's tag, or 0.</summary>
    public uint AnimationTag { get; init; }

    /// <summary>The animation drawn or tried, or null.</summary>
    public BosLevelSceneActorAnimation? Animation { get; init; }

    /// <summary>True when the actor is drawn posed.</summary>
    public bool IsPosed => Kind == BosLevelSceneActorPoseKind.Posed;

    /// <summary>
    ///     The palette the actor's held weapons hang from: the drawn animation's when posed, else null (the bind pose's
    ///     identity bones).
    /// </summary>
    public IReadOnlyList<BosBoneMatrix>? Palette => IsPosed ? Animation!.Palette : null;

    /// <summary>
    ///     Resolves an actor placement's rest pose (see <see cref="BosActorRestAnimation" /> and
    ///     <see cref="BosActorAnimationSets" />): the set walk, the spawned weapons and the first one's stance, the stance
    ///     map (0x00180240: the last set with the stance wins, -1 for none), the initial state's slot, the slot's tag and
    ///     its animation.
    /// </summary>
    /// <param name="properties">The placement's properties.</param>
    /// <param name="record">The actor record's payload.</param>
    /// <param name="dataFile">The level <c>.DDF</c>'s bytes (the weapon record's stance byte).</param>
    /// <param name="lookup">The level record a hash names (first in directory order), or null.</param>
    /// <param name="animations">The level's rest animations.</param>
    /// <returns>The pose.</returns>
    public static BosLevelSceneActorPose Resolve(IReadOnlyList<string> properties, ReadOnlySpan<byte> record,
        ReadOnlySpan<byte> dataFile, Func<uint, BosDataRecord?> lookup, BosLevelSceneActorAnimations animations)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(animations);
        var culture = CultureInfo.InvariantCulture;
        var weapons = BosActorRestAnimation.SpawnedWeapons(properties, record, lookup);
        var weapon = weapons.Count > 0 ? weapons[0] : null;
        var idle = BosActorRestAnimation.IdleState(properties);
        if (!BosActorAnimationSets.TryRead(record, out var sets, out var error))
        {
            return new BosLevelSceneActorPose
            {
                Kind = BosLevelSceneActorPoseKind.BindPose,
                Reason = "the record's animation sets do not read: " + error,
                Weapons = weapons,
                IdleState = idle
            };
        }

        var stance = 0;
        if (weapon is not null)
        {
            var weaponRecord = BosDataFile.Read(dataFile, weapon.Record);
            if (BosActorRestAnimation.Stance(weaponRecord) is not { } stored)
            {
                return new BosLevelSceneActorPose
                {
                    Kind = BosLevelSceneActorPoseKind.BindPose,
                    Reason = string.Create(culture,
                        $"the stance weapon's record {weapon.Record.Index} is {weapon.Record.Size} bytes, too short for its +0x100 stance"),
                    Sets = sets,
                    Weapons = weapons,
                    IdleState = idle
                };
            }

            stance = stored;
        }

        var set = sets.SetFor(stance);
        var pose = new BosLevelSceneActorPose
        {
            Kind = BosLevelSceneActorPoseKind.BindPose,
            Sets = sets,
            Weapons = weapons,
            Stance = stance,
            Set = set,
            IdleState = idle
        };
        if (set < 0)
        {
            return pose with
            {
                Reason = string.Create(culture,
                    $"stance {stance} has no animation set (the record's sets answer {Stances(sets)}): the game would read set -1")
            };
        }

        if (BosActorRestAnimation.StartSlot(idle) is not { } slot)
        {
            return pose with
            {
                Reason = string.Create(culture, $"the initial AI state {idle}'s animation is not traced (states 0 to 3 are)")
            };
        }

        var tag = sets.Sets[set].Slots[slot];
        pose = pose with { Slot = slot, AnimationTag = tag };
        if (tag == 0)
        {
            return pose with
            {
                Kind = BosLevelSceneActorPoseKind.NoChannel,
                Reason = string.Create(culture, $"set {set} slot {slot} is 0: nothing is pushed (0x001803C8)")
            };
        }

        var animation = animations.Get(tag);
        if (animation.IsUnresolved)
        {
            return pose with { Kind = BosLevelSceneActorPoseKind.NoChannel, Animation = animation, Reason = animation.Problem };
        }

        return animation.IsUsable
            ? pose with { Kind = BosLevelSceneActorPoseKind.Posed, Animation = animation }
            : pose with { Animation = animation, Reason = animation.Problem };
    }

    private static string Stances(BosActorAnimationSets sets)
    {
        return sets.Sets.Count == 0
            ? "none"
            : string.Join(", ", sets.Sets.Select(static s => s.Stance.ToString(CultureInfo.InvariantCulture)));
    }
}
