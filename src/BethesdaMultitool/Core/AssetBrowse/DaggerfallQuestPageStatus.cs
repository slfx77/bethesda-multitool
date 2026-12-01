using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Inspection;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Everything a Daggerfall quest page says that is not the quest document itself: its status line, its links note,
///     the documents it shows for a preparation that produced no quest, and the messages of its hosts and links, all
///     as resource-keyed <see cref="DocumentText" /> (<c>DaggerfallQuestPage_*</c> in
///     <c>Strings/en-US/Resources.resw</c>, every one listed in <see cref="ResourceKeys" />). File names, sources and
///     reasons are raw text and never translated.
/// </summary>
/// <remarks>
///     The documents here carry no references, so nothing on them navigates. Each has its own inspection domain (the
///     host's identity, the opening's generation, the file or quest name), never the quest document's.
/// </remarks>
internal static class DaggerfallQuestPageStatus
{
    /// <summary>The inspection domain's granularity identity of a status document (no occurrence).</summary>
    internal const string Granularity = "daggerfall.quest.status";

    /// <summary>The automation name of the page's status line.</summary>
    internal const string StatusNameKey = Prefix + "StatusName";

    /// <summary>The automation name of the page's details view.</summary>
    internal const string DetailsNameKey = Prefix + "DetailsName";

    private const string Prefix = "DaggerfallQuestPage_";

    /// <summary>
    ///     Every resource key the page and its hosts use, so a test can hold the English resources to all of them; each
    ///     takes the arguments its use passes.
    /// </summary>
    internal static IReadOnlyList<string> ResourceKeys { get; } =
    [
        Key("Preparing"), Key("ReadFrom"), Key("AbsentObserved"), Key("StatusPair"), Key("CaptionUnavailable"),
        Key("CaptionInvalid"), Key("CaptionBusy"), Key("CaptionCleanup"), Key("CaptionRetired"), Key("CaptionFailed"),
        Key("FactProgram"), Key("FactText"), Key("ComponentReadable"), Key("ComponentAbsent"),
        Key("ComponentUnavailable"), Key("ComponentInvalid"), Key("ComponentNotPrepared"), Key("NoSource"),
        Key("NoQuestFiles"), Key("AmbiguousQuestFiles"), Key("LinkStale"), Key("LinkMapsNotRouted"), Key("LinkNoWorld"),
        Key("LinkMapNotListed"), Key("LinkMapNoView"), Key("LinkMapNoViewNoReason"), Key("LinkAssetMissing"),
        Key("LinkNotAvailable"), Key("RefusedRecords"), Key("RefusedPlaces"), Key("RefusedMovies"),
        Key("RefusedMovieMissing"), Key("RefusedFaces"), Key("RefusedFaceMissing"), Key("RefusedSounds"),
        Key("NotePair"), StatusNameKey, DetailsNameKey
    ];

    /// <summary>The status line while a quest is read.</summary>
    /// <param name="fileName">The selected file.</param>
    /// <returns>The text.</returns>
    internal static DocumentText Preparing(string fileName) => Text("Preparing", fileName);

    /// <summary>
    ///     The status line of a prepared quest: where each half was actually read from (its own layer's provenance,
    ///     which need not be the selected file's), named as the game's data names it
    ///     (<see cref="DaggerfallQuestGamePath.FolderOf" />), or that it was observed absent, the program first.
    /// </summary>
    /// <param name="preview">A prepared preview.</param>
    /// <returns>The text, or null when neither half has readable or absent evidence.</returns>
    /// <exception cref="ArgumentNullException">The preview is null.</exception>
    internal static DocumentText? StatusLine(DaggerfallQuestPreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        var program = Evidence(preview.Program);
        var text = Evidence(preview.Text);
        if (program is null || text is null)
            return program ?? text;
        return Text("StatusPair", program, text);
    }

    /// <summary>
    ///     The page for a preparation that produced no quest (unavailable, outside the page's limits, busy, cleanup
    ///     required, retired): a caption naming the status, a fact per half and the service's reason as the note.
    /// </summary>
    /// <param name="preview">The preview.</param>
    /// <param name="identity">The host's document identity.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static StructuredDocument StatusDocument(DaggerfallQuestPreview preview, object identity)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(identity);
        var facts = new List<DocumentProperty>();
        AddComponent(facts, "FactProgram", preview.Program);
        AddComponent(facts, "FactText", preview.Text);
        return new StructuredDocument(Domain(identity, preview.SourceGeneration, preview.SelectedPath),
            DocumentText.Raw(EnginePath.FileName(preview.SelectedPath)), caption: Caption(preview), facts: facts,
            note: DocumentText.Raw(Shown(preview.Reason)));
    }

    /// <summary>
    ///     The reasons <see cref="StatusDocument" /> shows with a local path named by its last name, as the reader
    ///     wrote them, for the host to log whole (the page never shows the drive path; the log keeps it): the
    ///     preview's reason, then each half's where the page shows it (unavailable, or outside the page's limits).
    /// </summary>
    /// <param name="preview">The preview.</param>
    /// <returns>The reasons in the page's order; none when the page shows every reason as written.</returns>
    /// <exception cref="ArgumentNullException">The preview is null.</exception>
    internal static List<string> ShortenedReasons(DaggerfallQuestPreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        var reasons = new List<string>();
        foreach (var reason in new[] { preview.Reason, ShownReason(preview.Program), ShownReason(preview.Text) })
        {
            if (reason is not null && !string.Equals(Shown(reason), reason, StringComparison.Ordinal))
            {
                reasons.Add(reason);
            }
        }

        return reasons;
    }

    /// <summary>The page for a preparation that faulted; the message is raw.</summary>
    /// <param name="fileName">The selected file.</param>
    /// <param name="failure">The fault.</param>
    /// <param name="identity">The host's document identity.</param>
    /// <param name="generation">The opening's generation.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static StructuredDocument FailureDocument(string fileName, Exception failure, object identity,
        long generation)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(failure);
        return new StructuredDocument(Domain(identity, generation, fileName), DocumentText.Raw(fileName),
            caption: Text("CaptionFailed", Shown(failure.Message)));
    }

    /// <summary>A page that only says something (no source, no quest files, an ambiguous quest).</summary>
    /// <param name="title">The raw title: the quest's or the file's name.</param>
    /// <param name="message">What the page says.</param>
    /// <param name="identity">The host's document identity.</param>
    /// <param name="generation">The opening's generation, or 0 without one.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static StructuredDocument MessageDocument(string title, DocumentText message, object identity,
        long generation)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        return new StructuredDocument(Domain(identity, generation, title), DocumentText.Raw(title), caption: message);
    }

    /// <summary>The Data pane has no Daggerfall opening to read the record's quest from.</summary>
    internal static DocumentText NoSource() => Text("NoSource");

    /// <summary>The opening's tree lists neither half of the record's quest.</summary>
    /// <param name="questName">The quest's name.</param>
    internal static DocumentText NoQuestFiles(string questName) => Text("NoQuestFiles", questName);

    /// <summary>More than one folder of the opening holds the record's quest.</summary>
    /// <param name="questName">The quest's name.</param>
    internal static DocumentText AmbiguousQuestFiles(string questName) => Text("AmbiguousQuestFiles", questName);

    /// <summary>A followed link belongs to an opening that is no longer current.</summary>
    internal static DocumentText LinkStale() => Text("LinkStale");

    /// <summary>Explore does not route Maps to the Assets pane for this source.</summary>
    internal static DocumentText LinkMapsNotRouted() => Text("LinkMapsNotRouted");

    /// <summary>The Maps viewer shows no Daggerfall world for this source.</summary>
    internal static DocumentText LinkNoWorld() => Text("LinkNoWorld");

    /// <summary>The Maps catalog does not list the entry a place link composes.</summary>
    /// <param name="entryId">The entry identity.</param>
    internal static DocumentText LinkMapNotListed(string entryId) => Text("LinkMapNotListed", entryId);

    /// <summary>
    ///     The Maps catalog lists the entry but it offers no view, with the adapter's reason when it states one.
    /// </summary>
    /// <param name="label">The entry's label.</param>
    /// <param name="reason">The adapter's reason, or null.</param>
    internal static DocumentText LinkMapNoView(string label, string? reason) => string.IsNullOrWhiteSpace(reason)
        ? Text("LinkMapNoViewNoReason", label)
        : Text("LinkMapNoView", label, reason);

    /// <summary>A movie's or face sheet's file is not in the opening's tree beside the quest.</summary>
    /// <param name="fileName">The file name.</param>
    internal static DocumentText LinkAssetMissing(string fileName) => Text("LinkAssetMissing", fileName);

    /// <summary>The link does not open from this page.</summary>
    internal static DocumentText LinkNotAvailable() => Text("LinkNotAvailable");

    /// <summary>
    ///     The page's links note: why the display-only links of each kind its host refused do not open (the policy, or
    ///     for a movie or a face sheet a file the opening's tree does not list beside the quest), one sentence per kind
    ///     in link-kind order, a movie's before a face sheet's. A link the install's data does not name says why in its
    ///     own label, so it is never counted here.
    /// </summary>
    /// <param name="refused">What the refused links would have opened (<c>DaggerfallQuestDocument.Refused</c>).</param>
    /// <param name="policy">The policy the page was prepared with.</param>
    /// <returns>The note, or null when the host refused no link.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static DocumentText? RefusedLinks(IReadOnlyList<DaggerfallQuestLinkTarget> refused,
        DaggerfallQuestLinkPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(refused);
        ArgumentNullException.ThrowIfNull(policy);
        DocumentText? note = null;
        var kinds = refused
            .Select(target => (target.Kind, Face: target.Kind == DaggerfallQuestLinkKind.Asset &&
                                                 DaggerfallQuestFaces.IsFaceSheet(target.FileName)))
            .Distinct().Order();
        foreach (var (kind, face) in kinds)
        {
            var reason = Refusal(kind, face, policy);
            note = note is null ? reason : Text("NotePair", note, reason);
        }

        return note;
    }

    private static DocumentText Refusal(DaggerfallQuestLinkKind kind, bool face, DaggerfallQuestLinkPolicy policy) =>
        kind switch
        {
            DaggerfallQuestLinkKind.Record => Text("RefusedRecords"),
            DaggerfallQuestLinkKind.MapLocation => Text("RefusedPlaces"),
            DaggerfallQuestLinkKind.Asset when face => Text(policy.Assets ? "RefusedFaceMissing" : "RefusedFaces"),
            DaggerfallQuestLinkKind.Asset => Text(policy.Assets ? "RefusedMovieMissing" : "RefusedMovies"),
            _ => Text("RefusedSounds")
        };

    private static DocumentText Caption(DaggerfallQuestPreview preview) => preview.Status switch
    {
        DaggerfallQuestPreparationStatus.InvalidInput => Text("CaptionInvalid", Shown(preview.Reason)),
        DaggerfallQuestPreparationStatus.Busy => Text("CaptionBusy"),
        DaggerfallQuestPreparationStatus.CleanupRequired => Text("CaptionCleanup"),
        DaggerfallQuestPreparationStatus.Retired => Text("CaptionRetired"),
        _ => Text("CaptionUnavailable", Shown(preview.Reason))
    };

    private static DocumentText? Evidence(DaggerfallQuestComponent? component)
    {
        if (component is null)
        {
            return null;
        }

        // The folder or archive by the name the game's data gives it, never its location on this computer.
        return component.Availability switch
        {
            DaggerfallQuestAvailability.Readable => Text("ReadFrom", FileName(component),
                DaggerfallQuestGamePath.FolderOf(component)),
            DaggerfallQuestAvailability.AbsentObserved => Text("AbsentObserved", FileName(component)),
            _ => null
        };
    }

    private static void AddComponent(List<DocumentProperty> facts, string name, DaggerfallQuestComponent? component)
    {
        if (component is not null)
            facts.Add(new DocumentProperty(Text(name, FileName(component)), Availability(component)));
    }

    private static DocumentText Availability(DaggerfallQuestComponent component) => component.Availability switch
    {
        DaggerfallQuestAvailability.Readable => Text("ComponentReadable", DaggerfallQuestGamePath.FolderOf(component),
            component.ByteLength ?? 0),
        DaggerfallQuestAvailability.AbsentObserved => Text("ComponentAbsent"),
        DaggerfallQuestAvailability.Unavailable => Text("ComponentUnavailable", Shown(component.Reason)),
        DaggerfallQuestAvailability.InvalidInput => Text("ComponentInvalid", Shown(component.Reason)),
        _ => Text("ComponentNotPrepared")
    };

    private static string FileName(DaggerfallQuestComponent component) => EnginePath.FileName(component.VirtualPath);

    private static InspectionDomain Domain(object identity, long generation, string catalog)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return new InspectionDomain(identity, generation, catalog, DaggerfallQuestDocument.Provider, Granularity, 0);
    }

    private static string Key(string name) => Prefix + name;

    /// <summary>
    ///     A reader's reason as the page shows it: a local path in it is named by its last name, as the page names a
    ///     source (<see cref="DaggerfallQuestGamePath" />), never by its location on this computer
    ///     (<see cref="SourcePathDisplay" />).
    /// </summary>
    private static string Shown(string reason) => SourcePathDisplay.Shorten(reason, null);

    /// <summary>A half's reason where the page shows it (<see cref="Availability" />), else null.</summary>
    private static string? ShownReason(DaggerfallQuestComponent? component) =>
        component is { Availability: DaggerfallQuestAvailability.Unavailable }
            or { Availability: DaggerfallQuestAvailability.InvalidInput }
            ? component.Reason
            : null;

    private static DocumentText Text(string name, params object?[] arguments) =>
        DocumentText.Resource(Prefix + name, arguments);
}
