using System.Globalization;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The RMB exterior scene's own diagnostics (cut-2 SCENE-3D plan, slice S4), counted over every placed block: what is
///     placed, what resolves to nothing, how the flats are drawn, and every part of the exterior the scene keeps native
///     (sub-block flats, interiors, ground) or places by a rule that is not fully read (the misc-model rotation, the
///     vertical rule and terrain height), each said plainly with its count.
/// </summary>
internal static class DaggerfallRmbSceneReport
{
    /// <summary>The scene diagnostics, in a fixed order.</summary>
    /// <param name="resolved">Every placed block with its resolutions.</param>
    /// <param name="flats">Every sprite the scene resolved.</param>
    /// <param name="scene">The composed document (for the image census).</param>
    /// <param name="editorPlacements">The number of editor flats placed in the editor layer set.</param>
    /// <returns>The diagnostics.</returns>
    public static List<SceneDiagnostic> Diagnostics(List<DaggerfallRmbSceneResolvedBlock> resolved,
        IReadOnlyList<DaggerfallSceneFlat> flats, ModelDocument scene, int editorPlacements)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(flats);
        ArgumentNullException.ThrowIfNull(scene);
        var tally = Tally.Of(resolved);
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<SceneDiagnostic>();
        if (tally.PlacedModels + tally.PlacedFlats == 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.NothingPlaced, string.Create(
                culture,
                $"the {resolved.Count} placed block(s) place no model or flat: their exterior is only what the block row " +
                $"keeps (ground and scenery grids, sub-block flats, interiors), so the document's scene is empty (retail: " +
                $"22 of the 920 RMB blocks, which declare no sub-block, model or flat)")));
        }

        AddUnresolved(diagnostics, tally, flats, culture);
        AddFlats(diagnostics, tally, flats, editorPlacements, culture);
        AddNative(diagnostics, tally, culture);
        AddRules(diagnostics, tally, culture);
        var distinctImages = scene.Images.Select(static image => image.Source?.Original?.Sha256)
            .Distinct(StringComparer.Ordinal).Count();
        if (distinctImages < scene.Images.Count)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.ImagesPerMesh, string.Create(culture,
                $"{scene.Images.Count} image rows carry {distinctImages} distinct originals: an image used by several " +
                $"placed meshes is carried once per mesh document (the composer shares resources per document); each " +
                $"draws identically")));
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

        if (tally.UnresolvedFlatPlacements > 0)
        {
            var names = flats.Where(static flat => !flat.IsResolved).ToList();
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatUnresolved, string.Create(culture,
                $"{tally.UnresolvedFlatPlacements} flat(s) name a sprite that resolves to nothing and are kept in " +
                $"{DaggerfallRmbSceneNativeState.FlatsKind} only: " +
                $"{string.Join("; ", names.Take(16).Select(static flat => flat.Name + " (" + flat.Reason + ")"))}")));
        }
    }

    private static void AddFlats(List<SceneDiagnostic> diagnostics, Tally tally, IReadOnlyList<DaggerfallSceneFlat> flats,
        int editorPlacements, CultureInfo culture)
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
                $"{tally.PlacedFlats} of the blocks' own flat(s) are billboard quads drawn as FALL.EXE draws RMB " +
                $"block-level flats: {DaggerfallSceneFlats.SizeRule} ({tally.ScaledFlats} carry a non-zero scale); anchor " +
                $"{DaggerfallSceneFlatStyle.RmbAnchorRule}; facing {DaggerfallSceneFlats.FacingEvidence}; " +
                $"{DaggerfallSceneFlats.TransparencyEvidence}; brightness: {DaggerfallSceneFlatStyle.RmbBrightnessRule}; " +
                $"still approximate: the GLB writer keeps the rest pose (Degraded), the engine animates multi-frame " +
                $"records where the quad shows frame 0, and the engine's light level is not modeled")));
        }

        if (editorPlacements > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.EditorFlats, string.Create(culture,
                $"{editorPlacements} editor flat(s) (TEXTURE.199, which FALL.EXE skips in RMB flat lists unless the " +
                $"'marker' option is set) are placed in the default-off {SceneLayerKinds.LayerId(SceneLayerKinds.Editor)} " +
                $"layer set; --include editor draws them")));
        }

        var frame0 = flats.Where(static flat => flat.IsFrame0).Select(static flat => flat.Name).ToList();
        if (frame0.Count > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatFrame0, string.Create(culture,
                $"{frame0.Count} flat sprite(s) hold more than frame 0 and show frame 0 (derivation " +
                $"{XnGineModelTextures.Frame0Recipe}, Degraded in both writers): {string.Join(", ", frame0.Take(16))}")));
        }
    }

    private static void AddNative(List<SceneDiagnostic> diagnostics, Tally tally, CultureInfo culture)
    {
        if (tally.SubBlockFlats > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.SubBlockFlatsNative,
                string.Create(culture,
                    $"{tally.SubBlockFlats} sub-block exterior flat(s) ({tally.SubBlockEditorFlats} of them TEXTURE.199 " +
                    $"editor flats) are kept in {DaggerfallRmbSceneNativeState.FlatsKind} only and not drawn: " +
                    $"{DaggerfallRmbSceneNativeState.SubBlockFlatReason}")));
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

        diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.GroundNative, string.Create(culture,
            $"the ground of {tally.Blocks} placed block(s) ({tally.GroundTiles} tile records and {tally.SceneryCells} " +
            $"scenery cells) is kept in {DaggerfallRmbSceneNativeState.BlockKind} and not drawn: " +
            $"{DaggerfallRmbSceneFormat.GroundRule.Handling}")));
    }

    private static void AddRules(List<SceneDiagnostic> diagnostics, Tally tally, CultureInfo culture)
    {
        if (tally.RotatedMiscModels > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.MiscRotationInferred,
                string.Create(culture,
                    $"{tally.RotatedMiscModels} of the {tally.PlacedMiscModels} placed misc model(s) carry a non-zero " +
                    $"yaw, turned by Ry(-yaw) under {DaggerfallRmbSceneUnits.MiscRotationRuleId}: " +
                    $"{DaggerfallRmbSceneUnits.MiscRotationEvidence}")));
        }

        if (tally.PlacedModels + tally.PlacedFlats > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.VerticalNotModeled,
                string.Create(culture,
                    $"every placement keeps its record's stored Y: FALL.EXE adds the terrain height under a block's own " +
                    $"models and flats (sub_14B45B; {tally.PlacedMiscModels + tally.PlacedFlats} placed here) and applies " +
                    $"a vertical rule to sub-block models (0x84C38..0x84CB0; {tally.SubModelsWithHeight} placed here " +
                    $"have y != 0), and a block read without its location's terrain models neither; the legacy block " +
                    $"export keeps the stored Y the same way")));
        }
    }

    /// <summary>The counts the diagnostics report, over every placed block.</summary>
    private sealed class Tally
    {
        public int Blocks { get; private set; }

        public int SubBlocks { get; private set; }

        public int PlacedModels { get; private set; }

        public int PlacedMiscModels { get; private set; }

        public int RotatedMiscModels { get; private set; }

        public int SubModelsWithHeight { get; private set; }

        public int PlacedFlats { get; private set; }

        public int ScaledFlats { get; private set; }

        public int UnresolvedMeshPlacements { get; private set; }

        public List<DaggerfallSceneMesh> UnresolvedMeshes { get; } = [];

        public int UnresolvedFlatPlacements { get; private set; }

        public int SubBlockFlats { get; private set; }

        public int SubBlockEditorFlats { get; private set; }

        public int InteriorModels { get; private set; }

        public int InteriorFlats { get; private set; }

        public int InteriorPeople { get; private set; }

        public int InteriorDoors { get; private set; }

        public int InteriorSection3 { get; private set; }

        public int InteriorObjects => InteriorModels + InteriorFlats + InteriorPeople + InteriorDoors + InteriorSection3;

        public int ExteriorRecords { get; private set; }

        public int GroundTiles { get; private set; }

        public int SceneryCells { get; private set; }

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
            SubBlocks += parsed.SubRecords.Count;
            GroundTiles += parsed.GroundTiles.Count;
            SceneryCells += parsed.GroundScenery.Count(static cell => cell.HasScenery);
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
            switch (entry.Kind)
            {
                case DaggerfallRmbSceneObjectKind.SubBlockFlat:
                    SubBlockFlats++;
                    if (entry.Flat is { TextureArchive: DaggerfallSceneFlats.EditorArchive })
                    {
                        SubBlockEditorFlats++;
                    }

                    break;
                case DaggerfallRmbSceneObjectKind.MiscFlat:
                    AddFlat(block.Flats[entry.Ordinal]);
                    break;
                default:
                    AddModel(block.Meshes[entry.Ordinal], entry);
                    break;
            }
        }

        private void AddFlat(DaggerfallSceneFlat? sprite)
        {
            if (sprite is { IsResolved: true })
            {
                PlacedFlats++;
                if (sprite.ScaleX != 0)
                {
                    ScaledFlats++;
                }
            }
            else
            {
                UnresolvedFlatPlacements++;
            }
        }

        private void AddModel(DaggerfallSceneMesh? mesh, DaggerfallRmbSceneObject entry)
        {
            if (mesh is not { IsResolved: true })
            {
                UnresolvedMeshPlacements++;
                if (mesh is not null && !UnresolvedMeshes.Contains(mesh))
                {
                    UnresolvedMeshes.Add(mesh);
                }

                return;
            }

            PlacedModels++;
            var model = entry.Model.GetValueOrDefault();
            if (entry.Kind == DaggerfallRmbSceneObjectKind.MiscModel)
            {
                PlacedMiscModels++;
                if (model.YRotation % DaggerfallSceneUnits.AngleUnitsPerTurn != 0)
                {
                    RotatedMiscModels++;
                }
            }
            else if (model.YPos != 0)
            {
                SubModelsWithHeight++;
            }
        }
    }
}
