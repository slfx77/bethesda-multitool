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

    /// <summary>
    ///     What every check before a read here tests, in order: this preview source's retirement and the opening's
    ///     cancellation, read directly, then the token the work runs under (a worker's linked token, or the shared
    ///     index build's component token: never a selection's, since that build is shared). Both owners cancel with
    ///     CancelAsync, which marks their own token at once but cancels a linked token only from a callback the
    ///     thread pool runs later; tested through the linked token alone, a read could begin after the request.
    /// </summary>
    internal readonly record struct ReadStop
    {
        private readonly CancellationToken _retirement;
        private readonly CancellationToken _opening;

        /// <summary>A stop for <paramref name="token" />, plus the owners' tokens when the caller has them.</summary>
        internal ReadStop(CancellationToken token, CancellationToken retirement = default,
            CancellationToken opening = default)
        {
            Token = token;
            _retirement = retirement;
            _opening = opening;
        }

        /// <summary>The token handed on to bounded callees that take a CancellationToken.</summary>
        internal CancellationToken Token { get; }

        internal void ThrowIfStopping()
        {
            _retirement.ThrowIfCancellationRequested();
            _opening.ThrowIfCancellationRequested();
            Token.ThrowIfCancellationRequested();
        }
    }

    private static readonly string[] MapsPrefixes = ["MAPNAMES.", "MAPTABLE.", "MAPPITEM.", "MAPDITEM."];

    // A copy of the options LooseFileSystem.ObserveFilesBounded uses for its own directory operation.
    private static readonly EnumerationOptions LooseEnumeration = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false
    };

    /// <summary>
    ///     The start of the note for sound metadata the preview could not read. The 1.0 CD's PACKED.DAT route IS tried
    ///     (the mount serves its DAGGER.SND as a layer), so the note names only the routes never opened and says that a
    ///     PACKED.DAT that does not decode serves none.
    /// </summary>
    internal const string SoundUnavailableNote =
        "Sound metadata unavailable (demo and nested routes are not opened; a PACKED.DAT that does not decode serves " +
        "none): ";

    private static LayerObservation InspectLayers(IGameFileSystem filesystem, ReadStop stop)
    {
        var result = new List<IGameFileSystem>();
        var complete = true;
        var visited = 0;
        var reasons = new List<string>();
        Walk(filesystem, 0);
        return new LayerObservation(result, complete, string.Join("; ", reasons));

        void Walk(IGameFileSystem current, int depth)
        {
            stop.ThrowIfStopping();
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
            // A loose directory under a prefix (the CDs' DEMOS beside DAGGER) lists every entry under its own name, so
            // its bounded page observes it whole; another prefixed layer stays opaque.
            else if (current is ArchiveFileSystem or LooseFileSystem or PrefixedFileSystem { Inner: LooseFileSystem })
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

    internal static CatalogObservation Observe(IGameFileSystem filesystem, string anchor, ReadStop stop)
    {
        var layers = InspectLayers(filesystem, stop);
        var entries = new List<GameFileEntry>();
        var sources = new List<string>();
        var complete = layers.Complete;
        var looseBudget = new LooseFileSystem.TraversalBudget(DaggerfallQuestPreviewLimits.CatalogEntries);
        var reasons = new List<string>();
        if (!layers.Complete)
            reasons.Add(layers.Reason);
        foreach (var layer in layers.Layers)
        {
            stop.ThrowIfStopping();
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
                stop.ThrowIfStopping();
                IReadOnlyList<GameFileEntry> observedEntries;
                bool pageComplete;
                if (layer is LooseFileSystem loose)
                {
                    var observation = loose.ObserveFilesBounded(null, remaining, looseBudget,
                        directory => Checked(directory, stop), stop.Token);
                    observedEntries = observation.Entries;
                    pageComplete = observation.IsComplete;
                }
                else
                {
                    var page = layer.EnumerateFilesBounded(null, remaining);
                    observedEntries = page.Entries;
                    pageComplete = !page.IsTruncated;
                }
                stop.ThrowIfStopping();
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
                    stop.ThrowIfStopping();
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

    /// <summary>
    ///     One directory's listing for the loose walk, with the stop tested before the directory opens, before every
    ///     advance and after the last one: the walk itself tests only <see cref="ReadStop.Token" />, a linked token,
    ///     between its filesystem calls, and the check after the last advance runs before it reads the next
    ///     directory's attributes.
    /// </summary>
    private static IEnumerable<FileSystemInfo> Checked(DirectoryInfo directory, ReadStop stop)
    {
        stop.ThrowIfStopping();
        using var children = directory.EnumerateFileSystemInfos("*", LooseEnumeration).GetEnumerator();
        while (true)
        {
            stop.ThrowIfStopping();
            if (!children.MoveNext())
                break;
            yield return children.Current;
        }
        stop.ThrowIfStopping();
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
        ReadStop stop)
    {
        var observed = Observe(filesystem, anchor, stop); // Never use the cached catalog as negative proof.
        var present = observed.Entries.Any(entry => SamePath(entry.Path, path));
        return new DaggerfallQuestComponent(observed.Complete && !present
                ? DaggerfallQuestAvailability.AbsentObserved : DaggerfallQuestAvailability.Unavailable,
            path, null, null, null, null,
            present ? "An entry was observed but no bounded readable copy was obtained." : observed.Reason,
            observed.Sources);
    }

    internal static IndexResult BuildIndex(IGameFileSystem filesystem, DaggerfallQbnBuild build, string parent,
        Lazy<CatalogObservation> catalogOwner, ReadStop stop)
    {
        var components = new List<DaggerfallQuestComponent>();
        var notes = new List<string>();
        var count = ReadComponent(filesystem, Join(parent, DaggerfallQbnOpcodes.CountFileName),
            DaggerfallQuestPreviewLimits.CountBytes, stop);
        components.Add(count.Evidence);
        var opcodes = count.Bytes is { } digits
            ? DaggerfallQbnOpcodes.FromCountDat(digits, build, DaggerfallQuestGamePath.Of(count.Evidence))
            : DaggerfallQbnOpcodes.ForBuild(build);
        stop.ThrowIfStopping();
        if (count.Bytes is null)
        {
            notes.Add("COUNT.DAT unavailable; explicit " + build + " baked fallback: " + count.Evidence.Reason);
        }

        IReadOnlyDictionary<int, IReadOnlyList<string>>? factions = null;
        DaggerfallFactionTypes? factionTypes = null;
        var faction = ReadComponent(filesystem, Join(parent, DaggerfallQuestReferenceIndex.FactionFileName),
            DaggerfallQuestPreviewLimits.FactionBytes, stop);
        if (faction.Bytes is { } factionBytes)
        {
            try
            {
                DaggerfallQuestPreviewLimits.CheckFactions(factionBytes, stop.Token);
                factions = DaggerfallSaveVars.ParseFactionText(factionBytes);
                factionTypes = DaggerfallFactionTypes.Parse(factionBytes);
                stop.ThrowIfStopping();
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

        // MAGIC.DEF beside the quest, as the data root's index reads it, so a group 4 or 5 item is named alike in
        // Explore > Assets and Explore > Data.
        DaggerfallMagicDef? magic = null;
        var magicRead = ReadComponent(filesystem, Join(parent, DaggerfallMagicDef.FileName),
            DaggerfallQuestPreviewLimits.MagicBytes, stop);
        if (magicRead.Bytes is { } magicBytes)
        {
            try
            {
                magic = DaggerfallMagicDef.Parse(magicBytes);
                stop.ThrowIfStopping();
            }
            catch (InvalidDataException error)
            {
                magicRead = magicRead with
                {
                    Evidence = magicRead.Evidence with
                    {
                        Availability = DaggerfallQuestAvailability.Unavailable,
                        Reason = error.Message
                    }
                };
            }
        }
        components.Add(magicRead.Evidence);
        if (magic is null)
            notes.Add("MAGIC.DEF unavailable: " + magicRead.Evidence.Reason);

        var catalog = catalogOwner.Value;
        stop.ThrowIfStopping();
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

        var maps = ReadMaps(filesystem, parent, components, notes, stop);
        var sounds = ReadSounds(filesystem, parent, components, notes, stop);
        stop.ThrowIfStopping();
        var references = DaggerfallQuestReferenceIndex.Create(maps, factions, sounds, movies, quests, notes,
            factionTypes, magic);
        stop.ThrowIfStopping();
        // Only copied reference metadata escapes; MAPS objects, their arrays and admitted inputs do not become cache fields.
        return new IndexResult(references, opcodes, components.ToArray());
    }

    private static ArchiveFileSystem? UniqueMounted(IGameFileSystem filesystem, string parent, string name,
        ReadStop stop, out string reason)
    {
        // Known concrete archive mounts expose their entries at the VFS root. Opaque prefixed/nested routes stay unavailable.
        if (parent.Length != 0)
        {
            reason = "No inspectable archive mount is qualified for this non-root virtual namespace.";
            return null;
        }
        var observation = InspectLayers(filesystem, stop);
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
        List<DaggerfallQuestComponent> components, List<string> notes, ReadStop stop)
    {
        const string name = DaggerfallQuestReferenceIndex.MapsFileName;
        var mount = UniqueMounted(filesystem, parent, name, stop, out var reason);
        if (mount is not null)
        {
            try
            {
                stop.ThrowIfStopping();
                var reader = ObserveReader(mount, out reason);
                stop.ThrowIfStopping();
                if (reader is null || reader.Backend is not XnGineBsaBackend || reader.TotalFiles > DaggerfallQuestPreviewLimits.ArchiveDirectoryEntries)
                    throw new InvalidDataException("MAPS mount type/directory count is outside preview admission.");
                var entries = reader.ListFiles();
                stop.ThrowIfStopping();
                var byName = new Dictionary<string, ArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in entries)
                {
                    stop.ThrowIfStopping();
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
                        stop.ThrowIfStopping();
                        var key = prefix + region.ToString("D3", CultureInfo.InvariantCulture);
                        if (!byName.TryGetValue(key, out var entry))
                            throw new InvalidDataException("MAPS mount lacks " + key + ".");
                        var limit = Math.Min(DaggerfallQuestPreviewLimits.MapsEntryBytes, DaggerfallQuestPreviewLimits.MapsBytes - bytes);
                        var body = reader.ExtractBounded(entry, limit);
                        stop.ThrowIfStopping();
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
                        inputs["MAPPITEM." + suffix], inputs["MAPDITEM." + suffix], totals, stop.Token);
                }
                var maps = DaggerfallMapsFile.FromEntries(key => inputs.GetValueOrDefault(key));
                stop.ThrowIfStopping();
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
        List<DaggerfallQuestComponent> components, List<string> notes, ReadStop stop)
    {
        const string name = DaggerfallSoundFile.FileName;
        var mount = UniqueMounted(filesystem, parent, name, stop, out var reason);
        if (mount is not null)
        {
            try
            {
                stop.ThrowIfStopping();
                var reader = ObserveReader(mount, out reason);
                stop.ThrowIfStopping();
                if (reader is null || reader.Backend is not XnGineBsaBackend
                    || reader.FormatName != XnGineBsaBackend.NumberedFormatName
                    || reader.TotalFiles > DaggerfallQuestPreviewLimits.ArchiveDirectoryEntries)
                    throw new InvalidDataException("Sound mount is not an admitted retail-numbered directory.");
                var directory = reader.ListFiles();
                stop.ThrowIfStopping();
                var sounds = new List<(uint, int)>(directory.Count);
                foreach (var entry in directory)
                {
                    stop.ThrowIfStopping();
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

    internal static ComponentRead ReadComponent(IGameFileSystem filesystem, string path, int maximumBytes,
        ReadStop stop)
    {
        stop.ThrowIfStopping();
        var read = filesystem.TryReadAllBytesBounded(path, maximumBytes);
        stop.ThrowIfStopping();
        if (read is null)
        {
            return new ComponentRead(null, Unavailable(path, "No readable copy within the bounded byte allowance."));
        }
        if (read.Data.Length > maximumBytes || !SamePath(read.Entry.Path, path))
        {
            throw new InvalidDataException("The bounded VFS read returned bytes outside the requested path or allowance.");
        }
        var hash = Convert.ToHexString(SHA256.HashData(read.Data));
        stop.ThrowIfStopping();
        return new ComponentRead(read.Data, new DaggerfallQuestComponent(DaggerfallQuestAvailability.Readable,
            path, read.Entry.Source, read.Entry.Path, read.Data.Length, hash, "Provenance belongs to this actual bounded read.",
            [read.Entry.Source]));
    }

    internal static DaggerfallQuestComponent Unavailable(string path, string reason, string? source = null) =>
        new(DaggerfallQuestAvailability.Unavailable, path, source, null, null, null, reason,
            source is null ? [] : [source]);

    internal sealed record ComponentRead(byte[]? Bytes, DaggerfallQuestComponent Evidence);
}
