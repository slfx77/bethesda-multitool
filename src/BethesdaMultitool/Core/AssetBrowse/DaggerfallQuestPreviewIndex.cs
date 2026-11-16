using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Bounded VFS observation and reference-index building for <see cref="DaggerfallQuestPreviewSource" />.</summary>
internal static class DaggerfallQuestPreviewIndex
{
    // Contract: only DaggerfallQuestPreviewSource calls these filesystem workers, passing the filesystem it read under
    // its admitted source lease; they keep no lease, source or cache of their own.
    internal sealed record CatalogObservation(bool Complete, IReadOnlyList<GameFileEntry> Entries,
        IReadOnlyList<string> Sources, string Reason);

    internal sealed record IndexResult(DaggerfallQuestReferenceIndex References, DaggerfallQbnOpcodes Opcodes,
        IReadOnlyList<DaggerfallQuestComponent> Components);

    private sealed record LayerObservation(IReadOnlyList<IGameFileSystem> Layers, bool Complete, string Reason);

    private static readonly string[] MapsPrefixes = ["MAPNAMES.", "MAPTABLE.", "MAPPITEM.", "MAPDITEM."];

    /// <summary>
    ///     The start of the note for sound metadata the preview could not read. The 1.0 CD's PACKED.DAT route IS tried
    ///     (the mount serves its DAGGER.SND as a layer), so the note names only the routes never opened and says that a
    ///     PACKED.DAT that does not decode serves none.
    /// </summary>
    internal const string SoundUnavailableNote =
        "Sound metadata unavailable (demo and nested routes are not opened; a PACKED.DAT that does not decode serves " +
        "none): ";

    private static LayerObservation InspectLayers(IGameFileSystem filesystem, CancellationToken token)
    {
        var result = new List<IGameFileSystem>();
        var complete = true;
        var visited = 0;
        var reasons = new List<string>();
        Walk(filesystem, 0);
        return new LayerObservation(result, complete, string.Join("; ", reasons));

        void Walk(IGameFileSystem current, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (!complete)
                return;
            if (++visited > DaggerfallQuestPreviewLimits.ObservationNodes)
            {
                complete = false;
                reasons.Add("Composite traversal exceeds the bounded layer-observation work allowance.");
                return;
            }
            if (depth > DaggerfallQuestPreviewLimits.LayerDepth)
            {
                complete = false;
                reasons.Add("Layer depth exceeds the preview budget.");
                return;
            }
            if (current is LayeredGameFileSystem layered)
            {
                foreach (var child in layered.Layers)
                {
                    if (!complete)
                        return;
                    Walk(child, depth + 1);
                }
            }
            else if (current is ArchiveFileSystem or LooseFileSystem)
            {
                if (result.Count == DaggerfallQuestPreviewLimits.ConcreteLayers)
                {
                    complete = false;
                    reasons.Add("Concrete layer count exceeds the preview budget.");
                }
                else
                    result.Add(current);
            }
            else
            {
                complete = false;
                reasons.Add("Opaque filesystem layer cannot establish complete observation: " + current.Label);
            }
        }
    }

    internal static CatalogObservation Observe(IGameFileSystem filesystem, string anchor, CancellationToken token)
    {
        var layers = InspectLayers(filesystem, token);
        var entries = new List<GameFileEntry>();
        var sources = new List<string>();
        var complete = layers.Complete;
        var looseBudget = new LooseFileSystem.TraversalBudget(DaggerfallQuestPreviewLimits.CatalogEntries);
        var reasons = new List<string>();
        if (!layers.Complete)
            reasons.Add(layers.Reason);
        foreach (var layer in layers.Layers)
        {
            token.ThrowIfCancellationRequested();
            sources.Add(layer.Label);
            var remaining = DaggerfallQuestPreviewLimits.CatalogEntries - entries.Count;
            try
            {
                if (layer is ArchiveFileSystem archive)
                {
                    var reader = ObserveReader(archive, out var failure);
                    if (reader is null || reader.TotalFiles > remaining)
                    {
                        complete = false;
                        reasons.Add(reader is null ? failure : "Archive directory exceeds the remaining observation budget: " + layer.Label);
                        continue; // Never call ListFiles on that oversized or failed directory.
                    }
                }
                token.ThrowIfCancellationRequested();
                IReadOnlyList<GameFileEntry> observedEntries;
                bool pageComplete;
                if (layer is LooseFileSystem loose)
                {
                    var observation = loose.ObserveFilesBounded(null, remaining, looseBudget, token);
                    observedEntries = observation.Entries;
                    pageComplete = observation.IsComplete;
                }
                else
                {
                    var page = layer.EnumerateFilesBounded(null, remaining);
                    observedEntries = page.Entries;
                    pageComplete = !page.IsTruncated;
                }
                token.ThrowIfCancellationRequested();
                entries.AddRange(observedEntries);
                if (!pageComplete)
                {
                    complete = false;
                    reasons.Add("Whole-root observation is incomplete: " + layer.Label);
                }
                if (layer is LooseFileSystem)
                {
                    var anchorListed = observedEntries.Any(entry => SamePath(entry.Path, anchor));
                    var health = anchorListed
                        ? layer.TryReadAllBytesBounded(anchor, DaggerfallQuestPreviewLimits.HalfBytes)
                        : null;
                    token.ThrowIfCancellationRequested();
                    if (health is null || !SamePath(health.Entry.Path, anchor))
                    {
                        complete = false;
                        reasons.Add("No readable same-layer selected anchor in the fresh loose observation: " + layer.Label);
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                complete = false;
                reasons.Add(error.GetType().Name + " while observing " + layer.Label + ": " + error.Message);
            }
        }
        return new CatalogObservation(complete, entries, sources,
            complete ? "Complete bounded observation at enumeration time; disk contents are not frozen." : string.Join("; ", reasons));
    }

    private static ArchiveHandle? ObserveReader(ArchiveFileSystem archive, out string reason)
    {
        try
        {
            reason = string.Empty;
            return archive.Reader;
        }
        catch (InvalidOperationException error)
        {
            // Reader reports a failed lazy open this way. Do not classify arbitrary index-worker faults as absence.
            reason = "Archive reader is unavailable: " + error.Message;
            return null;
        }
    }

    internal static DaggerfallQuestComponent ObserveMissing(IGameFileSystem filesystem, string path, string anchor,
        CancellationToken token)
    {
        var observed = Observe(filesystem, anchor, token); // Never use the cached catalog as negative proof.
        var present = observed.Entries.Any(entry => SamePath(entry.Path, path));
        return new DaggerfallQuestComponent(observed.Complete && !present
                ? DaggerfallQuestAvailability.AbsentObserved : DaggerfallQuestAvailability.Unavailable,
            path, null, null, null, null,
            present ? "An entry was observed but no bounded readable copy was obtained." : observed.Reason,
            observed.Sources);
    }

    internal static IndexResult BuildIndex(IGameFileSystem filesystem, DaggerfallQbnBuild build, string parent,
        Lazy<CatalogObservation> catalogOwner, CancellationToken token)
    {
        var components = new List<DaggerfallQuestComponent>();
        var notes = new List<string>();
        var count = ReadComponent(filesystem, Join(parent, DaggerfallQbnOpcodes.CountFileName),
            DaggerfallQuestPreviewLimits.CountBytes, token);
        components.Add(count.Evidence);
        var opcodes = count.Bytes is { } digits
            ? DaggerfallQbnOpcodes.FromCountDat(digits, build, count.Evidence.ActualSource + "!" + count.Evidence.ActualPath)
            : DaggerfallQbnOpcodes.ForBuild(build);
        token.ThrowIfCancellationRequested();
        if (count.Bytes is null)
        {
            notes.Add("COUNT.DAT unavailable; explicit " + build + " baked fallback: " + count.Evidence.Reason);
        }

        IReadOnlyDictionary<int, IReadOnlyList<string>>? factions = null;
        var faction = ReadComponent(filesystem, Join(parent, DaggerfallQuestReferenceIndex.FactionFileName),
            DaggerfallQuestPreviewLimits.FactionBytes, token);
        if (faction.Bytes is { } factionBytes)
        {
            try
            {
                DaggerfallQuestPreviewLimits.CheckFactions(factionBytes, token);
                factions = DaggerfallSaveVars.ParseFactionText(factionBytes);
                token.ThrowIfCancellationRequested();
            }
            catch (InvalidDataException error)
            {
                faction = faction with { Evidence = faction.Evidence with
                    { Availability = DaggerfallQuestAvailability.Unavailable, Reason = error.Message } };
            }
        }
        components.Add(faction.Evidence);
        if (factions is null)
            notes.Add("FACTION.TXT unavailable: " + faction.Evidence.Reason);

        var catalog = catalogOwner.Value;
        token.ThrowIfCancellationRequested();
        IEnumerable<string>? movies = null;
        IEnumerable<string>? quests = null;
        if (catalog.Complete)
        {
            var own = catalog.Entries.Where(entry => SamePath(ParentOf(entry.Path), parent))
                .Select(entry => EnginePath.FileName(entry.Path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            movies = own;
            quests = own.Where(IsQuestPath).Select(EnginePath.FileNameWithoutExtension)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        else
            notes.Add("Quest/movie names unavailable: " + catalog.Reason);
        components.Add(new DaggerfallQuestComponent(catalog.Complete ? DaggerfallQuestAvailability.Readable
                : DaggerfallQuestAvailability.Unavailable, parent, null, null, null, null,
            catalog.Reason, catalog.Sources));

        var maps = ReadMaps(filesystem, parent, components, notes, token);
        var sounds = ReadSounds(filesystem, parent, components, notes, token);
        token.ThrowIfCancellationRequested();
        var references = DaggerfallQuestReferenceIndex.Create(maps, factions, sounds, movies, quests, notes);
        token.ThrowIfCancellationRequested();
        // Only copied reference metadata escapes; MAPS objects, their arrays and admitted inputs do not become cache fields.
        return new IndexResult(references, opcodes, components.ToArray());
    }

    private static ArchiveFileSystem? UniqueMounted(IGameFileSystem filesystem, string parent, string name,
        CancellationToken token, out string reason)
    {
        // Known concrete archive mounts expose their entries at the VFS root. Opaque prefixed/nested routes stay unavailable.
        if (parent.Length != 0)
        {
            reason = "No inspectable archive mount is qualified for this non-root virtual namespace.";
            return null;
        }
        var observation = InspectLayers(filesystem, token);
        if (!observation.Complete)
        {
            reason = observation.Reason;
            return null;
        }
        var matches = observation.Layers.OfType<ArchiveFileSystem>()
            .Where(layer => EnginePath.FileName(layer.Label).Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        reason = matches.Length == 1 ? string.Empty : "Expected one already-mounted " + name + "; found " + matches.Length + ".";
        return matches.Length == 1 ? matches[0] : null;
    }

    private static DaggerfallMapsFile? ReadMaps(IGameFileSystem filesystem, string parent,
        List<DaggerfallQuestComponent> components, List<string> notes, CancellationToken token)
    {
        const string name = DaggerfallQuestReferenceIndex.MapsFileName;
        var mount = UniqueMounted(filesystem, parent, name, token, out var reason);
        if (mount is not null)
        {
            try
            {
                var reader = ObserveReader(mount, out reason);
                token.ThrowIfCancellationRequested();
                if (reader is null || reader.Backend is not XnGineBsaBackend || reader.TotalFiles > DaggerfallQuestPreviewLimits.ArchiveDirectoryEntries)
                    throw new InvalidDataException("MAPS mount type/directory count is outside preview admission.");
                var entries = reader.ListFiles();
                token.ThrowIfCancellationRequested();
                var byName = new Dictionary<string, ArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in entries)
                {
                    token.ThrowIfCancellationRequested();
                    if (!byName.TryAdd(entry.FullPath, entry))
                        throw new InvalidDataException("MAPS mount has an ambiguous duplicate directory name.");
                }
                var inputs = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                long bytes = 0;
                using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                for (var region = 0; region < DaggerfallMapsFile.RegionCount; region++)
                {
                    foreach (var prefix in MapsPrefixes)
                    {
                        token.ThrowIfCancellationRequested();
                        var key = prefix + region.ToString("D3", CultureInfo.InvariantCulture);
                        if (!byName.TryGetValue(key, out var entry))
                            throw new InvalidDataException("MAPS mount lacks " + key + ".");
                        var limit = Math.Min(DaggerfallQuestPreviewLimits.MapsEntryBytes, DaggerfallQuestPreviewLimits.MapsBytes - bytes);
                        var body = reader.ExtractBounded(entry, limit);
                        token.ThrowIfCancellationRequested();
                        bytes = checked(bytes + body.Length);
                        if (body.Length > limit || bytes > DaggerfallQuestPreviewLimits.MapsBytes)
                            throw new InvalidDataException("MAPS decoded bytes exceed preview admission.");
                        inputs.Add(key, body);
                        digest.AppendData(body);
                    }
                }
                var totals = new DaggerfallQuestPreviewLimits.MapsAdmission();
                for (var region = 0; region < DaggerfallMapsFile.RegionCount; region++)
                {
                    var suffix = region.ToString("D3", CultureInfo.InvariantCulture);
                    DaggerfallQuestPreviewLimits.MeasureRegion(inputs["MAPNAMES." + suffix], inputs["MAPTABLE." + suffix],
                        inputs["MAPPITEM." + suffix], inputs["MAPDITEM." + suffix], totals, token);
                }
                var maps = DaggerfallMapsFile.FromEntries(key => inputs.GetValueOrDefault(key));
                token.ThrowIfCancellationRequested();
                components.Add(new DaggerfallQuestComponent(DaggerfallQuestAvailability.Readable, name, mount.Label, name,
                    (int)bytes, Convert.ToHexString(digest.GetHashAndReset()),
                    $"248 admitted entries in region/prefix order; {totals.Locations} location, {totals.Buildings} building, " +
                    $"{totals.Dungeons} dungeon-row, {totals.Blocks} block occurrences; {totals.FramingBytes} framed bytes.", [mount.Label]));
                return maps;
            }
            catch (Exception error) when (error is NotSupportedException or IOException or InvalidDataException or OverflowException)
            {
                reason = error.GetType().Name + ": " + error.Message;
            }
        }
        notes.Add("MAPS unavailable: " + reason);
        components.Add(Unavailable(name, reason, mount?.Label));
        return null;
    }

    private static List<(uint Id, int Bytes)>? ReadSounds(IGameFileSystem filesystem, string parent,
        List<DaggerfallQuestComponent> components, List<string> notes, CancellationToken token)
    {
        const string name = DaggerfallSoundFile.FileName;
        var mount = UniqueMounted(filesystem, parent, name, token, out var reason);
        if (mount is not null)
        {
            try
            {
                var reader = ObserveReader(mount, out reason);
                token.ThrowIfCancellationRequested();
                if (reader is null || reader.Backend is not XnGineBsaBackend || reader.FormatName != "BSA (XnGine, numbered)"
                    || reader.TotalFiles > DaggerfallQuestPreviewLimits.ArchiveDirectoryEntries)
                    throw new InvalidDataException("Sound mount is not an admitted retail-numbered directory.");
                var directory = reader.ListFiles();
                token.ThrowIfCancellationRequested();
                var sounds = new List<(uint, int)>(directory.Count);
                foreach (var entry in directory)
                {
                    token.ThrowIfCancellationRequested();
                    if (entry.Record is not XnGineBsaEntry { Id: { } id } record)
                        throw new InvalidDataException("Sound directory does not carry typed physical numbered records.");
                    sounds.Add((id, record.Size));
                }
                components.Add(new DaggerfallQuestComponent(DaggerfallQuestAvailability.Readable, name, mount.Label, name,
                    null, null, $"{sounds.Count} physical directory rows, including duplicate IDs and zero-length samples; no sample decoded.", [mount.Label]));
                return sounds;
            }
            catch (Exception error) when (error is NotSupportedException or IOException or InvalidDataException)
            {
                reason = error.GetType().Name + ": " + error.Message;
            }
        }
        notes.Add(SoundUnavailableNote + reason);
        components.Add(Unavailable(name, reason, mount?.Label));
        return null;
    }

    internal static bool IsQuestPath(string path) => path.EndsWith(".QBN", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".QRC", StringComparison.OrdinalIgnoreCase);

    internal static bool SamePath(string left, string right) => string.Equals(left.Replace('/', '\\'),
        right.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);

    internal static string ParentOf(string path) => EnginePath.DirectoryName(path).Replace('/', '\\');
    private static string Join(string parent, string name) => parent.Length == 0 ? name : parent + "\\" + name;

    internal static ComponentRead ReadComponent(IGameFileSystem filesystem, string path, int maximumBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var read = filesystem.TryReadAllBytesBounded(path, maximumBytes);
        token.ThrowIfCancellationRequested();
        if (read is null)
        {
            return new ComponentRead(null, Unavailable(path, "No readable copy within the bounded byte allowance."));
        }
        if (read.Data.Length > maximumBytes || !SamePath(read.Entry.Path, path))
        {
            throw new InvalidDataException("The bounded VFS read returned bytes outside the requested path or allowance.");
        }
        var hash = Convert.ToHexString(SHA256.HashData(read.Data));
        token.ThrowIfCancellationRequested();
        return new ComponentRead(read.Data, new DaggerfallQuestComponent(DaggerfallQuestAvailability.Readable,
            path, read.Entry.Source, read.Entry.Path, read.Data.Length, hash, "Provenance belongs to this actual bounded read.",
            [read.Entry.Source]));
    }

    internal static DaggerfallQuestComponent Unavailable(string path, string reason, string? source = null) =>
        new(DaggerfallQuestAvailability.Unavailable, path, source, null, null, null, reason,
            source is null ? [] : [source]);

    internal sealed record ComponentRead(byte[]? Bytes, DaggerfallQuestComponent Evidence);
}
