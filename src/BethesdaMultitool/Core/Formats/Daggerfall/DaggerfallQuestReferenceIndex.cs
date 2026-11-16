using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The names an install's own data gives the values quest programs point at: built once per data root
///     (<see cref="ForDataRoot" />) and applied per program (<see cref="Resolve" />). Each name is a lookup in a file
///     the install ships, keyed the way FALL.EXE keys it:
///     <para>
///         A permanent place's location id (place +4) against MAPS.BSA, where an exterior carries its record header's
///         id and a dungeon its own (retail: the exterior's + 1, 4,232 of 4,232); the name is the location's MAPNAMES
///         entry and the region's (the table <see cref="DaggerfallMapsFile.RegionNames" /> the <c>DLOC</c> records
///         use). An id more than one location carries is listed, never resolved (nothing read says which the game
///         takes).
///     </para>
///     <para>
///         An NPC of kind -1 (faction) or -8 (individual) against FACTION.TXT, every name the id declares
///         (<see cref="DaggerfallSaveVars.ParseFactionText" />; retail declares id 77 twice).
///     </para>
///     <para>
///         Slot 1 of op 60 (play sound) and op 84 (play sound every) against the DAGGER.SND directory BY ID, the first
///         entry carrying it, as the engine's <c>bsa_find</c> does (retail id 220 is stored twice, at entries 300 and
///         376, and the engine plays 300). The 1.0 CD keeps DAGGER.SND only inside PACKED.DAT, which is read out of it
///         in memory (<see cref="ClassicPackedArchive" />).
///     </para>
///     <para>
///         Op 50's movie and op 8's quests by the file names their handlers format (<c>anim%04d.vid</c>,
///         <c>s%07d.qbn</c>), against the files the data root holds.
///     </para>
///     <para>
///         Values whose names need more of FALL.EXE than these lookups stay unnamed: creatures and classes, item
///         templates, people groups and NPC kinds -3..-7, faction types, a permanent place's sub id, spells, diseases
///         and global variables (the quest view design's RE-Q1 and RE-Q3).
///     </para>
/// </summary>
internal sealed class DaggerfallQuestReferenceIndex
{
    /// <summary>The world index's file name in ARENA2.</summary>
    public const string MapsFileName = "MAPS.BSA";

    /// <summary>The faction table's file name in ARENA2.</summary>
    public const string FactionFileName = "FACTION.TXT";

    private const string ThisInstall = "this install";
    private const int RangeNamesShown = 8;

    private readonly IReadOnlyDictionary<int, IReadOnlyList<string>>? _factions;
    private readonly Dictionary<int, List<LocationMatch>>? _locations;
    private readonly int _locationCount;
    private readonly List<string>? _movies;
    private readonly int _questCount;
    private readonly SortedDictionary<int, string>? _quests;
    private readonly int _soundCount;
    private readonly Dictionary<uint, List<(int Index, int Bytes)>>? _sounds;

    private DaggerfallQuestReferenceIndex(DaggerfallMapsFile? maps,
        IReadOnlyDictionary<int, IReadOnlyList<string>>? factions, IReadOnlyList<(uint Id, int Bytes)>? soundDirectory,
        IEnumerable<string>? movieFileNames, IEnumerable<string>? questNames, IReadOnlyList<string> notes)
    {
        if (maps is not null)
        {
            _locations = IndexLocations(maps);
            _locationCount = maps.LocationCount;
        }

        _factions = factions;
        if (soundDirectory is not null)
        {
            _sounds = IndexSounds(soundDirectory);
            _soundCount = soundDirectory.Count;
        }

        if (movieFileNames is not null)
        {
            // The DVID records' order: the install's VID files by name, ignoring case.
            _movies = movieFileNames.Where(DaggerfallVidFile.IsVidFileName).Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        if (questNames is not null)
        {
            var names = questNames.ToList();
            _questCount = names.Count;
            _quests = new SortedDictionary<int, string>();
            foreach (var name in names)
            {
                if (TryParseQuestNumber(name, out var number))
                {
                    _quests.TryAdd(number, name.ToUpperInvariant());
                }
            }
        }

        Notes = notes;
    }

    /// <summary>
    ///     An index with no data: every reference it resolves is
    ///     <see cref="DaggerfallQuestReferenceStatus.Unavailable" />.
    /// </summary>
    public static DaggerfallQuestReferenceIndex Empty { get; } = new(null, null, null, null, null, []);

    /// <summary>What the data root lacks or could not read, in words (empty when every source was read).</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>
    ///     An index over data already read. Any part may be null, and the references it would name are then
    ///     <see cref="DaggerfallQuestReferenceStatus.Unavailable" />: <paramref name="soundDirectory" /> is
    ///     DAGGER.SND's directory in order (id and byte count per entry), <paramref name="movieFileNames" /> the data
    ///     root's file names (only VID files are kept) and <paramref name="questNames" /> its quest names.
    /// </summary>
    public static DaggerfallQuestReferenceIndex Create(DaggerfallMapsFile? maps = null,
        IReadOnlyDictionary<int, IReadOnlyList<string>>? factions = null,
        IReadOnlyList<(uint Id, int Bytes)>? soundDirectory = null, IEnumerable<string>? movieFileNames = null,
        IEnumerable<string>? questNames = null, IEnumerable<string>? notes = null)
    {
        var noteList = notes is null ? new List<string>() : notes.ToList();
        return new DaggerfallQuestReferenceIndex(maps, factions, soundDirectory, movieFileNames, questNames, noteList);
    }

    /// <summary>
    ///     The index of a data root (ARENA2): its MAPS.BSA (or <paramref name="maps" />, when the caller has read it),
    ///     FACTION.TXT, DAGGER.SND, VID file names and quest names, each file name matched ignoring case. A file that
    ///     is absent, or that does not parse, leaves its references unavailable and is noted rather than thrown.
    /// </summary>
    public static DaggerfallQuestReferenceIndex ForDataRoot(IArchiveOpener archiveOpener, string dataRoot, DaggerfallMapsFile? maps = null)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(archiveOpener);

        var notes = new List<string>();
        if (!Directory.Exists(dataRoot))
        {
            notes.Add("no data root at " + dataRoot);
            return new DaggerfallQuestReferenceIndex(maps, null, null, null, null, notes);
        }

        if (maps is null && Existing(dataRoot, MapsFileName) is { } mapsPath)
        {
            maps = TryRead<DaggerfallMapsFile>(mapsPath, path => DaggerfallMapsFile.Open(archiveOpener, path), notes);
        }
        else if (maps is null)
        {
            notes.Add("no " + MapsFileName);
        }

        IReadOnlyDictionary<int, IReadOnlyList<string>>? factions = null;
        if (Existing(dataRoot, FactionFileName) is { } factionPath)
        {
            factions = DaggerfallSaveVars.ParseFactionText(File.ReadAllBytes(factionPath));
        }
        else
        {
            notes.Add("no " + FactionFileName);
        }

        IReadOnlyList<(uint Id, int Bytes)>? sounds = null;
        if (Existing(dataRoot, DaggerfallSoundFile.FileName) is { } soundPath)
        {
            sounds = TryRead<IReadOnlyList<(uint Id, int Bytes)>>(soundPath, ReadSoundDirectory, notes);
        }
        else if (ClassicPackedArchive.Find(dataRoot, DaggerfallSoundFile.FileName) is { } packed)
        {
            // The 1.0 CD: DAGGER.SND only inside PACKED.DAT, read out of it in memory. A container no reader opens
            // and one that holds no DAGGER.SND are two causes, noted in two texts (ClassicPackedArchive.TryRead).
            sounds = TryRead<IReadOnlyList<(uint Id, int Bytes)>>(packed.ContainerPath, _ => ReadPackedSounds(packed),
                notes);
        }
        else
        {
            notes.Add("no " + DaggerfallSoundFile.FileName);
        }

        var files = new DirectoryInfo(dataRoot).EnumerateFiles().Select(file => file.Name).ToList();
        return new DaggerfallQuestReferenceIndex(maps, factions, sounds, files,
            DaggerfallQuestFile.EnumerateNames(dataRoot), notes);
    }

    /// <summary>
    ///     The movie op 50 plays for a number, <c>anim%04d.vid</c> in upper case as ARENA2 spells it, or null for a
    ///     negative number.
    /// </summary>
    public static string? MovieFileName(int number)
    {
        return number < 0 ? null : string.Create(CultureInfo.InvariantCulture, $"ANIM{number:D4}.VID");
    }

    /// <summary>
    ///     The quest op 8 starts for a number, <c>s%07d.qbn</c>'s base name in upper case as BMT names quests, or null
    ///     for a negative number.
    /// </summary>
    public static string? QuestName(int number)
    {
        return number < 0 ? null : string.Create(CultureInfo.InvariantCulture, $"S{number:D7}");
    }

    /// <summary>
    ///     Op 8's quests for a range: one name when <paramref name="first" /> equals <paramref name="last" />, else
    ///     <c>first..last</c>; null when either number is negative.
    /// </summary>
    public static string? QuestRange(int first, int last)
    {
        if (QuestName(first) is not { } low || QuestName(last) is not { } high)
        {
            return null;
        }

        return first == last ? low : low + ".." + high;
    }

    /// <summary>
    ///     The sources in one line, e.g. "MAPS.BSA (15,251 locations), FACTION.TXT (365 ids), DAGGER.SND (459 entries),
    ///     17 VID file(s), 234 quest name(s)", then the <see cref="Notes" />; "none" when nothing was read.
    /// </summary>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>();
        if (_locations is not null)
        {
            parts.Add(string.Create(culture, $"{MapsFileName} ({_locationCount:N0} locations)"));
        }

        if (_factions is not null)
        {
            parts.Add(string.Create(culture, $"{FactionFileName} ({_factions.Count:N0} ids)"));
        }

        if (_sounds is not null)
        {
            parts.Add(string.Create(culture, $"{DaggerfallSoundFile.FileName} ({_soundCount:N0} entries)"));
        }

        if (_movies is not null)
        {
            parts.Add(string.Create(culture, $"{_movies.Count:N0} VID file(s)"));
        }

        if (_quests is not null)
        {
            parts.Add(string.Create(culture, $"{_questCount:N0} quest name(s)"));
        }

        parts.AddRange(Notes);
        return parts.Count == 0 ? "none" : string.Join(", ", parts);
    }

    /// <summary>
    ///     Every value of a program this index can name, in program order: the permanent places, the faction and
    ///     individual NPCs, then each action's sound, movie and quest slots. A unit slot that is not an immediate, or
    ///     is a residue slot (between the file's operand count and COUNT.DAT's), is left out: retail holds an immediate
    ///     in every such slot.
    /// </summary>
    public IReadOnlyList<DaggerfallQuestReference> Resolve(DaggerfallQbnFile program)
    {
        ArgumentNullException.ThrowIfNull(program);

        var references = new List<DaggerfallQuestReference>();
        foreach (var place in program.Places)
        {
            if (place.Scope == DaggerfallQbnPlaceScope.Permanent)
            {
                references.Add(ResolvePlace(place));
            }
        }

        foreach (var npc in program.Npcs)
        {
            if (npc.KindClass is DaggerfallQbnNpcKind.Faction or DaggerfallQbnNpcKind.Individual)
            {
                references.Add(ResolveFaction(npc));
            }
        }

        foreach (var action in program.Actions)
        {
            AddActionReferences(references, action);
        }

        return references;
    }

    private void AddActionReferences(List<DaggerfallQuestReference> references, DaggerfallQbnAction action)
    {
        foreach (var operand in action.Operands)
        {
            if (!IsUnitValue(operand))
            {
                continue;
            }

            switch (DaggerfallQbnOpcodes.UnitOf(action.Opcode, operand.Slot))
            {
                case DaggerfallQbnOperandUnit.SoundId:
                    references.Add(ResolveSound(action.Index, operand.Slot, operand.StoredValue));
                    break;
                case DaggerfallQbnOperandUnit.MovieNumber:
                    references.Add(ResolveMovie(action.Index, operand.Slot, operand.StoredValue));
                    break;
                case DaggerfallQbnOperandUnit.QuestFirst
                    when action.Operands.Count > 2 && IsUnitValue(action.Operands[2]):
                    references.Add(ResolveQuest(action.Index, operand.Slot, operand.StoredValue,
                        action.Operands[2].StoredValue));
                    break;
            }
        }
    }

    private DaggerfallQuestReference ResolvePlace(DaggerfallQbnPlace place)
    {
        var reference = new DaggerfallQuestReference
        {
            Kind = DaggerfallQuestReferenceKind.Place,
            Section = DaggerfallQbnSection.Place,
            RecordIndex = place.Index,
            Value = place.LocationId,
            Status = DaggerfallQuestReferenceStatus.Unavailable,
            Provenance = DaggerfallQuestNameProvenance.GameData,
            Text = "no " + MapsFileName
        };
        if (_locations is null)
        {
            return reference;
        }

        if (!_locations.TryGetValue(place.LocationId, out var matches))
        {
            return reference with { Status = DaggerfallQuestReferenceStatus.Missing, Text = "not in " + MapsFileName };
        }

        if (matches.Count == 1)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Named,
                Text = matches[0].Description,
                Targets = [matches[0].Target]
            };
        }

        var candidates = string.Join("; ", matches.Select(m => m.Description));
        return reference with
        {
            Status = DaggerfallQuestReferenceStatus.Ambiguous,
            Text = string.Create(CultureInfo.InvariantCulture,
                $"{matches.Count} {MapsFileName} locations carry the id: {candidates}"),
            Targets = [.. matches.Select(m => m.Target)]
        };
    }

    private DaggerfallQuestReference ResolveFaction(DaggerfallQbnNpc npc)
    {
        var reference = new DaggerfallQuestReference
        {
            Kind = npc.KindClass == DaggerfallQbnNpcKind.Individual
                ? DaggerfallQuestReferenceKind.Individual
                : DaggerfallQuestReferenceKind.Faction,
            Section = DaggerfallQbnSection.Npc,
            RecordIndex = npc.Index,
            Value = npc.Value,
            Status = DaggerfallQuestReferenceStatus.Unavailable,
            Provenance = DaggerfallQuestNameProvenance.GameData,
            Text = "no " + FactionFileName
        };
        if (_factions is null)
        {
            return reference;
        }

        if (!_factions.TryGetValue(npc.Value, out var names) || names.Count == 0)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing, Text = "not in " + FactionFileName
            };
        }

        var name = string.Join(" / ", names);
        return reference with
        {
            Status = DaggerfallQuestReferenceStatus.Named,
            Text = name,
            Targets = [new DaggerfallQuestReferenceTarget(name) { FactionId = npc.Value }]
        };
    }

    private DaggerfallQuestReference ResolveSound(int action, int slot, int value)
    {
        var culture = CultureInfo.InvariantCulture;
        var reference = new DaggerfallQuestReference
        {
            Kind = DaggerfallQuestReferenceKind.Sound,
            Section = DaggerfallQbnSection.Action,
            RecordIndex = action,
            Slot = slot,
            Value = value,
            Status = DaggerfallQuestReferenceStatus.Unavailable,
            Provenance = DaggerfallQuestNameProvenance.GameData,
            Text = "no " + DaggerfallSoundFile.FileName
        };
        if (_sounds is null)
        {
            return reference;
        }

        if (value < 0 || !_sounds.TryGetValue((uint)value, out var entries))
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing,
                Text = "not in DAGGER.SND; the engine stops with an internal error when sound is on"
            };
        }

        var (index, bytes) = entries[0];
        var seconds = bytes / (double)DaggerfallSoundFile.SampleRate;
        var text = string.Create(culture, $"DAGGER.SND entry {index}, {seconds:F2} s");
        if (entries.Count > 1)
        {
            var others = string.Join(", ", entries.Skip(1).Select(e => e.Index.ToString(culture)));
            text += string.Create(culture, $"; the id is also entry {others}, and the engine plays the first");
        }

        return reference with
        {
            Status = DaggerfallQuestReferenceStatus.Named,
            Text = text,
            Targets =
            [
                new DaggerfallQuestReferenceTarget(string.Create(culture, $"DAGGER.SND entry {index}"))
                {
                    SoundIndex = index
                }
            ]
        };
    }

    private DaggerfallQuestReference ResolveMovie(int action, int slot, int value)
    {
        var name = MovieFileName(value);
        var reference = new DaggerfallQuestReference
        {
            Kind = DaggerfallQuestReferenceKind.Movie,
            Section = DaggerfallQbnSection.Action,
            RecordIndex = action,
            Slot = slot,
            Value = value,
            Status = DaggerfallQuestReferenceStatus.Unavailable,
            Provenance = DaggerfallQuestNameProvenance.ExecutableFormat,
            Text = name ?? "no anim%04d.vid name for a negative number"
        };
        if (name is null)
        {
            return reference with { Status = DaggerfallQuestReferenceStatus.Missing };
        }

        if (_movies is null)
        {
            return reference;
        }

        var index = _movies.FindIndex(movie => string.Equals(movie, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing, Text = name + ", not in " + ThisInstall
            };
        }

        return reference with
        {
            Status = DaggerfallQuestReferenceStatus.Named,
            Targets = [new DaggerfallQuestReferenceTarget(name) { FileIndex = index }]
        };
    }

    private DaggerfallQuestReference ResolveQuest(int action, int slot, int first, int last)
    {
        var culture = CultureInfo.InvariantCulture;
        var range = QuestRange(first, last);
        var reference = new DaggerfallQuestReference
        {
            Kind = DaggerfallQuestReferenceKind.Quest,
            Section = DaggerfallQbnSection.Action,
            RecordIndex = action,
            Slot = slot,
            Value = first,
            LastValue = last,
            Status = DaggerfallQuestReferenceStatus.Unavailable,
            Provenance = DaggerfallQuestNameProvenance.ExecutableFormat,
            Text = range ?? "no s%07d.qbn name for a negative number"
        };
        if (range is null)
        {
            return reference with { Status = DaggerfallQuestReferenceStatus.Missing };
        }

        if (last < first)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing,
                Text = range + ": the range runs backwards, and what the game draws then is not read"
            };
        }

        if (_quests is null)
        {
            return reference;
        }

        var found = _quests.Where(pair => pair.Key >= first && pair.Key <= last).Select(pair => pair.Value).ToList();
        if (found.Count == 0)
        {
            var absent = first == last ? ", not in " : ", none in ";
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing, Text = range + absent + ThisInstall
            };
        }

        if (first == last)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Named,
                Targets = [new DaggerfallQuestReferenceTarget(range)]
            };
        }

        var shown = string.Join(", ", found.Take(RangeNamesShown));
        var more = found.Count > RangeNamesShown
            ? string.Create(culture, $" and {found.Count - RangeNamesShown} more")
            : string.Empty;
        var size = (long)last - first + 1;
        return reference with
        {
            Status = DaggerfallQuestReferenceStatus.Named,
            Text = string.Create(culture, $"{range}: {shown}{more} in {ThisInstall} ({found.Count} of {size:N0})"),
            Targets = [.. found.Select(name => new DaggerfallQuestReferenceTarget(name))]
        };
    }

    private static bool IsUnitValue(DaggerfallQbnOperand operand)
    {
        return operand.Kind == DaggerfallQbnOperandKind.Immediate && !operand.IsResidue;
    }

    private static Dictionary<int, List<LocationMatch>> IndexLocations(DaggerfallMapsFile maps)
    {
        var locations = new Dictionary<int, List<LocationMatch>>();
        foreach (var region in maps.Regions)
        {
            foreach (var location in region.Locations)
            {
                AddLocation(locations, location.LocationId, region, location, false);
                if (location.Dungeon is { } dungeon)
                {
                    AddLocation(locations, dungeon.LocationId, region, location, true);
                }
            }
        }

        return locations;
    }

    private static void AddLocation(Dictionary<int, List<LocationMatch>> locations, int id, DaggerfallRegion region,
        DaggerfallLocation location, bool isDungeon)
    {
        if (!locations.TryGetValue(id, out var matches))
        {
            matches = [];
            locations[id] = matches;
        }

        var target = new DaggerfallQuestReferenceTarget(location.Name)
        {
            RegionIndex = region.Index,
            LocationIndex = location.Index,
            IsDungeon = isDungeon
        };
        var kind = isDungeon ? "dungeon" : "exterior";
        matches.Add(new LocationMatch(target, location.Name + " (" + kind + ", " + region.Name + " region)"));
    }

    private static Dictionary<uint, List<(int Index, int Bytes)>> IndexSounds(
        IReadOnlyList<(uint Id, int Bytes)> soundDirectory)
    {
        var sounds = new Dictionary<uint, List<(int Index, int Bytes)>>();
        for (var i = 0; i < soundDirectory.Count; i++)
        {
            var (id, bytes) = soundDirectory[i];
            if (!sounds.TryGetValue(id, out var entries))
            {
                entries = [];
                sounds[id] = entries;
            }

            entries.Add((i, bytes));
        }

        return sounds;
    }

    private static bool TryParseQuestNumber(string name, out int number)
    {
        number = 0;
        return name.Length >= 8 && (name[0] is 'S' or 's') &&
               int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
               string.Equals(QuestName(number), name, StringComparison.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<(uint Id, int Bytes)> ReadSoundDirectory(string path)
    {
        return SoundDirectory(DaggerfallSoundFile.Open(path));
    }

    /// <summary>
    ///     The DAGGER.SND directory a PACKED.DAT serves; when it serves none, the cause as the message of an
    ///     <see cref="InvalidDataException" />: "no archive reader opens it" or "it holds no DAGGER.SND".
    /// </summary>
    private static (uint Id, int Bytes)[] ReadPackedSounds(ClassicPackedSource packed)
    {
        if (ClassicPackedArchive.TryRead(packed, out var failure) is not { } bytes)
        {
            throw new InvalidDataException(failure ?? ClassicPackedArchive.ContainerUnreadReason);
        }

        return SoundDirectory(DaggerfallSoundFile.FromBytes(bytes, packed.Label));
    }

    private static (uint Id, int Bytes)[] SoundDirectory(DaggerfallSoundFile sounds)
    {
        var directory = new (uint Id, int Bytes)[sounds.Count];
        for (var i = 0; i < sounds.Count; i++)
        {
            directory[i] = (sounds.SoundId(i), sounds.Samples(i).Length);
        }

        return directory;
    }

    private static T? TryRead<T>(string path, Func<string, T> read, List<string> notes) where T : class
    {
        try
        {
            return read(path);
        }
        catch (InvalidDataException ex)
        {
            notes.Add(Path.GetFileName(path) + " does not read: " + ex.Message);
            return null;
        }
    }

    private static string? Existing(string dataRoot, string fileName)
    {
        var path = HostPath.TryResolveExisting(dataRoot, fileName);
        return path is not null && File.Exists(path) ? path : null;
    }

    /// <summary>
    ///     A location an id names: the target and its description ("Daggerfall (exterior, Daggerfall region)").
    /// </summary>
    private sealed record LocationMatch(DaggerfallQuestReferenceTarget Target, string Description);
}
