using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>What the scene made of a weapon a placed actor spawns (BoS level plan, slice S9c).</summary>
internal enum BosLevelSceneActorWeaponKind
{
    /// <summary>Drawn at the actor's object matrix x M_bone x H (<see cref="BosLevelSceneFormat.ActorWeaponRuleId" />).</summary>
    Drawn,

    /// <summary>The weapon record's <c>+0x30</c> mesh tag is 0 (claws, bites, fists): the engine draws nothing.</summary>
    Meshless,

    /// <summary>The weapon record is too short for the object fields.</summary>
    RecordTooShort,

    /// <summary>The weapon's (mesh, texture) document is not drawn (mesh unresolved or refused, no triangle, budget).</summary>
    DocumentNotDrawn,

    /// <summary>The weapon mesh's <c>+0x13</c> is 0xFF: it names no hardpoint (that draw path is not traced).</summary>
    NoHardpointIndex,

    /// <summary>
    ///     The wearer mesh has no hardpoint table (PS2 <c>+0x22</c> inside the header; Xbox <c>+0xA5</c> is 0), the index is
    ///     past the 32-entry table, or the table does not fit (PS2: the entry ends past the first submesh; Xbox: the table
    ///     starts before the segment table's end or runs past the next structure).
    /// </summary>
    NoHardpoint,

    /// <summary>
    ///     The entry is all zero: H = 0 would collapse the weapon to a point (the 5 CRB_2 torch hammers on each disc).
    /// </summary>
    EmptyHardpoint,

    /// <summary>The entry's bone is in 0..63 but not below the drawn animation's bone count (stale palette slots).</summary>
    BonePastAnimation
}

/// <summary>
///     A spawned weapon: one of the up to three weapons a placed actor spawns, every one of which the game draws (BoS
///     level plan, slice S9c; <see cref="BosLevelSceneFormat.ActorWeaponRuleId" />): its record and document, the
///     wearer's hardpoint it hangs from and its composed transform, or why it is not drawn.
/// </summary>
internal sealed class BosLevelSceneActorWeapon
{
    /// <summary>The identity prefix of a weapon placement in the composition (its helper root's name).</summary>
    public const string IdentityPrefix = "weapon:";

    /// <summary>The actor's outcome.</summary>
    public required BosLevelSceneObjectOutcome Actor { get; init; }

    /// <summary>The spawned weapon: its slot, hash and record.</summary>
    public required BosActorWeaponChoice Choice { get; init; }

    /// <summary>True for the first weapon the actor spawns, the one that sets its stance.</summary>
    public required bool IsStanceWeapon { get; init; }

    /// <summary>The weapon record's object fields, or null when too short.</summary>
    public BosLevelSceneObjectRecord? Record { get; init; }

    /// <summary>The weapon's (mesh, texture) document, or null.</summary>
    public BosLevelSceneObjectDocument? Document { get; init; }

    /// <summary>The hardpoint index (the weapon mesh's <c>+0x13</c>), or null.</summary>
    public int? HardpointIndex { get; init; }

    /// <summary>The wearer's hardpoint entry, or null.</summary>
    public BosMeshHardpoint? Hardpoint { get; init; }

    /// <summary>The weapon document's placement transform (row-vector), or null when not drawn.</summary>
    public Matrix4x4? Transform { get; init; }

    /// <summary>What it became.</summary>
    public required BosLevelSceneActorWeaponKind Kind { get; init; }

    /// <summary>Why it is not drawn, or null.</summary>
    public string? Reason { get; init; }

    /// <summary>True when the weapon is composed.</summary>
    public bool IsDrawn => Kind == BosLevelSceneActorWeaponKind.Drawn;

    /// <summary>
    ///     The weapon's identity in the composition: <c>weapon:&lt;actor placement index&gt;</c> for the stance weapon (the
    ///     name every first weapon has carried since slice S9c), <c>weapon:&lt;actor placement index&gt;:&lt;slot&gt;</c> for a
    ///     later one.
    /// </summary>
    public string Identity => IsStanceWeapon
        ? IdentityPrefix + Actor.Placement.Index.ToString(CultureInfo.InvariantCulture)
        : string.Create(CultureInfo.InvariantCulture, $"{IdentityPrefix}{Actor.Placement.Index}:{Choice.Slot}");
}
