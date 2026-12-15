using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.Formats.Esm.Plugin.Writers.Encoders.World;

/// <summary>
///     Encodes a new <see cref="CellRecord" /> as PC-format CELL subrecord bytes — used for
///     DMP cells that don't exist in the master ESM. Supports both interior cells and
///     exterior cells (with synthetic XCLC).
///     Subrecords emitted in fopdoc-canonical CELL order:
///     EDID, FULL?, DATA, XCLC?, LTMP?, LNAM?, XCLW?, XCLR?, XCLL?, XEZN?, XCAS?, XCMO?, XCIM?.
///     For interior cells, bit 0 of DATA is set and XCLC is omitted.
///     For exterior cells, bit 0 of DATA is cleared and XCLC carries the grid coords.
/// </summary>
public sealed class CellEncoder : IRecordEncoder
{
    private static readonly Dictionary<string, Func<CellRecord, object?>> XclcExtractors = new(StringComparer.Ordinal)
    {
        ["X"] = m => m.GridX ?? 0,
        ["Y"] = m => m.GridY ?? 0,
        // XCLC byte 8, the land-hide flags, as the CELL record stored them. Record data, not the derived
        // HiddenLandQuadrants draw rule; unknown (null) zero-fills as before.
        ["LandFlags"] = m => m.LandHideFlags
    };

    /// <summary>The bit the running game sets in a cell's flags once its LAND is loaded. No plugin stores it.</summary>
    private const int LandLoadedFlag = 0x10;

    public string RecordType => "CELL";
    public Type ModelType => typeof(CellRecord);

    /// <summary>Produces override subrecords for an existing CELL (a cell) from its runtime-mutable fields.</summary>
    public EncodedRecord Encode(object model)
    {
        var cell = (CellRecord)model;
        var subs = new List<EncodedSubrecord>();
        var warnings = new List<string>();

        // Interior cells need an EDID for editor/script navigation; exterior cells are
        // identified by XCLC grid coords and legitimately have no EDID, so the missing-EDID
        // warning would be pure noise on exteriors.
        if (string.IsNullOrEmpty(cell.EditorId) && cell.IsInterior)
        {
            warnings.Add($"New interior CELL 0x{cell.FormId:X8} has no EditorId — emitting empty EDID.");
        }

        // EDID — emit only when we have a non-empty value. Worldspace persistent cells
        // (block -1, sub-block -1 of each worldspace) legitimately have no EDID in master.
        // Appending an empty EDID subrecord to a master cell that has none confuses the
        // engine's special-case handling of the persistent cell and crashes havok during
        // cell-attach across every modified worldspace. When EditorId is null/empty, the
        // merge engine retains master's "no EDID" shape. When EditorId is set, our value
        // overrides master's first EDID slot.
        if (!string.IsNullOrEmpty(cell.EditorId))
        {
            subs.Add(EncodeStringSubrecord("EDID", cell.EditorId));
        }

        if (!string.IsNullOrEmpty(cell.FullName))
        {
            subs.Add(EncodeStringSubrecord("FULL", cell.FullName));
        }

        // DATA — 1 byte cell flags. Bit 0 = interior; clear it for exterior.
        // The model's IsInterior is computed from Flags bit 0 already, but we sanitize:
        // if cell.IsInterior, force bit 0 on; else force it off.
        // This legacy conversion encoder currently emits the classic one-byte DATA shape. The
        // semantic model retains wider Creation flags for rendering/parsing, but this writer's
        // existing target format remains U8 until modern plugin emission is implemented.
        var rawFlags = (byte)cell.Flags;
        var emitWater = ShouldEmitCellWater(cell, warnings);
        // An exterior cell's water bit in memory is the result of the game's land test, which a load repeats; every
        // exterior cell of the masters stores the bit (30,109 of FalloutNV.esm).
        var dataFlags = cell.IsInterior
            ? (byte)(rawFlags | 0x01)
            : (byte)((rawFlags & ~(0x01 | LandLoadedFlag)) | 0x02);

        subs.Add(new EncodedSubrecord("DATA", [dataFlags]));

        // XCLC, exterior cells only. 12 bytes: int32 X, int32 Y, u8 LandFlags (the cell's LandHideFlags), 3 unused.
        if (!cell.IsInterior)
        {
            if (!cell.GridX.HasValue || !cell.GridY.HasValue)
            {
                warnings.Add(
                    $"Exterior CELL 0x{cell.FormId:X8} has no grid coords — emitting XCLC at (0,0).");
            }

            subs.Add(SchemaModelSerializer.SerializeSubrecord("XCLC", "", 12, cell, XclcExtractors));
        }

        var embedsLightingInheritance = cell.LightingData?.ContainsKey("Inherits") == true;

        // LTMP / LNAM — lighting template and inheritance flags. LNAM (inheritance flags) is
        // only meaningful paired with LTMP; FNVEdit flags lone LNAM as "unexpected (or out of
        // order)". Without an explicit LTMP, the cell inherits the worldspace default — that's
        // the safe behavior, so we drop a stray LNAM rather than synthesize a zero LTMP. Skyrim's
        // 92-byte XCLL embeds this word, so emitting LNAM as well would fabricate a second source.
        if (cell.LightingTemplateFormId.HasValue)
        {
            subs.Add(EncodeFormIdSubrecord("LTMP", cell.LightingTemplateFormId.Value));

            if (cell.LightingTemplateInheritanceFlags.HasValue && !embedsLightingInheritance)
            {
                var lnam = new byte[4];
                SubrecordEncoder.WriteUInt32(lnam, 0, cell.LightingTemplateInheritanceFlags.Value);
                subs.Add(new EncodedSubrecord("LNAM", lnam));
            }
        }

        if (emitWater)
        {
            var xclw = new byte[4];
            SubrecordEncoder.WriteFloat(xclw, 0, cell.WaterHeight.GetValueOrDefault());
            subs.Add(new EncodedSubrecord("XCLW", xclw));
        }

        // XCLR — coarse candidate-region REGN FormIDs (weather/sound/object/radiation data).
        // Emit when the cell captured at least one region; dropping the array would remove all
        // of those authored per-area behaviors from the override.
        if (cell.RadiationRegionFormIds.Count > 0)
        {
            var xclr = new byte[cell.RadiationRegionFormIds.Count * 4];
            for (var i = 0; i < cell.RadiationRegionFormIds.Count; i++)
            {
                SubrecordEncoder.WriteFormId(xclr, i * 4, cell.RadiationRegionFormIds[i]);
            }

            subs.Add(new EncodedSubrecord("XCLR", xclr));
        }

        // XCLL — direct cell lighting. Existing master cells inherit their original XCLL
        // because PluginConversionPipeline emits the master CELL anchor verbatim; this matters for
        // new DMP-only cells where no master CELL exists to supply ambient/fog lighting.
        if (cell.LightingData is not null)
        {
            // Pick the layout the parsed dictionary actually carries: TES4 is 36 bytes, FO3/FNV
            // is 40, and Skyrim's reviewed shape is 92 with an embedded Inherits word. Using the
            // 40-byte schema for Skyrim would silently discard its directional ambient/far-fog
            // fields and inheritance mask on a typed round trip.
            int xcllLength;
            if (embedsLightingInheritance)
            {
                xcllLength = 92;
            }
            else
            {
                xcllLength = cell.LightingData.ContainsKey("FogPow") ? 40 : 36;
            }

            var schema = SubrecordSchemaRegistry.GetSchema("XCLL", "CELL", xcllLength);
            if (schema is not null)
            {
                subs.Add(new EncodedSubrecord("XCLL",
                    SchemaDictionarySerializer.Serialize(schema, cell.LightingData)));
            }
            else
            {
                warnings.Add($"CELL 0x{cell.FormId:X8} has XCLL lighting data but no schema was registered.");
            }
        }

        if (cell.EncounterZoneFormId.HasValue)
        {
            subs.Add(EncodeFormIdSubrecord("XEZN", cell.EncounterZoneFormId.Value));
        }

        if (cell.AcousticSpaceFormId.HasValue)
        {
            subs.Add(EncodeFormIdSubrecord("XCAS", cell.AcousticSpaceFormId.Value));
        }

        if (cell.MusicTypeFormId.HasValue)
        {
            subs.Add(EncodeFormIdSubrecord("XCMO", cell.MusicTypeFormId.Value));
        }

        if (cell.ImageSpaceFormId.HasValue)
        {
            subs.Add(EncodeFormIdSubrecord("XCIM", cell.ImageSpaceFormId.Value));
        }

        return new EncodedRecord
        {
            Subrecords = subs,
            Warnings = warnings
        };
    }

    private static bool ShouldEmitCellWater(CellRecord cell, List<string> warnings)
    {
        // The level is the plugin's, in a New Vegas memory dump too (measured over 32 dumps): neither its height nor
        // the land under it says otherwise. 155 of the 437 levels of FalloutNV.esm's exterior cells lie more than 256
        // above the top of their land, the deep parts of its lakes.
        if (cell.WaterHeight is not { } level || !WorldHeightNormalizer.IsReportableHeight(level))
        {
            return false;
        }

        // XCLW is only meaningful for cells marked as water-bearing: the retail masters also keep a level in a few
        // interiors whose flag is clear, and those are dry.
        if (cell.IsInterior && !cell.HasWater)
        {
            warnings.Add(
                $"CELL 0x{cell.FormId:X8} XCLW {level:F1} ignored because DATA has no water flag.");
            return false;
        }

        return true;
    }

    private static EncodedSubrecord EncodeStringSubrecord(string signature, string value)
    {
        var byteCount = Encoding.Latin1.GetByteCount(value);
        var buffer = new byte[byteCount + 1];
        Encoding.Latin1.GetBytes(value, buffer);
        // Final byte already 0 (null terminator).
        return new EncodedSubrecord(signature, buffer);
    }

    private static EncodedSubrecord EncodeFormIdSubrecord(string signature, uint formId)
    {
        var bytes = new byte[4];
        SubrecordEncoder.WriteFormId(bytes, 0, formId);
        return new EncodedSubrecord(signature, bytes);
    }
}
