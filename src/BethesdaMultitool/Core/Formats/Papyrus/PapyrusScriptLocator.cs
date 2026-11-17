using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Papyrus;

/// <summary>
///     Where a script NAME's compiled file sits in a game's Data mount: <c>Scripts\</c> plus the name with each ':' as
///     '\' plus <c>.pex</c>; Fallout 76 under <c>Scripts\Client\</c>, the client copies its install holds. Our rule,
///     measured on the installs (VMAD-PAPYRUS design D11: Skyrim 9,357 of 9,357 VMAD script names resolve, Fallout 4
///     5,046 of 5,068, Fallout 76 5,650 of 5,720 under Client and none without it, Starfield 3,253 of 3,278), not read
///     from a game program.
/// </summary>
internal static class PapyrusScriptLocator
{
    /// <summary>The path a script name would take, or null for a game without Papyrus.</summary>
    internal static string? CandidatePath(BethesdaGame game, string scriptName)
    {
        ArgumentNullException.ThrowIfNull(scriptName);
        var folder = game switch
        {
            BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Starfield => @"Scripts\",
            BethesdaGame.Fallout76 => @"Scripts\Client\",
            _ => null
        };

        return folder is null ? null : folder + scriptName.Replace(':', '\\') + ".pex";
    }
}
