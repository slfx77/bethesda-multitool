using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Minidump;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     What the dialogue provenance reads of a memory dump: its bytes, its length, its memory regions and how a FormID
///     in a recovered result script is named (EditorID first, then full name; null for none). A parse gives one from
///     its <see cref="RecordParserContext" /> (<see cref="From" />); the Dialogue tab builds one from the session it
///     keeps, which retains no parser context (DUMP-PROVENANCE-GUI).
/// </summary>
/// <param name="Accessor">The dump's bytes, or null when none are mapped.</param>
/// <param name="FileSize">The dump's length in bytes.</param>
/// <param name="MinidumpInfo">The dump's memory regions, or null for a source that is not a dump.</param>
/// <param name="ResolveFormName">Names a FormID referenced by a recovered result script.</param>
internal sealed record DumpMemoryView(
    IMemoryAccessor? Accessor,
    long FileSize,
    MinidumpInfo? MinidumpInfo,
    Func<uint, string?> ResolveFormName)
{
    /// <summary>The view of a parse's context: its accessor, its length, its regions and its own name lookup.</summary>
    internal static DumpMemoryView From(RecordParserContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new DumpMemoryView(context.Accessor, context.FileSize, context.MinidumpInfo, context.ResolveFormName);
    }
}
