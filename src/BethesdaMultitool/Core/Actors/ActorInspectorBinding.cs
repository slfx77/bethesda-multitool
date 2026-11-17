using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Actors;

/// <summary>
///     The Actors browser of a plugin whose game is classified and is not Skyrim (seen on Fallout 3 and New Vegas) is
///     published from the structural record index before the semantic parse ends. Its inspector binds once the parsed
///     records exist, and again whenever the effective records are another collection.
/// </summary>
internal static class ActorInspectorBinding
{
    /// <summary>True when an inspector must be (re)created for <paramref name="effectiveRecords" />.</summary>
    internal static bool NeedsBinding(ActorInspector? inspector, RecordCollection? effectiveRecords) =>
        effectiveRecords is not null && (inspector is null || !ReferenceEquals(inspector.Records, effectiveRecords));
}
