using System.Globalization;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     An actor tile's text in the display language: a one-line caption of FormID, Editor ID and race (or creature type)
///     under the tile, and the full metadata its tooltip and screen readers announce. Pure formatting over the list row and
///     the caller's race-name lookup; the Actors list rows already carry everything else.
/// </summary>
internal static class ActorGalleryText
{
    /// <summary>The caption: <c>{0} · {1} · {2}</c> (FormID, Editor ID, race or creature type).</summary>
    internal const string CaptionKey = "ActorGallery_Caption";

    /// <summary>Shown for a row without an Editor ID.</summary>
    internal const string NoEditorIdKey = "ActorGallery_NoEditorId";

    /// <summary>The caption's race when only its FormID is known: <c>race {0}</c>.</summary>
    internal const string RaceFormIdKey = "ActorGallery_RaceFormId";

    /// <summary>The caption's race when nothing is known about it.</summary>
    internal const string RaceUnknownKey = "ActorGallery_RaceUnknown";

    /// <summary>A metadata value nothing states.</summary>
    internal const string UnknownKey = "ActorGallery_Unknown";

    /// <summary>An NPC tile's metadata: name, FormID, Editor ID and race, one per line.</summary>
    internal const string NpcMetadataKey = "ActorGallery_NpcMetadata";

    /// <summary>A creature tile's metadata: name, FormID, Editor ID and creature type, one per line.</summary>
    internal const string CreatureMetadataKey = "ActorGallery_CreatureMetadata";

    /// <summary>A FormID as the Actors tab prints it: eight uppercase hexadecimal digits.</summary>
    /// <param name="formId">The FormID.</param>
    /// <returns>The text.</returns>
    internal static string FormId(uint formId)
    {
        return formId.ToString("X8", CultureInfo.InvariantCulture);
    }

    /// <summary>The one-line caption under a tile.</summary>
    /// <param name="actor">The list row.</param>
    /// <param name="raceName">Resolves a race FormID to its display name, or returns null.</param>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>FormID, Editor ID and race (NPC) or creature type (creature).</returns>
    internal static string Caption(NpcListItem actor, Func<uint, string?> raceName, IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(raceName);
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Format(CaptionKey, FormId(actor.FormId), EditorId(actor, catalog),
            CaptionKind(actor, raceName, catalog));
    }

    /// <summary>The complete metadata a tooltip and a screen reader present for a tile.</summary>
    /// <param name="actor">The list row.</param>
    /// <param name="displayName">The tile's name, as the list shows it.</param>
    /// <param name="raceName">Resolves a race FormID to its display name, or returns null.</param>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>One field per line.</returns>
    internal static string Metadata(NpcListItem actor, string displayName, Func<uint, string?> raceName,
        IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentNullException.ThrowIfNull(raceName);
        ArgumentNullException.ThrowIfNull(catalog);
        if (actor.IsCreature)
        {
            return catalog.Format(CreatureMetadataKey, displayName, FormId(actor.FormId), EditorId(actor, catalog),
                actor.CreatureTypeName ?? catalog.GetString(UnknownKey));
        }

        return catalog.Format(NpcMetadataKey, displayName, FormId(actor.FormId), EditorId(actor, catalog),
            MetadataRace(actor, raceName, catalog));
    }

    /// <summary>The row's Editor ID, or the localized note that it has none.</summary>
    private static string EditorId(NpcListItem actor, IStringCatalog catalog)
    {
        return string.IsNullOrWhiteSpace(actor.EditorId) ? catalog.GetString(NoEditorIdKey) : actor.EditorId;
    }

    /// <summary>The caption's third field.</summary>
    private static string CaptionKind(NpcListItem actor, Func<uint, string?> raceName, IStringCatalog catalog)
    {
        if (actor.IsCreature)
        {
            return actor.CreatureTypeName ?? catalog.GetString(UnknownKey);
        }

        if (RaceName(actor, raceName) is { } name)
        {
            return name;
        }

        return actor.RaceFormId is { } race
            ? catalog.Format(RaceFormIdKey, FormId(race))
            : catalog.GetString(RaceUnknownKey);
    }

    /// <summary>The metadata's race: its name, else its FormID, else unknown.</summary>
    private static string MetadataRace(NpcListItem actor, Func<uint, string?> raceName, IStringCatalog catalog)
    {
        if (RaceName(actor, raceName) is { } name)
        {
            return name;
        }

        return actor.RaceFormId is { } race ? FormId(race) : catalog.GetString(UnknownKey);
    }

    /// <summary>The resolved race name, or null when the row has no race or the lookup knows none.</summary>
    private static string? RaceName(NpcListItem actor, Func<uint, string?> raceName)
    {
        return actor.RaceFormId is { } race && raceName(race) is { Length: > 0 } name ? name : null;
    }
}
