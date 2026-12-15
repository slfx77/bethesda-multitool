using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

public sealed record AudioCatalogResponse(byte Number, string? Text)
{
    /// <summary>Starfield's WEM File ID, whose low 24 bits name the voice file; null for other games.</summary>
    public uint? MediaId { get; init; }

    /// <summary>The plugin whose voice folder holds it (<see cref="DialogueAudioIndex.MediaOwner" />).</summary>
    public string? MediaPlugin { get; init; }
}
public sealed record AudioCatalogInfo(string Plugin, uint FormId, string Source, long Offset,
    IReadOnlyList<AudioCatalogResponse> Responses);
public sealed record AudioCatalogMatch(string Source, long Offset, string? Text);
public sealed record AudioCatalogRow(string Path, string Source, string? Plugin, string? VoiceType,
    uint? OriginalInfoFormId, byte? ResponseNumber, string State, bool AmbiguousAudio,
    IReadOnlyList<AudioCatalogMatch> Matches, IReadOnlyList<string> LipPaths)
{
    /// <summary>Starfield: the media number the file is named by; null for every other game.</summary>
    public uint? MediaId { get; init; }
}

/// <summary>Joins archive identities to explicit original plugin records, preserving orphan entries.</summary>
public static class DialogueAudioCatalog
{
    /// <summary>
    ///     One plugin's INFO records as the catalog joins them: each under the plugin that adds it, with its responses'
    ///     numbers and text, and for Starfield their media numbers.
    /// </summary>
    /// <remarks>
    ///     A record whose slot the header does not list is left out, except a Starfield medium or small plugin's own
    ///     record, whose high byte is 0xFD or 0xFE.
    /// </remarks>
    /// <param name="path">The plugin's path, shown as the matches' source.</param>
    /// <param name="owners">The plugin's masters in order, then the plugin itself.</param>
    /// <param name="dialogues">The plugin's INFO records with the plugin's own FormIDs.</param>
    internal static IEnumerable<AudioCatalogInfo> Records(string path, IReadOnlyList<string> owners,
        IEnumerable<DialogueRecord> dialogues)
    {
        ArgumentNullException.ThrowIfNull(owners);
        ArgumentNullException.ThrowIfNull(dialogues);
        var source = Path.GetFullPath(path);
        foreach (var info in dialogues)
        {
            var slot = (int)(info.FormId >> 24);
            if (slot >= owners.Count && slot is not (0xFD or 0xFE)) { continue; }
            yield return new AudioCatalogInfo(owners[Math.Min(slot, owners.Count - 1)], info.FormId, source,
                info.Offset, info.Responses.Select(response => new AudioCatalogResponse(response.ResponseNumber,
                    response.Text)
                {
                    MediaId = response.Starfield?.WemFileId,
                    MediaPlugin = response.Starfield is { } media
                        ? DialogueAudioIndex.MediaOwner(media.WemFileId, owners)
                        : null
                }).ToArray());
        }
    }

    public static IReadOnlyList<AudioCatalogRow> Build(IEnumerable<GameFileEntry> assets,
        IEnumerable<AudioCatalogInfo> records, IEnumerable<string> suppliedPlugins,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entries = assets.ToArray();
        var index = DialogueAudioIndex.Create(entries, cancellationToken);
        var parsed = index.Entries.ToArray();
        var media = index.MediaEntries.ToArray();
        var parsedPaths = parsed.Concat(media).Select(entry => (entry.Audio.Path, entry.Audio.Source)).ToHashSet();
        var plugins = suppliedPlugins.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var catalog = records as IReadOnlyCollection<AudioCatalogInfo> ?? [.. records];
        var infos = catalog.GroupBy(record => Key(record.Plugin, record.FormId))
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        var rows = new List<AudioCatalogRow>();
        foreach (var entry in parsed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hasInfo = infos.TryGetValue(Key(entry.Plugin, entry.OriginalInfoFormId), out var candidates);
            var matches = (candidates ?? []).SelectMany(info => info.Responses
                .Where(response => response.Number == entry.ResponseNumber)
                .Select(response => new AudioCatalogMatch(info.Source, info.Offset, response.Text)))
                .Distinct().OrderBy(match => match.Source, StringComparer.Ordinal).ThenBy(match => match.Offset).ToArray();
            var audioCount = index.Resolve(new DialogueAudioIdentity(entry.Plugin, entry.OriginalInfoFormId,
                entry.ResponseNumber, entry.VoiceType)).Candidates.Count;
            var state = matches.Length > 1 ? "ambiguous" : matches.Length == 1 ? "matched"
                : hasInfo ? "unmatched-response" : plugins.Contains(entry.Plugin) ? "unmatched-info" : "unavailable-plugin";
            rows.Add(new(entry.Audio.Path, entry.Audio.Source, entry.Plugin, entry.VoiceType,
                entry.OriginalInfoFormId, entry.ResponseNumber, state, audioCount > 1, matches,
                entry.LipCompanions.Select(lip => $"{lip.Source}:{lip.Path}").ToArray()));
        }
        if (media.Length > 0)
        {
            AddMediaRows(rows, index, media, catalog, plugins, cancellationToken);
        }
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (parsedPaths.Contains((entry.Path, entry.Source)) ||
                !entry.Path.Replace('\\', '/').StartsWith("sound/voice/", StringComparison.OrdinalIgnoreCase) ||
                !DialogueAudioIndex.IsAudioExtension(Path.GetExtension(entry.Path))) continue;
            rows.Add(new(entry.Path, entry.Source, null, null, null, null, "unparsed-name", false, [], []));
        }
        return rows.OrderBy(row => row.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Source, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    ///     Joins Starfield's voice files to the responses that name their media number. A file one response names takes
    ///     that INFO's FormID; Starfield stores no response number, so none is written.
    /// </summary>
    private static void AddMediaRows(List<AudioCatalogRow> rows, DialogueAudioIndex index,
        IReadOnlyList<DialogueAudioCandidate> media, IEnumerable<AudioCatalogInfo> records, HashSet<string> plugins,
        CancellationToken cancellationToken)
    {
        var lines = records.SelectMany(static info => info.Responses
                .Where(static response => response is { MediaId: not null, MediaPlugin: not null })
                .Select(response => (Info: info, Response: response)))
            .GroupBy(static line => Key(line.Response.MediaPlugin!, line.Response.MediaId!.Value))
            .ToDictionary(static group => group.Key, static group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        foreach (var entry in media)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var named = lines.GetValueOrDefault(Key(entry.Plugin, entry.MediaId!.Value)) ?? [];
            var matches = named.Select(static line =>
                    new AudioCatalogMatch(line.Info.Source, line.Info.Offset, line.Response.Text))
                .Distinct().OrderBy(static match => match.Source, StringComparer.Ordinal)
                .ThenBy(static match => match.Offset).ToArray();
            var state = matches.Length switch
            {
                > 1 => "ambiguous",
                1 => "matched",
                _ => plugins.Contains(entry.Plugin) ? "unmatched-media" : "unavailable-plugin"
            };
            var copies = index.Resolve(new DialogueAudioIdentity(entry.Plugin, 0, 0, entry.VoiceType)
            {
                MediaId = entry.MediaId
            }).Candidates.Count;
            rows.Add(new AudioCatalogRow(entry.Audio.Path, entry.Audio.Source, entry.Plugin, entry.VoiceType,
                matches.Length == 1 ? named[0].Info.FormId : null, null, state, copies > 1, matches, [])
            {
                MediaId = entry.MediaId
            });
        }
    }

    private static string Key(string plugin, uint formId) => $"{plugin}/{formId & 0x00FFFFFF:X6}";
}
