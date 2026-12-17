using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

/// <summary>
///     Meaning of the high CELL DATA flag bits. TES3/Oblivion/FNV use bit 7 for
///     "behaves like exterior", Fallout 3 uses bit 6, and Creation-era games instead
///     use bit 7 for "show sky" plus bit 8 for the independent "use sky lighting" option.
/// </summary>
public enum CellDataFlagSemantics : byte
{
    /// <summary>
    ///     Source game was unavailable. Preserve the historical/classic bit-7 interpretation so
    ///     hand-built records and partial dump recoveries do not silently change behavior.
    /// </summary>
    Unknown = 0,

    /// <summary>TES3/Oblivion/Fallout: New Vegas flags, with Behave Like Exterior at bit 7.</summary>
    ClassicBit7 = 1,

    /// <summary>Fallout 3 flags, with Behave Like Exterior at bit 6.</summary>
    Fallout3 = 2,

    /// <summary>Skyrim and later Creation-engine flags.</summary>
    Creation = 3
}

/// <summary>
///     Parsed Cell record with placed objects.
///     Aggregates data from CELL main record header and associated REFR/ACHR/ACRE records.
/// </summary>
public record CellRecord : IReflectedEsmModel
{
    /// <summary>FormID of the CELL record.</summary>
    public uint FormId { get; init; }

    /// <summary>Editor ID.</summary>
    public string? EditorId { get; init; }

    /// <summary>Display name.</summary>
    public string? FullName { get; init; }

    /// <summary>TES3 RGNN editor ID, also authored on interiors that behave like exteriors.</summary>
    public string? Tes3WeatherRegion { get; init; }

    /// <summary>Cell X coordinate in the grid (from XCLC, null for interior cells).</summary>
    public int? GridX { get; init; }

    /// <summary>Cell Y coordinate in the grid (from XCLC, null for interior cells).</summary>
    public int? GridY { get; init; }

    /// <summary>Parent worldspace FormID (null for interior cells).</summary>
    public uint? WorldspaceFormId { get; init; }

    /// <summary>
    ///     Exterior cell edge length in world units, when it differs from the engine default
    ///     (<c>TerrainConstants.LandCellWorldSize</c> = 4096, used by FO3/FNV/Oblivion/Skyrim).
    ///     Morrowind exterior cells are 8192. 0 means "use the default" — the terrain builder reads
    ///     this to place + space the heightmap so it aligns with the cell's absolute-coordinate objects.
    /// </summary>
    public float CellWorldSize { get; init; }

    /// <summary>Diagnostic source for the current worldspace assignment.</summary>
    public string? WorldspaceAssignmentSource { get; init; }

    /// <summary>
    ///     Candidate worldspaces considered during fallback inference. Multiple entries
    ///     mean bounds alone were ambiguous and a stronger signal was needed.
    /// </summary>
    public IReadOnlyList<uint> CandidateWorldspaceFormIds { get; init; } = [];

    /// <summary>
    ///     Cell flags from the DATA subrecord. This is intentionally 32-bit: Skyrim/FO4 use a
    ///     16-bit value and Fallout 76 can carry either 16 or 32 bits, while the classic games use
    ///     only the low byte.
    /// </summary>
    public uint Flags { get; init; }

    /// <summary>The game-family interpretation to apply to <see cref="Flags" />.</summary>
    public CellDataFlagSemantics DataFlagSemantics { get; init; }

    /// <summary>Whether this is an interior cell.</summary>
    public bool IsInterior => (Flags & 0x01) != 0;

    /// <summary>
    ///     Whether a classic-family interior uses exterior sky/weather semantics (DATA bit 7).
    ///     Unknown sources retain this historical interpretation for compatibility; Creation-family
    ///     records never report this from their unrelated Show Sky bit.
    /// </summary>
    public bool BehavesLikeExterior =>
        IsInterior &&
        DataFlagSemantics switch
        {
            CellDataFlagSemantics.Creation => false,
            CellDataFlagSemantics.Fallout3 => (Flags & 0x40u) != 0,
            // Unknown retains the historical bit-7 behavior for compatibility with synthetic records
            // and partial recoveries whose source game could not be classified.
            _ => (Flags & 0x80u) != 0
        };

    /// <summary>Whether a Creation-family interior exposes the sky (DATA bit 7).</summary>
    public bool ShowsSky =>
        IsInterior &&
        DataFlagSemantics == CellDataFlagSemantics.Creation &&
        (Flags & 0x80u) != 0;

    /// <summary>Whether a Creation-family interior requests sky lighting (DATA bit 8).</summary>
    public bool UsesSkyLighting =>
        IsInterior &&
        DataFlagSemantics == CellDataFlagSemantics.Creation &&
        (Flags & 0x100u) != 0;

    /// <summary>
    ///     Whether this cell has water: the DATA bit as stored. For an exterior cell of Fallout 3, New Vegas, Skyrim
    ///     and Oblivion the engine forces the bit on at CELL Load and keeps water by the land minimum
    ///     (<c>EngineCellWater</c>), so the stored bit decides nothing there.
    /// </summary>
    public bool HasWater => (Flags & 0x02) != 0;

    /// <summary>
    ///     Per-cell water height from XCLW. On an exterior CELL, the canonical sentinel means no
    ///     explicit per-cell override, so resolution uses the WRLD default; interiors have no WRLD fallback.
    /// </summary>
    public float? WaterHeight { get; init; }

    /// <summary>
    ///     XCLW's float exactly as the record stores it, before <c>WorldHeightNormalizer</c> folds a value outside
    ///     +-100,000 or not finite into the FLT_MAX sentinel <see cref="WaterHeight" /> holds; null without XCLW and
    ///     for cells no CELL record built (runtime-only dump cells, Morrowind). The exterior water rule reads it
    ///     (<c>EngineCellWater.CellHeight</c>: Skyrim rounds a value below 2^31 at load, and holds -FLT_MAX and -2^31
    ///     as -2147483648, which is dry); reports keep <see cref="WaterHeight" />.
    /// </summary>
    public float? StoredWaterHeight { get; init; }

    /// <summary>
    ///     Per-cell water type FormID (XCWT subrecord). When absent or unresolved, exterior cells
    ///     inherit the parent worldspace's NAM2 default water type.
    /// </summary>
    public uint? WaterFormId { get; init; }

    /// <summary>
    ///     Starfield's authored CELL water-type string (XCWM subrecord). This is distinct from
    ///     <see cref="WaterFormId" />: XCWM is not a WATR FormID. An empty string is retained as an
    ///     authored value; <see langword="null" /> means the subrecord was absent.
    /// </summary>
    public string? StarfieldWaterType { get; init; }

    /// <summary>Encounter zone FormID (XEZN subrecord).</summary>
    public uint? EncounterZoneFormId { get; init; }

    /// <summary>Music type FormID (XCMO subrecord).</summary>
    public uint? MusicTypeFormId { get; init; }

    /// <summary>Acoustic space FormID (XCAS subrecord).</summary>
    public uint? AcousticSpaceFormId { get; init; }

    /// <summary>Image space FormID (XCIM subrecord).</summary>
    public uint? ImageSpaceFormId { get; init; }

    /// <summary>
    ///     Classic-family per-cell climate override (XCCM subrecord in Oblivion/FO3/FNV). Skyrim and
    ///     later reuse XCCM for a REGN sky/weather source, so their values are not stored here.
    /// </summary>
    public uint? ClimateFormId { get; init; }

    /// <summary>Lighting template FormID (LTMP subrecord / pLightingTemplate pointer).</summary>
    public uint? LightingTemplateFormId { get; init; }

    /// <summary>Lighting template inheritance flags (LTMP data / iLightingTemplateInheritanceFlags).</summary>
    public uint? LightingTemplateInheritanceFlags { get; init; }

    /// <summary>Direct cell lighting fields from XCLL. Used when a new DMP-only cell has no master CELL to inherit.</summary>
    public IReadOnlyDictionary<string, object?>? LightingData { get; init; }

    /// <summary>
    ///     CELL XCLR candidate-region FormIDs. The historical property name predates broader
    ///     REGN support; entries can supply weather, sounds, objects, grass, or radiation and do
    ///     not prove that the entire cell lies inside the region polygon.
    /// </summary>
    public IReadOnlyList<uint> RadiationRegionFormIds { get; init; } = [];

    /// <summary>
    ///     Nonbreaking semantic alias for <see cref="RadiationRegionFormIds" />. Consumers must
    ///     still test the camera/object position against the referenced REGN RPLI/RPLD polygons.
    /// </summary>
    public IReadOnlyList<uint> RegionFormIds => RadiationRegionFormIds;

    /// <summary>Placed objects in this cell (REFR, ACHR, ACRE records).</summary>
    public List<PlacedReference> PlacedObjects { get; init; } = [];

    /// <summary>
    ///     Mines, projectiles and hazards that a plugin places in this cell, each with its own record type
    ///     (<see cref="PlacedRecordTypes.IsHazard" />), kept apart from the ordinary references. The 3D map draws them
    ///     with the rest. One that the world's persistent cell holds stays there. A memory dump's cells list their mines among
    ///     <see cref="PlacedObjects" />.
    /// </summary>
    public List<PlacedReference> PlacedHazards { get; init; } = [];

    /// <summary>The placed objects and then the mines, projectiles and hazards.</summary>
    internal IEnumerable<PlacedReference> AllPlacements()
    {
        return PlacedHazards.Count == 0 ? PlacedObjects : PlacedObjects.Concat(PlacedHazards);
    }

    /// <summary>FormIDs of cells reachable via doors in this cell.</summary>
    public List<uint> LinkedCellFormIds { get; init; } = [];

    /// <summary>
    ///     Fallout 4: the precombined mesh keys of this cell's XCRI, in stored order, each with its flag bits 31 and
    ///     30 as stored (H7, Read in Fallout4.exe 1.10.155). Mesh key k names the precombined model
    ///     <c>PreCombined\{cell:X8}_{k:X8}_OC.NIF</c> (R7). Not a FormID: never remapped. Null when the cell has no
    ///     XCRI, its XCRI was refused, or the game is not Fallout 4.
    /// </summary>
    public uint[]? CombinedMeshKeys { get; init; }

    /// <summary>
    ///     Fallout 4: the placed references this cell's XCRI lists, in stored order (H7). From CELL form version 0x72
    ///     XCRI stores (reference, mesh key) pairs, below it references alone. The engine gives a listed reference no
    ///     3D of its own unless it is an actor or its base is an inventory item (H1, H2); BMT hides it only where it
    ///     can draw the precombined art (R6b). Stored file-local, so a Load Order rebase maps each element as it
    ///     maps the cell's REFR FormIDs (registered in <c>EsmFormIdPropertyRegistry</c>; the mapping Inferred).
    ///     Null when <see cref="CombinedMeshKeys" /> is null.
    /// </summary>
    public uint[]? CombinedReferenceFormIds { get; init; }

    /// <summary>
    ///     Fallout 4: the mesh key paired with each entry of <see cref="CombinedReferenceFormIds" /> (same length and
    ///     order; 0 for every reference below CELL form version 0x72, H7). Not a FormID: never remapped. Null when
    ///     <see cref="CombinedMeshKeys" /> is null.
    /// </summary>
    public uint[]? CombinedReferenceMeshKeys { get; init; }

    /// <summary>
    ///     Fallout 4: the file name of the plugin that defines this cell (R7), resolved at parse from the cell's
    ///     FormID file index in the file that holds the parsed CELL record: that file's master at that index, else
    ///     the file itself. A cell defined by Fallout4.esm has its precombined meshes in <c>PreCombined\</c>, any
    ///     other in <c>PreCombined\{plugin}\</c>. Captured at parse, so a rebased or merged cell keeps it. Null when
    ///     the cell has no combined references or the source is not a plugin.
    /// </summary>
    public string? CombinedObjectDefiningPlugin { get; init; }

    /// <summary>
    ///     Associated LAND record heightmap (if found). Settable so the BTD terrain injector can
    ///     attach decoded heights post-parse — Fallout 76 stores heights in external .btd files rather
    ///     than in-record VHGT, and Starfield has no LAND record at all. See
    ///     <see cref="BethesdaMultitool.Core.Formats.Esm.Land.BtdTerrainInjector" />.
    ///     In a child worldspace this can be the terrain the cell holds from another worldspace's cell (Fallout 3,
    ///     New Vegas and Skyrim WRLD PNAM bit 0, or the TES4-era WNAM rule): the object's
    ///     <c>SourceParentCellFormId</c> names that cell, and <see cref="OwnLandHeightmap" /> keeps this cell's own,
    ///     if it has one. It can also be TESObjectLAND::CreateLandscape's flat grid, which no record stores, with no
    ///     provenance stamp: under PNAM bit 0 where the source worldspace has no LAND heights at the grid
    ///     (<see cref="LandHeightmapOrigin.EngineDefaultRemapped" />), and in Fallout 3, New Vegas, Skyrim and Oblivion
    ///     worldspaces that do not remap their LAND where the cell has no LAND record
    ///     (<see cref="LandHeightmapOrigin.EngineDefaultNoLand" />) or its LAND has no VHGT
    ///     (<see cref="LandHeightmapOrigin.EngineDefaultNoHeights" />); <see cref="LandHeightmap.Origin" /> says which.
    ///     <see cref="HiddenLandQuadrants" /> says which part of it the engine draws.
    /// </summary>
    public LandHeightmap? Heightmap { get; set; }

    /// <summary>
    ///     True when a LAND record belongs to this cell, with or without VHGT or visual subrecords. The parse sets it from
    ///     every LAND header the file's group structure parents to the cell (<c>EsmRecordScanResult.LandToCellMap</c>: a
    ///     LAND holding only DATA reaches no terrain field) and from any terrain attached, Oblivion's pre-release relic
    ///     LANDs excepted; the load-order view sets it from every winning LAND identity. Settable, as
    ///     <see cref="Heightmap" /> is, for the in-place attach. A gridded cell without one draws CreateLandscape's flat
    ///     grid in game where its worldspace does not remap its LAND.
    /// </summary>
    public bool HasLandRecord { get; set; }

    /// <summary>
    ///     VHGT parsed directly from an authored/captured LAND record before runtime terrain
    ///     enrichment replaces <see cref="Heightmap" /> with an ExactHeights mesh projection.
    ///     Conversion planning uses this provenance-preserving copy before considering a
    ///     runtime mesh fallback.
    /// </summary>
    public LandHeightmap? CapturedLandHeightmap { get; set; }

    /// <summary>
    ///     Associated LAND visual subrecords (VCLR/VTEX/BTXT/ATXT/VTXT), if found. In a child worldspace this can be
    ///     the visual data the cell holds from another worldspace's cell (Fallout 3, New Vegas and Skyrim WRLD PNAM
    ///     bit 0, or the TES4-era WNAM rule): the object's <c>SourceParentCellFormId</c> names that cell, and
    ///     <see cref="OwnLandVisualData" /> keeps this cell's own, if it has one. Under PNAM bit 0 it is null where
    ///     that worldspace's same-grid LAND carries none or there is no LAND there.
    /// </summary>
    // Settable (like Heightmap) so the Fallout 76 terrain injector can attach BTD-derived land-texture
    // data to an already-parsed exterior cell (FO76 keeps terrain in an external .btd, not the CELL).
    public LandVisualData? LandVisualData { get; set; }

    /// <summary>
    ///     The cell's OWN LAND heights while <see cref="Heightmap" /> holds what another worldspace's LAND gives it.
    ///     Set only by the Fallout 3, New Vegas and Skyrim WRLD PNAM bit 0 rule
    ///     (<c>CellLinkageHandler.InheritTerrainFromParentWorldspaces</c>): every exterior cell of a child worldspace
    ///     whose PNAM sets bit 0 (PU_LAND, "Use Land Data") loads its source worldspace's same-grid LAND, its own
    ///     record's terrain unread by the engine. Kept so the source values stay reachable; null when the cell holds
    ///     its own LAND or its own LAND has no heights.
    /// </summary>
    public LandHeightmap? OwnLandHeightmap { get; set; }

    /// <summary>
    ///     The cell's OWN LAND visual data while <see cref="CellRecord.LandVisualData" /> holds another worldspace's,
    ///     as for <see cref="OwnLandHeightmap" />; null when the cell holds its own LAND or its own LAND carries none.
    /// </summary>
    public LandVisualData? OwnLandVisualData { get; set; }

    /// <summary>
    ///     XCLC byte 8 as stored, the land-hide flags: bit q hides quadrant q of the cell's LAND (0 south-west,
    ///     1 south-east, 2 north-west, 3 north-east; bits 4 to 7 are unused). TESObjectCELL::GetHideLand tests it
    ///     (New Vegas 0x823821D0, Fallout 3 0x00744E80, Skyrim 0x005135C0). Null when the XCLC has no byte 8, as with
    ///     the 8-byte XCLC most Fallout 3 cells store, which leaves the engine's copy 0.
    /// </summary>
    public byte? LandHideFlags { get; init; }

    /// <summary>
    ///     The quadrants of this cell's terrain the engine does not draw, bit q for quadrant q as in
    ///     <see cref="LandHideFlags" />; 0 draws all of it. Set for Fallout 3, New Vegas, Skyrim and Oblivion by
    ///     <c>CellLinkageHandler.InheritTerrainFromParentWorldspaces</c> from TESObjectLAND::Attach3D's cull.
    ///     Fallout 3, New Vegas and Skyrim: all four when the cell's worldspace remaps its LAND (WRLD PNAM bit 0) and
    ///     the cell holds no reference, unless in Skyrim its water is kept
    ///     (<see cref="LandShownAfterLoadingScreen" />), each quadrant whose <see cref="LandHideFlags" /> bit is set,
    ///     and in Skyrim all four when the cell's worldspace sets WRLD DATA 0x10. Oblivion: all four when the cell's
    ///     worldspace's WNAM resolves and the cell holds no reference or its CELL DATA has 0x08, else none (Oblivion
    ///     1.2.0416 culls the four together and stores no hide bits). 0 for every other game. A draw rule only:
    ///     <see cref="Heightmap" /> and <see cref="CellRecord.LandVisualData" /> keep the terrain the engine loads and
    ///     builds collision from before the cull, and the 3D view, its picking and the 2D map leave the hidden
    ///     quadrants out. The cell's water is not hidden with them: the engine decides it per cell over the whole LAND
    ///     (<c>EngineCellWater</c>), and the 2D map draws a kept cell's water over its hidden quadrants.
    /// </summary>
    public byte HiddenLandQuadrants { get; set; }

    /// <summary>
    ///     Skyrim: true when this remapped cell's empty reference list would hide its land at an attach made while
    ///     the player walks, but its water is kept, so it is drawn as after a loading-screen arrival (a door, fast
    ///     travel, a save load), the state BMT draws at the owner's request. Read and Emulated in TESV.exe 2013-07-17
    ///     (the TESV.map build): under the loading menu LoadVertices does not attach the land, the auto-water
    ///     reference joins the cell's list, and AttachAllLand3D then makes the land's first Attach3D, whose cull finds
    ///     the list non-empty (docs/formats/exterior-cell-water-20261027.md section 7). A cell that streams in while
    ///     walking stays hidden in the game until the next loading-screen arrival; BMT draws it too.
    ///     <see cref="HiddenLandQuadrants" /> then holds XCLC byte 8's bits only. False for a cell holding
    ///     CreateLandscape's stand-in outside a complete load order. Set by <c>CellLinkageHandler</c> with the mask;
    ///     false everywhere else.
    /// </summary>
    public bool LandShownAfterLoadingScreen { get; set; }

    /// <summary>Runtime terrain mesh extracted from LoadedLandData heap pointers (if available).</summary>
    // Settable like its terrain siblings above, so AttachTerrainData can assign in place
    // instead of cloning every gridded cell (and forking the aliased worldspace cell lists).
    public RuntimeTerrainMesh? RuntimeTerrainMesh { get; set; }

    /// <summary>
    ///     True when this cell contains persistent references whose world positions may be
    ///     far from the cell's own grid coordinates.  The worldspace persistent cell typically
    ///     has grid (0,0) but holds objects scattered across the entire map.  Rendering code
    ///     must not cull this cell by grid bounds — it should use per-object IsPointInView instead.
    /// </summary>
    public bool HasPersistentObjects { get; init; }

    /// <summary>True for synthetic cells created to hold orphan references in DMP mode.</summary>
    public bool IsVirtual { get; init; }

    /// <summary>
    ///     True when this CellRecord represents the worldspace's persistent cell container
    ///     (the logical owner of refs flagged with the persistent flag 0x0400). Persistent
    ///     cells have no grid coordinate of their own — refs they own are redistributed to
    ///     real exterior tiles by world position. Renderers must not draw this cell at any
    ///     grid tile, and reports should label it "Persistent" instead of "[gx,gy]".
    /// </summary>
    public bool IsPersistentCell { get; init; }

    /// <summary>
    ///     True when this is a synthetic catch-all bucket for orphan refs whose owning
    ///     cell could not be resolved (no parent cell pointer and no plausible grid match
    ///     against any worldspace's known bounds). GridX/GridY are null. Renderers should
    ///     surface these in a side panel rather than placing them on a tile.
    /// </summary>
    public bool IsUnresolvedBucket { get; init; }

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }
}
