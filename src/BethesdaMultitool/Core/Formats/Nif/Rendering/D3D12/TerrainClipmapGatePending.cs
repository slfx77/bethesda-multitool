namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The capture gate's pending level count of the Fallout 76 terrain grids (fix pass, after review BEH-6; addendum
///     part C R3: "a capture waits for the wide ground, it does not accept the fallback"). Since BEH-6 the frame draws
///     the game-width set until a wider set has drawn whole for
///     <see cref="WorldData.TerrainClipmap.TerrainClipmapViewPolicy.WiderSetSettleFrames" /> live frames, so the
///     residency of the set asked for can report 0 pending while every pass still draws the fallback. Pure:
///     <c>TerrainClipmapRenderer12.LevelsPendingFor</c> (GUI-gated) asks it, and <c>StatsFor</c> through it.
/// </summary>
internal static class TerrainClipmapGatePending
{
    /// <summary>
    ///     The pending count the gate reads: at least 1 while a width wider than the game's is asked for and the live
    ///     frame's set is not the set asked for; otherwise the residency's own count.
    /// </summary>
    /// <param name="residencyPending">The set asked for's residency count for the capture's camera.</param>
    /// <param name="widerWidthRequested">Whether the width the plan wants is wider than the game's 1,024.</param>
    /// <param name="liveChoiceIsRequestedSet">Whether the last live frame drew the set asked for.</param>
    /// <returns>The pending level count.</returns>
    public static int LevelsPending(int residencyPending, bool widerWidthRequested, bool liveChoiceIsRequestedSet)
    {
        return widerWidthRequested && !liveChoiceIsRequestedSet ? Math.Max(residencyPending, 1) : residencyPending;
    }
}
