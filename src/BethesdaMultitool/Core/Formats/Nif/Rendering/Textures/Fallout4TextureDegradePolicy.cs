using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

/// <summary>
///     Fallout 4's texture level by distance, read from Fallout4.exe 1.10.163 with its PDB. A level drops that many
///     of a texture's largest mips. The distances are the static defaults of iTextureDegradeDistance0 and 1; the
///     game's inis do not set them. The exe also registers iTextureUpgradeDistance0 and 1 (600 and 1200), but only
///     their initialization touches them, so textures return to full size at the same distances.
/// </summary>
internal static class Fallout4TextureDegradePolicy
{
    /// <summary>fUpdateTextureTime: seconds between two rounds over the placed objects.</summary>
    internal const float RoundSeconds = 1.5f;

    /// <summary>fTextureUpgradeDisabledMinSpeed: no texture gains detail at or above this speed, in units a second.</summary>
    internal const float UpgradeDisabledMinSpeed = 600f;

    private const float FirstDistance = 800f;
    private const float SecondDistance = 1500f;
    private const int MinimumSide = 512;

    /// <summary>The level one object asks for (GetDesiredDegradeLevel): its distance is measured to its bounding sphere.</summary>
    internal static int DesiredLevel(Vector3 center, float radius, Vector3 viewer)
    {
        var distance = Vector3.Distance(center, viewer) - radius;
        return distance > SecondDistance ? 2 : distance > FirstDistance ? 1 : 0;
    }

    /// <summary>
    ///     The level a texture can take of <paramref name="desired" />. The game degrades a texture with a side of at
    ///     least 512 and more than one mip (CanTextureDegrade). Two limits are Direct3D's, not the game's: one mip
    ///     must remain, and the largest mip of a block-compressed texture must be a multiple of four texels.
    /// </summary>
    internal static int ApplicableLevel(int desired, int width, int height, int mipCount, bool blockCompressed)
    {
        if (width < MinimumSide && height < MinimumSide)
        {
            return 0;
        }

        var level = Math.Min(desired, mipCount - 1);
        while (level > 0 && blockCompressed && (((width >> level) & 3) != 0 || ((height >> level) & 3) != 0))
        {
            level--;
        }

        return Math.Max(level, 0);
    }
}
