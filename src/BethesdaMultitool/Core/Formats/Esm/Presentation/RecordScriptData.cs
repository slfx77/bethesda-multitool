using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>What a view learns when it asks for a record's Papyrus script data.</summary>
internal enum RecordScriptStatus
{
    /// <summary>The game has no VMAD layout (Morrowind to New Vegas, the classics): nothing is read or shown.</summary>
    NoLayout,

    /// <summary>The record's stored bytes were read and hold no VMAD.</summary>
    NoScriptData,

    /// <summary>The VMAD was read (completely, or Partial with its reason).</summary>
    Read,

    /// <summary>
    ///     The record may hold a VMAD but its stored bytes cannot be read here: its file is closed (a load-order view
    ///     whose loads were disposed) or no file is behind it. The views say so.
    /// </summary>
    NotReadable
}

/// <summary>The status of one record's script data, and the data when it was read.</summary>
internal sealed record RecordScriptRead(RecordScriptStatus Status, VmadData? Data);

/// <summary>
///     A record's Papyrus script data (VMAD), read on demand from its stored subrecords when a view asks: nothing is
///     retained on the record (VMAD-PAPYRUS design D5). The byte order is the record's own
///     <see cref="GenericEsmRecord.IsBigEndian" />, which the schema parser copies from the scanned header's
///     <c>DetectedMainRecord.IsBigEndian</c> (big-endian on the Xbox 360 Skyrim master), the same flag the QUST stage
///     reader takes; the game-scoped little-endian overlay of the schema decoder is not involved.
///     <para>
///         A record the FormID rebaser cloned (selection and load-order views) reads through its
///         <see cref="GenericEsmRecord.RebasedOrigin" />, and every object FormID read from it goes through the same
///         mapping the rebase applied to the record, so a view resolves and links it in the clone's namespace, never
///         as the file-local value it is stored as.
///     </para>
/// </summary>
internal static class RecordScriptData
{
    private static readonly RecordScriptRead NoLayout = new(RecordScriptStatus.NoLayout, null);
    private static readonly RecordScriptRead NoScriptData = new(RecordScriptStatus.NoScriptData, null);
    private static readonly RecordScriptRead NotReadable = new(RecordScriptStatus.NotReadable, null);

    /// <summary>The first VMAD subrecord read under the game's layout; null without one or without a layout.</summary>
    internal static VmadData? Read(IReadOnlyList<RawSubrecord> subrecords, string recordType, BethesdaGame game,
        bool bigEndian)
    {
        ArgumentNullException.ThrowIfNull(subrecords);
        if (VmadLayout.For(game) is not { } layout)
        {
            return null;
        }

        foreach (var subrecord in subrecords)
        {
            if (subrecord.Signature == "VMAD")
            {
                return VmadReader.Read(subrecord.Data, recordType, layout, bigEndian);
            }
        }

        return null;
    }

    /// <summary>The record's script data when it was read; null for every other status.</summary>
    internal static VmadData? Read(GenericEsmRecord record, BethesdaGame game) => Inspect(record, game).Data;

    /// <summary>
    ///     The record's script data through its stored bytes: its own source
    ///     (<see cref="GenericEsmRecord.ReadSubrecords" />), else a clone's
    ///     <see cref="GenericEsmRecord.RebasedOrigin" /> with every object FormID mapped. No file is read for a game
    ///     without a layout. When neither can be read, the record is <see cref="RecordScriptStatus.NotReadable" />
    ///     unless its decoded tree shows it holds no VMAD.
    /// </summary>
    internal static RecordScriptRead Inspect(GenericEsmRecord record, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (VmadLayout.For(game) is null)
        {
            return NoLayout;
        }

        if (record.ReadSubrecords() is { } own)
        {
            return Read(own, record.RecordType, game, record.IsBigEndian) is { } data
                ? new RecordScriptRead(RecordScriptStatus.Read, data)
                : NoScriptData;
        }

        if (record.RebasedOrigin is { } origin && origin.ReadSubrecords() is { } stored)
        {
            return Read(stored, record.RecordType, game, record.IsBigEndian) is { } data
                ? new RecordScriptRead(RecordScriptStatus.Read, MapFormIds(data, origin.MapFormId))
                : NoScriptData;
        }

        return MayHoldScriptData(record) ? NotReadable : NoScriptData;
    }

    /// <summary>
    ///     The first record of <paramref name="formId" /> whose VMAD reads, in list order; else the first that is
    ///     <see cref="RecordScriptStatus.NotReadable" />; else null. One pass over the list collects the candidates. On
    ///     the Xbox 360 Skyrim master a split INFO keeps its VMAD on the first stored record, its base half (4,414 base
    ///     halves hold one, no response half does; SPLIT-INFO-SCHEMA measured both halves, TOFT data included), and
    ///     the schema parser reads the pair as one record whose stored subrecords hold both halves.
    /// </summary>
    internal static (GenericEsmRecord Record, RecordScriptRead Read)? FindByFormId(
        IReadOnlyList<GenericEsmRecord> records, uint formId, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(records);
        return VmadLayout.For(game) is null ? null : Find(records, record => record.FormId == formId, game);
    }

    /// <summary>As <see cref="FindByFormId" /> for the records <paramref name="matches" /> selects.</summary>
    internal static (GenericEsmRecord Record, RecordScriptRead Read)? Find(IReadOnlyList<GenericEsmRecord> records,
        Func<GenericEsmRecord, bool> matches, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(matches);
        if (VmadLayout.For(game) is null)
        {
            return null;
        }

        var candidates = new List<GenericEsmRecord>();
        foreach (var record in records)
        {
            if (matches(record))
            {
                candidates.Add(record);
            }
        }

        (GenericEsmRecord Record, RecordScriptRead Read)? unreadable = null;
        foreach (var candidate in candidates)
        {
            var read = Inspect(candidate, game);
            if (read.Status == RecordScriptStatus.Read)
            {
                return (candidate, read);
            }

            if (read.Status == RecordScriptStatus.NotReadable && unreadable is null)
            {
                unreadable = (candidate, read);
            }
        }

        return unreadable;
    }

    /// <summary>
    ///     The data with every object FormID (properties, array elements, struct members, quest alias objects) passed
    ///     through <paramref name="mapFormId" />; FormID 0 (None) is never handed to the mapper.
    /// </summary>
    internal static VmadData MapFormIds(VmadData data, Func<uint, uint> mapFormId)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(mapFormId);
        var fragments = data.Fragments is not { } block
            ? null
            : block with
            {
                Script = MapScript(block.Script, mapFormId),
                Aliases = block.Aliases.Select(alias => alias with
                {
                    Alias = MapObject(alias.Alias, mapFormId),
                    Scripts = alias.Scripts.Select(script => MapScript(script, mapFormId)).ToList()
                }).ToList()
            };
        return data with
        {
            Scripts = data.Scripts.Select(script => MapScript(script, mapFormId)).ToList(),
            Fragments = fragments
        };
    }

    /// <summary>A record whose decoded tree is known and holds no VMAD node holds no script data.</summary>
    private static bool MayHoldScriptData(GenericEsmRecord record)
    {
        return record.DecodedTree is not { Count: > 0 } tree ||
               tree.Any(node => string.Equals(node.Signature, "VMAD", StringComparison.Ordinal));
    }

    private static VmadScript MapScript(VmadScript script, Func<uint, uint> mapFormId) =>
        script with { Properties = script.Properties.Select(property => MapProperty(property, mapFormId)).ToList() };

    private static VmadProperty MapProperty(VmadProperty property, Func<uint, uint> mapFormId) =>
        property with { Value = MapValue(property.Value, mapFormId) };

    private static VmadValue MapValue(VmadValue value, Func<uint, uint> mapFormId) => value switch
    {
        VmadObjectValue reference => MapObject(reference, mapFormId),
        VmadStructValue structure => new VmadStructValue(
            structure.Members.Select(member => MapProperty(member, mapFormId)).ToList()),
        VmadArrayValue array => new VmadArrayValue(
            array.Elements.Select(element => MapValue(element, mapFormId)).ToList()),
        _ => value
    };

    private static VmadObjectValue MapObject(VmadObjectValue reference, Func<uint, uint> mapFormId) =>
        reference.FormId == 0 ? reference : reference with { FormId = mapFormId(reference.FormId) };
}
