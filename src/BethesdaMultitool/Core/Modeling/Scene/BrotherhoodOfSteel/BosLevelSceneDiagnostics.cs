using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The BoS level scene reader's concise rendering facts and counts. Detailed rules remain in format metadata; each
///     code at most once per document. Every message is raw text. A PS2 level raises the codes slice S4 raised; an Xbox
///     level adds <see cref="Saturation" />; since slice S10 <see cref="Alpha" /> states how world texture alpha is
///     drawn and <see cref="Passes" /> the environment pass and the darkening split; since slice S11
///     <see cref="Lighting" /> states the world vertex lighting and what the static state leaves out, and
///     <see cref="LightBake" /> how the colors reach the document and what that approximates.
/// </summary>
internal static class BosLevelSceneDiagnostics
{
    /// <summary>What loading the level noted: the locator's diagnostics and the companion clumps that did not resolve.</summary>
    public const string Load = "bmt.bos.level.load";

    /// <summary>
    ///     The frame (<see cref="BosLevelSceneFormat.UnitPolicy" />): the world unit an Assumed inch, +Z up, right-handed.
    /// </summary>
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

    /// <summary>
    ///     How world texture alpha is drawn (slice S10, V-ALPHA): the level's Af and its source, the cutouts' MASK
    ///     materials, the plain elements' darkening and, on a conversion read, the texel totals.
    /// </summary>
    public const string Alpha = "bmt.bos.level.alpha";

    /// <summary>
    ///     The flag-0x10 environment pass, which is not reproduced, and the PS2 darkening batches split into their own
    ///     primitives (or, where not, how they are drawn).
    /// </summary>
    public const string Passes = "bmt.bos.level.passes";

    /// <summary>
    ///     The world vertex lighting (slice S11, <see cref="BosLevelSceneFormat.VertexLightRuleId" />; on the Xbox its own
    ///     chain, <see cref="BosLevelSceneFormat.XboxLightingRuleId" />): the light set, the census, and the Assumed rules
    ///     (<see cref="BosLevelSceneFormat.LightingRuleId" />; on the Xbox also
    ///     <see cref="BosLevelSceneFormat.XboxLightingPrecisionRuleId" /> and <see cref="BosLevelSceneFormat.XboxAlphaRuleId" />).
    /// </summary>
    public const string Lighting = "bmt.bos.level.lighting";

    /// <summary>
    ///     How the vertex colors reach the document (<see cref="BosLevelSceneFormat.LightBakeRuleId" />): palette bakes,
    ///     truecolor bakes with their approximation counts, untextured vertex colors.
    /// </summary>
    public const string LightBake = "bmt.bos.level.light-bake";

    /// <summary>Water elements are static flat quads under the Assumed rules of <see cref="BosLevelSceneFormat.WaterRuleId" />.</summary>
    public const string Water = "bmt.bos.level.water";

    /// <summary>Elements whose packet does not decode, or yields no kept triangle, and are not drawn.</summary>
    public const string RefusedElements = "bmt.bos.level.refused-elements";

    /// <summary>The placements that are markers, the light names and the names that resolve to nothing.</summary>
    public const string Markers = "bmt.bos.level.markers";

    /// <summary>The placement list does not read, so no marker is placed.</summary>
    public const string PlacementsUnread = "bmt.bos.level.placements-unread";

    /// <summary>
    ///     The collision layer (slice S7): the ground records drawn, the rest with their reasons, the rules; raised by
    ///     <see cref="BosLevelSceneGroundDiagnostics" /> on every read.
    /// </summary>
    public const string Collision = "bmt.bos.level.collision";

    /// <summary>
    ///     Xbox: the images draw their palettes through the loader's saturation boost, applied before the vertex color and
    ///     the alpha rule; the palette rows keep the disc's colors (<see cref="BosLevelSceneFormat.XboxSaturationRuleId" />).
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

        diagnostics.Add(new SceneDiagnostic(Frame,
            DocumentText.Raw("Source axes: right-handed, +Z up; scene scale 0.0254 m/unit."),
        SceneDiagnosticSeverity.Information));
        var drawn = world.Elements.Where(static outcome => outcome.Arrays is not null && outcome.Node is not null)
            .Select(static outcome => outcome.Arrays!).ToList();
        diagnostics.Add(new SceneDiagnostic(Orientation, DocumentText.Raw(string.Create(culture,
            $"{drawn.Sum(static a => (long)a.Triangles)} kept triangles over {drawn.Count} drawn elements: " +
            $"{drawn.Sum(static a => (long)a.Agreed)} agree with their vertex normals, " +
            $"{drawn.Sum(static a => (long)a.Flipped)} flipped, {drawn.Sum(static a => (long)a.ZeroArea)} zero-area, " +
            $"{drawn.Sum(static a => (long)a.ZeroNormalSum)} with a zero normal sum and " +
            $"{drawn.Sum(static a => (long)a.Perpendicular)} perpendicular kept in strip order.")),
            SceneDiagnosticSeverity.Information));
        var repaired = drawn.Sum(static a => (long)a.RepairedNormals);
        var fallback = drawn.Sum(static a => (long)a.FallbackNormals);
        if (repaired + fallback > 0)
        {
            diagnostics.Add(Create(Normals, string.Create(culture,
                $"{drawn.Sum(static a => (long)a.ZeroNormals)} zero and {drawn.Sum(static a => (long)a.ShortNormals)} " +
                $"short stored normals: {repaired} recomputed from their incident triangles, {fallback} set to +Z (every " +
                $"incident triangle has zero area).")));
        }

        AddRotations(inputs, world, diagnostics);
        var alpha = BosLevelSceneAlphaSummary.Of(inputs, world);
        AddTextures(inputs, world, alpha, diagnostics);
        AddPasses(inputs, alpha, diagnostics);
        AddLighting(inputs, world, diagnostics);
        AddLightBake(world, diagnostics);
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
            diagnostics.Add(new SceneDiagnostic(Mirrored, DocumentText.Raw(string.Create(culture,
                $"{mirrored} mirrored element(s) retain their transforms; materials are double-sided.")),
                SceneDiagnosticSeverity.Information));
        }

        if (nonUnit.Count > 0)
        {
            diagnostics.Add(new SceneDiagnostic(NonUnitRotation, DocumentText.Raw(string.Create(culture,
                $"{nonUnit.Count} element(s) whose stored cosine and sine are not a unit vector, applied as stored (the " +
                $"element is scaled by that length in x and y): {Join(nonUnit)}")),
                SceneDiagnosticSeverity.Information));
        }
    }

    private static void AddTextures(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        BosLevelSceneAlphaSummary alpha, List<SceneDiagnostic> diagnostics)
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
                $"{listed}; white material with vertex colors.")));
        }

        var partial = world.Elements.Where(static o => o.Texture is { MissingBlocks: > 0, ImageIndex: not null }).ToList();
        if (partial.Count > 0)
        {
            diagnostics.Add(Create(MissingBlocks, string.Create(culture,
                $"{partial.Count} texture(s) omit {partial.Sum(static o => (long)o.Texture!.MissingBlocks)} 16 x 16 " +
                $"block(s) in total: those texels are index 0, outside the sampled UVs.")));
        }

        var xbox = inputs.Level.Platform == BosPlatform.Xbox;
        if (world.Elements.Any(static o => o.Kind == BosLevelSceneElementKind.Textured))
        {
            diagnostics.Add(Create(Alpha, AlphaMessage(alpha, xbox)));
        }

        if (xbox && (world.Textures.Images.Count > 0 || world.WaterImage is not null))
        {
            var textures = world.Textures;
            var kept = textures.SaturationKept > 0
                ? string.Create(CultureInfo.InvariantCulture,
                    $"; {textures.SaturationKept} keep the stored colors (the texture header sets bit 0x08)")
                : string.Empty;
            diagnostics.Add(Create(Saturation, string.Create(CultureInfo.InvariantCulture,
                $"{textures.SaturationBoosted} of {textures.Images.Count} image(s): Xbox saturation boost 1.3, before " +
                $"vertex color and alpha processing{kept}. " +
                $"Source palette rows retain stored colors. {DisplayGammaNote}")));
        }
    }

    /// <summary>The saturation note's last sentence: where the Xbox's display gamma ramp is drawn, and where not.</summary>
    public const string DisplayGammaNote =
        "Display gamma: the Xbox's ramp (g = 1.44 at the default Brightness, 128 shows as 95) is a display transform of " +
        "the picture, drawn in the 2D top view and its export, not baked into any image (" +
        BosLevelSceneFormat.XboxDisplayGammaRuleId + "); the 3D view and its captures draw it once Shared applies a " +
        "scene's display ramp.";

    /// <summary>The alpha diagnostic's message: Af and its source, then each class's lowering and the texel totals.</summary>
    private static string AlphaMessage(BosLevelSceneAlphaSummary alpha, bool xbox)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(alpha.Ambient.Describe()).Append(". ");
        text.Append(string.Create(culture,
            $"{alpha.Textured(BosWorldAlphaClass.Cutout)} textured cutout(s) (flag 0x0400) draw with a MASK material, " +
            $"cutoff {BosLevelSceneFormat.CutoutCutoff}, over a coverage tRNS: an entry is kept iff (At x Af) >> 7 is " +
            $"below 0x2F, stored LOW alpha solid; "));
        text.Append(string.Create(culture,
            $"{alpha.Textured(BosWorldAlphaClass.Plain)} textured plain element(s) draw OPAQUE with every palette entry " +
            $"darkened, RGB + floor(-RGB x As / 128); "));
        text.Append(string.Create(culture,
            $"{alpha.Textured(BosWorldAlphaClass.Environment)} textured flag-0x0010 element(s) draw OPAQUE with their " +
            $"colors as stored"));
        var unclassified = alpha.Drawn(BosWorldAlphaClass.Unclassified);
        if (unclassified > 0)
        {
            text.Append(string.Create(culture,
                $"; {unclassified} element(s) of an unclassified flag combination draw OPAQUE with their colors as " +
                $"stored"));
        }

        text.Append(xbox
            ? ". The stored alpha (Xbox 0..255, a' = 2a - 1) is read back as (a' + 1) >> 1"
            : ". The stored alpha (PS2 0..0x80) is used as stored");
        if (alpha.HasTexels)
        {
            var covered = alpha.Covered(BosWorldAlphaClass.Cutout);
            text.Append(string.Create(culture,
                $". Texels: the cutouts keep {alpha.CutoutKept} of {covered} covered texels and discard " +
                $"{covered - alpha.CutoutKept}; the plain elements' {alpha.Covered(BosWorldAlphaClass.Plain)} covered " +
                $"texels sum {alpha.PlainDarkening} / 128 of darkening factor"));
            if (alpha.PlainMeanFactor() is { } mean)
            {
                text.Append(string.Create(culture, $" (mean {mean:0.####})"));
            }

            text.Append(string.Create(culture,
                $", {alpha.PlainChanged} plain element(s) changed by the bake and {alpha.PlainUnchanged} unchanged"));
        }

        if (alpha.Mismatches.Count > 0)
        {
            text.Append(string.Create(culture,
                $". {alpha.Mismatches.Count} of {alpha.CheckedBatches} batches store a draw state other than their " +
                $"class's: {alpha.MismatchText()}"));
        }

        return text.ToString();
    }

    private static void AddPasses(BosLevelSceneInputs inputs, BosLevelSceneAlphaSummary alpha,
        List<SceneDiagnostic> diagnostics)
    {
        var environment = alpha.Drawn(BosWorldAlphaClass.Environment);
        if (environment == 0)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder(string.Create(culture,
            $"{environment} element(s) with the environment-mapped second pass (flag 0x0010): their additive " +
            $"environment reflection (ALPHA_1 = 9, Cs + Cd x As over the envtex.tex pass drawn first) is not " +
            $"reproduced; the base uses its stored colors"));
        if (inputs.Level.Platform == BosPlatform.Xbox)
        {
            text.Append("; the Xbox draws each whole with refworld.xpu, so none has darkening batches");
        }
        else
        {
            text.Append(string.Create(culture,
                $"; {alpha.SplitElements} of them draw {alpha.SplitBatches} batch(es) after a mid-packet FLUSH under " +
                $"the plain darkening, {alpha.SplitTriangles} triangles split into their own primitive bound to a " +
                $"darkened image"));
            if (alpha.Unsplit.Count > 0)
            {
                text.Append(string.Create(culture, $"; {alpha.Unsplit.Count} not split: {Join(alpha.Unsplit)}"));
            }
        }

        diagnostics.Add(Create(Passes, text.ToString()));
    }

    private static void AddLighting(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        List<SceneDiagnostic> diagnostics)
    {
        var lighting = world.Lighting;
        if (lighting.Elements == 0)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        var set = lighting.Set;
        var ambient = world.Textures.Ambient;
        var xboxChain = lighting.Chain == BosLevelSceneLightChain.Xbox;
        var chain = xboxChain
            ? string.Create(culture,
                $"the Xbox's own chain (builder 0x00074DE0, world.xvu): the four nearest lights by the element box's " +
                $"center, each x max(0, N.L), no ambient slot (the record's A = ({lighting.Ambient.Red}, " +
                $"{lighting.Ambient.Green}, {lighting.Ambient.Blue}) unused), unlit color B, 0x80 = 1.0 (256 x the " +
                $"Xbox's oD0, drawn x 2)")
            : string.Create(culture,
                $"A = ({lighting.Ambient.Red}, {lighting.Ambient.Green}, {lighting.Ambient.Blue}), unlit color " +
                $"({lighting.Unlit.Red}, {lighting.Unlit.Green}, {lighting.Unlit.Blue}, 0x{lighting.Unlit.Alpha:X2}), " +
                $"0x80 = 1.0");
        var text = new StringBuilder(string.Create(culture,
            $"Vertex lighting: B = ({lighting.Base.Red}, {lighting.Base.Green}, " +
            $"{lighting.Base.Blue}, 0x{lighting.Base.Alpha:X2}), the first-visit start-up state (this level's record " +
            $"vertex color is ({ambient.Red}, {ambient.Green}, {ambient.Blue})), {chain}; {set.Kept.Count} of " +
            $"{set.Lights.Count} constructed light(s) kept"));
        foreach (var disposition in Enum.GetValues<BosWorldLightDisposition>())
        {
            var count = set.Lights.Count(light => light.Disposition == disposition);
            if (disposition != BosWorldLightDisposition.Kept && count > 0)
            {
                text.Append(string.Create(culture, $"; {count} {disposition}"));
            }
        }

        if (set.StartLight is { } start)
        {
            text.Append(string.Create(culture,
                $"; the start-up light {start.RecordName} at ({start.X}, {start.Y}, ground {set.StartGround} + " +
                $"{start.GroundOffset})"));
        }

        text.Append(xboxChain
            ? string.Create(culture,
                $"; {lighting.LitVertices} of {lighting.PoolVertices} pool vertices lit in {lighting.LitElements} of " +
                $"{lighting.Elements} element(s) ({lighting.CandidateElements} listed a light, {lighting.MoreThanFour} " +
                $"more than four, whose fifth and later are unused), {lighting.AboveUnitVertices} above 0x80 on a " +
                $"channel, {lighting.AlphaVertices} with a light's alpha; float32 to nearest (Assumed, " +
                $"{BosLevelSceneFormat.XboxLightingPrecisionRuleId})")
            : string.Create(culture,
                $"; {lighting.LitVertices} of {lighting.PoolVertices} pool vertices lit in {lighting.LitElements} of " +
                $"{lighting.Elements} element(s) ({lighting.CandidateElements} listed a light, {lighting.MoreThanThree} " +
                $"more than three, whose fourth and later are unused), {lighting.AboveUnitVertices} above 0x80 on a " +
                $"channel, {lighting.AlphaVertices} with a light's alpha; EE arithmetic {lighting.Arithmetic}"));
        if (lighting.EndedByNormalClamp > 0)
        {
            text.Append(string.Create(culture,
                $"; {lighting.EndedByNormalClamp} selection(s) ended by a light's +0xDC below 1 (the engine leaves a " +
                $"slot unwritten; drawn as empty)"));
        }

        if (lighting.Unlightable > 0)
        {
            text.Append(string.Create(culture,
                $"; {lighting.Unlightable} element(s) of flag 0x2000 or 0x0800 drawn with the unlit color"));
        }

        text.Append(". Static first-visit lighting; flicker, player spotlight, event lights and runtime ambient " +
                    "changes are not drawn. Alpha is tested per texel.");
        if (inputs.Level.Platform == BosPlatform.Xbox)
        {
            text.Append(" " + XboxWorldAlphaNote);
        }

        diagnostics.Add(Create(Lighting, text.ToString()));
    }

    /// <summary>The Xbox lighting note's last sentence: the world alpha still follows the PS2 rules.</summary>
    public const string XboxWorldAlphaNote =
        "Xbox world alpha follows the PS2 rules on the read-back palette alpha (" + BosLevelSceneFormat.XboxAlphaRuleId +
        ").";

    private static void AddLightBake(BosLevelSceneWorldResult world, List<SceneDiagnostic> diagnostics)
    {
        var drawn = world.Elements.Where(static outcome => outcome.IsDrawn && outcome.Light is not null).ToList();
        if (drawn.Count == 0)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        var palette = drawn.Count(static outcome => outcome.LightBake == BosLevelSceneLightBakeKind.Palette);
        var texels = drawn.Count(static outcome => outcome.LightBake == BosLevelSceneLightBakeKind.Texels);
        var vertex = drawn.Count(static outcome => outcome.LightBake == BosLevelSceneLightBakeKind.VertexColors);
        var text = new StringBuilder(string.Create(culture,
            $"{palette} textured element(s) of one vertex color bake it into their palettes; {texels} lit " +
            $"element(s) bake their varying colors into truecolor images at texel centers; {vertex} untextured " +
            $"element(s) carry a white texel modulated by Cf as vertex colors"));
        var bakes = drawn.Select(static outcome => outcome.Texture?.BakeStatistics)
            .Where(static bake => bake is { Images: > 0 }).Select(static bake => bake!).ToList();
        if (bakes.Count > 0)
        {
            var inside = bakes.Sum(static bake => bake.Inside);
            var conflicting = bakes.Sum(static bake => bake.Conflicting);
            text.Append(string.Create(culture,
                $". Baked: {bakes.Sum(static bake => bake.Images)} truecolor image(s), {inside} texels interpolated " +
                $"inside a triangle ({conflicting} of them covered twice in two colors, the first triangle kept, " +
                $"{(inside == 0 ? 0d : 100d * conflicting / inside):0.##}%), {bakes.Sum(static bake => bake.Extended)} " +
                $"extended from a triangle within one texel, {bakes.Sum(static bake => bake.Unreached)} unreached (the " +
                $"unlit color), {bakes.Sum(static bake => bake.DegenerateTriangles)} triangle(s) of zero texture area; the " +
                $"Gouraud variation inside a texel and the GS's Gouraud rounding are not reproduced"));
        }

        text.Append(". GLB does not carry the original per-vertex Cf attributes.");
        diagnostics.Add(Create(LightBake, text.ToString()));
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
            $"{drawn} of {water.Count} water element(s) drawn as static flat quads, {texture}; one texture repeat " +
            $"per tile. Water tint and ripples are not applied.")));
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
            $"{kinds.GetValueOrDefault(BosPlacementKind.Unnamed)} unnamed entries stay native rows.")));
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
