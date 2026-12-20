using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

/// <summary>
///     Schema/identity carrier for records represented as
///     EDID + FULL + MODL + OBND + type-specific subrecords. The hand-written FNV parser
///     uses it for MSTT, TACT, CAMS, ANIO, IPDS, EFSH, RGDL, LSCR, ASPC, MSET, CHIP,
///     CSNO, DOBJ, ADDN, IDLM, IMGS, GRAS, AMEF, and FLOR; schema-primary parsers also use
///     it as their general decoded-record carrier. PWAT and TREE use dedicated typed models
///     because their runtime data contains embedded pointers/arrays the generic reader does
///     not reconstruct.
/// </summary>
public record GenericEsmRecord : IReflectedEsmModel
{
    private readonly IReadOnlyList<DecodedNode>? _decodedTree;

    /// <summary>FormID of the record.</summary>
    public uint FormId { get; init; }

    /// <summary>4-character ESM record type signature (e.g., "MSTT", "CAMS").</summary>
    public string RecordType { get; init; } = "";

    /// <summary>Editor ID.</summary>
    public string? EditorId { get; init; }

    /// <summary>Display name (FULL subrecord).</summary>
    public string? FullName { get; init; }

    /// <summary>Model file path (MODL subrecord).</summary>
    public string? ModelPath { get; init; }

    /// <summary>Object bounds (OBND subrecord).</summary>
    public ObjectBounds? Bounds { get; init; }

    /// <summary>
    ///     The Morrowind (TES3) values read from this record's stored subrecords (Tes3RecordParser), present on every
    ///     record of a TES3 plugin and null for every other game. Its presence is what routes a record to the
    ///     Morrowind views (Tes3RecordViews), never another game's presentation profile.
    /// </summary>
    public Tes3RecordData? Tes3 { get; init; }

    /// <summary>
    ///     Type-specific subrecord fields parsed via SubrecordDataReader schemas
    ///     or stored as raw byte arrays. Keys are subrecord signatures.
    ///     <para>
    ///         Defaults to a shared empty instance rather than a fresh dictionary: the schema-driven
    ///         parser populates <see cref="DecodedTree" /> instead and never touches this, so on a
    ///         schema-primary master every record was carrying its own empty dictionary — 483,277 of
    ///         them on Fallout 76, none ever read.
    ///     </para>
    /// </summary>
    public IReadOnlyDictionary<string, object?> Fields { get; init; } =
        ReadOnlyDictionary<string, object?>.Empty;

    /// <summary>
    ///     The schema-decoded, ordered, labeled field tree, when this record was read by the schema-driven
    ///     reader (<see cref="Parsing.SchemaDrivenRecordParser" />). Null for records read by the
    ///     hand-written FNV handlers, which populate <see cref="Fields" /> instead.
    ///     <para>
    ///         Decoded on demand when <see cref="TreeSource" /> is attached — see that member. Reading
    ///         this in a loop over every record will decode every record.
    ///     </para>
    ///     <para>
    ///         On a console split INFO read as one record (<see cref="SplitResponseDescriptor" />) the tree is decoded
    ///         from both stored records, in the PC record's order.
    ///     </para>
    /// </summary>
    public IReadOnlyList<DecodedNode>? DecodedTree
    {
        get => _decodedTree ?? TreeSource?.GetTree(Descriptor, SplitResponseDescriptor) ?? RebasedOrigin?.ReadDecodedTree();
        init => _decodedTree = value;
    }

    internal IReadOnlyList<DecodedNode>? MaterializedDecodedTree => _decodedTree;

    /// <summary>
    ///     Lazy decoder for <see cref="DecodedTree" />, attached by the schema-driven parser instead of
    ///     materializing a tree per record: on Fallout 76 the eager trees measured 1,873 MB, 27% of the
    ///     post-load managed heap, for data only the browser and the presentation profiles read.
    ///     <para>
    ///         Deliberately a pair of plain references rather than a <c>Func&lt;&gt;</c>. A closure per
    ///         record would allocate a display class and a delegate for each of ~484k records (~46 MB);
    ///         two reference fields cost 16 bytes each and point at objects that already exist — the
    ///         one shared source, and the descriptor the scan result already holds.
    ///     </para>
    /// </summary>
    internal DecodedTreeSource? TreeSource { get; init; }

    /// <summary>
    ///     This record's on-disk header descriptor, carried so <see cref="TreeSource" /> can re-read and
    ///     re-decode it exactly: offset, header size, data size, compression flag, endianness and form
    ///     version. Form version is not optional — <c>SchemaRecordDecoder</c> selects between union arms
    ///     on it, so a re-decode without it would silently choose the wrong layout.
    /// </summary>
    internal DetectedMainRecord? Descriptor { get; init; }

    /// <summary>
    ///     On the one record a console split INFO is read as (the Skyrim and Oblivion Xbox 360 masters store most INFO
    ///     records as two records with one FormID; <see cref="Parsing.Dialogue.ConsoleSplitInfo" />), the header of its
    ///     response half, the second stored record; <see cref="Descriptor" /> and <see cref="Offset" /> stay the base
    ///     half's. Null on every other record. <see cref="DecodedTree" /> and <see cref="ReadSubrecords" /> read both
    ///     records through it, in the PC record's order, with the base half's form version and byte order (measured
    ///     equal on both halves). Set only by the schema-driven parser; a clone the FormID rebaser made keeps it on its
    ///     <see cref="RebasedOrigin" />.
    /// </summary>
    internal DetectedMainRecord? SplitResponseDescriptor { get; init; }

    /// <summary>
    ///     The record's stored subrecords, re-read through <see cref="TreeSource" /> (both stored records of a console
    ///     split INFO, <see cref="SplitResponseDescriptor" />); null without one.
    /// </summary>
    internal IReadOnlyList<RawSubrecord>? ReadSubrecords() =>
        TreeSource?.ReadSubrecords(Descriptor, SplitResponseDescriptor);

    /// <summary>
    ///     On a clone the FormID rebaser made (selection and load-order views), the original record's stored-byte
    ///     source with the FormID mapping applied to it; null on every other record. Set only by
    ///     <c>RecordCollectionFormIdRebaser</c>. <see cref="TreeSource" />, <see cref="Descriptor" />,
    ///     <see cref="ReadSubrecords" /> do not consult it. Readers of the clone's stored bytes fall back to it
    ///     explicitly. A live selection can also use it to decode the original field tree on demand.
    /// </summary>
    internal StoredSubrecordOrigin? RebasedOrigin { get; init; }

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }
}
