using BethesdaMultitool.Core.Formats.Esm.Runtime;

namespace BethesdaMultitool.Core.Formats.Esm.Records;

/// <summary>
///     Constants for runtime Editor ID extraction: FormType-to-offset mappings for
///     TESFullName fields and INFO record prompt offsets.
///     FormType byte values from PDB ENUM_FORM_ID. Offsets from the MemDebug PDB class layouts.
/// </summary>
internal static class EsmEditorIdConstants
{
    /// <summary>
    ///     Offset of the prompt/dialogue text BSStringT within an INFO record's TESForm.
    /// </summary>
    internal const int InfoPromptOffset = 44;

    /// <summary>
    ///     Maps every runtime FormType byte value (ENUM_FORM_ID) whose class has the base TESFullName to the offset of
    ///     that base's BSStringT. The offset counts from the whole object: MSTT and FLOR map values point at interior
    ///     TESForm subobjects (+20 and +12), so callers must rebase before adding it.
    /// </summary>
    internal static readonly IReadOnlyDictionary<byte, int> FullNameOffsetByFormType = PdbStructLayouts.Layouts
        .Values.SelectMany(static layout => layout.Fields, static (layout, field) => (layout.FormType, Field: field))
        .Where(static pair => pair.Field is { Name: "cFullName", Owner: "TESFullName" })
        .ToDictionary(static pair => pair.FormType, static pair => pair.Field.Offset);
}
