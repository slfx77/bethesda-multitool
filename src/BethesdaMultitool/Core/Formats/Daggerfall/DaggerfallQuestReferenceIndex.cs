using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The names an install's own data and FALL.EXE's tables give the values quest programs point at: built once per
///     data root (<see cref="ForDataRoot" />) and applied per program (<see cref="Resolve" />). Each name is a lookup
///     in a file the install ships or a table the executable holds, keyed the way FALL.EXE keys it:
///     <para>
///         A permanent place's location id (place +4) against MAPS.BSA, where an exterior carries its record header's
///         id and a dungeon its own (retail: the exterior's + 1, 4,232 of 4,232); the name is the location's MAPNAMES
///         entry and the region's (the table <see cref="DaggerfallMapsFile.RegionNames" /> the <c>DLOC</c> records
///         use). An id more than one location carries is listed, never resolved (nothing read says which the game
///         takes).
///     </para>
///     <para>
///         An NPC of kind -1 (faction) or -8 (individual) against FACTION.TXT, every name the id declares
///         (<see cref="DaggerfallSaveVars.ParseFactionText" />; retail declares id 77 twice). An NPC of kind -2 against
///         FACTION.TXT's <c>type:</c> lines and the header comment's type names
///         (<see cref="DaggerfallFactionTypes" />), listing the factions of that type, one of which the game picks at
///         random; type 10 is FALL.EXE's own list of ten knightly orders.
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
///         From FALL.EXE's tables (<see cref="DaggerfallQuestValueTables" />; the 1.0 CD's and the 1996-10-21 demo's
///         FALL.EXE hold identical creature, class, template and group tables, and the 1.0 CD's also the talk building
///         types and knightly-order ids, which were not compared in the demo): a foe's monster id (the creature names,
///         ids 98 and 99 read as 0; the class names from 0x80, whose stats come from CLASS%02d.CFG for the id and
///         0x7F); a non-gold item's group and subgroup (the template of the group's list, the painting, book and map
///         groups' fixed templates, and for groups 4 and 5 the subgroup-th MAGIC.DEF record of the group's kind, read
///         from the data root); the MAPS.BSA building type an NPC's people group (kind 0..20; 21 is the questor), kind
///         -6 and a local or remote building place select (the talk menu's names; type 16 and types 17 to 20, which the
///         game takes alike, have none, and are called a palace and a home, inferred from the factions MAPS.BSA's
///         buildings of those types carry, medium confidence). An NPC of kind -7, -5, -4 or -3 names another NPC of the
///         program and what the game takes from it (its opposite sex, its faction, an enemy or an ally of its faction);
///         those NPCs wait while the other has no person yet.
///     </para>
///     <para>
///         Values whose names need more of FALL.EXE than these lookups stay unnamed: a permanent place's sub id, a
///         dungeon place's type, spells, diseases and global variables. Gold is no reference: the game prints its
///         amount, and the record already gives its bounds.
///     </para>
/// </summary>
internal sealed class DaggerfallQuestReferenceIndex
{
    /// <summary>The world index's file name in ARENA2.</summary>
    public const string MapsFileName = "MAPS.BSA";

    /// <summary>The faction table's file name in ARENA2.</summary>
    public const string FactionFileName = "FACTION.TXT";

    /// <summary>What a person of kind -4 picks from when its value is this, instead of another NPC (0x32034).</summary>
    public const int HostileFactionValue = 10000;

    /// <summary>The kind that takes any building but a home, alone or after kind -7.</summary>
    public const int NonHomeKind = -6;

    /// <summary>The people group of the questor, which the game takes from the quest's giver (0x31BB0).</summary>
    public const int QuestorKind = 21;

    private const string ThisInstall = "this install";
    private const string Tables = "FALL.EXE tables (creatures, classes, items, buildings, knightly orders)";
    private const string NonHome = "a person in any building that is not a home (a building type below 17)";
    // Both are inferences (READ section 4, medium confidence), and say so; no "; " inside, which the quest page uses to
    // join a person's row.
    private const string Palace =
        "a palace (inferred from MAPS.BSA: building type 16 has no talk name, and its buildings carry the rulers' " +
        "factions)";
    private const string Home =
        "a home (inferred from MAPS.BSA: building types 17 to 20 have no talk name and mostly no faction, though " +
        "type 18 also hosts the Thieves Guild and the Dark Brotherhood), and the game matches any of 17 to 20 with " +
        "any other";
    private const int RangeNamesShown = 8;

    private readonly IReadOnlyDictionary<int, IReadOnlyList<string>>? _factions;
    private readonly DaggerfallFactionTypes? _factionTypes;
    private readonly Dictionary<int, List<LocationMatch>>? _locations;
    private readonly int _locationCount;
    private readonly DaggerfallMagicDef? _magic;
    private readonly List<string>? _movies;
    private readonly int _questCount;
    private readonly SortedDictionary<int, string>? _quests;
    private readonly int _soundCount;
    private readonly Dictionary<uint, List<(int Index, int Bytes)>>? _sounds;

    private DaggerfallQuestReferenceIndex(DaggerfallMapsFile? maps,
        IReadOnlyDictionary<int, IReadOnlyList<string>>? factions, IReadOnlyList<(uint Id, int Bytes)>? soundDirectory,
        IEnumerable<string>? movieFileNames, IEnumerable<string>? questNames, IReadOnlyList<string> notes,
        DaggerfallFactionTypes? factionTypes, DaggerfallMagicDef? magic)
    {
        if (maps is not null)
        {
            _locations = IndexLocations(maps);
            _locationCount = maps.LocationCount;
        }

        _factions = factions;
        _factionTypes = factionTypes;
        _magic = magic;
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
    ///     An index with no data read from an install: every reference that needs an install file is
    ///     <see cref="DaggerfallQuestReferenceStatus.Unavailable" />; FALL.EXE's tables still name what they hold.
    /// </summary>
    public static DaggerfallQuestReferenceIndex Empty { get; } = new(null, null, null, null, null, [], null, null);

    /// <summary>What the data root lacks or could not read, in words (empty when every source was read).</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>
    ///     An index over data already read. Any part may be null, and the references it would name are then
    ///     <see cref="DaggerfallQuestReferenceStatus.Unavailable" />: <paramref name="soundDirectory" /> is
    ///     DAGGER.SND's directory in order (id and byte count per entry), <paramref name="movieFileNames" /> the data
    ///     root's file names (only VID files are kept), <paramref name="questNames" /> its quest names,
    ///     <paramref name="factionTypes" /> FACTION.TXT's types and <paramref name="magic" /> its MAGIC.DEF.
    /// </summary>
    public static DaggerfallQuestReferenceIndex Create(DaggerfallMapsFile? maps = null,
        IReadOnlyDictionary<int, IReadOnlyList<string>>? factions = null,
        IReadOnlyList<(uint Id, int Bytes)>? soundDirectory = null, IEnumerable<string>? movieFileNames = null,
        IEnumerable<string>? questNames = null, IEnumerable<string>? notes = null,
        DaggerfallFactionTypes? factionTypes = null, DaggerfallMagicDef? magic = null)
    {
        var noteList = notes is null ? new List<string>() : notes.ToList();
        return new DaggerfallQuestReferenceIndex(maps, factions, soundDirectory, movieFileNames, questNames, noteList,
            factionTypes, magic);
    }

    /// <summary>
    ///     The index of a data root (ARENA2): its MAPS.BSA (or <paramref name="maps" />, when the caller has read it),
    ///     FACTION.TXT (names and types), DAGGER.SND, MAGIC.DEF, VID file names and quest names, each file name matched
    ///     ignoring case. A file that is absent, or that does not parse, leaves its references unavailable and is noted
    ///     rather than thrown.
    /// </summary>
    public static DaggerfallQuestReferenceIndex ForDataRoot(IArchiveOpener archiveOpener, string dataRoot, DaggerfallMapsFile? maps = null)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(archiveOpener);

        var notes = new List<string>();
        if (!Directory.Exists(dataRoot))
        {
            notes.Add("no data root at " + dataRoot);
            return new DaggerfallQuestReferenceIndex(maps, null, null, null, null, notes, null, null);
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
        DaggerfallFactionTypes? factionTypes = null;
        if (Existing(dataRoot, FactionFileName) is { } factionPath)
        {
            var factionBytes = File.ReadAllBytes(factionPath);
            factions = DaggerfallSaveVars.ParseFactionText(factionBytes);
            factionTypes = DaggerfallFactionTypes.Parse(factionBytes);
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

        DaggerfallMagicDef? magic = null;
        if (Existing(dataRoot, DaggerfallMagicDef.FileName) is { } magicPath)
        {
            magic = TryRead<DaggerfallMagicDef>(magicPath, DaggerfallMagicDef.Open, notes);
        }
        else
        {
            notes.Add("no " + DaggerfallMagicDef.FileName);
        }

        var files = new DirectoryInfo(dataRoot).EnumerateFiles().Select(file => file.Name).ToList();
        return new DaggerfallQuestReferenceIndex(maps, factions, sounds, files,
            DaggerfallQuestFile.EnumerateNames(dataRoot), notes, factionTypes, magic);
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
    ///     17 VID file(s), 234 quest name(s), MAGIC.DEF (59 records), FALL.EXE tables (...)", then the
    ///     <see cref="Notes" />. The FALL.EXE tables are always there.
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

        if (_magic is not null)
        {
            parts.Add(string.Create(culture, $"{DaggerfallMagicDef.FileName} ({_magic.Records.Count:N0} records)"));
        }

        parts.Add(Tables);
        parts.AddRange(Notes);
        return string.Join(", ", parts);
    }

    /// <summary>
    ///     Every value of a program this index can name, in program order: the places (permanent, and the type of a
    ///     local or remote building), the NPCs (faction, individual, faction type, people group and kinds -7 to -3),
    ///     the non-gold items, the foes, then each action's sound, movie and quest slots. A unit slot that is not an
    ///     immediate, or is a residue slot (between the file's operand count and COUNT.DAT's), is left out: retail
    ///     holds an immediate in every such slot.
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
            else if (place.Scope is DaggerfallQbnPlaceScope.Local or DaggerfallQbnPlaceScope.Remote &&
                     place.Word4 == 0 && place.Word6 >= 0)
            {
                // A building place's type, matched by sub_337AD under the people groups' rules (0x32B9B). A dungeon
                // place (+4 = 1) goes through sub_87F76, which is not read; -1 is any building.
                references.Add(ResolveBuilding(DaggerfallQbnSection.Place, place.Index, place.Word6));
            }
        }

        foreach (var npc in program.Npcs)
        {
            if (ResolveNpc(program, npc) is { } reference)
            {
                references.Add(reference);
            }
        }

        foreach (var item in program.Items)
        {
            if (!item.IsGold)
            {
                references.Add(ResolveItem(item));
            }
        }

        foreach (var foe in program.Foes)
        {
            references.Add(ResolveFoe(foe));
        }

        foreach (var action in program.Actions)
        {
            AddActionReferences(references, action);
        }

        return references;
    }

    private DaggerfallQuestReference? ResolveNpc(DaggerfallQbnFile program, DaggerfallQbnNpc npc)
    {
        return npc.KindClass switch
        {
            DaggerfallQbnNpcKind.Faction or DaggerfallQbnNpcKind.Individual => ResolveFaction(npc),
            DaggerfallQbnNpcKind.FactionType => ResolveFactionType(npc),
            DaggerfallQbnNpcKind.Group when npc.Kind != QuestorKind =>
                ResolveBuilding(DaggerfallQbnSection.Npc, npc.Index, npc.Kind),
            DaggerfallQbnNpcKind.Other when npc.Kind == NonHomeKind =>
                ResolveBuilding(DaggerfallQbnSection.Npc, npc.Index, npc.Kind),
            DaggerfallQbnNpcKind.Other when npc.Kind is -7 or -5 or -4 or -3 => ResolvePerson(program, npc),
            _ => null
        };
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

    /// <summary>
    ///     Kind -2 (<c>sub_31B8A</c>, 0x31FDE..0x32027): a member of a random faction whose FACTION.TXT type is the
    ///     value (<c>sub_1961A</c>), the NPC then a kind -1; a value of 10 picks one of FALL.EXE's ten knightly orders
    ///     (<c>rand(0, 9)</c> into 0x17A270), named from FACTION.TXT where it is read.
    /// </summary>
    private DaggerfallQuestReference ResolveFactionType(DaggerfallQbnNpc npc)
    {
        var culture = CultureInfo.InvariantCulture;
        var reference = new DaggerfallQuestReference
        {
            Kind = DaggerfallQuestReferenceKind.FactionType,
            Section = DaggerfallQbnSection.Npc,
            RecordIndex = npc.Index,
            Value = npc.Value,
            Status = DaggerfallQuestReferenceStatus.Unavailable,
            Provenance = DaggerfallQuestNameProvenance.GameData,
            // Create may be given FACTION.TXT's names without its types: then the file is there, its types unread.
            Text = _factions is null ? "no " + FactionFileName : FactionFileName + "'s types not read"
        };
        if (npc.Value == DaggerfallQuestValueTables.KnightlyOrderType)
        {
            var orders = DaggerfallQuestValueTables.KnightlyOrders.Select(id => (Id: id, Name: FactionName(id)))
                .ToList();
            var ordersText = string.Join(", ", orders.Select(order => order.Name is null
                ? string.Create(culture, $"faction {order.Id}")
                : string.Create(culture, $"{order.Name} ({order.Id})")));
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Named,
                Provenance = DaggerfallQuestNameProvenance.ExecutableTable,
                Text = "a knightly order, one of FALL.EXE's ten at random: " + ordersText,
                Targets =
                [
                    .. orders.Select(order => new DaggerfallQuestReferenceTarget(
                        order.Name ?? string.Create(culture, $"faction {order.Id}")) { FactionId = order.Id })
                ]
            };
        }

        if (_factionTypes is null)
        {
            return reference;
        }

        var type = _factionTypes.TypeNames.TryGetValue(npc.Value, out var typeName)
            ? typeName
            : string.Create(culture, $"type {npc.Value}");
        var members = _factionTypes.OfType(npc.Value);
        if (members.Count == 0)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing,
                Text = type + ": no " + FactionFileName + " faction has this type"
            };
        }

        var factions = members.Select(member => new DaggerfallQuestReferenceTarget(
            member.Name ?? string.Create(culture, $"faction {member.Id}")) { FactionId = member.Id }).ToList();
        var listed = Listed([.. factions.Select(faction => faction.Name)]);
        return reference with
        {
            Status = DaggerfallQuestReferenceStatus.Named,
            Text = string.Create(culture,
                $"{type}: one of {members.Count} {FactionFileName} faction(s) at random: {listed}"),
            Targets = factions
        };
    }

    /// <summary>
    ///     Every name FACTION.TXT declares for an id, joined, or null when it is not read or declares none.
    /// </summary>
    private string? FactionName(int id)
    {
        return _factions is not null && _factions.TryGetValue(id, out var names) && names.Count > 0
            ? string.Join(" / ", names)
            : null;
    }

    /// <summary>
    ///     A MAPS.BSA building type (+0x18 of the 26-byte building record), which the candidate matcher
    ///     (<c>sub_339B2</c>, and <c>sub_337AD</c> for places) compares with the value: equal, except that 17 to 20
    ///     match each other; kind -6 takes any type below 17. The names are the talk menu's (<c>sub_1822D</c>); the
    ///     game never prints a people group.
    /// </summary>
    private static DaggerfallQuestReference ResolveBuilding(DaggerfallQbnSection section, int record, int value)
    {
        var reference = new DaggerfallQuestReference
        {
            Kind = DaggerfallQuestReferenceKind.Building,
            Section = section,
            RecordIndex = record,
            Value = value,
            Status = DaggerfallQuestReferenceStatus.Named,
            Provenance = DaggerfallQuestNameProvenance.ExecutableTable,
            Text = NonHome
        };
        if (value == NonHomeKind)
        {
            return reference;
        }

        if (DaggerfallQuestValueTables.BuildingTalkNames.TryGetValue(value, out var name))
        {
            return reference with { Text = name, Targets = [new DaggerfallQuestReferenceTarget(name)] };
        }

        return value switch
        {
            DaggerfallQuestValueTables.PalaceBuildingType => reference with
            {
                Text = Palace, Targets = [new DaggerfallQuestReferenceTarget("palace")]
            },
            >= DaggerfallQuestValueTables.FirstHomeBuildingType
                and <= DaggerfallQuestValueTables.LastHomeBuildingType =>
                reference with { Text = Home, Targets = [new DaggerfallQuestReferenceTarget("home")] },
            _ => reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing,
                Text = string.Create(CultureInfo.InvariantCulture,
                    $"building type {value} has no name in FALL.EXE's talk menu")
            }
        };
    }

    /// <summary>
    ///     Kinds -7, -5, -4 and -3 (<c>sub_31B8A</c>, the jump table at 0x32106): the value is another NPC of the
    ///     program (<c>sub_30A23</c>), and the NPC waits a pass while that one has no person yet. -7 takes the opposite
    ///     sex of the other's flat (FLATS.CFG's sex bit), then any building but a home (0x32144); -5 the other's
    ///     faction (0x3219F); -4 and -3 one of its faction's three <c>enemy:</c> or <c>ally:</c> factions at random, or
    ///     The Merchants (510) when it lists none, and become kind -5 when the other's faction has no record
    ///     (0x321BB..0x32277). -4 with the value 10000 picks a faction whose reputation is below 0 instead, else any
    ///     building but a home (0x32034).
    /// </summary>
    private static DaggerfallQuestReference ResolvePerson(DaggerfallQbnFile program, DaggerfallQbnNpc npc)
    {
        var other = DaggerfallQbnSections.Label(DaggerfallQbnSection.Npc) +
                    npc.Value.ToString(CultureInfo.InvariantCulture);
        var reference = new DaggerfallQuestReference
        {
            Kind = DaggerfallQuestReferenceKind.Person,
            Section = DaggerfallQbnSection.Npc,
            RecordIndex = npc.Index,
            Value = npc.Value,
            Status = DaggerfallQuestReferenceStatus.Named,
            Provenance = DaggerfallQuestNameProvenance.ExecutableTable,
            Text = string.Empty
        };
        if (npc.Kind == -4 && npc.Value == HostileFactionValue)
        {
            return reference with
            {
                Text = "a member of a faction whose record's reputation (+0x1D, which FACTION.TXT's rep: sets) is " +
                       "below 0, at random (anyone outside a home, as kind -6, when there is none)"
            };
        }

        if (program.Record(DaggerfallQbnSection.Npc, npc.Value) is null)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing, Text = "no " + other + " in this program"
            };
        }

        var text = npc.Kind switch
        {
            -7 => "of the opposite sex to " + other + ", then anyone outside a home (as kind -6)",
            -5 => "a member of " + other + "'s faction",
            -4 => "a member of an enemy of " + other + "'s faction: one of its enemy: factions at random, The " +
                  "Merchants (510) when it lists none (kind -5 when " + other + "'s faction has no record)",
            _ => "a member of an ally of " + other + "'s faction: one of its ally: factions at random, The Merchants " +
                 "(510) when it lists none (kind -5 when " + other + "'s faction has no record)"
        };
        return reference with { Text = text };
    }

    /// <summary>
    ///     A non-gold item (<c>sub_32EC8</c>): a group below 0 is drawn at random from the 25 groups 0 to 27 with a
    ///     list (0x330D8..0x33105); a subgroup below 0 is picked by <c>sub_5E450</c> (not read: the group's templates
    ///     are listed); otherwise <c>sub_5E540</c> builds the subgroup-th template of the group's list, group 13 always
    ///     the painting, group 7 always the book, group 11 the map, groups 4 and 5 the subgroup-th MAGIC.DEF record of
    ///     their kind. Groups 6 and 12 swap the stored group by the player's sex, and groups 9 and 10 rewrite some
    ///     stored subgroups, after the template is chosen (0x5DF15..0x5DF4F): the name does not change.
    /// </summary>
    private DaggerfallQuestReference ResolveItem(DaggerfallQbnItem item)
    {
        var culture = CultureInfo.InvariantCulture;
        var group = (int)item.Word3;
        var subgroup = (int)item.Word5;
        var reference = new DaggerfallQuestReference
        {
            Kind = DaggerfallQuestReferenceKind.Item,
            Section = DaggerfallQbnSection.Item,
            RecordIndex = item.Index,
            Value = group,
            Subgroup = subgroup,
            Status = DaggerfallQuestReferenceStatus.Named,
            Provenance = DaggerfallQuestNameProvenance.ExecutableTable,
            Text = string.Empty
        };
        if (group < 0)
        {
            var then = subgroup < 0
                ? "a template of it as the game picks it"
                : string.Create(culture, $"its subgroup {subgroup}");
            return reference with
            {
                Text = "a random group, any of groups 0 to 27 but 4, 5 and 11, then " + then
            };
        }

        if (group >= DaggerfallQuestValueTables.ItemGroupCount)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing,
                Text = string.Create(culture, $"no item group {group}: FALL.EXE's groups are 0 to 28")
            };
        }

        if (group is DaggerfallQuestValueTables.MagicItemGroup or DaggerfallQuestValueTables.ArtifactGroup)
        {
            return ResolveMagic(reference, group, subgroup);
        }

        if (group == DaggerfallQuestValueTables.PaintingGroup)
        {
            return Template(reference, DaggerfallQuestValueTables.PaintingTemplate, true);
        }

        if (group == DaggerfallQuestValueTables.MapGroup)
        {
            return Template(reference, DaggerfallQuestValueTables.MapTemplate, true);
        }

        if (group == DaggerfallQuestValueTables.BookGroup)
        {
            var book = Template(reference, DaggerfallQuestValueTables.BookTemplate, false);
            return book with { Text = book.Text + " (the game shows the title of the book it picks)" };
        }

        var list = DaggerfallQuestValueTables.ItemGroups[group]!;
        var printed = group != DaggerfallQuestValueTables.GoldGroup;
        if (subgroup < 0)
        {
            var names = list.Select(index => DaggerfallQuestValueTables.ItemTemplateNames[index]).Distinct().ToList();
            if (names.Count == 1)
            {
                return reference with
                {
                    Text = names[0], Targets = [new DaggerfallQuestReferenceTarget(names[0])], IsPrintedName = printed
                };
            }

            return reference with
            {
                Text = string.Create(culture,
                    $"one of group {group}'s {list.Count} templates{DistinctNames(names.Count, list.Count)}, as the " +
                    $"game picks it: {Listed(names)}"),
                Targets = [.. names.Select(name => new DaggerfallQuestReferenceTarget(name))]
            };
        }

        if (subgroup >= list.Count)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing,
                Text = string.Create(culture,
                    $"subgroup {subgroup} is past group {group}'s {list.Count} templates (the game reads past the " +
                    $"list)")
            };
        }

        return Template(reference, list[subgroup], printed && !item.IsLetter);
    }

    private DaggerfallQuestReference ResolveMagic(DaggerfallQuestReference reference, int group, int subgroup)
    {
        var culture = CultureInfo.InvariantCulture;
        if (_magic is null)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Unavailable,
                Provenance = DaggerfallQuestNameProvenance.GameData,
                Text = "no " + DaggerfallMagicDef.FileName
            };
        }

        // Both kinds are enchanted items, which the '%it' handler (0x4847E) hands to sub_4A56A, not read: the value is
        // named as the record it selects, and IsPrintedName stays false, so the record keeps its label.
        var artifacts = group == DaggerfallQuestValueTables.ArtifactGroup;
        var records = artifacts ? _magic.Artifacts : _magic.Regular;
        var kind = artifacts ? "artifacts" : "records of group 4, each on a random base item";
        reference = reference with { Provenance = DaggerfallQuestNameProvenance.GameData };
        if (subgroup < 0)
        {
            var names = records.Select(record => record.Name).Distinct().ToList();
            var distinct = DistinctNames(names.Count, records.Count);
            var listed = Listed(names);
            return reference with
            {
                Text = string.Create(culture,
                    $"one of {DaggerfallMagicDef.FileName}'s {records.Count} {kind}{distinct}, as the game picks " +
                    $"it: {listed}"),
                Targets = [.. names.Select(name => new DaggerfallQuestReferenceTarget(name))]
            };
        }

        if (subgroup >= records.Count)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing,
                Text = string.Create(culture,
                    $"{DaggerfallMagicDef.FileName} holds {records.Count} {kind}, and subgroup {subgroup} is past them")
            };
        }

        var chosen = records[subgroup].Name;
        return reference with
        {
            Text = artifacts ? chosen : chosen + " (" + DaggerfallMagicDef.FileName + ", on a random base item)",
            Targets = [new DaggerfallQuestReferenceTarget(chosen)]
        };
    }

    private static DaggerfallQuestReference Template(DaggerfallQuestReference reference, int template, bool printed)
    {
        var name = DaggerfallQuestValueTables.ItemTemplateNames[template];
        return reference with
        {
            Text = name, Targets = [new DaggerfallQuestReferenceTarget(name)], IsPrintedName = printed
        };
    }

    /// <summary>
    ///     A foe (<c>sub_3323C</c> into <c>sub_78566</c>): ids 98 and 99 are read as 0; below 0x80 the creature table,
    ///     from 0x80 the class table at the id less 0x80, whose stats come from CLASS%02d.CFG for the id and 0x7F. The
    ///     name is what qkey prints for the foe's macro (but the '=foe_' form, which prints a generated name).
    /// </summary>
    private static DaggerfallQuestReference ResolveFoe(DaggerfallQbnFoe foe)
    {
        var culture = CultureInfo.InvariantCulture;
        var id = (int)foe.MonsterId;
        var reference = new DaggerfallQuestReference
        {
            Kind = DaggerfallQuestReferenceKind.Foe,
            Section = DaggerfallQbnSection.Foe,
            RecordIndex = foe.Index,
            Value = id,
            Status = DaggerfallQuestReferenceStatus.Named,
            Provenance = DaggerfallQuestNameProvenance.ExecutableTable,
            Text = string.Empty
        };
        if (DaggerfallQuestValueTables.CreatureName(id) is { } creature)
        {
            return Printed(reference, creature, creature);
        }

        if (id is 98 or 99)
        {
            var rat = DaggerfallQuestValueTables.CreatureNames[0];
            return Printed(reference, rat, string.Create(culture, $"{rat} (the game reads {id} as creature 0)"));
        }

        if (id == DaggerfallQuestValueTables.NullClassId)
        {
            return reference with
            {
                Status = DaggerfallQuestReferenceStatus.Missing,
                Text = "no name: FALL.EXE's class-name entry for 147 is a null pointer (the game loads the Rat's " +
                       "stats, ENEMY000.CFG)"
            };
        }

        if (DaggerfallQuestValueTables.ClassName(id) is { } className)
        {
            var stats = id & 0x7F;
            return Printed(reference, className,
                string.Create(culture, $"{className} (stats from CLASS{stats:D2}.CFG)"));
        }

        return reference with
        {
            Status = DaggerfallQuestReferenceStatus.Missing,
            Text = id < DaggerfallQuestValueTables.FirstClassId
                ? "not a creature: FALL.EXE names creatures 0 to 42, and its name table runs on into ingredient names"
                : "not a class: FALL.EXE names classes 128 to 146"
        };
    }

    private static DaggerfallQuestReference Printed(DaggerfallQuestReference reference, string name, string text)
    {
        return reference with
        {
            Text = text, Targets = [new DaggerfallQuestReferenceTarget(name)], IsPrintedName = true
        };
    }

    /// <summary>
    ///     " (33 distinct names)" when a list names some entries alike (group 6's 41 templates name 33), else empty:
    ///     <see cref="Listed" /> shows each name once.
    /// </summary>
    private static string DistinctNames(int distinct, int entries)
    {
        return distinct == entries
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $" ({distinct} distinct names)");
    }

    /// <summary>The first names, then how many more: "Dagger, Tanto, Staff and 16 more".</summary>
    private static string Listed(List<string> names)
    {
        var shown = string.Join(", ", names.Take(RangeNamesShown));
        return names.Count > RangeNamesShown
            ? shown + string.Create(CultureInfo.InvariantCulture, $" and {names.Count - RangeNamesShown} more")
            : shown;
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
