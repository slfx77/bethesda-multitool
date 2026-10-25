using BethesdaMultitool.Core.Formats.Esm.Enums;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Scanned WEAP record data used for static best-weapon resolution.
/// </summary>
internal sealed class WeapScanEntry
{
    public string? EditorId { get; init; }
    public string? ModelPath { get; init; }
    public string? Mod2ModelPath { get; init; }
    public WeaponType WeaponType { get; init; }
    /// <summary>Original Skyrim fields; when present, Fallout weapon fields do not define selection or attachment.</summary>
    public OriginalSkyrimWeaponScanData? SkyrimWeapon { get; init; }
    public short Damage { get; init; }
    public int Health { get; init; }
    public float ShotsPerSec { get; init; }
    public float Spread { get; init; }
    public float MinRange { get; init; }
    public float MaxRange { get; init; }
    public byte Flags { get; init; }
    public uint FlagsEx { get; init; }
    public uint? AmmoFormId { get; init; }
    public uint SkillActorValue { get; init; }
    public uint SkillRequirement { get; init; }
    public uint StrengthRequirement { get; init; }
    public byte HandGripAnim { get; init; }
    public string? EmbeddedWeaponNode { get; init; }

    /// <summary>
    ///     Game-native skeleton pose used for static attachment when the title does not ship
    ///     Fallout-style <c>*Holster.kf</c> sequences (for example Oblivion's onehand/staff/bow idle KFs).
    /// </summary>
    public string? AttachmentPoseKfPath { get; init; }
}
