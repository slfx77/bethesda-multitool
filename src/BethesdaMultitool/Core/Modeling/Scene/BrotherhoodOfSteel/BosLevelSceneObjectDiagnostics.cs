using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The placed objects' document diagnostics (BoS level plan, slices S9, S9b and S9c: "every Assumed rule appears in format
///     metadata and a diagnostic"), raised after the S4/S5 codes, each at most once, and only when the level has a
///     placement of a class 0, 1, 2, 3 or 13 record. Every message is raw text
///     (<see cref="BosLevelSceneDiagnostics.Create" />).
/// </summary>
internal static class BosLevelSceneObjectDiagnostics
{
    /// <summary>The summary: placed, skipped and marker-only counts and the matrix rule.</summary>
    public const string Objects = "bmt.bos.level.objects";

    /// <summary>Placements of drawn-class records that are not placed for another reason than a mesh tag of 0.</summary>
    public const string Refused = "bmt.bos.level.object-refused";

    /// <summary>
    ///     The placed actors: posed at frame 0 of their rest animation, or in the bind pose
    ///     (<see cref="BosLevelSceneFormat.ActorPoseRuleId" />, with the timing rule
    ///     <see cref="BosLevelSceneFormat.ActorPoseAssumedRuleId" />).
    /// </summary>
    public const string Actors = "bmt.bos.level.actors";

    /// <summary>The actors drawn in the bind pose as a fallback, each with the reason (raised only when there is one).</summary>
    public const string ActorPoseFallback = "bmt.bos.level.actor-pose-fallback";

    /// <summary>
    ///     Every weapon the actors spawn, the stance weapons and the later ones: drawn, or why not
    ///     (<see cref="BosLevelSceneFormat.ActorWeaponRuleId" />).
    /// </summary>
    public const string ActorWeapons = "bmt.bos.level.actor-weapons";

    /// <summary>Classes 0, 2, 3 and 13 are placed by the class-1 rule (<see cref="BosLevelSceneFormat.ObjectClassesRuleId" />, partly Assumed).</summary>
    public const string Classes = "bmt.bos.level.object-classes";

    /// <summary>The record scales applied and the jitter not applied (<see cref="BosLevelSceneFormat.ObjectScaleRuleId" />, Assumed).</summary>
    public const string Scale = "bmt.bos.level.object-scale";

    /// <summary>The placements of records the V-OBJ verification found off the rule, drawn by it (<see cref="BosLevelSceneObjectAnomalies" />).</summary>
    public const string Anomalies = "bmt.bos.level.object-anomalies";

    /// <summary>The object textures: bound, untextured, the UV (Assumed wrap) and the Xbox saturation boost notes.</summary>
    public const string Textures = "bmt.bos.level.object-textures";

    /// <summary>
    ///     The object texture alpha (<see cref="BosLevelSceneFormat.ObjectAlphaRuleId" />): the documents by class and mode,
    ///     what each approximation leaves out, the no-depth-write placements, the Xbox read-back, and the Assumed state.
    /// </summary>
    public const string Alpha = "bmt.bos.level.object-alpha";

    /// <summary>The objects' orientation and normal counts (the S8 rules; the normal repair Assumed).</summary>
    public const string Geometry = "bmt.bos.level.object-geometry";

    /// <summary>Default-hidden submeshes left out of the placed documents.</summary>
    public const string Submeshes = "bmt.bos.level.object-submeshes";

    /// <summary>How many reasons or names a message lists before it says "and N more".</summary>
    private const int Listed = 8;

    /// <summary>Every object diagnostic of one read, in code order (see the constants), or none.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="objects">The placed objects.</param>
    /// <returns>The diagnostics.</returns>
    public static List<SceneDiagnostic> All(BosLevelSceneInputs inputs, BosLevelSceneObjectsResult objects)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(objects);
        var diagnostics = new List<SceneDiagnostic>();
        if (objects.IsEmpty)
        {
            return diagnostics;
        }

        var placed = objects.Placed.ToList();
        var documents = objects.Documents.Where(static document => document.Document is not null).ToList();
        diagnostics.Add(BosLevelSceneDiagnostics.Create(Objects, Summary(objects, placed, documents)));
        AddRefused(objects, diagnostics);
        AddActors(objects, placed, diagnostics);
        AddActorFallbacks(objects, diagnostics);
        AddActorWeapons(objects, diagnostics);
        AddClasses(placed, diagnostics);
        AddScale(placed, diagnostics);
        AddAnomalies(objects, diagnostics);
        AddTextures(inputs, documents, diagnostics);
        AddAlpha(inputs, documents, diagnostics);
        AddGeometry(documents, diagnostics);
        AddSubmeshes(documents, diagnostics);
        return diagnostics;
    }

    private static string Summary(BosLevelSceneObjectsResult objects, List<BosLevelSceneObjectOutcome> placed,
        List<BosLevelSceneObjectDocument> documents)
    {
        var culture = CultureInfo.InvariantCulture;
        var byClass = placed.GroupBy(static outcome => outcome.Record!.Class).OrderBy(static group => group.Key)
            .Select(group => string.Create(culture, $"class {group.Key} {group.Count()}"));
        var meshless = objects.Outcomes.Count(static outcome => outcome.Kind == BosLevelSceneObjectKind.Meshless);
        var markers = objects.MarkerClasses.Count == 0
            ? "none"
            : string.Join(", ", objects.MarkerClasses.Select(pair => string.Create(culture,
                $"class {pair.Key} {pair.Value}{MarkerNote(pair.Key)}")));
        return string.Create(culture,
            $"{placed.Count} of {objects.Outcomes.Count} placements of class 0, 1, 2, 3 and 13 records placed " +
            $"({string.Join(", ", byClass)}) through {documents.Count} object document(s) of " +
            $"{documents.Sum(static d => d.Triangles)} kept triangles and {documents.Sum(static d => d.Vertices)} " +
            $"vertices, each at world = p + s Rz(2 pi (a + 0x4000) / 65536) (v / 16) " +
            $"({BosLevelSceneFormat.ObjectMatrixRuleId}); {meshless} placement(s) of records whose +0x30 mesh tag is 0 " +
            $"(never drawn, 0x001813E4) are skipped; record placements that stay markers only: {markers}");
    }

    private static string MarkerNote(uint type)
    {
        return type switch
        {
            BosLevelSceneObjectRecord.DebrisClass => " (debris sets: render function not traced)",
            _ => BosDataFile.DescribeType(type) is { } name ? " (" + name + ")" : string.Empty
        };
    }

    private static void AddRefused(BosLevelSceneObjectsResult objects, List<SceneDiagnostic> diagnostics)
    {
        var refused = objects.Outcomes
            .Where(static outcome => !outcome.IsPlaced && outcome.Kind != BosLevelSceneObjectKind.Meshless)
            .Select(static outcome => string.Create(CultureInfo.InvariantCulture,
                $"placement {outcome.Placement.Index} ({outcome.Placement.Name}): {outcome.Reason}"))
            .ToList();
        if (refused.Count > 0)
        {
            diagnostics.Add(BosLevelSceneDiagnostics.Create(Refused, string.Create(CultureInfo.InvariantCulture,
                $"{refused.Count} placement(s) of class 0, 1, 2, 3 and 13 records not placed: {Join(refused)}")));
        }
    }

    private static void AddActors(BosLevelSceneObjectsResult objects, List<BosLevelSceneObjectOutcome> placed,
        List<SceneDiagnostic> diagnostics)
    {
        var actors = placed.Where(static outcome => outcome.Record!.IsActor).ToList();
        if (actors.Count == 0)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        var all = objects.Outcomes.Count(static outcome =>
            outcome.Placement.Record?.Type == BosLevelSceneObjectRecord.ActorClass);
        var documents = actors.Select(static outcome => outcome.Document!).Distinct().ToList();
        var skeletons = actors.Count(static outcome => outcome.Record!.HasSkeleton);
        var jittered = actors.Count(static outcome => !IsZero(outcome.Record!.Jitter));
        var posed = actors.Where(static outcome => outcome.Pose!.IsPosed).ToList();
        var restSlot = posed.Count(static outcome => outcome.Pose!.Slot == BosActorRestAnimation.RestSlot);
        var idleSlot = posed.Count(static outcome => outcome.Pose!.Slot == BosActorRestAnimation.IdleThreeSlot);
        var animations = posed.Select(static outcome => outcome.Pose!.AnimationTag).Distinct().Count();
        var noChannel = actors.Count(static outcome => outcome.Pose!.Kind == BosLevelSceneActorPoseKind.NoChannel);
        var fallback = actors.Count(static outcome => outcome.Pose!.Kind == BosLevelSceneActorPoseKind.BindPose);
        diagnostics.Add(BosLevelSceneDiagnostics.Create(Actors, string.Create(culture,
            $"{actors.Count} of {all} actor placement(s) (class 0) drawn through {documents.Count} document(s) of " +
            $"{documents.Sum(static d => d.Triangles)} kept triangles: {posed.Count} posed at frame 0 of their rest " +
            $"animation ({restSlot} resting on slot 0, {idleSlot} on slot 55 for idle=3; {animations} animation(s)), " +
            $"{noChannel} in the bind pose with no animation channel (a slot tag of 0 or in no resident clump, which the " +
            $"engine skips), {fallback} in the bind pose as a fallback ({ActorPoseFallback}); {skeletons} carry the " +
            $"skeleton flag 0x200; {jittered} carry a scale jitter, drawn at the base scale; rule " +
            $"{BosLevelSceneFormat.ActorPoseRuleId}: {BosLevelSceneFormat.ActorPoseRule}; timing rule (read, the stated " +
            $"still and the Assumed rest) {BosLevelSceneFormat.ActorPoseAssumedRuleId}: " +
            $"{BosLevelSceneFormat.ActorPoseAssumedRule}")));
    }

    private static void AddActorFallbacks(BosLevelSceneObjectsResult objects, List<SceneDiagnostic> diagnostics)
    {
        var fallbacks = objects.Outcomes
            .Where(static outcome => outcome.IsPlaced && outcome.Pose?.Kind == BosLevelSceneActorPoseKind.BindPose)
            .Select(static outcome => string.Create(CultureInfo.InvariantCulture,
                $"placement {outcome.Placement.Index} ({outcome.Placement.Name}): {outcome.Pose!.Reason}"))
            .ToList();
        if (fallbacks.Count > 0)
        {
            diagnostics.Add(BosLevelSceneDiagnostics.Create(ActorPoseFallback, string.Create(CultureInfo.InvariantCulture,
                $"{fallbacks.Count} actor placement(s) drawn in the bind pose instead of their rest animation's frame 0 " +
                $"({BosLevelSceneFormat.ActorPoseRuleId}): {Join(fallbacks)}")));
        }
    }

    private static void AddActorWeapons(BosLevelSceneObjectsResult objects, List<SceneDiagnostic> diagnostics)
    {
        if (objects.Weapons.Count == 0)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        var actors = objects.Weapons.Count(static weapon => weapon.IsStanceWeapon);
        var drawn = objects.Weapons.Where(static weapon => weapon.IsDrawn).ToList();
        var drawnStance = drawn.Count(static weapon => weapon.IsStanceWeapon);
        var documents = drawn.Select(static weapon => weapon.Document!).Distinct().Count();
        var kinds = objects.Weapons.Where(static weapon => !weapon.IsDrawn).GroupBy(static weapon => weapon.Kind)
            .OrderBy(static group => group.Key)
            .Select(group => string.Create(culture, $"{group.Key} {group.Count()}"));
        var reasons = objects.Weapons
            .Where(static weapon => !weapon.IsDrawn && weapon.Kind != BosLevelSceneActorWeaponKind.Meshless)
            .Select(static weapon => string.Create(CultureInfo.InvariantCulture,
                $"placement {weapon.Actor.Placement.Index} ({weapon.Actor.Placement.Name}) slot {weapon.Choice.Slot}: " +
                $"{weapon.Reason}"))
            .ToList();
        var listed = reasons.Count > 0 ? "; not drawn: " + Join(reasons) : string.Empty;
        var notDrawn = drawn.Count == objects.Weapons.Count ? "none" : string.Join(", ", kinds);
        diagnostics.Add(BosLevelSceneDiagnostics.Create(ActorWeapons, string.Create(culture,
            $"{actors} placed actor(s) spawn {objects.Weapons.Count} weapon(s) that name a record ({actors} stance " +
            $"weapon(s), the first each spawns, and {objects.Weapons.Count - actors} later; the game draws every one): " +
            $"{drawn.Count} drawn ({drawnStance} stance, {drawn.Count - drawnStance} later) at the actor's object matrix " +
            $"x M_bone x H through {documents} document(s); not drawn by kind: {notDrawn}{listed}; rule " +
            $"{BosLevelSceneFormat.ActorWeaponRuleId}: {BosLevelSceneFormat.ActorWeaponRule}")));
    }

    private static void AddClasses(List<BosLevelSceneObjectOutcome> placed, List<SceneDiagnostic> diagnostics)
    {
        var others = placed.Count(static outcome => outcome.Record!.Class != BosLevelSceneObjectRecord.WorldObjectClass);
        if (others > 0)
        {
            diagnostics.Add(BosLevelSceneDiagnostics.Create(Classes, string.Create(CultureInfo.InvariantCulture,
                $"{others} placement(s) of class 0, 2, 3 and 13 records are placed by the class-1 rule; rule " +
                $"{BosLevelSceneFormat.ObjectClassesRuleId}: {BosLevelSceneFormat.ObjectClassesRule}")));
        }
    }

    private static void AddScale(List<BosLevelSceneObjectOutcome> placed, List<SceneDiagnostic> diagnostics)
    {
        var culture = CultureInfo.InvariantCulture;
        var scaled = placed.Where(static outcome => !IsOne(outcome.Record!.Scale)).ToList();
        var jittered = placed.Count(static outcome => !IsZero(outcome.Record!.Jitter));
        if (scaled.Count == 0 && jittered == 0)
        {
            return;
        }

        var scales = scaled.GroupBy(static outcome => outcome.Record!.Scale).OrderBy(static group => group.Key)
            .Select(group => string.Create(culture, $"{group.Key:0.####} x{group.Count()}"));
        diagnostics.Add(BosLevelSceneDiagnostics.Create(Scale, string.Create(culture,
            $"{scaled.Count} placement(s) drawn at a record scale other than 1 ({string.Join(", ", scales)}); " +
            $"{jittered} carry a scale jitter, not applied (Assumed rule {BosLevelSceneFormat.ObjectScaleRuleId}: " +
            $"{BosLevelSceneFormat.ObjectScaleRule})")));
    }

    private static void AddAnomalies(BosLevelSceneObjectsResult objects, List<SceneDiagnostic> diagnostics)
    {
        var found = objects.Outcomes.Where(static outcome => outcome.Anomaly is not null)
            .GroupBy(static outcome => outcome.Anomaly!)
            .Select(group => string.Create(CultureInfo.InvariantCulture,
                $"{group.Key.Pattern}{(group.Key.IsPrefix ? "*" : string.Empty)}: {group.Count()} placement(s), " +
                $"{group.Count(static outcome => outcome.IsPlaced)} placed ({group.Key.Note})"))
            .ToList();
        if (found.Count > 0)
        {
            diagnostics.Add(BosLevelSceneDiagnostics.Create(Anomalies, string.Create(CultureInfo.InvariantCulture,
                $"records the V-OBJ verification found off the rule, drawn by it as the engine draws them (spec 14.2): " +
                $"{Join(found)}")));
        }
    }

    private static void AddTextures(BosLevelSceneInputs inputs, List<BosLevelSceneObjectDocument> documents,
        List<SceneDiagnostic> diagnostics)
    {
        if (documents.Count == 0)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        var bound = documents.Count(static document => document.Texture!.IsBound);
        var untextured = documents.Where(static document => !document.Texture!.IsBound)
            .Select(static document => string.Create(CultureInfo.InvariantCulture,
                $"{BosLevelSceneObjects.DocumentName(document.MeshTag, document.TextureTag, document.AnimationTag)} ({document.Placements} " +
                $"placement(s)): {document.Texture!.UntexturedReason}"))
            .ToList();
        var listed = untextured.Count > 0 ? "; untextured: " + Join(untextured) : string.Empty;
        var xbox = inputs.Level.Platform == BosPlatform.Xbox;
        var saturation = xbox
            ? string.Create(culture,
                $"; each Xbox PLTE is the palette's RGB through the loader's saturation boost, the tRNS from the stored " +
                $"alpha ({BosLevelSceneFormat.XboxSaturationRuleId})")
            : string.Empty;
        diagnostics.Add(BosLevelSceneDiagnostics.Create(Textures, string.Create(culture,
            $"{bound} of {documents.Count} object document(s) textured with their record's +0x34 texture{listed}; " +
            $"each palette row keeps the stored alpha ({(xbox ? "Xbox 0..254" : "PS2 0..0x80")}) and each image's alpha " +
            $"is lowered by the object alpha rule ({BosLevelSceneFormat.ObjectAlphaRuleId}, the {Alpha} diagnostic)" +
            $"{saturation}; Assumed rule {BosLevelSceneFormat.ObjectUvRuleId}: {BosLevelSceneFormat.ObjectUvRule}")));
    }

    private static void AddAlpha(BosLevelSceneInputs inputs, List<BosLevelSceneObjectDocument> documents,
        List<SceneDiagnostic> diagnostics)
    {
        var textured = documents.Where(static document => document.Texture!.Alpha is not null).ToList();
        if (textured.Count == 0)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        var byClass = textured.GroupBy(static document => document.Texture!.Alpha!.Context.Class)
            .OrderBy(static group => group.Key)
            .Select(group => string.Create(culture, $"{BosLevelSceneFormat.ObjectAlphaClassName(group.Key)} " +
                                                    $"{Modes(group)}"));
        var environment = CountClass(textured, BosObjectAlphaClass.Environment);
        var fixedAdditive = CountClass(textured, BosObjectAlphaClass.FixedAdditive);
        var additive = CountClass(textured, BosObjectAlphaClass.Additive);
        var unclassified = CountClass(textured, BosObjectAlphaClass.Unclassified);
        var unblended = textured.Count(static document => document.Texture!.Alpha!.Context.Unblended);
        var uncounted = textured.Count(static document => !document.Texture!.Alpha!.Counted);
        var noDepth = documents.Sum(static document => document.NoDepthWritePlacements);
        var placements = documents.Sum(static document => document.Placements);
        var fromTable = textured.Count(static document =>
            document.Texture!.Alpha!.Context.ClassSource == BosLevelSceneObjectAlphaContext.XboxTableClassSource);
        var xbox = inputs.Level.Platform == BosPlatform.Xbox;
        var xboxNote = xbox
            ? string.Create(culture,
                $"; Xbox: each stored a' is read back as the PS2 alpha (a = (256 - a') / 2, a' / 2 on the " +
                $"{BosObjectAlphaTable.AdditiveTextures.Count} additive-only textures) and each mesh's class taken from its " +
                $"flags with {fromTable} " +
                $"from the measured exception table; the PS2 look is drawn ({BosLevelSceneFormat.ObjectXboxAlphaRuleId}: " +
                $"{BosLevelSceneFormat.ObjectXboxAlphaRule})")
            : string.Empty;
        diagnostics.Add(BosLevelSceneDiagnostics.Create(Alpha, string.Create(culture,
            $"{textured.Count} textured object document(s) by the mesh's ALPHA_1 class ({BosLevelSceneFormat.ObjectAlphaRuleId}, " +
            $"decided from each texture's uploaded texels): {string.Join("; ", byClass)}; every class discards At >= 0x7F " +
            $"(TEST_1 0x507F5); an At <= 1 texel is drawn opaque, the GS's 1/128 destination leak not drawn; " +
            $"{unblended} drawn with blending off (PRIM 0x11C: MASK); {environment} environment-mapped (0x09): base drawn " +
            $"whole, the reflection pass not reproduced, the alpha (its weight) declared Opaque or Coverage, not Auxiliary; " +
            $"{fixedAdditive} FIX-blended (0x29): drawn opaque, Cs + Cd FIX / 128 approximated; {additive} additive " +
            $"(0x48): drawn BLEND with alpha At / 128, Cs At / 128 + Cd approximated; {unclassified} of an ALPHA_1 no retail " +
            $"mesh carries, drawn by the hole test alone; {uncounted} whose texels could not be counted (drawn opaque); " +
            $"{noDepth} of {placements} placements draw without a depth write in the game (record +0x08 bit 4), which " +
            $"glTF cannot express{xboxNote}; Assumed rule {BosLevelSceneFormat.ObjectAlphaStateRuleId}: " +
            $"{BosLevelSceneFormat.ObjectAlphaStateRule}")));
    }

    private static int CountClass(List<BosLevelSceneObjectDocument> documents, BosObjectAlphaClass alphaClass)
    {
        return documents.Count(document => document.Texture!.Alpha!.Context.Class == alphaClass);
    }

    private static string Modes(IEnumerable<BosLevelSceneObjectDocument> documents)
    {
        var modes = documents.GroupBy(static document => document.Texture!.Alpha!.Mode).OrderBy(static group => group.Key)
            .Select(static group => string.Create(CultureInfo.InvariantCulture,
                $"{group.Key.ToString().ToUpperInvariant()} {group.Count()}"));
        return string.Join(", ", modes);
    }

    private static void AddGeometry(List<BosLevelSceneObjectDocument> documents, List<SceneDiagnostic> diagnostics)
    {
        if (documents.Count == 0)
        {
            return;
        }

        var counts = new BosMeshGeometryCounts();
        foreach (var document in documents)
        {
            counts.Add(document.Counts);
        }

        var repairs = counts.RepairedNormals + counts.FallbackNormals > 0
            ? string.Create(CultureInfo.InvariantCulture,
                $"; {counts.ZeroNormals} zero and {counts.ShortNormals} short stored normals: {counts.RepairedNormals} " +
                $"recomputed from their incident triangles, {counts.FallbackNormals} set to +Z (Assumed rule " +
                $"{BosMeshModelFormat.NormalRepairRuleId})")
            : string.Empty;
        diagnostics.Add(BosLevelSceneDiagnostics.Create(Geometry, string.Create(CultureInfo.InvariantCulture,
            $"{documents.Sum(static d => d.Triangles)} kept object triangles: {counts.Agreed} agree with their vertex " +
            $"normals, {counts.Flipped} flipped, {counts.ZeroArea} zero-area, {counts.ZeroNormalSum} with a zero normal " +
            $"sum and {counts.Perpendicular} perpendicular kept in strip order ({BosMeshModelFormat.OrientationRuleId})" +
            $"{repairs}")));
    }

    private static void AddSubmeshes(List<BosLevelSceneObjectDocument> documents, List<SceneDiagnostic> diagnostics)
    {
        var hiding = documents.Where(static document =>
            (~document.HiddenMask & SubmeshMask(document.Submeshes)) != SubmeshMask(document.Submeshes)).ToList();
        if (hiding.Count == 0)
        {
            return;
        }

        var listed = hiding.Select(static document => string.Create(CultureInfo.InvariantCulture,
            $"{BosLevelSceneObjects.DocumentName(document.MeshTag, document.TextureTag, document.AnimationTag)}: " +
            $"{System.Numerics.BitOperations.PopCount(document.HiddenMask & SubmeshMask(document.Submeshes))} of " +
            $"{document.Submeshes} submesh(es) hidden")).ToList();
        diagnostics.Add(BosLevelSceneDiagnostics.Create(Submeshes, string.Create(CultureInfo.InvariantCulture,
            $"{hiding.Count} object document(s) leave out the submeshes their mesh's +0x08 hides by default: " +
            $"{Join(listed)} ({BosLevelSceneFormat.ObjectSubmeshRule})")));
    }

    private static ulong SubmeshMask(int submeshes)
    {
        return submeshes >= 64 ? ulong.MaxValue : (1UL << submeshes) - 1;
    }

#pragma warning disable S1244 // A record scale of exactly 1 and a jitter of exactly 0 are stored values, compared as stored.
    private static bool IsOne(float value)
    {
        return value == 1f;
    }

    private static bool IsZero(float value)
    {
        return value == 0f;
    }
#pragma warning restore S1244

    /// <summary>The first <see cref="Listed" /> texts joined, with how many more.</summary>
    private static string Join(List<string> texts)
    {
        var shown = string.Join("; ", texts.Take(Listed));
        return texts.Count > Listed
            ? string.Create(CultureInfo.InvariantCulture, $"{shown}; and {texts.Count - Listed} more")
            : shown;
    }
}
