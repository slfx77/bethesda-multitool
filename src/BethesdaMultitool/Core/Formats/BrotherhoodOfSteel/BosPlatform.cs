namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The console a Fallout: Brotherhood of Steel file was built for. The world header cannot tell the two
///     apart, so the caller chooses from CONTENT, never from a file extension or a directory name
///     (docs/formats/bos-level-worlds.md section 18; implementation plan, Architecture).
///     <para>
///         ⚑ Two content rules, each measured on both discs (2026-10-11, scripts/census_platform.py):
///         <see cref="BosWorldFile.TryDetectPlatform" /> reads the world elements' <c>+0x08</c> word, which is the
///         VIF packet length in qwords on the PS2 (14 or more on all 80,213 drawable elements) and 1 on the Xbox
///         (77,106 of 77,106); <see cref="BosLevelLocator" /> falls back to the level record's slot-7 water texture
///         when a level has no world, which is a PS2 <see cref="BosTexture" /> on 54 of 54 PS2 levels and an Xbox
///         <see cref="BosXboxTexture" /> on 54 of 54 Xbox levels, never both. ⛔ Control: a PS2 world parsed as
///         Xbox finds no well-formed mesh record (refused on 54 of 54), and an Xbox world parsed as PS2 leaves its
///         vertex and index buffers outside every region, so its census shows non-zero gap bytes (53 of 53).
///     </para>
/// </summary>
internal enum BosPlatform
{
    /// <summary>PlayStation 2: data under <c>DATA/</c>, VIF world packets, CSM1 palettes.</summary>
    Ps2,

    /// <summary>Xbox: data under <c>resx/</c>, mesh records with 16-byte vertices, linear palettes.</summary>
    Xbox
}
