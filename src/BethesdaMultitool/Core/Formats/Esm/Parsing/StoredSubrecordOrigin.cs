using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     Where a record the FormID rebaser cloned (a selection or load-order view) still finds its stored subrecords:
///     the original record's <see cref="DecodedTreeSource" /> and descriptor, with the FormID mapping the rebase
///     applied to that record's file. The clone's own TreeSource and Descriptor stay null. A live selection can
///     decode its original field tree through this origin. A reader of a clone's stored bytes falls back to this when its own read is
///     null (the Papyrus script reader <c>RecordScriptData</c>, Oblivion's world-object views
///     <c>OblivionWorldObjectFields</c> and the dialogue story order's <c>QuestStageScales</c>) and maps every
///     FormID it reads through <see cref="MapFormId" /> before a view resolves or links it (a QUST INDX, a stage
///     index, is not a FormID and is not mapped).
///     <para>
///         A read after the original file was closed returns null: <see cref="DecodedTreeSource.ReadSubrecords" />
///         catches the ObjectDisposedException a closed memory-mapped view throws (and IO, InvalidData and
///         NotSupported), and the view states that the data was not read.
///     </para>
///     <para>
///         A clone of a console split INFO read as one record keeps the original's response half too
///         (<see cref="SplitResponseDescriptor" />), so its stored subrecords are both records, spliced, as the
///         original's are.
///     </para>
/// </summary>
internal sealed class StoredSubrecordOrigin
{
    private StoredSubrecordOrigin(DecodedTreeSource source, DetectedMainRecord descriptor,
        DetectedMainRecord? splitResponseDescriptor, Func<uint, uint> mapFormId, Func<uint, uint?> mapScriptReference,
        bool keepDecodedTreeLazy)
    {
        Source = source;
        Descriptor = descriptor;
        SplitResponseDescriptor = splitResponseDescriptor;
        MapFormId = mapFormId;
        MapScriptReference = mapScriptReference;
        _keepDecodedTreeLazy = keepDecodedTreeLazy;
    }

    private readonly bool _keepDecodedTreeLazy;

    /// <summary>The original record's lazy reader over its (perhaps closed) file.</summary>
    internal DecodedTreeSource Source { get; }

    /// <summary>The original record's header descriptor, in its file's own FormID namespace.</summary>
    internal DetectedMainRecord Descriptor { get; }

    /// <summary>
    ///     The original's <c>GenericEsmRecord.SplitResponseDescriptor</c>: the response half of a console split INFO
    ///     the parser read as one record (its base half is <see cref="Descriptor" />); null for every other record.
    /// </summary>
    internal DetectedMainRecord? SplitResponseDescriptor { get; }

    /// <summary>The FormID mapping from the stored (file-local) values to the clone's namespace.</summary>
    internal Func<uint, uint> MapFormId { get; }

    /// <summary>Maps a stored script operand only when the owning slot is known.</summary>
    internal Func<uint, uint?> MapScriptReference { get; }

    /// <summary>
    ///     The origin a clone of <paramref name="original" /> made with <paramref name="mapFormId" /> keeps: the
    ///     original's source with this mapping, or, for a clone of a clone, the first source with both mappings
    ///     composed. Null when the original has no stored bytes behind it.
    /// </summary>
    internal static StoredSubrecordOrigin? For(GenericEsmRecord original, Func<uint, uint> mapFormId,
        Func<uint, uint?> mapScriptReference, bool keepDecodedTreeLazy = false)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(mapFormId);
        if (original.RebasedOrigin is { } earlier)
        {
            var first = earlier.MapFormId;
            return new StoredSubrecordOrigin(earlier.Source, earlier.Descriptor, earlier.SplitResponseDescriptor,
                id => mapFormId(first(id)),
                local => earlier.MapScriptReference(local) is { } id ? mapScriptReference(id) : null,
                keepDecodedTreeLazy);
        }

        return original.TreeSource is { } source && original.Descriptor is { } descriptor
            ? new StoredSubrecordOrigin(source, descriptor, original.SplitResponseDescriptor, mapFormId,
                mapScriptReference, keepDecodedTreeLazy)
            : null;
    }

    internal IReadOnlyList<DecodedNode>? ReadDecodedTree() =>
        _keepDecodedTreeLazy ? Source.GetTree(Descriptor, SplitResponseDescriptor) : null;

    /// <summary>
    ///     The stored subrecords (both records of a console split INFO, spliced), or null when the file behind them is
    ///     closed or cannot be read.
    /// </summary>
    internal IReadOnlyList<RawSubrecord>? ReadSubrecords() =>
        Source.ReadSubrecords(Descriptor, SplitResponseDescriptor);
}
