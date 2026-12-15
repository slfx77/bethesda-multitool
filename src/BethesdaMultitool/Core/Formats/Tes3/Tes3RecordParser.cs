using System.Buffers;
using System.Collections.Frozen;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Builds a <see cref="RecordCollection" /> from a scanned Morrowind (TES3) plugin. Because TES3
///     record/subrecord layouts share nothing with TES4+, the TES4 typed handlers can't run on this
///     data; records are parsed here. Most become a <see cref="GenericEsmRecord" /> whose
///     <see cref="GenericEsmRecord.Fields" /> carry decoded, typed subrecord values
///     (<see cref="Tes3SubrecordDecoder" />); CELLs become typed <see cref="CellRecord" />s with
///     resolved <see cref="PlacedReference" />s, and a synthetic exterior <see cref="WorldspaceRecord" />
///     groups them — so the world browser and 3D viewer get the typed structures they key off.
/// </summary>
internal sealed class Tes3RecordParser(RecordParserContext context)
{
    private const float MorrowindCellWorldSize = 8192f;

    /// <summary>The exterior sea's world Z: Morrowind.exe 0x51ba20 writes -1.0f (0xbf800000) at 0x51ba5d.</summary>
    internal const float MorrowindExteriorSeaHeight = -1f;

    /// <summary>
    ///     The record types a cell can place. A reference names its base by id alone, and a record of another type can
    ///     hold the same id: a script, and in Morrowind.esm the dialogue topics of 229 placed creatures, people and
    ///     weapons ("mudcrab"). Every reference of the Morrowind masters finds its base among these types.
    /// </summary>
    private static readonly FrozenSet<string> PlacedRecordTypes = FrozenSet.Create(StringComparer.Ordinal,
        "ACTI", "ALCH", "APPA", "ARMO", "BOOK", "CLOT", "CONT", "CREA", "DOOR", "INGR", "LEVC", "LIGH", "LOCK",
        "MISC", "NPC_", "PROB", "REPA", "STAT", "WEAP");

    private readonly RecordParserContext _context = context;
    private readonly List<Tes3DialogueExtractor.Tes3InfoDraft> _infoDrafts = [];

    // Typed dialogue, built positionally (an INFO belongs to the most recent DIAL in file order) so the
    // Dialogue tab works for Morrowind. INFO speakers are editor-id strings resolved to synthetic FormIDs
    // after the whole-file id index is built.
    private readonly List<DialogTopicRecord> _topics = [];

    public RecordCollection ParseAll()
    {
        var reader = new Tes3DefinitionReader(_context, includeDisplayFields: true);
        var generic = new List<GenericEsmRecord>(_context.ScanResult.MainRecords.Count);
        var cellDrafts = new List<Tes3CellDraft>();
        var landDrafts = new List<Tes3LandDraft>();
        var landTextures = new List<LandscapeTextureRecord>();
        var textureSets = new List<TextureSetRecord>();
        var ltexIndexToFormId = new Dictionary<int, uint>();
        var formIdToEditorId = new Dictionary<uint, string>();
        var formIdToDisplayName = new Dictionary<uint, string>();

        // editor-id → base-record info, for resolving the string-keyed cell references. Morrowind
        // ids are case-insensitive.
        var idToFormId = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        var idToModel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var idToType = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var idToScale = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        // The same ids by record type, so a dialogue speaker resolves in NPC_ / CREA and never to a topic of the
        // same name (Tes3DialogueExtractor.ToRecord). idToFormId keeps feeding the cell references unchanged.
        var idsByType = new Dictionary<string, Dictionary<string, uint>>(StringComparer.Ordinal);
        var maxFormId = 0u;

        // Positional DIAL→INFO linkage: an INFO belongs to the most recent DIAL in file order.
        uint? currentTopicFormId = null;
        ushort currentInfoIndex = 0;

        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            // Pass 1: decode every record; CELLs/LAND are drafted (references + terrain resolved in
            // pass 2 once the whole-file editor-id + land-texture indexes exist).
            foreach (var record in _context.ScanResult.MainRecords)
            {
                maxFormId = Math.Max(maxFormId, record.FormId);

                if (record.RecordType == "CELL")
                {
                    var read = _context.ReadRecordData(record, buffer);
                    if (read != null)
                    {
                        cellDrafts.Add(Tes3CellParser.Parse(read.Value.Data, read.Value.Size, record.FormId,
                            record.Offset));
                    }

                    continue;
                }

                if (record.RecordType == "LAND")
                {
                    var read = _context.ReadRecordData(record, buffer);
                    if (read != null && Tes3LandParser.Parse(read.Value.Data, read.Value.Size) is { } land)
                    {
                        landDrafts.Add(land);
                    }

                    continue;
                }

                if (record.RecordType == "LTEX")
                {
                    var read = _context.ReadRecordData(record, buffer);
                    if (read != null)
                    {
                        AddLandTexture(read.Value.Data, read.Value.Size, record.Flags, landTextures, textureSets,
                            ltexIndexToFormId);
                    }

                    continue;
                }

                var (parsed, subs) = reader.Read(record, buffer);
                generic.Add(parsed);

                if (!string.IsNullOrEmpty(parsed.EditorId))
                {
                    formIdToEditorId[parsed.FormId] = parsed.EditorId;

                    // Only what a cell can place enters the id-only maps that resolve a placed reference's base,
                    // type and model (BuildCells): a topic or a script named like an object, in this plugin or in
                    // its master, would otherwise capture that object's references.
                    var resolvesPlacements = PlacedRecordTypes.Contains(parsed.RecordType);
                    if (resolvesPlacements)
                    {
                        idToFormId[parsed.EditorId] = parsed.FormId;
                        idToType[parsed.EditorId] = parsed.RecordType;
                        if (parsed.Tes3?.Actor?.Scale is { } ownScale)
                        {
                            idToScale[parsed.EditorId] = ownScale;
                        }
                    }

                    if (!idsByType.TryGetValue(parsed.RecordType, out var byId))
                    {
                        byId = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
                        idsByType.Add(parsed.RecordType, byId);
                    }

                    byId[parsed.EditorId] = parsed.FormId;
                    if (resolvesPlacements && !string.IsNullOrEmpty(parsed.ModelPath))
                    {
                        idToModel[parsed.EditorId] = parsed.ModelPath!;
                    }
                }

                if (!string.IsNullOrEmpty(parsed.FullName))
                {
                    formIdToDisplayName[parsed.FormId] = parsed.FullName!;
                }

                // Dialogue: a DIAL opens a topic; the INFOs that follow it (until the next DIAL) are its
                // responses. Speakers (ONAM/FNAM/RNAM strings) are resolved after the loop, once every
                // record's editor-id → synthetic-FormID mapping exists.
                switch (record.RecordType)
                {
                    case "DIAL":
                        currentTopicFormId = record.FormId;
                        currentInfoIndex = 0;
                        _topics.Add(Tes3DialogueExtractor.BuildTopic(record.FormId, parsed.EditorId, subs));
                        break;
                    case "INFO":
                        _infoDrafts.Add(Tes3DialogueExtractor.BuildInfoDraft(
                            record.FormId, currentTopicFormId, currentInfoIndex++, subs));
                        break;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        // Resolve INFO speaker editor-id strings to the synthetic FormIDs now that the whole-file id
        // index is complete, then assemble the topic→response tree the reports read, as before. The Dialogue tab
        // and the CLI twins read Tes3DialogueTreeBuilder's view of the collection instead (topics merged by name,
        // INFOs in PNAM order, the synthetic Choice steps), so no synthetic id reaches this tree.
        var dialogues = _infoDrafts.Select(d => Tes3DialogueExtractor.ToRecord(d, idsByType)).ToList();
        var dialogueTree = new DialogueTreeBuilder(_context).BuildDialogueTrees(dialogues, _topics, []);

        // Pass 2: build typed cells (with terrain) + a synthetic exterior worldspace. The worldspace
        // uses a fixed cross-plugin FormID (not maxFormId+1) so every Morrowind plugin's exterior folds
        // into one worldspace at merge time; per-record synthetic IDs are namespaced by load order later
        // (Tes3FormIdScheme.Namespace) so they don't collide across plugins.
        var nextFormId = maxFormId + 1;
        var worldspaceFormId = WorldspaceRecord.Tes3SyntheticExteriorFormId;
        var modelPathIndex = new Dictionary<uint, string>();
        var landByGrid = landDrafts
            .GroupBy(l => (l.GridX, l.GridY))
            .ToDictionary(g => g.Key, g => g.First());
        var cells = BuildCells(cellDrafts, idToFormId, idToModel, idToType, idToScale, worldspaceFormId,
            ref nextFormId, modelPathIndex, landByGrid, ltexIndexToFormId);
        var worldspaces = BuildWorldspaces(cells, worldspaceFormId);
        // Morrowind has no map-marker records: one synthesized marker per named exterior location
        // (Tes3LocationMarkers, which a load-order merge derives again from the merged cells).
        var mapMarkers = Tes3LocationMarkers.Build(cells, ref nextFormId);

        return new RecordCollection
        {
            GenericRecords = generic,
            Cells = cells,
            Worldspaces = worldspaces,
            MapMarkers = mapMarkers,
            LandTextures = landTextures,
            TextureSets = textureSets,
            ModelPathIndex = modelPathIndex,
            DialogTopics = _topics,
            Dialogues = dialogues,
            DialogueTree = dialogueTree,
            FormIdToEditorId = formIdToEditorId,
            FormIdToDisplayName = formIdToDisplayName,
            TotalRecordsProcessed = _context.ScanResult.MainRecords.Count,
            IsTes3 = true,
            Game = _context.Game
            // UnparsedTypeCounts intentionally left empty: every TES3 record is parsed (typed cells/
            // worldspaces + decoded GenericRecords), so nothing should display as "not parsed".
        };
    }

    // Morrowind LTEX: NAME = editor id, INTV = land-texture index (VTEX references index+1),
    // DATA = the texture file name. We model each as a LandscapeTextureRecord whose TextureSetFormId
    // points at a synthetic TextureSetRecord carrying the diffuse path, so the existing land-texture
    // palette (LTEX → TXST → diffuse) resolves it unchanged.
    private static void AddLandTexture(
        byte[] data, int dataSize, uint recordFlags,
        List<LandscapeTextureRecord> landTextures,
        List<TextureSetRecord> textureSets,
        Dictionary<int, uint> ltexIndexToFormId)
    {
        string? editorId = null;
        string? texturePath = null;
        var index = -1;
        var deleted = (recordFlags & Tes3RecordDataReader.DeletedRecordFlag) != 0;

        foreach (var sub in Tes3SubrecordUtils.IterateSubrecords(data, dataSize))
        {
            var span = data.AsSpan(sub.DataOffset, sub.DataLength);
            var c = new Tes3Cursor(span);
            switch (sub.Signature)
            {
                case "NAME":
                    editorId = c.ReadRemainingString();
                    break;
                case "INTV" when span.Length >= 4:
                    index = c.ReadInt32();
                    break;
                case "DELE":
                    deleted = true;
                    break;
                case "DATA":
                    texturePath = c.ReadRemainingString();
                    break;
            }
        }

        // The native LTEX loader sets the same object flag from a DELE subrecord or the record header.
        // A deleted texture at this local index resolves to the default in the LAND blend pass.
        if (deleted && index >= 0)
        {
            ltexIndexToFormId.Remove(index);
        }

        if (index < 0 || string.IsNullOrEmpty(texturePath))
        {
            return;
        }

        var ltexFormId = Tes3FormIdScheme.LtexFormIdBase + (uint)index;
        var txstFormId = Tes3FormIdScheme.LtexTextureSetFormIdBase + (uint)index;
        if (!deleted)
        {
            ltexIndexToFormId[index] = ltexFormId;
        }

        landTextures.Add(new LandscapeTextureRecord
        {
            FormId = ltexFormId,
            EditorId = editorId,
            TextureSetFormId = txstFormId
        });
        textureSets.Add(new TextureSetRecord
        {
            FormId = txstFormId,
            EditorId = editorId,
            DiffuseTexture = texturePath
        });
    }

    private static List<CellRecord> BuildCells(
        List<Tes3CellDraft> drafts,
        Dictionary<string, uint> idToFormId,
        Dictionary<string, string> idToModel,
        Dictionary<string, string> idToType,
        Dictionary<string, float> idToScale,
        uint worldspaceFormId,
        ref uint nextFormId,
        Dictionary<uint, string> modelPathIndex,
        Dictionary<(int, int), Tes3LandDraft> landByGrid,
        Dictionary<int, uint> ltexIndexToFormId)
    {
        // Destination lookup for door teleports (the "Links to" line): TES3 doors name interior
        // targets by cell NAME (DNAM) and imply exterior targets by DODT position — both resolve to
        // the synthetic cell FormIDs assigned at parse, so this pre-pass must cover ALL drafts before
        // any reference resolves (a door can point at a cell parsed later in the file).
        var interiorCellsByName = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        var exteriorCellsByGrid = new Dictionary<(int GridX, int GridY), uint>();
        foreach (var draft in drafts)
        {
            if (draft.IsInterior)
            {
                if (!string.IsNullOrEmpty(draft.Name))
                {
                    interiorCellsByName.TryAdd(draft.Name!, draft.FormId);
                }
            }
            else
            {
                exteriorCellsByGrid.TryAdd((draft.GridX, draft.GridY), draft.FormId);
            }
        }

        var cells = new List<CellRecord>(drafts.Count);
        foreach (var draft in drafts)
        {
            var placed = new List<PlacedReference>(draft.References.Count);
            foreach (var r in draft.References)
            {
                if (string.IsNullOrEmpty(r.BaseId))
                {
                    continue;
                }

                idToFormId.TryGetValue(r.BaseId, out var baseFormId);
                idToModel.TryGetValue(r.BaseId, out var model);
                idToType.TryGetValue(r.BaseId, out var baseType);

                if (baseFormId != 0 && !string.IsNullOrEmpty(model))
                {
                    modelPathIndex[baseFormId] = model;
                }

                placed.Add(new PlacedReference
                {
                    FormId = nextFormId++,
                    BaseFormId = baseFormId,
                    BaseEditorId = r.BaseId,
                    ModelPath = model,
                    RecordType = ReferenceRecordType(baseType),
                    X = r.X,
                    Y = r.Y,
                    Z = r.Z,
                    RotX = r.RotX,
                    RotY = r.RotY,
                    RotZ = r.RotZ,
                    Scale = r.Scale,
                    BaseScale = idToScale.TryGetValue(r.BaseId, out var baseScale) ? baseScale : null,
                    DestinationCellFormId = ResolveTeleportDestination(
                        r, interiorCellsByName, exteriorCellsByGrid),
                    // DODT arrival pose feeds the viewer's door warp (same shape as TES4 XTEL:
                    // destination-cell coords + radian rotations).
                    TeleportPosRot = r.HasTeleportDestination
                        ? new PositionSubrecord(
                            r.DestX, r.DestY, r.DestZ,
                            r.DestRotX, r.DestRotY, r.DestRotZ,
                            0, false)
                        : null
                });
            }

            var interior = draft.IsInterior;

            // Attach terrain to exterior cells from the matching LAND record (by grid coords). The
            // heights are kept at Morrowind's native 65×65 resolution (no downsample) so the 3D viewer
            // renders the terrain as-is; the 2D map downsamples internally in WorldRenderCache.
            LandHeightmap? heightmap = null;
            LandVisualData? visual = null;
            if (!interior && landByGrid.TryGetValue((draft.GridX, draft.GridY), out var land))
            {
                // A LAND whose heights the engine does not read (no VHGT, or DATA bit 0x01 clear) still draws: flat at
                // Z -2048, the template its blocks are reset to (Tes3LandDraft.DrawnHeights).
                heightmap = new LandHeightmap
                {
                    HeightDeltas = [], // unused: ExactHeights drives CalculateHeights()
                    ExactHeights = land.DrawnHeights()
                };

                visual = BuildLandVisualData(land, ltexIndexToFormId);
            }

            cells.Add(new CellRecord
            {
                FormId = draft.FormId,
                EditorId = CellEditorId(draft),
                FullName = interior ? draft.Name : draft.Region,
                Tes3WeatherRegion = draft.Region,
                GridX = interior ? null : draft.GridX,
                GridY = interior ? null : draft.GridY,
                // As the engine's loader leaves them (Tes3CellWater): has-water added to a behave-like-exterior
                // interior, and a water level only on an interior (an exterior's sea is the worldspace's).
                Flags = unchecked((uint)Tes3CellWater.LoadedFlags(draft.Flags)),
                DataFlagSemantics = CellDataFlagSemantics.ClassicBit7,
                WorldspaceFormId = interior ? null : worldspaceFormId,
                CellWorldSize = interior ? 0f : MorrowindCellWorldSize,
                WaterHeight = Tes3CellWater.StoredLevel(draft.Flags, draft.WaterHeight),
                Heightmap = heightmap,
                LandVisualData = visual,
                PlacedObjects = placed,
                Offset = draft.Offset
            });
        }

        return cells;
    }

    /// <summary>
    ///     Resolves a door reference's teleport destination to the target cell's synthetic FormID:
    ///     DNAM names an interior cell (exact NAME match, case-insensitive like the engine's cell
    ///     lookup); otherwise a DODT position implies an exterior cell via the 8192-unit grid. Null
    ///     when the reference isn't a teleport door or the target cell isn't in this file (a plugin
    ///     can door into a master's cell — resolvable only after merge, not per-file).
    /// </summary>
    internal static uint? ResolveTeleportDestination(
        Tes3RefDraft r,
        Dictionary<string, uint> interiorCellsByName,
        Dictionary<(int GridX, int GridY), uint> exteriorCellsByGrid)
    {
        if (r.DestinationCellName is { Length: > 0 } destName &&
            interiorCellsByName.TryGetValue(destName, out var byName))
        {
            return byName;
        }

        if (r.HasTeleportDestination)
        {
            var gridX = (int)MathF.Floor(r.DestX / MorrowindCellWorldSize);
            var gridY = (int)MathF.Floor(r.DestY / MorrowindCellWorldSize);
            if (exteriorCellsByGrid.TryGetValue((gridX, gridY), out var byGrid))
            {
                return byGrid;
            }
        }

        return null;
    }

    // Morrowind's land texturing is a flat 16×16 grid of land-texture indices (no TES4-style alpha
    // blending). Both terrain renderers prefer the resolved 16×16 FormId grid
    // (VtexTextureFormIds). The four per-quadrant dominant Base layers remain a compatibility
    // fallback for callers or records that lack a complete resolved grid.
    // The grid follows LAND DATA's texture flag as Morrowind.exe reads it (0x4cad3b): with the flag it is always
    // 256 entries, all 0 (the default) when the record stores no VTEX (86 LANDs in the Steam masters), and the
    // land's squares still blend toward textured neighbours; without the flag it is null and any VTEX is ignored
    // (none in the masters), since the engine runs no texture pass on that land. A LAND without DATA keeps the
    // VTEX it stores. TextureIndices keeps the stored VTEX either way.
    internal static LandVisualData? BuildLandVisualData(Tes3LandDraft land, Dictionary<int, uint> ltexIndexToFormId)
    {
        // Native 65×65×3 vertex colors (no downsample) so they line up 1:1 with the native heightmap
        // grid the 3D viewer builds; the per-vertex VertexColor read indexes j*65+i.
        var colors = land.VertexColors is { Length: Tes3LandDraft.Size * Tes3LandDraft.Size * 3 } &&
                     land.Reads(Tes3LandDraft.ColorsFlag, stored: true)
            ? land.VertexColors
            : null;
        var layers = new List<LandTextureLayer>(4);
        uint[]? vtexFormIds = null;

        var texturesCount = land.DataFlags is { } dataFlags
            ? (dataFlags & Tes3LandDraft.TexturesFlag) != 0
            : land.TextureIndices is not null;
        if (texturesCount)
        {
            // Resolve the full 16×16 grid to LTEX FormIds (0 = engine-default land texture) for the
            // shared 2D/3D terrain-texture paths.
            vtexFormIds = new uint[Tes3LandDraft.VtexSize * Tes3LandDraft.VtexSize];
            ushort[] vtex = land.TextureIndices is { Length: Tes3LandDraft.VtexSize * Tes3LandDraft.VtexSize } stored
                ? stored
                : [];
            for (var k = 0; k < vtex.Length; k++)
            {
                var v = vtex[k];
                vtexFormIds[k] = v != 0 && ltexIndexToFormId.TryGetValue(v - 1, out var ltexFormId)
                    ? ltexFormId
                    : 0u;
            }

            for (byte quadrant = 0; quadrant < 4; quadrant++)
            {
                var rowStart = (quadrant & 2) != 0 ? 8 : 0; // bits: 2 = north half, 1 = east half
                var colStart = (quadrant & 1) != 0 ? 8 : 0;
                var counts = new Dictionary<uint, int>();
                for (var r = rowStart; r < rowStart + 8; r++)
                {
                    for (var c = colStart; c < colStart + 8; c++)
                    {
                        var formId = vtexFormIds[r * Tes3LandDraft.VtexSize + c];
                        if (formId == 0)
                        {
                            continue; // 0 = engine default land texture
                        }

                        counts[formId] = counts.GetValueOrDefault(formId) + 1;
                    }
                }

                if (counts.Count == 0)
                {
                    continue;
                }

                var dominant = counts.OrderByDescending(kv => kv.Value).First().Key;
                layers.Add(new LandTextureLayer
                {
                    Kind = LandTextureLayerKind.Base,
                    TextureFormId = dominant,
                    Quadrant = quadrant
                });
            }
        }

        // A stored VTEX or VCLR keeps the record's visual data even without its flag, so a plugin's LAND still
        // replaces the master's in a merge (its grid then null: no texture pass, no colours) instead of inheriting them.
        if (colors == null && layers.Count == 0 && vtexFormIds == null && land.TextureIndices == null &&
            land.VertexColors == null)
        {
            return null;
        }

        // These are the plugin's own authored subrecords — stamp them Dmp so a merge treats them as
        // authored data rather than an unstamped (None) source.
        return new LandVisualData
        {
            VertexColors = colors,
            VertexColorsSource = colors is null ? VisualDataSource.None : VisualDataSource.Dmp,
            TextureLayers = layers,
            TextureLayersSource = layers.Count > 0 ? VisualDataSource.Dmp : VisualDataSource.None,
            TextureIndices = land.TextureIndices?.Select(v => (uint)v).ToArray(),
            TextureIndicesSource = land.TextureIndices is null ? VisualDataSource.None : VisualDataSource.Dmp,
            VtexTextureFormIds = vtexFormIds,
            Source = VisualDataSource.Dmp
        };
    }

    internal static List<WorldspaceRecord> BuildWorldspaces(List<CellRecord> cells, uint worldspaceFormId)
    {
        var exterior = cells.Where(c => !c.IsInterior).ToList();
        if (exterior.Count == 0)
        {
            return [];
        }

        return
        [
            new WorldspaceRecord
            {
                FormId = worldspaceFormId,
                EditorId = "Wilderness",
                FullName = "Morrowind (Exterior)",
                // Morrowind (TES3) has no DNAM land/water-height block (a Fallout 3 addition, the
                // HasWorldspaceDefaultWaterHeight capability TES3 lacks), so without a worldspace default every
                // coastal cell falls through to "no water" in WorldRenderCache.ResolveEffectiveWaterHeight and
                // Vvardenfell's ocean renders dry. Morrowind.exe draws the exterior sea at Z -1, not 0: 0x51ba20
                // sets the Water Node's Z to the constant -1.0 and replaces it only while an interior is loaded,
                // so land authored at exactly 0 (the patch by the Seyda Neen lighthouse) stays above the sea
                // (docs/formats/reference/morrowind-engine.md, "Morrowind exterior sea").
                DefaultWaterHeight = MorrowindExteriorSeaHeight,
                Cells = exterior
            }.WithMorrowindExteriorBounds(exterior)
        ];
    }

    // Morrowind references actors (NPC_/CREA) too; map them to ACHR/ACRE so the static-mesh viewer
    // skips them (it only renders REFR), exactly as it does for FNV/Skyrim placed actors.
    private static string ReferenceRecordType(string? baseType)
    {
        return baseType switch
        {
            "NPC_" => "ACHR",
            "CREA" => "ACRE",
            _ => "REFR"
        };
    }

    private static string CellEditorId(Tes3CellDraft draft)
    {
        if (!string.IsNullOrEmpty(draft.Name))
        {
            return draft.Name!;
        }

        return draft.IsInterior
            ? $"Interior 0x{draft.FormId:X8}"
            : $"[{draft.GridX},{draft.GridY}]";
    }
}
