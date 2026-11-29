namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>The effect materials of one scene that the world view declares for Shared's display-encoded blend.</summary>
/// <param name="Materials">The distinct material ordinals to declare, ascending; empty when there is none.</param>
/// <param name="NotDeclared">The reached effect materials left out because they are not stock Blend materials, ascending.</param>
internal sealed record ShadowkeyDisplayBlendSelection(IReadOnlyList<int> Materials, IReadOnlyList<int> NotDeclared)
{
    /// <summary>No material to declare and none left out.</summary>
    public static ShadowkeyDisplayBlendSelection None { get; } = new([], []);
}
