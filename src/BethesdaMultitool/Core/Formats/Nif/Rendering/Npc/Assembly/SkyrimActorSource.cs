using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Admits exact Skyrim NIF revisions while preventing mixed-profile actor composition.</summary>
internal static class SkyrimActorSource
{
    /// <summary>Identifies one exact little-endian actor source profile.</summary>
    /// <param name="info">Borrowed parsed source metadata.</param>
    /// <param name="path">Selected source identity for refusal diagnostics.</param>
    /// <returns>The explicit BS83 or BS100 profile.</returns>
    /// <exception cref="NotSupportedException">The source revision is not admitted.</exception>
    internal static SkyrimActorSourceProfile Profile(NifInfo info, string path)
    {
        if (!info.IsBigEndian && info.BinaryVersion == 0x14020007 && info.UserVersion == 12)
        {
            if (info.BsVersion == 83)
            {
                return SkyrimActorSourceProfile.OriginalSkyrim;
            }
            if (info.BsVersion == 100)
            {
                return SkyrimActorSourceProfile.SkyrimSpecialEdition;
            }
        }
        throw new NotSupportedException($"Actor source is not a supported Skyrim NIF profile: {path}");
    }

    /// <summary>Requires every selected part and endpoint companion to match its actor skeleton.</summary>
    /// <param name="info">Borrowed parsed source metadata.</param>
    /// <param name="path">Selected source identity.</param>
    /// <param name="expected">The profile established by the selected skeleton.</param>
    /// <exception cref="NotSupportedException">The revision is unsupported or conflicts with the skeleton.</exception>
    internal static void Require(NifInfo info, string path, SkyrimActorSourceProfile expected)
    {
        if (Profile(info, path) != expected)
        {
            throw new NotSupportedException($"Actor source profile differs from the selected skeleton: {path}");
        }
    }
}
