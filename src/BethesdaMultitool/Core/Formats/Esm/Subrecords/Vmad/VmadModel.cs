namespace BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;

// The VMAD read model. Records only, outside the Models namespace and without IReflectedEsmModel: nothing walks
// them by reflection, and EsmModelTrimmingMarkerTests forbids the marker outside that namespace.

/// <summary>Whether a VMAD read to its last byte (Complete) or stopped with a stated reason (Partial).</summary>
internal enum VmadReadStatus
{
    Complete,
    Partial
}

/// <summary>Papyrus property types as the VMAD stores them (xEdit wbPropTypeEnum, Cited).</summary>
internal enum VmadPropertyType : byte
{
    None = 0,
    Object = 1,
    String = 2,
    Int32 = 3,
    Float = 4,
    Bool = 5,
    Variable = 6,
    Struct = 7,
    ObjectArray = 11,
    StringArray = 12,
    Int32Array = 13,
    FloatArray = 14,
    BoolArray = 15,
    VariableArray = 16,
    StructArray = 17
}

/// <summary>Which slot of its block a fragment fills.</summary>
internal enum VmadFragmentSlot
{
    Begin,
    End,
    Change,
    Stage,
    PhaseStart,
    PhaseCompletion,
    PhaseOther,
    Indexed
}

/// <summary>
///     One VMAD as read. <see cref="Version" /> and <see cref="ObjectFormat" /> are null when the payload is too short
///     to hold them (0 to 3 bytes): nothing is invented. Partial: <see cref="Scripts" /> holds the scripts completed
///     before the failing element, <see cref="Problem" /> the reason with the failing byte, <see cref="BytesRead" />
///     where the shown elements end (the script count and each completed script; a fragment block that does not read
///     is dropped whole) and <see cref="Unread" /> every byte from there to the end, so the elements shown and the
///     unread bytes are the whole subrecord; nothing after a failure is guessed.
/// </summary>
internal sealed record VmadData(
    short? Version,
    short? ObjectFormat,
    IReadOnlyList<VmadScript> Scripts,
    VmadFragments? Fragments,
    VmadReadStatus Status,
    string? Problem,
    int BytesRead,
    byte[] Unread);

/// <summary>An attached script: name, status byte (0 local, 1 inherited, 2 removed, 3 both), properties.</summary>
internal sealed record VmadScript(string Name, byte Status, IReadOnlyList<VmadProperty> Properties);

/// <summary>A script property: name, stored type, status byte (1 edited, 3 removed) and value.</summary>
internal sealed record VmadProperty(string Name, VmadPropertyType Type, byte Status, VmadValue Value);

/// <summary>A property value; the derived record says which shape.</summary>
internal abstract record VmadValue;

/// <summary>Type 0: no bytes.</summary>
internal sealed record VmadNoneValue : VmadValue;

/// <summary>Type 1 and the elements of type 11: a FormID and an alias index (-1: no alias).</summary>
internal sealed record VmadObjectValue(uint FormId, short Alias) : VmadValue;

/// <summary>Type 2 and the elements of type 12: the string as stored (UTF-8).</summary>
internal sealed record VmadStringValue(string Text) : VmadValue;

/// <summary>Type 3 and the elements of type 13.</summary>
internal sealed record VmadIntValue(int Value) : VmadValue;

/// <summary>Type 4 and the elements of type 14.</summary>
internal sealed record VmadFloatValue(float Value) : VmadValue;

/// <summary>Type 5 and the elements of type 15: the stored byte (0 False, 1 True, else kept as stored).</summary>
internal sealed record VmadBoolValue(byte Stored) : VmadValue;

/// <summary>Type 7 and the elements of type 17: the struct's members, each read as a property.</summary>
internal sealed record VmadStructValue(IReadOnlyList<VmadProperty> Members) : VmadValue;

/// <summary>Types 11 to 15 and 17: the elements in stored order.</summary>
internal sealed record VmadArrayValue(IReadOnlyList<VmadValue> Elements) : VmadValue;

/// <summary>
///     A record's fragment block. <see cref="Script" /> is Skyrim's file name (Status 0, no properties) or Fallout 4
///     and later's script entry (its name empty, with no status or properties, when a quest stores none).
/// </summary>
internal sealed record VmadFragments(
    VmadFragmentKind Kind,
    sbyte ExtraBindDataVersion,
    VmadScript Script,
    IReadOnlyList<VmadFragment> Items,
    IReadOnlyList<VmadQuestAlias> Aliases,
    byte[] TrailingUnknown);

/// <summary>
///     One fragment. Index: the stage, phase or fragment index (-1 for Begin, End and Change); EntryIndex: a stage's
///     log entry index (s32), a PhaseOther's flag byte, else 0.
/// </summary>
internal sealed record VmadFragment(
    VmadFragmentSlot Slot,
    int Index,
    int EntryIndex,
    string ScriptName,
    string FunctionName);

/// <summary>A quest alias's scripts: the alias object, its own version and object format words.</summary>
internal sealed record VmadQuestAlias(
    VmadObjectValue Alias,
    short Version,
    short ObjectFormat,
    IReadOnlyList<VmadScript> Scripts);
