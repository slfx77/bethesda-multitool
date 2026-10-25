namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Original Skyrim weapon fields used by static inventory preview, without Fallout ammo or strength semantics.</summary>
/// <param name="AnimationType">The authored DNAM subtype, including unrecognized values for explicit admission failure.</param>
/// <param name="Damage">The unsigned damage at DATA offset 8.</param>
/// <param name="Speed">The authored attack speed at DNAM offset 4.</param>
/// <param name="Flags2">The second DNAM flag word at offset 40.</param>
internal sealed record OriginalSkyrimWeaponScanData(
    OriginalSkyrimWeaponType AnimationType, ushort Damage, float Speed, uint Flags2)
{
    /// <summary>Ranks static preview candidates by base damage and speed; this is not a simulation of equipped AI state.</summary>
    internal float PreviewScore => float.IsFinite(Speed) && Speed > 0f ? Damage * Speed : 0f;
}
