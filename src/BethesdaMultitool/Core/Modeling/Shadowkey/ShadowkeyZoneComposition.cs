using System.Globalization;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>
///     The zone's placements through Shared's <see cref="ModelSceneComposer" /> (cut-2 plan sections 4.1 and 4.4,
///     decision D6): the terrain document at the identity, the sky document through <see cref="ShadowkeyModelUnits.SkyMatrix" />
///     with <see cref="SceneNodePresentation.IsSky" />, and one placement per composed <c>.ent</c> row
///     (<see cref="ShadowkeyZonePlacement.IsComposed" />) of the Placement-shape document of its effective slot, skin and
///     frame (<see cref="ShadowkeyPlacementState" />: what the row's Init script sets, docs/formats/shadowkey-6r51-script-state-20261028.md),
///     built once per (slot, skin, frame), so the composer shares meshes, materials and images by reference.
/// </summary>
/// <remarks>
///     <para>
///         Placement identities: <c>terrain</c>, <c>sky</c> and <c>ent:&lt;row&gt;</c>; the composer names each placement's
///         helper root after its identity. Transforms (<c>6r51.app</c>'s mesh composite, read 2026-10-27,
///         docs/formats/shadowkey-6r51-entity-composite-20261027.md): <see cref="ShadowkeyModelUnits.PlacementMatrix(BethesdaMultitool.Core.Formats.Travels.Shadowkey.ShadowkeyEntity)" />
///         (row vectors, mesh units into zone units, the basis map inside; all three angles applied on the reader's
///         mirrored record, the origin drawn 64 below z), exact on quarter turns and float32-rounded otherwise. The sky:
///         <see cref="ShadowkeyModelUnits.SkyMatrix" />, the placement rule turned a further quarter turn, doubled and
///         lifted 270, eye-relative through Shared's sky presentation. An id-1 row is the camera start InitLevel reads,
///         and a row whose id read signed is below 1 creates nothing (0x10025C64): neither is composed. A placement
///         outside the grid or on a blocked cell is placed as stored; nothing settles a placement at load (the mob floor
///         clamp runs only while a mob moves).
///     </para>
///     <para>
///         Script state (2026-10-28): each composed row is drawn at its state's scale (SetScale REPLACES the row's, case 45
///         0x100636E0, through <see cref="ShadowkeyModelUnits.PlacementMatrix(BethesdaMultitool.Core.Formats.Travels.Shadowkey.ShadowkeyEntity, ushort)" />),
///         skin (SetSkin, 0-based, the drawer's +0xCA) and frame (an Init PlayAnimation's sequence start); a row whose
///         Init calls <c>ShowEntity(false)</c> is composed into the layer set <see cref="HiddenLayerSetId" />, off by
///         default (the entity draw skips it, 0x10065008, read by one reader in the staging run).
///         The (0, 0) document keeps the identity <c>models.huge#&lt;slot&gt;</c>
///         (<see cref="SlotIdentity(int, int, int)" />).
///     </para>
///     <para>
///         Budgets are checked before composing: more than <see cref="ModelSceneComposer.MaximumPlacements" /> placements
///         (the two fixed ones included) is <see cref="NotSupportedException" />. Measured: the worst zone (raiders) has
///         1,072 placements; with Placement-shape documents (one node, one scene, no native rows or diagnostics) it
///         needs about 3,300 new rows of the composer's 65,536.
///     </para>
/// </remarks>
internal static class ShadowkeyZoneComposition
{
    /// <summary>The terrain placement's identity.</summary>
    public const string TerrainIdentity = "terrain";

    /// <summary>The sky placement's identity.</summary>
    public const string SkyIdentity = "sky";

    /// <summary>The placement identity of <c>.ent</c> row <paramref name="index" />.</summary>
    public static string EntityIdentity(int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"ent:{index}");
    }

    /// <summary>The layer set holding the placements an Init <c>ShowEntity(false)</c> hides at load, off by default.</summary>
    public const string HiddenLayerSetId = "shadowkey.zone.hidden-at-load";

    /// <summary>The label of <see cref="HiddenLayerSetId" />.</summary>
    public const string HiddenLayerSetLabel = "Placements hidden at load (Init ShowEntity(false))";

    /// <summary>The source kind of <see cref="HiddenLayerSetId" />.</summary>
    public const string HiddenLayerSourceKind = "bmt.shadowkey.zone.script-state";

    /// <summary>The source identity of a slot's frame-0, skin-0 Placement-shape document.</summary>
    public static string SlotIdentity(int slot)
    {
        return SlotIdentity(slot, 0, 0);
    }

    /// <summary>
    ///     The source identity of a slot's Placement-shape document at a skin and frame: <c>models.huge#&lt;slot&gt;</c> for
    ///     (0, 0), else <c>models.huge#&lt;slot&gt;/skin/&lt;skin&gt;</c> plus <c>/frame/&lt;frame&gt;</c> for a frame other
    ///     than 0, so the existing identity never changes.
    /// </summary>
    public static string SlotIdentity(int slot, int skin, int frame)
    {
        var culture = CultureInfo.InvariantCulture;
        if (skin == 0 && frame == 0)
        {
            return string.Create(culture, $"models.huge#{slot}");
        }

        return frame == 0
            ? string.Create(culture, $"models.huge#{slot}/skin/{skin}")
            : string.Create(culture, $"models.huge#{slot}/skin/{skin}/frame/{frame}");
    }

    /// <summary>
    ///     Composes the zone: the terrain, the sky and every composed placement (unresolved, camera-start and uncreated
    ///     rows are left out; their census rows are NativeOnly).
    /// </summary>
    /// <exception cref="NotSupportedException">The zone has more placements than the composer admits.</exception>
    public static ModelCompositionResult Compose(ShadowkeyZoneSet zone, IReadOnlyList<ShadowkeyZonePlacement> placements,
        IReadOnlyList<ShadowkeyPlacementState> states, ModelDocument terrain, ModelDocument sky,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(sky);
        if (states.Count != placements.Count)
        {
            throw new ArgumentException("One state is needed per placement.", nameof(states));
        }

        var resolved = placements.Count(static placement => placement.IsComposed);
        if (resolved + 2 > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{zone.Stem}.zmp': {resolved} placements plus the terrain and the sky exceed the composer's " +
                $"{ModelSceneComposer.MaximumPlacements} placements."));
        }

        var documents = new Dictionary<(int Slot, int Skin, int Frame), ModelDocument>();
        var list = new List<ModelScenePlacement>(resolved + 2)
        {
            new(TerrainIdentity, terrain, System.Numerics.Matrix4x4.Identity),
            new(SkyIdentity, sky, ShadowkeyModelUnits.SkyMatrix, presentation: new SceneNodePresentation(isSky: true))
        };
        for (var i = 0; i < placements.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var placement = placements[i];
            var state = states[i];
            if (!placement.IsComposed || state.Slot is not { } slot)
            {
                continue;
            }

            var key = (slot, state.Skin, state.Frame);
            if (!documents.TryGetValue(key, out var document))
            {
                document = SlotDocument(zone, slot, state.Skin, state.Frame, cancellationToken);
                documents.Add(key, document);
            }

            list.Add(new ModelScenePlacement(EntityIdentity(placement.Index), document,
                ShadowkeyModelUnits.PlacementMatrix(placement.Entity, state.MatrixScale)));
        }

        return ModelSceneComposer.Compose(zone.Map.ZoneName.Length > 0 ? zone.Map.ZoneName : zone.Stem, list,
            ShadowkeyModelUnits.Units, ShadowkeyModelUnits.ZoneBasis, zone.Stem + ".zmp", cancellationToken);
    }

    /// <summary>
    ///     Composes the world view's zone instance: the terrain at the identity and the sky as <see cref="Compose" />
    ///     places them, and no placement (the world scene places each row as its own instance).
    /// </summary>
    public static ModelCompositionResult ComposeGeometry(ShadowkeyZoneSet zone, ModelDocument terrain, ModelDocument sky,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(sky);
        List<ModelScenePlacement> list =
        [
            new(TerrainIdentity, terrain, System.Numerics.Matrix4x4.Identity),
            new(SkyIdentity, sky, ShadowkeyModelUnits.SkyMatrix, presentation: new SceneNodePresentation(isSky: true))
        ];
        return ModelSceneComposer.Compose(zone.Map.ZoneName.Length > 0 ? zone.Map.ZoneName : zone.Stem, list,
            ShadowkeyModelUnits.Units, ShadowkeyModelUnits.ZoneBasis, zone.Stem + ".zmp", cancellationToken);
    }

    /// <summary>
    ///     The layer set of the composed rows an Init <c>ShowEntity(false)</c> hides (<see cref="HiddenLayerSetId" />, off
    ///     by default; its members the rows' helper roots), or none when no composed row is hidden.
    /// </summary>
    public static IReadOnlyList<SceneLayerSet> HiddenLayerSets(ModelDocument composed,
        IReadOnlyList<ShadowkeyZonePlacement> placements, IReadOnlyList<ShadowkeyPlacementState> states,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(composed);
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(states);
        var hidden = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < placements.Count && i < states.Count; i++)
        {
            if (placements[i].IsComposed && states[i].Hidden)
            {
                hidden.Add(EntityIdentity(placements[i].Index));
            }
        }

        if (hidden.Count == 0)
        {
            return [];
        }

        var members = new List<int>(hidden.Count);
        for (var node = 0; node < composed.Nodes.Count; node++)
        {
            if (hidden.Contains(composed.Nodes[node].Name))
            {
                members.Add(node);
            }
        }

        return [new SceneLayerSet(HiddenLayerSetId, HiddenLayerSetLabel, members, false, HiddenLayerSourceKind,
            cancellationToken: cancellationToken)];
    }

    /// <summary>The Placement-shape document of one pack slot (frame 0, skin 0).</summary>
    public static ModelDocument SlotDocument(ShadowkeyZoneSet zone, int slot, CancellationToken cancellationToken)
    {
        return SlotDocument(zone, slot, 0, 0, cancellationToken);
    }

    /// <summary>The Placement-shape document of one pack slot at a skin and frame.</summary>
    public static ModelDocument SlotDocument(ShadowkeyZoneSet zone, int slot, int skin, int frame,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return SlotDocument(zone.Pack, zone.PackReference, slot, skin, frame, cancellationToken);
    }

    /// <summary>
    ///     The Placement-shape document of one slot of a pack at a skin and frame (the world source calls it without a zone
    ///     set; <paramref name="packReference" /> is the <c>models.huge</c> occurrence its locations name).
    /// </summary>
    /// <exception cref="InvalidDataException">The slot is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The skin or frame is past the record.</exception>
    public static ModelDocument SlotDocument(ShadowkeyModelPack pack, AssetReference packReference, int slot, int skin,
        int frame, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(packReference);
        var entry = pack.Entries[slot];
        var mesh = pack.GetMesh(slot) ??
                   throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                       $"models.huge slot {slot} is empty."));
        var source = new ShadowkeyMeshDocumentSource(ShadowkeyPackBackend.EntryName(slot, entry.FileName),
            SlotIdentity(slot, skin, frame), null, packReference.SourceId, packReference, entry.Offset, string.Empty);
        return ShadowkeyMeshDocumentBuilder.Build(mesh, pack.GetEntryBytes(slot).Span,
            ShadowkeyMeshDocumentShape.Placement, source, ModelNativeDetail.Metadata, skin, frame, cancellationToken);
    }
}
