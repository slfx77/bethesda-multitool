using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;

/// <summary>Which fragment block a record type carries after its scripts.</summary>
internal enum VmadFragmentKind
{
    Info,
    Package,
    Scene,
    Quest,
    Indexed
}

/// <summary>
///     One game's VMAD layout: xEdit's definitions (Cited, read as text, not a game program: wbDefinitionsTES5.pas
///     2934-3233, wbDefinitionsFO4.pas 4087-4438, wbDefinitionsFO76.pas 5268-5590, wbDefinitionsSF1.pas 3877-4238)
///     narrowed to the versions and object formats the game's retail masters hold (Measured: VMAD-PAPYRUS design D1,
///     D2; every retail VMAD of every master reads to its last byte). Keyed on the game, never on a family of games:
///     Skyrim never takes a Fallout layout or the reverse. What each rule is keyed on:
///     <list type="bullet">
///         <item>Versions and object formats: the game (Skyrim 4 and 5 with formats 1 and 2; Fallout 4 5 and 6;
///         Fallout 76 and Starfield 6; the last three format 2 only). A value outside the set is refused.</item>
///         <item>The object layout (FormID first or last): the object format the SUBRECORD stores.</item>
///         <item>The fragment head (Skyrim a file name, Fallout 4 and later a whole script entry), the struct property
///         types 7 and 17, the record types with a fragment block and the trailing unknown of Fallout 76's PERK and
///         TERM: the game.</item>
///         <item>The byte order: the record's (the Xbox 360 Skyrim master is big-endian), passed by the caller.</item>
///     </list>
/// </summary>
internal sealed class VmadLayout
{
    private static readonly VmadLayout Skyrim = new(BethesdaGame.Skyrim, [4, 5], [1, 2], false, false,
        [
            ("INFO", VmadFragmentKind.Info),
            ("PACK", VmadFragmentKind.Package),
            ("SCEN", VmadFragmentKind.Scene),
            ("QUST", VmadFragmentKind.Quest),
            ("PERK", VmadFragmentKind.Indexed)
        ],
        []);

    private static readonly VmadLayout Fallout4 = new(BethesdaGame.Fallout4, [5, 6], [2], true, true,
        [
            ("INFO", VmadFragmentKind.Info),
            ("PACK", VmadFragmentKind.Package),
            ("SCEN", VmadFragmentKind.Scene),
            ("QUST", VmadFragmentKind.Quest),
            ("PERK", VmadFragmentKind.Indexed),
            ("TERM", VmadFragmentKind.Indexed)
        ],
        []);

    private static readonly VmadLayout Fallout76 = new(BethesdaGame.Fallout76, [6], [2], true, true,
        [
            ("INFO", VmadFragmentKind.Info),
            ("PACK", VmadFragmentKind.Package),
            ("SCEN", VmadFragmentKind.Scene),
            ("QUST", VmadFragmentKind.Quest),
            ("PERK", VmadFragmentKind.Indexed),
            ("TERM", VmadFragmentKind.Indexed)
        ],
        ["PERK", "TERM"]);

    private static readonly VmadLayout Starfield = new(BethesdaGame.Starfield, [6], [2], true, true,
        [
            ("INFO", VmadFragmentKind.Info),
            ("PACK", VmadFragmentKind.Package),
            ("SCEN", VmadFragmentKind.Scene),
            ("QUST", VmadFragmentKind.Quest),
            ("PERK", VmadFragmentKind.Indexed),
            ("TERM", VmadFragmentKind.Indexed),
            ("TMLM", VmadFragmentKind.Indexed)
        ],
        []);

    private readonly (string RecordType, VmadFragmentKind Kind)[] _fragmentTypes;
    private readonly short[] _objectFormats;
    private readonly string[] _trailingUnknownTypes;
    private readonly short[] _versions;

    private VmadLayout(BethesdaGame game, short[] versions, short[] objectFormats, bool fragmentHeadIsScript,
        bool hasStructs, (string RecordType, VmadFragmentKind Kind)[] fragmentTypes, string[] trailingUnknownTypes)
    {
        Game = game;
        _versions = versions;
        _objectFormats = objectFormats;
        FragmentHeadIsScript = fragmentHeadIsScript;
        HasStructs = hasStructs;
        _fragmentTypes = fragmentTypes;
        _trailingUnknownTypes = trailingUnknownTypes;
    }

    /// <summary>The game this layout belongs to.</summary>
    internal BethesdaGame Game { get; }

    /// <summary>
    ///     False: Skyrim's fragment block names a file (a length string); true: Fallout 4 and later store a whole
    ///     script entry there.
    /// </summary>
    internal bool FragmentHeadIsScript { get; }

    /// <summary>Property types 7 (Struct) and 17 (array of Struct): Fallout 4 and later.</summary>
    internal bool HasStructs { get; }

    /// <summary>The versions measured for the game, for the refusal's text.</summary>
    internal IReadOnlyList<short> Versions => _versions;

    /// <summary>The object formats measured for the game, for the refusal's text.</summary>
    internal IReadOnlyList<short> ObjectFormats => _objectFormats;

    /// <summary>The game's layout, or null for a game without VMAD (Morrowind to New Vegas, the classics).</summary>
    internal static VmadLayout? For(BethesdaGame game) => game switch
    {
        BethesdaGame.Skyrim => Skyrim,
        BethesdaGame.Fallout4 => Fallout4,
        BethesdaGame.Fallout76 => Fallout76,
        BethesdaGame.Starfield => Starfield,
        _ => null
    };

    /// <summary>Whether the game's retail masters hold this version.</summary>
    internal bool AcceptsVersion(short version) => Array.IndexOf(_versions, version) >= 0;

    /// <summary>Whether the game's retail masters hold this object format.</summary>
    internal bool AcceptsObjectFormat(short format) => Array.IndexOf(_objectFormats, format) >= 0;

    /// <summary>The fragment block a record type carries in this game, or null when it carries none.</summary>
    internal VmadFragmentKind? FragmentKindOf(string recordType)
    {
        foreach (var (type, kind) in _fragmentTypes)
        {
            if (string.Equals(type, recordType, StringComparison.Ordinal))
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>
    ///     Whether bytes after the fragments are kept as xEdit's trailing unknown (Fallout 76 PERK and TERM: Cited
    ///     wbDefinitionsFO76.pas 5538-5545; Measured 37 of 51 SeventySix.esm PERK VMADs end with 03 00).
    /// </summary>
    internal bool KeepsTrailingUnknown(string recordType) => Array.IndexOf(_trailingUnknownTypes, recordType) >= 0;
}
