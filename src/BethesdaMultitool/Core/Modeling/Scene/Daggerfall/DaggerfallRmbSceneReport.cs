using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The RMB exterior scene's own diagnostics (cut-2 SCENE-3D plan, slice S4), counted over every placed block: what is
///     placed, what resolves to nothing, how the flats, the ground and the scenery are drawn, what FALL.EXE does not draw
///     in its default state (editor markers, skipped texture words), the person objects it draws and what would hide them
///     (B5), every part of the exterior the scene keeps native (interiors) and every placement rule that stays approximate
///     (the flat ground plane), each said plainly with its count.
/// </summary>
internal static class DaggerfallRmbSceneReport
{
    /// <summary>The scene diagnostics, in a fixed order.</summary>
    /// <param name="resolved">Every placed block with its resolutions.</param>
    /// <param name="flats">Every sprite the scene resolved.</param>
    /// <param name="scene">The composed document (for the image census).</param>
    /// <param name="ground">The scene's ground.</param>
    /// <param name="climate">The scene's climate set.</param>
    /// <param name="flatsConfig">The FLATS.CFG the scene's persons were looked up in.</param>
    /// <returns>The diagnostics.</returns>
    public static List<SceneDiagnostic> Diagnostics(List<DaggerfallRmbSceneResolvedBlock> resolved,
        IReadOnlyList<DaggerfallSceneFlat> flats, ModelDocument scene, DaggerfallRmbSceneGroundResult ground,
        DaggerfallRmbClimate climate, DaggerfallFlatsConfigLookup flatsConfig)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(flats);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(climate);
        ArgumentNullException.ThrowIfNull(flatsConfig);
        var tally = Tally.Of(resolved);
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<SceneDiagnostic>();
        if (tally.PlacedModels + tally.PlacedFlats == 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.NothingPlaced, string.Create(
                culture,
                $"the {resolved.Count} placed block(s) place no model or flat: their exterior is their ground and scenery " +
                $"and what the block row keeps (editor markers, interiors) (retail: 22 of the 920 RMB blocks in FALL.EXE's " +
                $"default state, exactly the 22 that declare no sub-block, model or flat; 27 before B12 drew the person " +
                $"objects)")));
        }

        AddUnresolved(diagnostics, tally, flats, culture);
        AddFlats(diagnostics, tally, flats, culture);
        AddPersons(diagnostics, tally, flatsConfig, culture);
        AddNative(diagnostics, tally, culture);
        AddGround(diagnostics, tally, ground, climate, culture);
        AddRules(diagnostics, tally, culture);
        var distinctImages = scene.Images.Select(static image => image.Source?.Original?.Sha256)
            .Distinct(StringComparer.Ordinal).Count();
        if (distinctImages < scene.Images.Count)
        {
            diagnostics.Add(new SceneDiagnostic(DaggerfallSceneDiagnostics.ImagesPerMesh,
                DocumentText.Raw(string.Create(culture,
                $"{scene.Images.Count} image rows carry {distinctImages} distinct originals: an image used by several " +
                $"placed meshes is carried once per mesh document (the composer shares resources per document); each " +
                $"draws identically")), SceneDiagnosticSeverity.Information));
        }

        return diagnostics;
    }

    private static void AddUnresolved(List<SceneDiagnostic> diagnostics, Tally tally,
        IReadOnlyList<DaggerfallSceneFlat> flats, CultureInfo culture)
    {
        if (tally.UnresolvedMeshPlacements > 0)
        {
            var meshes = tally.UnresolvedMeshes;
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.MeshUnresolved, string.Create(culture,
                $"{tally.UnresolvedMeshPlacements} model placement(s) of {meshes.Count} ARCH3D id(s) resolve to no " +
                $"placeable mesh and are kept in {DaggerfallRmbSceneNativeState.PlacementsKind} only: " +
                $"{string.Join("; ", meshes.Take(16).Select(static mesh => mesh.RequestedName + " (" + mesh.Reason + ")"))}" +
                $"{(meshes.Count > 16 ? "; ..." : string.Empty)}")));
        }

        if (tally.UnresolvedFlatPlacements + tally.UnresolvedScenery > 0)
        {
            var names = flats.Where(static flat => !flat.IsResolved).ToList();
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatUnresolved, string.Create(culture,
                $"{tally.UnresolvedFlatPlacements} drawn flat(s) and {tally.UnresolvedScenery} scenery flat(s) name a " +
                $"sprite that resolves to nothing and are kept in {DaggerfallRmbSceneNativeState.FlatsKind} and " +
                $"{DaggerfallRmbSceneNativeState.SceneryKind} only: " +
                $"{string.Join("; ", names.Take(16).Select(static flat => flat.Name + " (" + flat.Reason + ")"))}")));
        }
    }

    private static void AddFlats(List<SceneDiagnostic> diagnostics, Tally tally, IReadOnlyList<DaggerfallSceneFlat> flats,
        CultureInfo culture)
    {
        var wrapped = flats.Where(static flat => DaggerfallSceneFlats.FactorWraps(flat.ScaleX)).ToList();
        if (wrapped.Count > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatScaleWrapped, string.Create(
                culture,
                $"{wrapped.Count} flat sprite(s) carry a scale word for which 256 + scale is not positive, so FALL.EXE's " +
                $"16-bit factor (256 + scale) & 0xFFFF applies as the engine computes it (no retail record does this): " +
                $"{string.Join("; ", wrapped.Take(16).Select(static flat => DaggerfallSceneFlats.WrapNote(flat)))}" +
                $"{(wrapped.Count > 16 ? "; ..." : string.Empty)}")));
        }

        if (tally.PlacedFlats > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatPresentation, string.Create(
                culture,
                $"{tally.PlacedFlats} flat(s) are billboard quads drawn as FALL.EXE draws RMB flats ({tally.PlacedBlockFlats} " +
                $"of the blocks' own, {tally.PlacedPersons} of them person objects, {tally.PlacedSubBlockFlats} of " +
                $"sub-blocks; {tally.RemappedFlats} of archives 502 to " +
                $"504 and 510 drawn from the climate's nature archive; {tally.LightFlats} TEXTURE.210 block flat(s) lit by " +
                $"day, whose night light is not modeled): {DaggerfallSceneFlats.SizeRule} ({tally.ScaledFlats} carry a " +
                $"non-zero scale); anchor {DaggerfallSceneFlatStyle.RmbAnchorRule}; facing " +
                $"{DaggerfallSceneFlats.FacingEvidence}; {DaggerfallSceneFlats.TransparencyEvidence}; brightness: " +
                $"{DaggerfallSceneFlatStyle.RmbBrightnessRule}; {DaggerfallSceneFlatStyle.RmbSubBlockBrightnessRule}; " +
                $"still approximate: the GLB writer keeps the rest pose (Degraded), the engine animates multi-frame " +
                $"records where the quad shows frame 0, and the engine's light level is not modeled")));
        }

        if (tally.Markers > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.Markers, string.Create(culture,
                $"{tally.Markers} TEXTURE.199 editor marker(s) ({tally.SubBlockMarkers} of sub-blocks, " +
                $"{tally.MarkerObjects} of which also create an object) are kept in " +
                $"{DaggerfallRmbSceneNativeState.MarkersKind} with their positions and drawn as nothing: FALL.EXE draws " +
                $"them only when the marker option is set (RE-31)")));
        }

        if (tally.SkippedFlats + tally.SkippedPersons > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.FlatsNotDrawn, string.Create(
                culture,
                $"{tally.SkippedFlats} flat(s) carry a texture word of 0 or 0xFFFF, which the draw loops skip, and " +
                $"{tally.SkippedPersons} person object(s) carry one, which the person draw skips (retail: none of either); " +
                $"all are kept in {DaggerfallRmbSceneNativeState.FlatsKind} with their reason")));
        }

        var frame0 = flats.Where(static flat => flat.IsFrame0).Select(static flat => flat.Name).ToList();
        if (frame0.Count > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatFrame0, string.Create(culture,
                $"{frame0.Count} flat sprite(s) hold more than frame 0 and show frame 0 (derivation " +
                $"{XnGineModelTextures.Frame0Recipe}, Degraded in both writers): {string.Join(", ", frame0.Take(16))}")));
        }
    }

    /// <summary>
    ///     The person objects (B5, <see cref="DaggerfallPersonFlats" />): how many block flats are persons, how many the
    ///     scene draws, their factions, and how many FLATS.CFG's gate would hide (or cannot say).
    /// </summary>
    private static void AddPersons(List<SceneDiagnostic> diagnostics, Tally tally, DaggerfallFlatsConfigLookup flatsConfig,
        CultureInfo culture)
    {
        if (tally.Persons.Count == 0)
        {
            return;
        }

        var gates = tally.Persons.GroupBy(person => DaggerfallPersonFlats.Gate(flatsConfig, person.TextureArchive,
            person.TextureRecord)).ToDictionary(static group => group.Key, static group => group.Count());
        var factions = tally.Persons.Select(static person => person.FactionId).Distinct().Order()
            .Select(static faction => faction.ToString(CultureInfo.InvariantCulture)).ToList();
        var unknown = gates.GetValueOrDefault(DaggerfallPersonGate.Unknown) > 0
            ? string.Create(culture,
                $"; FLATS.CFG was not read ({flatsConfig.Reason}), so whether the gate would hide " +
                $"{gates[DaggerfallPersonGate.Unknown]} of them is not known")
            : string.Empty;
        diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.Persons, string.Create(culture,
            $"{tally.Persons.Count} block flat(s) carry a faction word, so FALL.EXE makes each a kind-8 person of the " +
            $"flat's own texture at the flat's position (sub_845f1) and draws it like a misc flat (mode 4, scale base " +
            $"0x100, brightness 0, by day and by night); the scene shows {DaggerfallPersonFlats.DefaultState}, so " +
            $"{tally.PlacedPersons} are drawn as their flats' billboards (factions {string.Join(", ", factions.Take(16))}" +
            $"{(factions.Count > 16 ? ", ..." : string.Empty)}); {gates.GetValueOrDefault(DaggerfallPersonGate.Parental)} " +
            $"carry FLATS.CFG's '?' flag and are hidden when DAGGER.GRD exists or when the location is built while a save " +
            $"loads (the stale options pointer), which the scene does not show (retail: 27 of the 75); " +
            $"{gates.GetValueOrDefault(DaggerfallPersonGate.Unlisted)} have a texture FLATS.CFG does not list, for which " +
            $"the gate reads byte 6 of linear address 0{unknown}; kept in {DaggerfallRmbSceneNativeState.PersonsKind} " +
            $"({DaggerfallPersonFlats.RuleId})")));
    }

    private static void AddNative(List<SceneDiagnostic> diagnostics, Tally tally, CultureInfo culture)
    {
        if (tally.SubBlockFlats > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.SubBlockFlatPositions,
                string.Create(culture,
                    $"{tally.SubBlockFlats} sub-block flat(s) are placed where FALL.EXE composes them ({tally.SubBlockFlatsOutside} " +
                    $"of them outside their block's square): {DaggerfallRmbSceneUnits.SubBlockFlatEvidence}")));
        }

        if (tally.InteriorObjects + tally.ExteriorRecords > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.InteriorsNative,
                string.Create(culture,
                    $"{tally.InteriorObjects} interior object(s) of {tally.SubBlocks} sub-block(s) ({tally.InteriorModels} " +
                    $"models, {tally.InteriorFlats} flats, {tally.InteriorPeople} people, {tally.InteriorDoors} doors, " +
                    $"{tally.InteriorSection3} section-3 records) and {tally.ExteriorRecords} exterior section-3, people " +
                    $"or door record(s) are kept as counts in {DaggerfallRmbSceneNativeState.BlockKind} (raw bytes with " +
                    $"full native detail) and not drawn: {DaggerfallRmbSceneFormat.ExteriorRule.Handling}")));
        }
    }

    private static void AddGround(List<SceneDiagnostic> diagnostics, Tally tally, DaggerfallRmbSceneGroundResult ground,
        DaggerfallRmbClimate climate, CultureInfo culture)
    {
        if (ground.ObjectsOnly)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.Ground, string.Create(culture,
                $"objects only: the ground and scenery of the {tally.Blocks} placed block(s) are not drawn here; a " +
                $"Daggerfall wilderness draws them from its terrain, into which FALL.EXE's city stamp sub_88551 wrote them " +
                $"(the block's models and flats keep {climate.Describe()})")));
            return;
        }

        if (ground.Reason is not null)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.GroundUnresolved,
                string.Create(culture,
                    $"{ground.DrawnTiles} ground tile(s) name records of a ground set that does not resolve, so no ground " +
                    $"is drawn and the grids stay in {DaggerfallRmbSceneNativeState.BlockKind}: {ground.Reason}")));
        }

        var drawn = ground.Placement is null ? 0 : ground.DrawnTiles;
        diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.Ground, string.Create(culture,
            $"the ground of {tally.Blocks} placed block(s) under {climate.Describe()}: {drawn} tile(s) drawn as flat " +
            $"quads of the ground set ({DaggerfallRmbSceneGround.GeometryRuleId}: {DaggerfallRmbSceneGround.UvRule}), " +
            $"{ground.TerrainTiles} tile(s) left to the generated terrain and not drawn, and {tally.PlacedScenery} scenery " +
            $"flat(s) of the nature set at their tiles' north-west vertices ({DaggerfallRmbSceneGround.SceneryRuleId}); " +
            $"{tally.ShiftedBlocks} of the {tally.Blocks} placed block(s) stamped one tile row south (the northmost row " +
            $"of a location with 8 block rows, {DaggerfallRmbSceneGround.NorthRowRuleId}); " +
            $"{DaggerfallRmbSceneGround.StateRule}")));
    }

    private static void AddRules(List<SceneDiagnostic> diagnostics, Tally tally, CultureInfo culture)
    {
        if (tally.PlacedModels + tally.PlacedFlats == 0)
        {
            return;
        }

        diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.VerticalGroundPlane,
            string.Create(culture,
                $"every placement follows FALL.EXE 1.07's vertical rule over one flat ground at H = 0 (the location's " +
                $"flattened terrain, whose absolute height depends on the generated terrain and is not modeled): " +
                $"{tally.PlacedMiscModels + tally.PlacedBlockFlats} block-level model(s) and flat(s) at y, " +
                $"{tally.PlacedSubBlockModels + tally.PlacedSubBlockFlats} sub-block model(s) and flat(s) at y - 6 (FALL.EXE " +
                $"1.0 uses y - 4); {tally.LiftConditionModels} sub-block model(s) meet 1.07's lift condition (y > 0 and " +
                $"ObjectId1 > 10; none on retail), whose lift by the mesh height is not modeled; " +
                $"{DaggerfallRmbSceneUnits.VerticalEvidence}")));
    }

    /// <summary>The counts the diagnostics report, over every placed block.</summary>
    private sealed class Tally
    {
        public int Blocks { get; private set; }

        public int ShiftedBlocks { get; private set; }

        public int SubBlocks { get; private set; }

        public int PlacedModels => PlacedMiscModels + PlacedSubBlockModels;

        public int PlacedMiscModels { get; private set; }

        public int PlacedSubBlockModels { get; private set; }

        public int LiftConditionModels { get; private set; }

        public int PlacedFlats => PlacedBlockFlats + PlacedSubBlockFlats;

        public int PlacedBlockFlats { get; private set; }

        public int PlacedSubBlockFlats { get; private set; }

        public int ScaledFlats { get; private set; }

        public int RemappedFlats { get; private set; }

        public int LightFlats { get; private set; }

        public int Markers { get; private set; }

        public int SubBlockMarkers { get; private set; }

        public int MarkerObjects { get; private set; }

        /// <summary>The block flats with a faction word (the person objects, B5), in block and object order.</summary>
        public List<DaggerfallRmbFlat> Persons { get; } = [];

        public int PlacedPersons { get; private set; }

        public int SkippedPersons { get; private set; }

        public int SkippedFlats { get; private set; }

        public int UnresolvedMeshPlacements { get; private set; }

        public List<DaggerfallSceneMesh> UnresolvedMeshes { get; } = [];

        public int UnresolvedFlatPlacements { get; private set; }

        public int SubBlockFlats { get; private set; }

        public int SubBlockFlatsOutside { get; private set; }

        public int InteriorModels { get; private set; }

        public int InteriorFlats { get; private set; }

        public int InteriorPeople { get; private set; }

        public int InteriorDoors { get; private set; }

        public int InteriorSection3 { get; private set; }

        public int InteriorObjects => InteriorModels + InteriorFlats + InteriorPeople + InteriorDoors + InteriorSection3;

        public int ExteriorRecords { get; private set; }

        public int PlacedScenery { get; private set; }

        public int UnresolvedScenery { get; private set; }

        public static Tally Of(List<DaggerfallRmbSceneResolvedBlock> resolved)
        {
            var tally = new Tally();
            foreach (var block in resolved)
            {
                tally.AddBlock(block);
                foreach (var entry in block.Placed.Block.Objects)
                {
                    tally.AddObject(block, entry);
                }
            }

            return tally;
        }

        private void AddBlock(DaggerfallRmbSceneResolvedBlock block)
        {
            var parsed = block.Placed.Block.Block;
            Blocks++;
            ShiftedBlocks += block.Placed.GroundShifted ? 1 : 0;
            SubBlocks += parsed.SubRecords.Count;
            foreach (var scenery in block.Scenery)
            {
                if (scenery.Sprite.IsResolved)
                {
                    PlacedScenery++;
                }
                else
                {
                    UnresolvedScenery++;
                }
            }

            foreach (var sub in parsed.SubRecords)
            {
                InteriorModels += sub.Interior.Models.Count;
                InteriorFlats += sub.Interior.Flats.Count;
                InteriorPeople += sub.Interior.People.Count;
                InteriorDoors += sub.Interior.Doors.Count;
                InteriorSection3 += sub.Interior.Section3.Count;
                ExteriorRecords += sub.Exterior.Section3.Count + sub.Exterior.People.Count + sub.Exterior.Doors.Count;
            }
        }

        private void AddObject(DaggerfallRmbSceneResolvedBlock block, DaggerfallRmbSceneObject entry)
        {
            if (entry.Model is { } model)
            {
                AddModel(block, entry, model);
                return;
            }

            if (block.FlatPlans[entry.Ordinal] is not { } plan || entry.Flat is not { } flat)
            {
                return;
            }

            var sub = block.Placed.Block.SubBlockOf(entry);
            if (sub is not null)
            {
                SubBlockFlats++;
                var (x, _, z) = DaggerfallRmbSceneUnits.SubBlockFlatPosition(sub, flat);
                if (!DaggerfallRmbSceneUnits.IsInsideBlock(x, z))
                {
                    SubBlockFlatsOutside++;
                }
            }

            switch (plan.Role)
            {
                case DaggerfallRmbSceneFlatRole.Marker:
                    Markers++;
                    SubBlockMarkers += sub is not null ? 1 : 0;
                    MarkerObjects += plan.MarkerObject ? 1 : 0;
                    break;
                case DaggerfallRmbSceneFlatRole.Person:
                    Persons.Add(flat);
                    if (!plan.IsDrawn)
                    {
                        SkippedPersons++;
                        break;
                    }

                    PlacedPersons += block.Flats[entry.Ordinal] is { IsResolved: true } ? 1 : 0;
                    AddDrawnFlat(block.Flats[entry.Ordinal], plan, false);
                    break;
                case DaggerfallRmbSceneFlatRole.Skipped:
                    SkippedFlats++;
                    break;
                default:
                    AddDrawnFlat(block.Flats[entry.Ordinal], plan, sub is not null);
                    break;
            }
        }

        private void AddDrawnFlat(DaggerfallSceneFlat? sprite, DaggerfallRmbSceneFlatPlan plan, bool subBlock)
        {
            if (sprite is not { IsResolved: true })
            {
                UnresolvedFlatPlacements++;
                return;
            }

            if (subBlock)
            {
                PlacedSubBlockFlats++;
            }
            else
            {
                PlacedBlockFlats++;
                RemappedFlats += plan.Remapped ? 1 : 0;
                LightFlats += plan.NightLightRecord is not null ? 1 : 0;
            }

            if (sprite.ScaleX != 0)
            {
                ScaledFlats++;
            }
        }

        private void AddModel(DaggerfallRmbSceneResolvedBlock block, DaggerfallRmbSceneObject entry,
            DaggerfallRmbModel model)
        {
            var mesh = block.Meshes[entry.Ordinal];
            if (mesh is not { IsResolved: true })
            {
                UnresolvedMeshPlacements++;
                if (mesh is not null && !UnresolvedMeshes.Contains(mesh))
                {
                    UnresolvedMeshes.Add(mesh);
                }

                return;
            }

            if (entry.Kind == DaggerfallRmbSceneObjectKind.MiscModel)
            {
                PlacedMiscModels++;
                return;
            }

            PlacedSubBlockModels++;
            if (DaggerfallRmbSceneUnits.WouldLift(model))
            {
                LiftConditionModels++;
            }
        }
    }
}
