using System.Numerics;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;

/// <summary>
///     Caps on how many placed-light emitters reach the shader, and the selection applied when the
///     whole-frame budget is exceeded.
///     <para>
///         The per-cell caps alone bound nothing outdoors: the gather runs per visible cell, so a
///         dense exterior would upload <see cref="MaxPerExteriorCell" /> × visibleCells into an
///         unbounded shader <c>[loop]</c> that every terrain and reference pixel walks.
///         <see cref="ClipToFrameBudget" /> is what actually bounds that loop.
///     </para>
///     <para>
///         Lives in <c>Core/</c> because the selection is pure geometry over a list — the renderer
///         that consumes it is <c>#if WINDOWS_GUI</c>, and while this logic sat in <c>App/</c> the
///         only available coverage was a regex that re-extracted the cap constants out of the
///         renderer's source text. Nearest-N selection and the tie-break had no coverage at all.
///     </para>
/// </summary>
internal static class PlacedLightFrameBudget
{
    /// <summary>
    ///     Interior per-cell cap. 64 is an interim ceiling until the engine-parity light-volume
    ///     selection work lands.
    /// </summary>
    public const int MaxPerInteriorCell = 64;

    /// <summary>
    ///     Exterior per-cell cap for every game except New Vegas (Oblivion, Fallout 3, Skyrim, the FO4
    ///     family, Unknown): deliberately lower, because exteriors accumulate across every visible cell
    ///     before the frame cap applies. New Vegas exteriors take <see cref="ExteriorCellCap" />.
    /// </summary>
    public const int MaxPerExteriorCell = 16;

    /// <summary>
    ///     Whole-frame ceiling on uploaded emitters. Must be at least
    ///     <see cref="MaxPerInteriorCell" /> so a single interior cell can never exceed the frame
    ///     budget it effectively bypasses — see
    ///     <c>PlacedLightFrameBudgetTests.Caps_AreOrdered…</c>.
    /// </summary>
    public const int MaxPerFrame = 64;

    /// <summary>
    ///     The per-cell cap an exterior cell's gather takes. New Vegas: <see cref="MaxPerFrame" />, so a cell
    ///     loses no eligible light that fits the frame budget. The engine has no per-cell or camera-distance
    ///     cut: a Lighting30 draw takes the sun in slot 0, then every point light whose radius reaches the
    ///     geometry, at most iMaxLights 20 - 1 = 19 of them in one draw's constants (X360 MemDebug
    ///     SetupGeometryConstants_Lights 0x82AACD18, 0x82AACF9C..0x82AACFCC; iMaxLights .data 0x8325BF2C;
    ///     SetPointLight3x rejects index 0x14 at 0x82A5F50C; FNV-DAYLIGHT C7 and C14). BMT's cap of 16 dropped
    ///     lights the engine draws. The 64-light frame clip, nearest the camera, stays BMT's GPU bound (the
    ///     64-bit tile mask of PlacedLightTileCuller; approximation A-6), and which 19 survive when more reach
    ///     one draw is Open (O-4: C13's order is one reader's).
    ///     <para>
    ///         The active-ADT base route (FnvActiveAdtBasePolicy.IsEligible) keys on the frame's
    ///         <c>PlacedLightCount == 0</c>. PlacedLightSelector.AppendNearest appends min(n, cap) lights, so the
    ///         count is zero exactly when no visible cell has an eligible light, under either cap: that route's
    ///         population does not move. Every other game keeps <see cref="MaxPerExteriorCell" />; interiors keep
    ///         <see cref="MaxPerInteriorCell" />.
    ///     </para>
    /// </summary>
    /// <param name="game">The scene's game.</param>
    /// <returns>The per-cell cap for an exterior cell of that game.</returns>
    public static int ExteriorCellCap(BethesdaGame game)
    {
        return game == BethesdaGame.FalloutNewVegas ? MaxPerFrame : MaxPerExteriorCell;
    }

    /// <summary>
    ///     Trims <paramref name="lights" /> to <see cref="MaxPerFrame" />, keeping the nearest to
    ///     <paramref name="cameraPosition" />. Returns how many were clipped (0 when within budget,
    ///     in which case the list is left untouched — including its order).
    ///     <para>
    ///         Nearest-first is the only ordering that degrades gracefully; FormID breaks ties so
    ///         the survivors do not shuffle between frames at equal distance, which would read as
    ///         flicker.
    ///     </para>
    /// </summary>
    public static int ClipToFrameBudget(List<PlacedLight> lights, Vector3 cameraPosition)
    {
        ArgumentNullException.ThrowIfNull(lights);

        if (lights.Count <= MaxPerFrame)
        {
            return 0;
        }

        var clipped = lights.Count - MaxPerFrame;
        lights.Sort((left, right) =>
        {
            var distanceOrder = Vector3.DistanceSquared(left.Position, cameraPosition)
                .CompareTo(Vector3.DistanceSquared(right.Position, cameraPosition));
            return distanceOrder != 0 ? distanceOrder : left.FormId.CompareTo(right.FormId);
        });
        lights.RemoveRange(MaxPerFrame, clipped);

        return clipped;
    }
}
