using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     What `show` and the Records panel read for Oblivion's six placeable object types, ACTI, DOOR, FURN, LIGH, STAT
///     and TREE (OB-WORLDOBJ-SHOW, 2026-11-18). An Oblivion load keeps New Vegas's typed handlers for these types
///     (RecordParser's schema bridge overlays Activators, Doors, Furniture, Lights, Statics and Trees, which the world
///     viewer reads), and until then `show` and the panel printed those typed records with New Vegas's rows: a door's
///     FNAM as a bare "Flags: 0x01" in `show` and by New Vegas's names in the panel (bit 0 "Automatic" where Oblivion's
///     bit 0 is Oblivion Gate), no random teleport destinations, a light's Time as "Duration: -1s", furniture marker
///     bits by New Vegas's names, and a tree in `show` with only the first of its SpeedTree seeds (the schema decoder
///     reads one u32 a SNAM subrecord; an Oblivion TREE stores all its seeds in one). The typed records and their
///     handlers are not changed here: this view reads the record's stored subrecords again (<see
///     cref="GenericEsmRecord.ReadSubrecords" />, or a rebased clone's <see cref="GenericEsmRecord.RebasedOrigin" />
///     with its FormID mapping, so that a load order shows the same view with load-order ids), little-endian (both
///     Oblivion masters BMT reads start "TES4"), and names every row as xEdit's
///     Sample/Reference_Code/TES5Edit/Core/wbDefinitionsTES4.pas does (the generator's input for OblivionSchema.g.cs),
///     in the panel's capitalization; flag names are xEdit's own spelling. Nothing here was read from Oblivion.exe:
///     <list type="bullet">
///         <item>
///             The model of all six (wbTexturedModel, wbDefinitionsCommon.pas lines 5753 to 5786, Oblivion arm): MODL
///             "Model" (xEdit's "Model Filename", named as the other Oblivion views name it), MODB "Bound Radius" (a
///             float; OblivionSchema.g.cs keeps it as a byte array named "Model Info") and MODT "Textures", an array of
///             24-byte texture hash entries (wbModelInfo, lines 5529 to 5550), shown as its number of entries. TREE
///             names the group "SPT File".
///         </item>
///         <item>
///             ACTI (wbDefinitionsTES4.pas lines 1746 to 1756): FULL, SCRI "Script", SNAM "Sound". DOOR (lines 2298 to
///             2319): SNAM "Open Sound", ANAM "Close Sound", BNAM "Loop Sound", FNAM "Flags" (u8: 0 Oblivion Gate,
///             1 Automatic Door, 2 Hidden, 3 Minimal Use) and TNAM "Random Teleport Destinations" (a CELL or WRLD
///             each). FURN (lines 2464 to 2473): MNAM "Marker Flags", a 4-byte byte array xEdit names no bit of, read
///             as a little-endian u32 and shown by its set bits (RECORDS-POLISH-1; it printed the stored bytes, "02 00
///             00 80"): bits 0 to 23 as the furniture marker each selects, "Marker 1", by the layout xEdit gives the
///             same field for Skyrim. Oblivion.exe classifies furniture with bits 30 (sitting) and 31 (sleeping).
///             Bits 24 to 29 retain their numbers.
///             STAT (lines 3663 to 3675): the model only (no DMTL is stored in either master).
///         </item>
///         <item>
///             LIGH (lines 2675 to 2712): FULL, ICON "Icon Filename", DATA "Data" (Time s32 +0, Radius u32 +4, Color
///             +8: Red, Green, Blue and an unused byte, Flags u32 +12 with eleven names, Falloff Exponent f32 +16,
///             FOV f32 +20, then optionally Value u32 +24 and Weight f32 +28: 24 and 32 bytes are both stored), FNAM
///             "Fade value", SNAM "Sound".
///         </item>
///         <item>
///             TREE (lines 3677 to 3699): ICON "Leaf Texture", SNAM "SpeedTree Seeds" (u32 each), CNAM "Tree Data"
///             (seven floats and Shadow Radius, an s32, at +20) and BNAM "Billboard Dimensions" (Width, Height).
///         </item>
///     </list>
///     A stored value prints as stored: integers in decimal, floats as the Oblivion actor views print them
///     (OblivionActorProfileFields.AsStored: the shortest round-trip text, ".0" on a whole number; a light's Falloff
///     Exponent of stored bits 0x00000001 reads "1E-45", not "0.00"), FormIDs as links, a stored FormID of 0
///     as "(none)". Coded rows (the door and light flags) carry <see cref="RecordDetailEntry.CodeMeaning" /> and
///     <see cref="RecordDetailEntry.CodeText" />: the panel shows the names and keeps the hex under Advanced; `show`
///     prints "0x01 (Oblivion Gate)". The record's header flags (Quest Item, Dangerous) are not shown, as before.
/// </summary>
internal static class OblivionWorldObjectFields
{
    /// <summary>The six record types this view takes for Oblivion.</summary>
    internal static readonly string[] RecordTypes = ["ACTI", "DOOR", "FURN", "LIGH", "STAT", "TREE"];

    /// <summary>DOOR FNAM, the bits xEdit names for Oblivion (wbDefinitionsTES4.pas lines 2309 to 2316).</summary>
    internal static readonly IReadOnlyDictionary<int, string> DoorFlagNames = new Dictionary<int, string>
    {
        [0] = "Oblivion Gate",
        [1] = "Automatic Door",
        [2] = "Hidden",
        [3] = "Minimal Use"
    };

    /// <summary>LIGH DATA Flags, the bits xEdit names for Oblivion (wbDefinitionsTES4.pas lines 2688 to 2702).
    /// </summary>
    internal static readonly IReadOnlyDictionary<int, string> LightFlagNames = new Dictionary<int, string>
    {
        [0] = "Dynamic",
        [1] = "Can be Carried",
        [2] = "Negative",
        [3] = "Flicker",
        [4] = "Unused",
        [5] = "Off By Default",
        [6] = "Flicker Slow",
        [7] = "Pulse",
        [8] = "Pulse Slow",
        [9] = "Spot Light",
        [10] = "Spot Shadow"
    };

    // One MODT texture entry: File Hash (PC), File Hash (Console) and Folder Hash, a u64 each (wbModelInfo).
    private const int TextureEntrySize = 24;

    // FURN MNAM: the highest bit read as a marker ('Sit 23' in xEdit's Skyrim layout of the same field).
    private const int LastMarkerBit = 23;

    private const string MarkerFlagsLabel = "Marker Flags";

    /// <summary>Whether this view takes the record type (for an Oblivion record).</summary>
    internal static bool Handles(string recordType)
    {
        return Array.IndexOf(RecordTypes, recordType) >= 0;
    }

    /// <summary>
    ///     The `show` lookup: the Oblivion record of the six types with the FormID, or else the Editor ID (ignoring
    ///     case), built from its stored subrecords. False for any other game, type or record, and when the record's
    ///     subrecords cannot be read (no file behind it): the typed renderers then take it as before.
    /// </summary>
    /// <param name="readSubrecords">
    ///     The stored subrecords of a record; null reads them through <see cref="GenericEsmRecord.ReadSubrecords" />.
    /// </param>
    internal static bool TryBuildForLookup(
        RecordCollection records,
        FormIdResolver resolver,
        uint? formId,
        string? editorId,
        out RecordDetailModel? model,
        Func<GenericEsmRecord, IReadOnlyList<RawSubrecord>?>? readSubrecords = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(resolver);
        model = Find(records, formId, editorId) is { } record ? Build(record, resolver, readSubrecords) : null;
        return model != null;
    }

    /// <summary>
    ///     The Records panel: the view of a selected Oblivion record of the six types, whether the panel lists it as
    ///     its typed record (DoorRecord, LightRecord, ...) or as the schema record of the same FormID. False for any
    ///     other game or record, and when the stored subrecords cannot be read.
    /// </summary>
    internal static bool TryBuildForRecord(
        object record,
        RecordCollection? records,
        FormIdResolver resolver,
        out RecordDetailModel? model,
        Func<GenericEsmRecord, IReadOnlyList<RawSubrecord>?>? readSubrecords = null)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(resolver);
        model = records is not null && FindFor(record, records) is { } generic
            ? Build(generic, resolver, readSubrecords)
            : null;
        return model != null;
    }

    /// <summary>
    ///     The view of one record of the six types from its stored subrecords (little-endian), or null for another
    ///     type. Identity is passed in, as the profiles take it from the record carrier. <paramref name="mapFormId" />
    ///     maps every FormID read from the bytes before it is linked (a rebased clone's mapping,
    ///     <see cref="StoredSubrecordOrigin.MapFormId" />); null keeps the stored ids.
    /// </summary>
    internal static RecordDetailModel? Build(
        string recordType, uint formId, string? editorId, string? displayName,
        IReadOnlyList<RawSubrecord> subrecords, FormIdResolver resolver, Func<uint, uint>? mapFormId = null)
    {
        ArgumentNullException.ThrowIfNull(subrecords);
        ArgumentNullException.ThrowIfNull(resolver);
        Func<uint, uint> map = mapFormId ?? StoredId;
        return recordType switch
        {
            "ACTI" => ActivatorView(formId, editorId, displayName, subrecords, resolver, map),
            "DOOR" => DoorView(formId, editorId, displayName, subrecords, resolver, map),
            "FURN" => FurnitureView(formId, editorId, displayName, subrecords, resolver, map),
            "LIGH" => LightView(formId, editorId, displayName, subrecords, resolver, map),
            "STAT" => StaticView(formId, editorId, subrecords),
            "TREE" => TreeView(formId, editorId, subrecords),
            _ => null
        };
    }

    /// <summary>
    ///     "0x{hex} ({names})": the set bits ascending, each its name or, unnamed, its own value; the hex alone when
    ///     none is set.
    /// </summary>
    internal static string FlagsText(long value, int hexDigits, IReadOnlyDictionary<int, string> names)
    {
        var hex = Hex(value, hexDigits);
        return SetBitNames(value, hexDigits, names) is { } set ? $"{hex} ({set})" : hex;
    }

    // The Oblivion record of the six types with the FormID or Editor ID; null for another game.
    private static GenericEsmRecord? Find(RecordCollection records, uint? formId, string? editorId)
    {
        if (records.Game != BethesdaGame.Oblivion)
        {
            return null;
        }

        return records.GenericRecords.Find(record =>
            record.Tes3 is null && Handles(record.RecordType) &&
            ((formId.HasValue && record.FormId == formId.Value) ||
             (!string.IsNullOrEmpty(editorId) &&
              string.Equals(record.EditorId, editorId, StringComparison.OrdinalIgnoreCase))));
    }

    // The schema record behind a panel row: the row itself when it is one, else the record of the typed row's type
    // and FormID. The typed rows of an Oblivion load are built from the same records (RecordParser's bridge).
    private static GenericEsmRecord? FindFor(object record, RecordCollection records)
    {
        if (records.Game != BethesdaGame.Oblivion)
        {
            return null;
        }

        if (record is GenericEsmRecord generic)
        {
            return generic.Tes3 is null && Handles(generic.RecordType) ? generic : null;
        }

        string type;
        uint formId;
        switch (record)
        {
            case ActivatorRecord activator:
                (type, formId) = ("ACTI", activator.FormId);
                break;
            case DoorRecord door:
                (type, formId) = ("DOOR", door.FormId);
                break;
            case FurnitureRecord furniture:
                (type, formId) = ("FURN", furniture.FormId);
                break;
            case LightRecord light:
                (type, formId) = ("LIGH", light.FormId);
                break;
            case StaticRecord stat:
                (type, formId) = ("STAT", stat.FormId);
                break;
            case TreeRecord tree:
                (type, formId) = ("TREE", tree.FormId);
                break;
            default:
                return null;
        }

        return records.GenericRecords.Find(candidate =>
            candidate.FormId == formId && candidate.Tes3 is null &&
            string.Equals(candidate.RecordType, type, StringComparison.Ordinal));
    }

    // The record's own stored bytes, else, for a clone the FormID rebaser made (every load-order entry and the GUI's
    // merged plugins), its RebasedOrigin's bytes with the origin's mapping applied to every FormID read, as
    // RecordScriptData.Inspect reads a clone's VMAD. Null when neither can be read (no file behind the record, or a
    // closed one): the typed route then takes it. A big-endian record (no Oblivion master BMT reads is one) keeps the
    // typed route too: this view reads little-endian.
    private static RecordDetailModel? Build(
        GenericEsmRecord record, FormIdResolver resolver, Func<GenericEsmRecord, IReadOnlyList<RawSubrecord>?>? read)
    {
        if (record.IsBigEndian)
        {
            return null;
        }

        if ((read is null ? record.ReadSubrecords() : read(record)) is { } own)
        {
            return Build(record.RecordType, record.FormId, record.EditorId, record.FullName, own, resolver);
        }

        return record.RebasedOrigin is { } origin && origin.ReadSubrecords() is { } stored
            ? Build(record.RecordType, record.FormId, record.EditorId, record.FullName, stored, resolver,
                origin.MapFormId)
            : null;
    }

    // The stored FormID, unmapped (a record read from its own file).
    private static uint StoredId(uint formId) => formId;

    private static RecordDetailModel ActivatorView(
        uint formId, string? editorId, string? displayName, IReadOnlyList<RawSubrecord> subrecords,
        FormIdResolver resolver, Func<uint, uint> map)
    {
        return RecordDetailHelpers.Model("ACTI", formId, editorId, displayName,
        [
            Identity(formId, editorId, displayName, true),
            RecordDetailHelpers.Section("References",
            [
                Reference("Script", First(subrecords, "SCRI"), resolver, map),
                Reference("Sound", First(subrecords, "SNAM"), resolver, map)
            ]),
            Presentation(subrecords, null)
        ]);
    }

    private static RecordDetailModel DoorView(
        uint formId, string? editorId, string? displayName, IReadOnlyList<RawSubrecord> subrecords,
        FormIdResolver resolver, Func<uint, uint> map)
    {
        var destinations = new List<RecordDetailListItem>();
        foreach (var data in All(subrecords, "TNAM"))
        {
            destinations.Add(DestinationItem(data, resolver, map));
        }

        return RecordDetailHelpers.Model("DOOR", formId, editorId, displayName,
        [
            Identity(formId, editorId, displayName, true),
            RecordDetailHelpers.Section("Door", [ByteFlagsEntry("Flags", First(subrecords, "FNAM"), DoorFlagNames)]),
            RecordDetailHelpers.ListSection("Random Teleport Destinations", destinations),
            RecordDetailHelpers.Section("References",
            [
                Reference("Script", First(subrecords, "SCRI"), resolver, map),
                Reference("Open Sound", First(subrecords, "SNAM"), resolver, map),
                Reference("Close Sound", First(subrecords, "ANAM"), resolver, map),
                Reference("Loop Sound", First(subrecords, "BNAM"), resolver, map)
            ]),
            Presentation(subrecords, null)
        ]);
    }

    private static RecordDetailModel FurnitureView(
        uint formId, string? editorId, string? displayName, IReadOnlyList<RawSubrecord> subrecords,
        FormIdResolver resolver, Func<uint, uint> map)
    {
        return RecordDetailHelpers.Model("FURN", formId, editorId, displayName,
        [
            Identity(formId, editorId, displayName, true),
            // xEdit reads MNAM as 4 bytes with no named bit: MarkerFlagsEntry reads the marker and activity bits.
            RecordDetailHelpers.Section("Furniture", [MarkerFlagsEntry(First(subrecords, "MNAM"))]),
            RecordDetailHelpers.Section("References",
                [Reference("Script", First(subrecords, "SCRI"), resolver, map)]),
            Presentation(subrecords, null)
        ]);
    }

    private static RecordDetailModel LightView(
        uint formId, string? editorId, string? displayName, IReadOnlyList<RawSubrecord> subrecords,
        FormIdResolver resolver, Func<uint, uint> map)
    {
        var data = First(subrecords, "DATA");
        var flags = ReadU32(data, 12);
        var unused = data is { Length: >= 12 } && data[11] != 0
            ? data[11].ToString(CultureInfo.InvariantCulture)
            : null;

        return RecordDetailHelpers.Model("LIGH", formId, editorId, displayName,
        [
            Identity(formId, editorId, displayName, true),
            RecordDetailHelpers.Section("Light",
            [
                RecordDetailHelpers.Scalar("Time", ReadS32(data, 0)?.ToString(CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Radius", ReadU32(data, 4)?.ToString(CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Color", ColorText(data)),
                // The color's fourth byte is xEdit's "Unused" (0 in every light of both masters): shown only if not 0.
                RecordDetailHelpers.Scalar("Unused", unused),
                FlagsEntry("Flags", flags, 8, LightFlagNames),
                RecordDetailHelpers.Scalar("Falloff Exponent", FloatText(ReadFloat(data, 16))),
                RecordDetailHelpers.Scalar("FOV", FloatText(ReadFloat(data, 20))),
                // Value and Weight end the 32-byte DATA; a 24-byte one has neither.
                RecordDetailHelpers.Scalar("Value", ReadU32(data, 24)?.ToString(CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Weight", FloatText(ReadFloat(data, 28))),
                RecordDetailHelpers.Scalar("Fade Value", FloatText(ReadFloat(First(subrecords, "FNAM"), 0)))
            ]),
            RecordDetailHelpers.Section("References",
            [
                Reference("Script", First(subrecords, "SCRI"), resolver, map),
                Reference("Sound", First(subrecords, "SNAM"), resolver, map)
            ]),
            Presentation(subrecords, "Icon Filename")
        ]);
    }

    private static RecordDetailModel StaticView(uint formId, string? editorId, IReadOnlyList<RawSubrecord> subrecords)
    {
        return RecordDetailHelpers.Model("STAT", formId, editorId, null,
        [
            Identity(formId, editorId, null, false),
            Presentation(subrecords, null)
        ]);
    }

    private static RecordDetailModel TreeView(uint formId, string? editorId, IReadOnlyList<RawSubrecord> subrecords)
    {
        var seeds = new List<RecordDetailListItem>();
        foreach (var data in All(subrecords, "SNAM"))
        {
            for (var offset = 0; offset + 4 <= data.Length; offset += 4)
            {
                seeds.Add(new RecordDetailListItem
                {
                    Label = "[" + seeds.Count.ToString(CultureInfo.InvariantCulture) + "]",
                    Value = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset))
                        .ToString(CultureInfo.InvariantCulture)
                });
            }
        }

        var cnam = First(subrecords, "CNAM");
        var bnam = First(subrecords, "BNAM");
        return RecordDetailHelpers.Model("TREE", formId, editorId, null,
        [
            Identity(formId, editorId, null, false),
            Presentation(subrecords, "Leaf Texture"),
            RecordDetailHelpers.ListSection("SpeedTree Seeds", seeds),
            RecordDetailHelpers.Section("Tree Data",
            [
                RecordDetailHelpers.Scalar("Leaf Curvature", FloatText(ReadFloat(cnam, 0))),
                RecordDetailHelpers.Scalar("Minimum Leaf Angle", FloatText(ReadFloat(cnam, 4))),
                RecordDetailHelpers.Scalar("Maximum Leaf Angle", FloatText(ReadFloat(cnam, 8))),
                RecordDetailHelpers.Scalar("Branch Dimming Value", FloatText(ReadFloat(cnam, 12))),
                RecordDetailHelpers.Scalar("Leaf Dimming Value", FloatText(ReadFloat(cnam, 16))),
                RecordDetailHelpers.Scalar("Shadow Radius", ReadS32(cnam, 20)?.ToString(CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Rock Speed", FloatText(ReadFloat(cnam, 24))),
                RecordDetailHelpers.Scalar("Rustle Speed", FloatText(ReadFloat(cnam, 28)))
            ]),
            RecordDetailHelpers.Section("Billboard Dimensions",
            [
                RecordDetailHelpers.Scalar("Width", FloatText(ReadFloat(bnam, 0))),
                RecordDetailHelpers.Scalar("Height", FloatText(ReadFloat(bnam, 4)))
            ])
        ]);
    }

    // Form ID, Editor ID and, for the four types whose layout has a FULL, the Name.
    private static RecordDetailSection Identity(uint formId, string? editorId, string? displayName, bool hasName)
    {
        var entries = new List<RecordDetailEntry>
        {
            RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
            RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)")
        };
        if (hasName)
        {
            entries.Add(RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"));
        }

        return RecordDetailHelpers.Section("Identity", entries);
    }

    // The model group (MODL, MODB, MODT), then the type's own texture path (LIGH ICON, TREE ICON) when it has one.
    private static RecordDetailSection Presentation(IReadOnlyList<RawSubrecord> subrecords, string? iconLabel)
    {
        var entries = new List<RecordDetailEntry>
        {
            RecordDetailHelpers.Scalar("Model", PathText(First(subrecords, "MODL"))),
            RecordDetailHelpers.Scalar("Bound Radius", FloatOrBytes(First(subrecords, "MODB"))),
            RecordDetailHelpers.Scalar("Textures", TexturesText(First(subrecords, "MODT")))
        };
        if (iconLabel != null)
        {
            entries.Add(RecordDetailHelpers.Scalar(iconLabel, PathText(First(subrecords, "ICON"))));
        }

        return RecordDetailHelpers.Section("Presentation", entries);
    }

    // A FormID subrecord as a link, mapped into the record set's namespace; a stored 0 reads "(none)"; another size its
    // bytes as stored; absent, no row.
    private static RecordDetailEntry Reference(
        string label, byte[]? data, FormIdResolver resolver, Func<uint, uint> map)
    {
        if (data is not { Length: 4 })
        {
            return RecordDetailHelpers.Scalar(label, StoredBytes(data));
        }

        var formId = BinaryPrimitives.ReadUInt32LittleEndian(data);
        return formId == 0
            ? RecordDetailHelpers.Scalar(label, "(none)")
            : RecordDetailHelpers.Link(label, map(formId), resolver);
    }

    // One TNAM destination as a list link, mapped as Reference maps; a stored 0 as "(none)", another size its bytes.
    private static RecordDetailListItem DestinationItem(byte[] data, FormIdResolver resolver, Func<uint, uint> map)
    {
        if (data.Length != 4)
        {
            return new RecordDetailListItem { Label = "Destination", Value = StoredBytes(data) ?? "" };
        }

        var formId = BinaryPrimitives.ReadUInt32LittleEndian(data);
        return formId == 0
            ? new RecordDetailListItem { Label = Hex(0, 8), Value = "(none)" }
            : RecordDetailHelpers.ListLinkItem(map(formId), resolver);
    }

    // The one-byte DOOR FNAM by xEdit's names; another size its bytes as stored.
    private static RecordDetailEntry ByteFlagsEntry(
        string label, byte[]? data, IReadOnlyDictionary<int, string> names)
    {
        return data is { Length: 1 }
            ? FlagsEntry(label, data[0], 2, names)
            : RecordDetailHelpers.Scalar(label, StoredBytes(data));
    }

    // FURN MNAM as a little-endian u32: "0x80000002 (Marker 1, Sleeping)" for `show`; the panel shows "Marker 1, Sleeping"
    // and keeps the hex under Advanced. Bits 0 to 23 name the furniture marker they select (the layout xEdit gives the
    // field for Skyrim). Oblivion.exe tests sitting at RVA 0xAE590 and sleeping at 0xAE5A0. Zero reads FlagRegistry.NoneName
    // beside its hex, the package's rule for a flags value with no bit set (as the Fallout 3 and New Vegas flag rows;
    // this view's older FlagsEntry keeps the hex alone, NOTES-draft.md); another size, its stored bytes.
    private static RecordDetailEntry MarkerFlagsEntry(byte[]? data)
    {
        if (data is not { Length: 4 })
        {
            return RecordDetailHelpers.Scalar(MarkerFlagsLabel, StoredBytes(data));
        }

        var value = BinaryPrimitives.ReadUInt32LittleEndian(data);
        var hex = Hex(value, 8);
        var set = new List<string>();
        for (var bit = 0; bit < 32; bit++)
        {
            if ((value & (1u << bit)) != 0)
            {
                set.Add(bit switch
                {
                    30 => "Sitting",
                    31 => "Sleeping",
                    <= LastMarkerBit => "Marker " + bit.ToString(CultureInfo.InvariantCulture),
                    _ => "bit " + bit.ToString(CultureInfo.InvariantCulture)
                });
            }
        }

        var meaning = set.Count == 0 ? FlagRegistry.NoneName : string.Join(", ", set);
        return RecordDetailHelpers.Scalar(MarkerFlagsLabel, $"{hex} ({meaning})") with
        {
            CodeMeaning = meaning,
            CodeText = hex
        };
    }

    // FlagsText for `show`; the panel shows the names and keeps the hex under Advanced. A zero value is hex only.
    private static RecordDetailEntry FlagsEntry(
        string label, long? value, int hexDigits, IReadOnlyDictionary<int, string> names)
    {
        if (value is not { } bits)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var set = SetBitNames(bits, hexDigits, names);
        return set is null
            ? RecordDetailHelpers.Scalar(label, Hex(bits, hexDigits))
            : RecordDetailHelpers.Scalar(label, FlagsText(bits, hexDigits, names)) with
            {
                CodeMeaning = set,
                CodeText = Hex(bits, hexDigits)
            };
    }

    // The set bits in ascending order, each its name or its own value in hex, joined by ", "; null when none is set.
    private static string? SetBitNames(long value, int hexDigits, IReadOnlyDictionary<int, string> names)
    {
        var bits = new List<string>();
        for (var bit = 0; bit < 32; bit++)
        {
            if ((value & (1L << bit)) != 0)
            {
                bits.Add(names.TryGetValue(bit, out var name) ? name : Hex(1L << bit, hexDigits));
            }
        }

        return bits.Count == 0 ? null : string.Join(", ", bits);
    }

    // "#RRGGBB (r, g, b)" from DATA +8 to +10, as `show` printed a light's color before.
    private static string? ColorText(byte[]? data)
    {
        if (data is not { Length: >= 11 })
        {
            return null;
        }

        var (red, green, blue) = (data[8], data[9], data[10]);
        return string.Create(CultureInfo.InvariantCulture, $"#{red:X2}{green:X2}{blue:X2} ({red}, {green}, {blue})");
    }

    // The MODT texture entries by number; a size that is not whole entries as its byte count.
    private static string? TexturesText(byte[]? data)
    {
        if (data is null)
        {
            return null;
        }

        return data.Length % TextureEntrySize == 0
            ? (data.Length / TextureEntrySize).ToString(CultureInfo.InvariantCulture)
            : data.Length.ToString(CultureInfo.InvariantCulture) + " bytes";
    }

    // MODB, a float: its text; another size its bytes as stored.
    private static string? FloatOrBytes(byte[]? data)
    {
        return data is { Length: 4 } ? FloatText(ReadFloat(data, 0)) : StoredBytes(data);
    }

    // The float as stored, by the Oblivion actor views' rule (OblivionActorProfileFields.AsStored): the shortest text
    // that reads back as the same float, ".0" on a whole number ("4918.8677", "90.0", "1E-45").
    private static string? FloatText(float? value)
    {
        return OblivionActorProfileFields.AsStored(value);
    }

    // A null-terminated path (Windows-1252); empty reads as absent.
    private static string? PathText(byte[]? data)
    {
        if (data is null)
        {
            return null;
        }

        var text = EsmStringUtils.ReadNullTermString(data);
        return text.Length == 0 ? null : text;
    }

    // The stored bytes in file order, "01 00 00 40"; null when absent.
    private static string? StoredBytes(byte[]? data)
    {
        return data is null ? null : string.Join(" ", data.Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
    }

    // The data of the first subrecord with the signature, or null.
    private static byte[]? First(IReadOnlyList<RawSubrecord> subrecords, string signature)
    {
        foreach (var subrecord in subrecords)
        {
            if (subrecord.Signature == signature)
            {
                return subrecord.Data;
            }
        }

        return null;
    }

    // The data of every subrecord with the signature, in stored order.
    private static List<byte[]> All(IReadOnlyList<RawSubrecord> subrecords, string signature)
    {
        var all = new List<byte[]>();
        foreach (var subrecord in subrecords)
        {
            if (subrecord.Signature == signature)
            {
                all.Add(subrecord.Data);
            }
        }

        return all;
    }

    private static string Hex(long value, int digits)
    {
        return "0x" + value.ToString("X" + digits.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
    }
}
