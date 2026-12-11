using System.Text;
using System.Text.Json;
using BethesdaAudioTranscriber.Models;
using BethesdaMultitool.Core.Utils;

namespace BethesdaAudioTranscriber.Services;

/// <summary>
///     Handles save/load/export of transcription projects as .fnvtranscript.json files. The file
///     lives in the data directory's <see cref="TranscriptSidecarStore" /> location, never in the
///     data directory itself.
/// </summary>
public static class TranscriptionFileService
{
    private const string FileName = TranscriptSidecarStore.TranscriptFileName;

    /// <summary>
    ///     Save a transcription project for the data directory.
    /// </summary>
    public static async Task SaveAsync(
        string dataDirectory,
        TranscriptionProject project,
        CancellationToken ct = default)
    {
        project.ModifiedAt = DateTimeOffset.UtcNow;
        var path = TranscriptSidecarStore.PathFor(dataDirectory, FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(project, TranscriptionJsonContext.Default.TranscriptionProject);
        await File.WriteAllTextAsync(path, json, ct);
    }

    /// <summary>
    ///     Load the transcription project for the data directory, if one exists. A project that an
    ///     earlier version saved inside the data directory is read as a fallback.
    /// </summary>
    public static async Task<TranscriptionProject?> LoadAsync(
        string dataDirectory,
        CancellationToken ct = default)
    {
        var path = TranscriptSidecarStore.FindExisting(dataDirectory, FileName);
        if (path is null)
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(path, ct);
        return JsonSerializer.Deserialize(json, TranscriptionJsonContext.Default.TranscriptionProject);
    }

    /// <summary>
    ///     Apply saved transcriptions to voice file entries (entries without ESM subtitles
    ///     get their text from saved data).
    /// </summary>
    public static void ApplyToEntries(TranscriptionProject project, List<VoiceFileEntry> entries)
    {
        var legacyKeysToRemove = new HashSet<string>();
        var unresolvedLegacyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in entries.GroupBy(static entry => entry.LegacyProjectKey, StringComparer.OrdinalIgnoreCase))
        {
            var sharesKey = group.Skip(1).Any();
            foreach (var entry in group)
            {
                entry.SharesLegacyProjectKey = sharesKey;
                if (!sharesKey)
                {
                    continue;
                }

                unresolvedLegacyKeys.Add(entry.LegacyProjectKey);
                unresolvedLegacyKeys.Add(entry.LegacyResponseKey);
                if (entry.ResponseIndex == 0)
                {
                    unresolvedLegacyKeys.Add(entry.FormId.ToString("X8"));
                }
            }
        }

        foreach (var entry in entries)
        {
            // Preserve original ESM text and mark ESM entries
            if (entry.SubtitleText != null && entry.TranscriptionSource == null)
            {
                entry.EsmSubtitleText = entry.SubtitleText;
                entry.TranscriptionSource = "esm";
            }

            // Always check for project overrides (even for ESM entries — a whisper
            // transcription on an ESM line must persist across reload).
            var occurrenceKey = entry.OccurrenceProjectKey;
            var hasOccurrence = project.Entries.TryGetValue(occurrenceKey, out var saved);
            entry.ProjectKey = entry.SharesLegacyProjectKey || hasOccurrence ? occurrenceKey : entry.LegacyProjectKey;
            var matchedKey = occurrenceKey;
            if (!hasOccurrence && !entry.SharesLegacyProjectKey)
            {
                saved = FindLegacyEntry(project, entry, out matchedKey);
            }

            if (saved != null)
            {
                entry.SubtitleText = saved.Text;
                entry.TranscriptionSource = saved.Source;

                // Migrate: ensure new-format key exists so each voice type
                // gets its own entry (legacy keys collapsed voice types).
                var newKey = entry.ProjectKey;
                if (matchedKey != newKey)
                {
                    legacyKeysToRemove.Add(matchedKey);

                    if (!project.Entries.ContainsKey(newKey))
                    {
                        project.Entries[newKey] = new TranscriptionEntry
                        {
                            Text = saved.Text,
                            Source = saved.Source,
                            WhisperModel = saved.WhisperModel,
                            VoiceType = entry.VoiceType,
                            SpeakerName = entry.SpeakerName ?? saved.SpeakerName,
                            QuestName = entry.QuestName ?? saved.QuestName,
                            TranscribedAt = saved.TranscribedAt
                        };
                    }
                }
            }
        }

        // Remove legacy keys that were migrated to new format
        foreach (var key in legacyKeysToRemove)
        {
            if (!unresolvedLegacyKeys.Contains(key))
            {
                project.Entries.Remove(key);
            }
        }
    }

    private static TranscriptionEntry? FindLegacyEntry(
        TranscriptionProject project, VoiceFileEntry entry, out string matchedKey)
    {
        // Current key format: voicetype|FormID_ResponseIndex
        matchedKey = entry.LegacyProjectKey;
        if (project.Entries.TryGetValue(matchedKey, out var saved))
        {
            return saved;
        }

        // Backward compat: legacy FormID_ResponseIndex key (no voice type)
        matchedKey = entry.LegacyResponseKey;
        if (project.Entries.TryGetValue(matchedKey, out saved))
        {
            return saved;
        }

        // Backward compat: legacy FormID-only key for response index 0
        if (entry.ResponseIndex == 0)
        {
            matchedKey = entry.FormId.ToString("X8");
            if (project.Entries.TryGetValue(matchedKey, out saved))
            {
                return saved;
            }
        }

        matchedKey = "";
        return null;
    }

    /// <summary>
    ///     Clear all transcription entries with a given source (e.g., "whisper") from
    ///     both the project dictionary and in-memory voice file entries.
    /// </summary>
    public static int ClearBySource(
        TranscriptionProject project,
        List<VoiceFileEntry> entries,
        string source)
    {
        var keysToRemove = project.Entries
            .Where(kv => kv.Value.Source == source)
            .Select(kv => kv.Key)
            .ToList();

        foreach (var key in keysToRemove)
        {
            project.Entries.Remove(key);
        }

        foreach (var entry in entries.Where(e => e.TranscriptionSource == source))
        {
            // Restore ESM text if available, otherwise clear completely
            if (entry.EsmSubtitleText != null)
            {
                entry.SubtitleText = entry.EsmSubtitleText;
                entry.TranscriptionSource = "esm";
            }
            else
            {
                entry.SubtitleText = null;
                entry.TranscriptionSource = null;
            }
        }

        return keysToRemove.Count;
    }

    /// <summary>
    ///     Export all transcriptions as CSV.
    /// </summary>
    public static async Task ExportCsvAsync(
        string outputPath,
        TranscriptionProject project,
        List<VoiceFileEntry>? entries = null,
        bool includeEsm = false,
        CancellationToken ct = default)
    {
        var rows = BuildExportRows(project, entries, includeEsm);

        var sb = new StringBuilder();
        // The model columns identify the model by name, hash and size; no local path is exported.
        sb.AppendLine("File,FormID,VoiceType,Speaker,Quest,Source,Text,ModelName,ModelSha256,ModelBytes");

        foreach (var r in rows)
        {
            sb.AppendLine(
                $"{Escape(r.FilePath)},{r.FormId},{Escape(r.VoiceType)},{Escape(r.Speaker)},{Escape(r.Quest)},{r.Source},{Escape(r.Text)}," +
                $"{Escape(r.WhisperModel?.Name)},{r.WhisperModel?.Sha256},{r.WhisperModel?.Bytes}");
        }

        await File.WriteAllTextAsync(outputPath, sb.ToString(), ct);
    }

    /// <summary>
    ///     Export all transcriptions as plain text, grouped by quest and speaker.
    /// </summary>
    public static async Task ExportTextAsync(
        string outputPath,
        TranscriptionProject project,
        List<VoiceFileEntry>? entries = null,
        bool includeEsm = false,
        CancellationToken ct = default)
    {
        var rows = BuildExportRows(project, entries, includeEsm);

        var sb = new StringBuilder();
        sb.AppendLine($"# {project.GameName} Transcriptions");
        sb.AppendLine($"# Exported: {DateTimeOffset.Now:yyyy-MM-dd HH:mm}");
        foreach (var model in rows.Select(row => row.WhisperModel).OfType<WhisperModelIdentity>().Distinct())
        {
            sb.AppendLine($"# Whisper model: {model.Name}; SHA-256: {model.Sha256}; bytes: {model.Bytes}");
        }
        sb.AppendLine();

        var byQuest = rows
            .GroupBy(r => r.Quest ?? "(No Quest)")
            .OrderBy(g => g.Key);

        foreach (var questGroup in byQuest)
        {
            sb.AppendLine($"## {questGroup.Key}");
            sb.AppendLine();

            var bySpeaker = questGroup
                .GroupBy(r => r.Speaker ?? "(Unknown Speaker)")
                .OrderBy(g => g.Key);

            foreach (var speakerGroup in bySpeaker)
            {
                sb.AppendLine($"### {speakerGroup.Key}");

                foreach (var r in speakerGroup)
                {
                    if (r.FilePath.Length > 0)
                        sb.AppendLine($"  [{r.FilePath}] {r.Text}");
                    else
                        sb.AppendLine($"  [{r.FormId}] {r.Text}");
                }

                sb.AppendLine();
            }
        }

        await File.WriteAllTextAsync(outputPath, sb.ToString(), ct);
    }

    /// <summary>
    ///     Build the unified export row list from project entries + optional ESM entries.
    /// </summary>
    private static List<ExportRow> BuildExportRows(
        TranscriptionProject project, List<VoiceFileEntry>? entries, bool includeEsm)
    {
        var pathLookup = BuildPathLookup(entries);
        var rows = new List<ExportRow>();

        // Project entries (whisper, manual, accepted)
        foreach (var (key, entry) in project.Entries)
        {
            rows.Add(new ExportRow(
                pathLookup?.GetValueOrDefault(key) ?? "",
                ExtractFormId(key),
                entry.VoiceType,
                entry.SpeakerName,
                entry.QuestName,
                entry.Source,
                entry.Text,
                entry.WhisperModel));
        }

        // ESM subtitle entries (only when checkbox is checked)
        if (includeEsm && entries != null)
        {
            // Only skip ESM entries that already have a project entry (whisper/manual override)
            var projectKeys = project.Entries.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var e in entries)
            {
                if (e.TranscriptionSource != "esm" || e.SubtitleText == null)
                    continue;

                var key = e.ProjectKey;
                if (projectKeys.Contains(key))
                    continue; // whisper/manual transcription takes priority

                rows.Add(new ExportRow(
                    e.BsaPath,
                    e.FormId.ToString("X8"),
                    e.VoiceType,
                    e.SpeakerName,
                    e.QuestName,
                    // Response-aware exports are safe at _2/_3/...; the converter
                    // quarantines legacy Source=esm rows because those files assigned
                    // INFO's first NAM1 to every response suffix.
                    "esm-response",
                    e.SubtitleText));
            }
        }

        rows.Sort((a, b) =>
        {
            var cmp = string.Compare(a.VoiceType, b.VoiceType, StringComparison.OrdinalIgnoreCase);
            return cmp != 0 ? cmp : string.Compare(a.FilePath, b.FilePath, StringComparison.OrdinalIgnoreCase);
        });

        return rows;
    }

    /// <summary>
    ///     Extract the 8-char hex FormID from a project key.
    ///     Handles legacy FormID and voice keys as well as voice keys with an occurrence suffix.
    /// </summary>
    private static string ExtractFormId(string key)
    {
        // New format: voicetype|FormID_ResponseIndex
        var pipeIdx = key.IndexOf('|');
        var segment = pipeIdx >= 0 ? key[(pipeIdx + 1)..] : key;

        // Strip _ResponseIndex suffix if present
        var underIdx = segment.IndexOf('_');
        return underIdx >= 0 ? segment[..underIdx] : segment;
    }

    /// <summary>
    ///     Build a lookup from project key → BSA path for export enrichment.
    /// </summary>
    private static Dictionary<string, string>? BuildPathLookup(List<VoiceFileEntry>? entries)
    {
        if (entries == null || entries.Count == 0)
            return null;

        var lookup = new Dictionary<string, string>(entries.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var group in entries.GroupBy(static entry => entry.LegacyProjectKey, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var entry in group)
            {
                lookup.TryAdd(entry.OccurrenceProjectKey, entry.BsaPath);
            }

            if (!group.Skip(1).Any())
            {
                lookup.TryAdd(group.Key, group.First().BsaPath);
            }
        }

        return lookup;
    }

    private static string Escape(string? value)
    {
        if (value == null)
        {
            return "";
        }

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }

    private readonly record struct ExportRow(
        string FilePath,
        string FormId,
        string? VoiceType,
        string? Speaker,
        string? Quest,
        string Source,
        string Text,
        WhisperModelIdentity? WhisperModel = null);
}
