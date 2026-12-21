using System.Globalization;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

/// <summary>Indexes voice directories by plugin, original INFO, response, voice identity, and provenance.</summary>
public sealed class DialogueAudioIndex
{
    /// <summary>The folders Oblivion Remastered keeps under a race and sex folder (measured in its archives).</summary>
    private static readonly HashSet<string> RemasterVoiceFolders = new(["altvoice", "beggar"],
        StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, List<DialogueAudioCandidate>> _entries;
    private readonly Dictionary<string, List<DialogueAudioCandidate>> _media;
    private readonly Dictionary<string, string[]> _sourcesByPlugin;

    /// <summary>Retains a completed immutable catalog index without owning the source filesystem.</summary>
    private DialogueAudioIndex(Dictionary<string, List<DialogueAudioCandidate>> entries,
        Dictionary<string, List<DialogueAudioCandidate>> media)
    {
        _entries = entries;
        _media = media;
        _sourcesByPlugin = entries.Values.Concat(media.Values).SelectMany(values => values)
            .GroupBy(candidate => candidate.Plugin, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Select(candidate => candidate.Audio.Source)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(), StringComparer.OrdinalIgnoreCase);
        Plugins = _sourcesByPlugin.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>
    ///     The plugin folders that hold a voice file, each once (case ignored), in name order: the Dialogue audio
    ///     box's Plugins list when neither a load order nor the line's header names a plugin (a capture).
    /// </summary>
    public IReadOnlyList<string> Plugins { get; }

    /// <summary>Catalogued voice source labels for the selected plugin folders.</summary>
    internal IReadOnlyList<string> SourcesForPlugins(IEnumerable<string> plugins) => plugins
        .SelectMany(plugin => _sourcesByPlugin.GetValueOrDefault(plugin) ?? [])
        .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    /// <summary>The voice files whose names hold an INFO and a response, by path, then source.</summary>
    public IEnumerable<DialogueAudioCandidate> Entries => Ordered(_entries);

    /// <summary>
    ///     Starfield's voice files, whose names hold a media number and no INFO
    ///     (<see cref="DialogueAudioCandidate.MediaId" />), by path, then source.
    /// </summary>
    public IEnumerable<DialogueAudioCandidate> MediaEntries => Ordered(_media);

    /// <summary>Builds a reusable metadata index without opening or decoding any audio payload.</summary>
    /// <param name="entries">The complete source catalog or its sound/voice subtree, with existing precedence applied.</param>
    /// <param name="cancellationToken">Cancels enumeration and index construction.</param>
    /// <returns>An index retaining alternate voices, filename stems, and source provenance.</returns>
    /// <exception cref="InvalidDataException">More than 500,000 voice entries are supplied.</exception>
    public static DialogueAudioIndex Create(IEnumerable<GameFileEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        cancellationToken.ThrowIfCancellationRequested();
        var audio = new List<DialogueAudioCandidate>();
        var media = new Dictionary<string, List<DialogueAudioCandidate>>(StringComparer.OrdinalIgnoreCase);
        var lips = new Dictionary<string, List<GameFileEntry>>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<(string Path, string Source)>();
        var count = 0;
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = AssetPath.Normalize(entry.Path);
            var parts = path.Split('/');
            if (parts.Length is not (5 or 6 or 7) || !parts[0].Equals("sound", StringComparison.OrdinalIgnoreCase) ||
                !parts[1].Equals("voice", StringComparison.OrdinalIgnoreCase)) { continue; }
            // Oblivion stores race/sex, rather than a single voice-type directory. Keep both
            // components: choosing a race alone must never silently select a male or female voice.
            if (parts.Length >= 6 && !parts[4].Equals("m", StringComparison.OrdinalIgnoreCase) &&
                !parts[4].Equals("f", StringComparison.OrdinalIgnoreCase)) { continue; }
            // Oblivion Remastered adds one folder under race and sex: altvoice and beggar (43,463 lines; most also
            // exist in the race/sex folder). The folder stays part of the voice, so race/sex alone never picks it;
            // which NPC the remaster gives it is not read. Any other folder name there is refused.
            if (parts.Length == 7 && !RemasterVoiceFolders.Contains(parts[5])) { continue; }
            var voice = parts.Length switch
            {
                7 => parts[3] + "/" + parts[4] + "/" + parts[5],
                6 => parts[3] + "/" + parts[4],
                _ => parts[3]
            };
            var extension = Path.GetExtension(parts[^1]);
            if (!IsAudioExtension(extension) && !extension.Equals(".lip", StringComparison.OrdinalIgnoreCase)) { continue; }
            var stem = Path.GetFileNameWithoutExtension(parts[^1]);
            if (extension.Equals(".wem", StringComparison.OrdinalIgnoreCase))
            {
                if (stem.Length != 8 || !uint.TryParse(stem, NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture, out var mediaId) ||
                    !seen.Add((path.ToUpperInvariant(), entry.Source))) { continue; }
                if (++count > 500000)
                { throw new InvalidDataException("Voice catalog exceeds the 500,000-entry limit."); }
                Add(media, MediaKey(parts[2], mediaId),
                    new DialogueAudioCandidate(parts[2], voice, 0, 0, entry, []) { MediaId = mediaId });
                continue;
            }
            var responseSeparator = stem.LastIndexOf('_');
            var formSeparator = responseSeparator > 0 ? stem.LastIndexOf('_', responseSeparator - 1) : -1;
            if (formSeparator < 0 || responseSeparator - formSeparator != 9 ||
                !uint.TryParse(stem.AsSpan(formSeparator + 1, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var formId) ||
                !byte.TryParse(stem.AsSpan(responseSeparator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var response)) { continue; }
            if (!seen.Add((path.ToUpperInvariant(), entry.Source))) { continue; }
            if (++count > 500000) { throw new InvalidDataException("Voice catalog exceeds the 500,000-entry limit."); }
            if (extension.Equals(".lip", StringComparison.OrdinalIgnoreCase))
            {
                var key = Path.ChangeExtension(path, null);
                if (!lips.TryGetValue(key, out var companions))
                {
                    companions = [];
                    lips.Add(key, companions);
                }
                companions.Add(entry);
            }
            else { audio.Add(new DialogueAudioCandidate(parts[2], voice, formId, response, entry, [])); }
        }
        var index = new Dictionary<string, List<DialogueAudioCandidate>>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in audio)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var stem = Path.ChangeExtension(AssetPath.Normalize(candidate.Audio.Path), null);
            // FUZ owns its embedded LIP. An unrelated external companion must not replace that payload.
            Add(index, Key(candidate.Plugin, candidate.OriginalInfoFormId, candidate.ResponseNumber),
                candidate with { LipCompanions = !DialogueAudioPayload.IsFuz(candidate.Audio.Path) &&
                    lips.TryGetValue(stem, out var companions) ? companions.ToArray() : [] });
        }
        return new DialogueAudioIndex(index, media);
    }

    /// <summary>Resolves one original response, retaining ambiguity when voice type or provenance is unspecified.</summary>
    /// <remarks>
    ///     An identity with a media number is looked up by that number alone, and its candidates take the identity's
    ///     INFO and response, which the caller read from the record that names the number.
    /// </remarks>
    /// <param name="identity">The explicit plugin and original response identity.</param>
    /// <returns>A missing, resolved, or ambiguous result; candidates are never ranked by guessed text or stems.</returns>
    public DialogueAudioResolution Resolve(DialogueAudioIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentException.ThrowIfNullOrWhiteSpace(identity.Plugin);
        if (identity.Plugin.IndexOfAny(['/', '\\']) >= 0)
        {
            throw new ArgumentException("The plugin identity must be a filename, not a filesystem path.", nameof(identity));
        }
        var candidates = identity.MediaId is { } mediaId
            ? _media.GetValueOrDefault(MediaKey(identity.Plugin, mediaId))?.Select(candidate => candidate with
            {
                OriginalInfoFormId = identity.OriginalInfoFormId,
                ResponseNumber = identity.ResponseNumber
            })
            : _entries.GetValueOrDefault(Key(identity.Plugin, identity.OriginalInfoFormId, identity.ResponseNumber));
        return new DialogueAudioResolution(identity, candidates?.Where(candidate =>
                (string.IsNullOrWhiteSpace(identity.VoiceType) || candidate.VoiceType.Equals(identity.VoiceType, StringComparison.OrdinalIgnoreCase)) &&
                (identity.Provenance is null || candidate.Audio.Source.Equals(identity.Provenance, StringComparison.Ordinal)))
            .OrderBy(candidate => candidate.Audio.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.Audio.Source, StringComparer.Ordinal).ToArray() ?? []);
    }

    /// <summary>
    ///     Recognizes Bethesda voice audio and FUZ filenames independently of installed codec support; <c>.adp</c> is the
    ///     New Vegas PlayStation 3 voice line (RIFF WAVE in IMA ADPCM) and <c>.wem</c> Starfield's (Wwise).
    /// </summary>
    internal static bool IsAudioExtension(string extension)
        => extension.Equals(".wav", StringComparison.OrdinalIgnoreCase) || extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase) ||
           extension.Equals(".ogg", StringComparison.OrdinalIgnoreCase) || extension.Equals(".xma", StringComparison.OrdinalIgnoreCase) ||
           extension.Equals(".fuz", StringComparison.OrdinalIgnoreCase) ||
           extension.Equals(".adp", StringComparison.OrdinalIgnoreCase) ||
           extension.Equals(".wem", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     The plugin whose voice folder holds a media number: the number's high byte is the plugin's master slot, as a
    ///     FormID's is, and the file's own name holds the low 24 bits alone.
    /// </summary>
    /// <remarks>
    ///     A medium or small plugin numbers its own media 0xFD or 0xFE, as its records, so a slot past the header's
    ///     list is the plugin itself. Measured in Starfield's six voiced plugins, whose masters are all full ones.
    /// </remarks>
    /// <param name="mediaId">The response's WEM File ID.</param>
    /// <param name="owners">The plugin's masters in order, then the plugin itself.</param>
    internal static string MediaOwner(uint mediaId, IReadOnlyList<string> owners)
    {
        ArgumentNullException.ThrowIfNull(owners);
        var slot = (int)(mediaId >> 24);
        return owners[Math.Min(slot, owners.Count - 1)];
    }

    /// <summary>Lists an index's files by path, then source.</summary>
    private static IOrderedEnumerable<DialogueAudioCandidate> Ordered(
        Dictionary<string, List<DialogueAudioCandidate>> entries) => entries.Values.SelectMany(static values => values)
        .OrderBy(static entry => entry.Audio.Path, StringComparer.OrdinalIgnoreCase)
        .ThenBy(static entry => entry.Audio.Source, StringComparer.Ordinal);

    /// <summary>Files one candidate under its key.</summary>
    private static void Add(Dictionary<string, List<DialogueAudioCandidate>> index, string key,
        DialogueAudioCandidate candidate)
    {
        if (!index.TryGetValue(key, out var candidates))
        {
            candidates = [];
            index.Add(key, candidates);
        }
        candidates.Add(candidate);
    }

    /// <summary>The plugin-local 24 bits of a media number, which are all its file name holds.</summary>
    private static string MediaKey(string plugin, uint mediaId)
        => string.Create(CultureInfo.InvariantCulture, $"{plugin}/{mediaId & 0x00FFFFFF:X8}");

    /// <summary>Uses the plugin-local 24-bit identity, matching the existing engine voice path builder.</summary>
    private static string Key(string plugin, uint formId, byte response)
        => string.Create(CultureInfo.InvariantCulture, $"{plugin}/{formId & 0x00FFFFFF:X8}/{response}");
}
