using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The collision layer's diagnostics (BoS level plan, slice S7: "each Assumed rule appears in format metadata and in a
///     diagnostic"), each code at most once per document, raised after the object diagnostics:
///     <see cref="BosLevelSceneDiagnostics.Collision" /> on every read, <see cref="Query" /> when the level has a ground
///     record and a placement list, <see cref="Extent" /> when a drawn record's patch reaches past its rectangle.
/// </summary>
internal static class BosLevelSceneGroundDiagnostics
{
    /// <summary>
    ///     The point query under the placements: how the stored z compare with its answer, the overlaps it chooses among
    ///     and the Assumed part of <see cref="BosLevelSceneFormat.GroundQueryRuleId" />.
    /// </summary>
    public const string Query = "bmt.bos.level.ground-query";

    /// <summary>
    ///     Drawn records whose patch reaches past their rectangle (<see cref="BosLevelSceneFormat.GroundExtentRuleId" />,
    ///     Assumed).
    /// </summary>
    public const string Extent = "bmt.bos.level.ground-extent";

    /// <summary>How many records a message names before it says "and N more".</summary>
    private const int Listed = 8;

    /// <summary>The stored-z distance within which a placement counts as standing on the answer (spec 14.4).</summary>
    private const double NearDistance = 0.5;

    /// <summary>The stored-z distance of spec 14.4's second bucket.</summary>
    private const double WithinDistance = 8;

    /// <summary>The (cosine, sine) length deviation past which a record's frame is reported.</summary>
    private const double UnitTolerance = 0.01;

    /// <summary>Every diagnostic of the collision layer, in code order (see the type summary).</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="ground">The collision layer's build.</param>
    /// <param name="cancellationToken">Cancels the point queries.</param>
    /// <returns>The diagnostics.</returns>
    public static List<SceneDiagnostic> All(BosLevelSceneInputs inputs, BosLevelSceneGroundResult ground,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(ground);
        var diagnostics = new List<SceneDiagnostic> { Collision(ground) };
        if (ground.IsEmpty)
        {
            return diagnostics;
        }

        if (inputs.Placements is { } list)
        {
            diagnostics.Add(QueryDiagnostic(inputs.Level.World, list, cancellationToken));
        }

        var past = ground.Drawn.Where(static record => record.ExtentPastRectangle > 0).ToList();
        if (past.Count > 0)
        {
            diagnostics.Add(BosLevelSceneDiagnostics.Create(Extent, string.Create(CultureInfo.InvariantCulture,
                $"{past.Count} drawn ground record(s) draw a patch reaching past their rectangle (at most " +
                $"{past.Max(static record => record.ExtentPastRectangle):0.###} units; " +
                $"{past.Sum(static record => (long)record.SamplesOutsideRectangle)} sample cell(s) with their centre " +
                $"outside it), where the point query never answers through them; Assumed rule " +
                $"{BosLevelSceneFormat.GroundExtentRuleId}: {BosLevelSceneFormat.GroundExtentRule}")));
        }

        return diagnostics;
    }

    private static SceneDiagnostic Collision(BosLevelSceneGroundResult ground)
    {
        var culture = CultureInfo.InvariantCulture;
        if (ground.IsEmpty)
        {
            return BosLevelSceneDiagnostics.Create(BosLevelSceneDiagnostics.Collision,
                "the level has no ground record (spec 12): scene.collision is empty");
        }

        var drawn = ground.Drawn.ToList();
        var built = ground.Patches.Where(static patch => patch.Mesh is not null).ToList();
        long[] rectangles = [0, 0, 0];
        foreach (var patch in built)
        {
            for (var k = 0; k < rectangles.Length; k++)
            {
                rectangles[k] += patch.Rectangles[k];
            }
        }

        var refused = ground.Records.Where(static record => !record.IsDrawn)
            .Select(static record => string.Create(CultureInfo.InvariantCulture,
                $"record {record.Record.Index}: {record.Reason}"))
            .ToList();
        var nonUnit = drawn.Where(static record => Math.Abs(record.FrameScale - 1) > UnitTolerance)
            .Select(static record => string.Create(CultureInfo.InvariantCulture,
                $"record {record.Record.Index}: stored cosine/sine ({record.Record.Cosine}, {record.Record.Sine}), " +
                $"length {record.FrameScale:0.#####}"))
            .ToList();
        var mirrored = drawn.Count(static record => record.Determinant < 0);
        var message = string.Create(culture,
            $"{drawn.Count} of {ground.Records.Count} ground records drawn as the default-off scene.collision layer " +
            $"over {built.Count} patch mesh(es): {rectangles.Sum()} terraced rectangles ({rectangles[0]} walkable, " +
            $"{rectangles[1]} obstruction, {rectangles[2]} floor-search skip), {ground.GroundVertices} vertices, " +
            $"{ground.GroundTriangles} triangles; {mirrored} mirrored record(s) (flag bit 0) keep their " +
            $"negative-determinant node transforms (every material is double-sided)");
        if (nonUnit.Count > 0)
        {
            message += string.Create(culture,
                $"; {nonUnit.Count} record(s) whose stored cosine and sine are not a unit vector, applied as stored: " +
                $"{Join(nonUnit)}");
        }

        if (refused.Count > 0)
        {
            message += string.Create(culture, $"; {refused.Count} not drawn: {Join(refused)}");
        }

        return BosLevelSceneDiagnostics.Create(BosLevelSceneDiagnostics.Collision,
            message + " (rule " + BosLevelSceneFormat.GroundRuleId + ")");
    }

    private static SceneDiagnostic QueryDiagnostic(BosWorldFile world, BosPlacementList list,
        CancellationToken cancellationToken)
    {
        var tally = new QueryTally();
        foreach (var placement in list.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            tally.Add(world, placement);
        }

        return BosLevelSceneDiagnostics.Create(Query, string.Create(CultureInfo.InvariantCulture,
            $"the point query under the {list.Entries.Count} placements: the stored z within {NearDistance} of its " +
            $"answer at {tally.Near}, within {WithinDistance} at {tally.Within}, farther at {tally.Far}, no ground at " +
            $"{tally.None}; " +
            $"{tally.Several} stand where two or more heights match and the query takes the highest (the stored z sits " +
            $"at the highest on {tally.AtHighest}, at a lower match only on {tally.AtLowerOnly}); rounding toward zero " +
            $"and IEEE rounding to nearest answer differently at {tally.Split}; rule " +
            $"{BosLevelSceneFormat.GroundQueryRuleId}, partly Assumed: {BosLevelSceneFormat.GroundQueryRule}"));
    }

    /// <summary>The first <see cref="Listed" /> texts joined, with how many more.</summary>
    private static string Join(List<string> texts)
    {
        var shown = string.Join("; ", texts.Take(Listed));
        return texts.Count > Listed
            ? string.Create(CultureInfo.InvariantCulture, $"{shown}; and {texts.Count - Listed} more")
            : shown;
    }

    /// <summary>How the stored z of the placements stand on the point query's answer (spec 14.4's buckets).</summary>
    private sealed class QueryTally
    {
        public int Near { get; private set; }

        public int Within { get; private set; }

        public int Far { get; private set; }

        public int None { get; private set; }

        public int Several { get; private set; }

        public int AtHighest { get; private set; }

        public int AtLowerOnly { get; private set; }

        public int Split { get; private set; }

        /// <summary>Counts one placement.</summary>
        public void Add(BosWorldFile world, BosPlacement placement)
        {
            var matches = BosGroundQuery.Matches(world, placement.X, placement.Y);
            var answer = BosGroundQuery.Highest(matches);
            if (answer != BosGroundQuery.Highest(world, placement.X, placement.Y, BosGroundArithmetic.ToNearest))
            {
                Split++;
            }

            if (answer is not { } height)
            {
                None++;
                return;
            }

            var distance = Distance(placement, height);
            if (distance <= NearDistance)
            {
                Near++;
            }
            else if (distance <= WithinDistance)
            {
                Within++;
            }
            else
            {
                Far++;
            }

            var heights = matches.Select(static match => match.Height).Distinct().ToList();
            if (heights.Count < 2)
            {
                return;
            }

            Several++;
            if (distance <= NearDistance)
            {
                AtHighest++;
            }
            else if (heights.Exists(other => Distance(placement, other) <= NearDistance))
            {
                AtLowerOnly++;
            }
        }

        private static double Distance(BosPlacement placement, int height)
        {
            return Math.Abs((double)placement.Z - height);
        }
    }
}
