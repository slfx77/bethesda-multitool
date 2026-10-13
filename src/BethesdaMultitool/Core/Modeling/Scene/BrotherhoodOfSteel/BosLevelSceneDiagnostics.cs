using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The document diagnostics the BoS level scene reader raises (BoS level plan, slices S4 and S5: "each Assumed rule
///     appears in format metadata and in a diagnostic; approximations are reported as diagnostics, never silent"), each
///     code at most once per document. Every message is raw text. A PS2 level raises the codes slice S4 raised; an Xbox
///     level adds <see cref="Saturation" />.
/// </summary>
internal static class BosLevelSceneDiagnostics
{
    /// <summary>What loading the level noted: the locator's diagnostics and the companion clumps that did not resolve.</summary>
    public const string Load = "bmt.bos.level.load";

    /// <summary>The units and handedness are not established (spec 16): Unknown units, +Z up, Unknown handedness.</summary>
    public const string Frame = "bmt.bos.level.frame";

    /// <summary>The orientation counts (<see cref="BosLevelSceneFormat.OrientationRuleId" />).</summary>
    public const string Orientation = "bmt.bos.level.orientation";

    /// <summary>Repaired stored normals (<see cref="BosLevelSceneFormat.NormalRepairRuleId" />, Assumed).</summary>
    public const string Normals = "bmt.bos.level.normals";

    /// <summary>Mirrored elements keep their negative-determinant transforms.</summary>
    public const string Mirrored = "bmt.bos.level.mirrored";

    /// <summary>
    ///     Elements whose stored cosine and sine are not a unit vector, applied as stored (BAR element 22 on the PS2, 23 on
    ///     the Xbox).
    /// </summary>
    public const string NonUnitRotation = "bmt.bos.level.non-unit-rotation";

    /// <summary>Elements drawn untextured: cell 0, or a descriptor that does not resolve, read or decode.</summary>
    public const string Untextured = "bmt.bos.level.untextured";

    /// <summary>Textures whose block groups omit blocks: those texels are index 0 and never sampled (spec 9.4).</summary>
    public const string MissingBlocks = "bmt.bos.level.missing-blocks";

    /// <summary>The alpha of world textures is kept raw and every element material is opaque (spec 17.2, V-ALPHA).</summary>
    public const string Alpha = "bmt.bos.level.alpha";

    /// <summary>The environment pass (flag 0x10) and the cutouts (flag 0x400) are native rows only.</summary>
    public const string Passes = "bmt.bos.level.passes";

    /// <summary>Water elements are static flat quads under the Assumed rules of <see cref="BosLevelSceneFormat.WaterRuleId" />.</summary>
    public const string Water = "bmt.bos.level.water";

    /// <summary>Elements whose packet does not decode, or yields no kept triangle, and are not drawn.</summary>
    public const string RefusedElements = "bmt.bos.level.refused-elements";

    /// <summary>The placements that are markers, the light names and the names that resolve to nothing.</summary>
    public const string Markers = "bmt.bos.level.markers";

    /// <summary>The placement list does not read, so no marker is placed.</summary>
    public const string PlacementsUnread = "bmt.bos.level.placements-unread";

    /// <summary>The ground tables become the collision layer in slice S7; until then they are native rows only.</summary>
    public const string Collision = "bmt.bos.level.collision";

    /// <summary>
    ///     Xbox: the colors are the disc's; the loader's palette saturation boost is not applied
    ///     (<see cref="BosLevelSceneFormat.XboxSaturationRuleId" />).
    /// </summary>
    public const string Saturation = "bmt.bos.level.xbox-saturation";

    /// <summary>How many reasons or elements a message names before it says "and N more".</summary>
    private const int Listed = 8;

    /// <summary>The cosine/sine length deviation past which an element's rotation is reported (BAR element 22: 1.07999).</summary>
    private const double UnitTolerance = 0.01;

    /// <summary>Every diagnostic of one read, in code order (see the constants), each raised at most once.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="world">The world document's build.</param>
    /// <returns>The diagnostics.</returns>
    public static List<SceneDiagnostic> All(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(world);
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<SceneDiagnostic>();
        if (inputs.Notes.Count > 0)
        {
            diagnostics.Add(Create(Load, string.Create(culture,
                $"{inputs.Notes.Count} load note(s): {Join(inputs.Notes)}")));
        }

        diagnostics.Add(Create(Frame, BosLevelSceneFormat.UnitPolicy));
        var drawn = world.Elements.Where(static outcome => outcome.Arrays is not null && outcome.Node is not null)
            .Select(static outcome => outcome.Arrays!).ToList();
        diagnostics.Add(Create(Orientation, string.Create(culture,
            $"{drawn.Sum(static a => (long)a.Triangles)} kept triangles over {drawn.Count} drawn elements: " +
            $"{drawn.Sum(static a => (long)a.Agreed)} agree with their vertex normals, " +
            $"{drawn.Sum(static a => (long)a.Flipped)} flipped, {drawn.Sum(static a => (long)a.ZeroArea)} zero-area, " +
            $"{drawn.Sum(static a => (long)a.ZeroNormalSum)} with a zero normal sum and " +
            $"{drawn.Sum(static a => (long)a.Perpendicular)} perpendicular kept in strip order " +
            $"({BosLevelSceneFormat.OrientationRuleId})")));
        var repaired = drawn.Sum(static a => (long)a.RepairedNormals);
        var fallback = drawn.Sum(static a => (long)a.FallbackNormals);
        if (repaired + fallback > 0)
        {
            diagnostics.Add(Create(Normals, string.Create(culture,
                $"{drawn.Sum(static a => (long)a.ZeroNormals)} zero and {drawn.Sum(static a => (long)a.ShortNormals)} " +
                $"short stored normals: {repaired} recomputed from their incident triangles, {fallback} set to +Z (every " +
                $"incident triangle has zero area); Assumed rule {BosLevelSceneFormat.NormalRepairRuleId}")));
        }

        AddRotations(inputs, world, diagnostics);
        AddTextures(inputs, world, diagnostics);
        AddPasses(inputs, diagnostics);
        AddWater(world, diagnostics);
        var refused = world.Elements.Where(static outcome => !outcome.IsDrawn)
            .Select(static outcome => string.Create(CultureInfo.InvariantCulture,
                $"element {outcome.Element}: {outcome.Reason}"))
            .ToList();
        if (refused.Count > 0)
        {
            diagnostics.Add(Create(RefusedElements, string.Create(culture,
                $"{refused.Count} element(s) not drawn: {Join(refused)}")));
        }

        AddMarkers(inputs, world, diagnostics);
        var ground = inputs.Level.World.Ground;
        diagnostics.Add(Create(Collision, string.Create(culture,
            $"the ground tables ({ground.Records.Count} records, {ground.Patches.Count} height patches, spec 12) become " +
            $"the collision layer in slice S7; until then they are native rows and scene.collision is empty")));
        return diagnostics;
    }

    /// <summary>Creates a diagnostic with raw text.</summary>
    /// <param name="code">The code.</param>
    /// <param name="message">The raw message.</param>
    /// <returns>The diagnostic.</returns>
    public static SceneDiagnostic Create(string code, string message)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(message));
    }

    private static void AddRotations(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        List<SceneDiagnostic> diagnostics)
    {
        var culture = CultureInfo.InvariantCulture;
        var mirrored = 0;
        var nonUnit = new List<string>();
        foreach (var outcome in world.Elements)
        {
            if (outcome.Node is null || outcome.Kind == BosLevelSceneElementKind.Water)
            {
                continue;
            }

            var element = inputs.Level.World.Elements[outcome.Element];
            var rotation = BosElementRotation.Of(element);
            if (rotation.Determinant < 0)
            {
                mirrored++;
            }

            if (!element.IsAxisAligned && Math.Abs(rotation.Scale - 1) > UnitTolerance)
            {
                nonUnit.Add(string.Create(culture,
                    $"element {element.Index}: stored cosine/sine ({element.Cosine}, {element.Sine}), length {rotation.Scale:0.#####}"));
            }
        }

        if (mirrored > 0)
        {
            diagnostics.Add(Create(Mirrored, string.Create(culture,
                $"{mirrored} mirrored element(s) (axis-aligned rotation codes 1, 2, 4 and 7, spec 5) keep their " +
                $"negative-determinant node transforms; every material is double-sided, so no face is lost to culling")));
        }

        if (nonUnit.Count > 0)
        {
            diagnostics.Add(Create(NonUnitRotation, string.Create(culture,
                $"{nonUnit.Count} element(s) whose stored cosine and sine are not a unit vector, applied as stored (the " +
                $"element is scaled by that length in x and y): {Join(nonUnit)}")));
        }
    }

    private static void AddTextures(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        List<SceneDiagnostic> diagnostics)
    {
        var culture = CultureInfo.InvariantCulture;
        var untextured = world.Elements.Where(static o => o.Kind == BosLevelSceneElementKind.Untextured).ToList();
        if (untextured.Count > 0)
        {
            var cellZero = untextured.Count(static o => o.Texture is { CellZero: true });
            var others = untextured.Where(static o => o.Texture is not { CellZero: true })
                .Select(static o => string.Create(CultureInfo.InvariantCulture, $"element {o.Element}: {o.Reason}"))
                .ToList();
            var listed = others.Count > 0 ? "; " + Join(others) : string.Empty;
            diagnostics.Add(Create(Untextured, string.Create(culture,
                $"{untextured.Count} element(s) drawn with the untextured material: {cellZero} name texture cell 0" +
                $"{listed} ({BosLevelSceneFormat.UntexturedRule})")));
        }

        var partial = world.Elements.Where(static o => o.Texture is { MissingBlocks: > 0, ImageIndex: not null }).ToList();
        if (partial.Count > 0)
        {
            diagnostics.Add(Create(MissingBlocks, string.Create(culture,
                $"{partial.Count} texture(s) omit {partial.Sum(static o => (long)o.Texture!.MissingBlocks)} 16 x 16 " +
                $"block(s) in total: those texels are index 0, which no UV samples (spec 9.4)")));
        }

        var xbox = inputs.Level.Platform == BosPlatform.Xbox;
        if (world.Elements.Any(static o => o.Kind == BosLevelSceneElementKind.Textured))
        {
            diagnostics.Add(Create(Alpha,
                "world texture alpha is kept raw in each palette (" + (xbox ? "Xbox 0..255" : "PS2 0..0x80") +
                ") and not in the PNG: its meaning is not established (spec 17.2), so every element material is opaque " +
                "with the alpha meaning Unknown until V-ALPHA"));
        }

        if (xbox && (world.Textures.Images.Count > 0 || world.WaterImage is not null))
        {
            diagnostics.Add(Create(Saturation, string.Create(CultureInfo.InvariantCulture,
                $"{world.Textures.Images.Count} image(s) keep the disc's palette colors; the Xbox draws them with its " +
                $"loader's saturation boost, which is not applied (rule {BosLevelSceneFormat.XboxSaturationRuleId}: " +
                $"{BosLevelSceneFormat.XboxSaturationRule})")));
        }
    }

    private static void AddPasses(BosLevelSceneInputs inputs, List<SceneDiagnostic> diagnostics)
    {
        var environment = 0;
        var cutouts = 0;
        foreach (var element in inputs.Level.World.Elements)
        {
            if (element.IsWater)
            {
                continue;
            }

            if ((element.Flags & BosWorldElement.EnvironmentPassFlag) != 0)
            {
                environment++;
            }

            if ((element.Flags & BosWorldElement.CutoutFlag) != 0)
            {
                cutouts++;
            }
        }

        if (environment + cutouts > 0)
        {
            diagnostics.Add(Create(Passes, string.Create(CultureInfo.InvariantCulture,
                $"{environment} element(s) with the environment-mapped second pass (flag 0x0010) and {cutouts} " +
                $"alpha-tested cutout(s) (flag 0x0400) are drawn as their base pass with an opaque material; both are " +
                $"native rows only ({BosLevelSceneNativeState.PassesKind}) until V-ALPHA")));
        }
    }

    private static void AddWater(BosLevelSceneWorldResult world, List<SceneDiagnostic> diagnostics)
    {
        var water = world.Elements.Where(static o => o.Water is not null).ToList();
        if (water.Count == 0)
        {
            return;
        }

        var drawn = water.Count(static o => o.IsDrawn);
        var texture = world.WaterImage is not null
            ? "textured with the slot-7 texture"
            : "untextured: " + (world.WaterReason ?? "no water texture");
        diagnostics.Add(Create(Water, string.Create(CultureInfo.InvariantCulture,
            $"{drawn} of {water.Count} water element(s) drawn as static flat quads, {texture}; Assumed rule " +
            $"{BosLevelSceneFormat.WaterRuleId}: {BosLevelSceneFormat.WaterRule}")));
    }

    private static void AddMarkers(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        List<SceneDiagnostic> diagnostics)
    {
        var culture = CultureInfo.InvariantCulture;
        if (inputs.Placements is not { } list)
        {
            diagnostics.Add(Create(PlacementsUnread, string.Create(culture,
                $"the placement list does not read ({inputs.PlacementProblem ?? "not located"}), so no marker is placed")));
            return;
        }

        var kinds = list.Entries.GroupBy(static entry => entry.Kind)
            .ToDictionary(static group => group.Key, static group => group.Count());
        diagnostics.Add(Create(Markers, string.Create(culture,
            $"{world.PlacementNodes.Count} of {list.Entries.Count} placements are marker nodes " +
            $"({kinds.GetValueOrDefault(BosPlacementKind.Special)} special names, " +
            $"{kinds.GetValueOrDefault(BosPlacementKind.Record)} record placements); " +
            $"{kinds.GetValueOrDefault(BosPlacementKind.Light)} light-name entries, " +
            $"{kinds.GetValueOrDefault(BosPlacementKind.Unresolved)} names that key no record and " +
            $"{kinds.GetValueOrDefault(BosPlacementKind.Unnamed)} unnamed entries stay native rows " +
            $"({BosLevelSceneFormat.MarkerRule})")));
    }

    /// <summary>The first <see cref="Listed" /> texts joined, with how many more.</summary>
    private static string Join(IReadOnlyList<string> texts)
    {
        var shown = string.Join("; ", texts.Take(Listed));
        return texts.Count > Listed
            ? string.Create(CultureInfo.InvariantCulture, $"{shown}; and {texts.Count - Listed} more")
            : shown;
    }
}
