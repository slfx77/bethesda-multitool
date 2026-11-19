using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Enables ordered transparent submission by default only for Morrowind.</summary>
internal static class BlendedIndirectSubmissionPolicy
{
    /// <summary>Exact 0 disables, exact 1 enables; other values retain the game's default.</summary>
    internal static bool IsEnabled(BethesdaGame game, string? overrideValue) => overrideValue switch
    {
        "0" => false,
        "1" => true,
        _ => game == BethesdaGame.Morrowind,
    };
}
