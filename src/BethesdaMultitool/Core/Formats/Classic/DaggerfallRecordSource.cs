using System.Globalization;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Synthesizes browsable records from a Daggerfall install. From <c>MAPS.BSA</c>: one
///     <c>DREG</c> per region (all 62, the 17 authored-empty ones included — they are named
///     entities the political overlay refers to) and one <c>DLOC</c> per location, carrying the
///     map-table classification and coordinates plus the exterior and dungeon summaries. From
///     <c>TEXT.RSC</c>: one <c>DTXT</c> per string-table record with its subrecord variants. From
///     <c>BOOKS/</c>: one <c>DBOK</c> per book with its pages. Then one <c>DMSH</c> per ARCH3D
///     mesh, one <c>DBLK</c> per BLOCKS entry, one <c>DQST</c> per quest (its QRC messages and
///     its decoded QBN program, whose places, people, sounds, movies and started quests are named
///     from the install's data: <see cref="DaggerfallQuestReferenceIndex" />), one <c>DSND</c> per
///     DAGGER.SND sound and one <c>DMUS</c> per MIDI.BSA song. ARCH3D.BSA and DAGGER.SND are read loose, else out of
///     the 1.0 CD's PACKED.DAT (<c>ClassicPackedArchive</c>). An install with no MAPS.BSA whose loose region tables
///     read (the 1995 demos, <see cref="Daggerfall1995RegionTables" />) gets one <c>DREG</c> for Z.CFG's region and
///     one <c>DLOC</c> per MAPTABLE entry instead, each holding the tables' own fields
///     (<see cref="BuildDemoRegionRecord" />, <see cref="BuildDemoLocationRecord" />).
/// </summary>
internal static class DaggerfallRecordSource
{
    /// <summary>Domain byte for <c>DREG</c> (region) records.</summary>
    public const byte RegionDomain = 0x10;

    /// <summary>Domain byte for <c>DLOC</c> (location) records.</summary>
    public const byte LocationDomain = 0x11;

    /// <summary>Domain byte for <c>DTXT</c> (TEXT.RSC string) records.</summary>
    public const byte TextDomain = 0x12;

    /// <summary>Domain byte for <c>DBOK</c> (book) records.</summary>
    public const byte BookDomain = 0x13;

    /// <summary>The record signature used for a region.</summary>
    public const string RegionRecordType = "DREG";

    /// <summary>The record signature used for a location.</summary>
    public const string LocationRecordType = "DLOC";

    /// <summary>The record signature used for a TEXT.RSC record.</summary>
    public const string TextRecordType = "DTXT";

    /// <summary>The record signature used for a book.</summary>
    public const string BookRecordType = "DBOK";

    /// <summary>Domain byte for <c>DMSH</c> (ARCH3D mesh) records.</summary>
    public const byte MeshDomain = 0x14;

    /// <summary>The record signature used for a mesh.</summary>
    public const string MeshRecordType = "DMSH";

    /// <summary>Domain byte for <c>DBLK</c> (BLOCKS.BSA block) records.</summary>
    public const byte BlockDomain = 0x15;

    /// <summary>The record signature used for a block.</summary>
    public const string BlockRecordType = "DBLK";

    /// <summary>Domain byte for <c>DQST</c> (quest) records.</summary>
    public const byte QuestDomain = 0x16;

    /// <summary>The record signature used for a quest.</summary>
    public const string QuestRecordType = "DQST";

    /// <summary>Domain byte for <c>DSND</c> (sound effect) records.</summary>
    public const byte SoundDomain = 0x17;

    /// <summary>Domain byte for <c>DMUS</c> (music) records.</summary>
    public const byte MusicDomain = 0x18;

    /// <summary>The record signature used for a sound effect.</summary>
    public const string SoundRecordType = "DSND";

    /// <summary>The record signature used for a music track.</summary>
    public const string MusicRecordType = "DMUS";

    /// <summary>Domain byte for <c>DVID</c> (movie) records.</summary>
    public const byte VideoDomain = 0x19;

    /// <summary>The record signature used for a movie.</summary>
    public const string VideoRecordType = "DVID";

    public const byte CreatureDomain = 0x1A;
    public const string CreatureRecordType = "DCRT";

    /// <summary>
    ///     The types whose FormID is the record's position, not an identity the game keeps: <c>DVID</c> (the .VID
    ///     files in name order), <c>DMUS</c> (the MIDI.BSA listing), <c>DBLK</c> (the BLOCKS.BSA index) and
    ///     <c>DMSH</c> (the ARCH3D.BSA index). One entry added moves every later id, so two builds pair these by
    ///     position (<see cref="ClassicPositionalIds" />). Every other type is keyed by the game's own number or name.
    /// </summary>
    public static readonly IReadOnlySet<string> PositionNumberedTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        VideoRecordType,
        MusicRecordType,
        BlockRecordType,
        MeshRecordType
    };

    private const string MusicArchiveName = "MIDI.BSA";

    private const string MapsArchiveName = "MAPS.BSA";
    private const string BooksDirectoryName = "BOOKS";

    /// <summary>
    ///     Reads <paramref name="dataRoot" /> (the ARENA2 directory) and appends every synthesized
    ///     record to <paramref name="records" />.
    /// </summary>
    public static void Populate(string dataRoot, RecordCollection records,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(records);

        // A PACKED.DAT tried for ARCH3D.BSA or DAGGER.SND that served nothing is reported on the log, which the
        // console shows, once per distinct text: both files' "no archive reader opens it" is one line.
        var packedFailures = new SortedSet<string>(StringComparer.Ordinal);
        var maps = PopulateMaps(dataRoot, records, cancellationToken);
        if (maps is null)
        {
            PopulateDemoRegionTables(dataRoot, records, cancellationToken);
        }

        PopulateText(dataRoot, records, cancellationToken);
        PopulateBooks(dataRoot, records, cancellationToken);
        PopulateMeshes(dataRoot, records, packedFailures, cancellationToken);
        PopulateBlocks(dataRoot, records, cancellationToken);
        PopulateQuests(dataRoot, maps, records, cancellationToken);
        PopulateSounds(dataRoot, records, packedFailures, cancellationToken);
        PopulateMusic(dataRoot, records, cancellationToken);
        PopulateVideos(dataRoot, records, cancellationToken);
        records.GenericRecords.AddRange(DaggerfallCreatureActors.ReadRecords(dataRoot, cancellationToken));
        foreach (var failure in packedFailures)
        {
            Logger.Instance.Warn("Daggerfall records: " + failure + ".");
        }
    }

    private static void PopulateVideos(string dataRoot, RecordCollection records, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(dataRoot))
        {
            return;
        }

        var paths = Directory.EnumerateFiles(dataRoot)
            .Where(p => DaggerfallVidFile.IsVidFileName(Path.GetFileName(p)))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (var i = 0; i < paths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(BuildVideoRecord(i,
                DaggerfallVidFile.Parse(File.ReadAllBytes(paths[i]), Path.GetFileName(paths[i]))));
        }
    }

    /// <summary>Builds the record form of one movie. Identity is its position in name order.</summary>
    public static GenericEsmRecord BuildVideoRecord(int index, DaggerfallVidFile video)
    {
        ArgumentNullException.ThrowIfNull(video);

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Width"] = video.Width,
            ["Height"] = video.Height,
            ["Frames"] = video.FrameCount,
            ["DeclaredFrames"] = video.DeclaredFrameCount,
            ["AudioSamples"] = video.Audio.Length,
            ["AudioSeconds"] = Math.Round(video.AudioSeconds, 2),
            ["HeaderDelay"] = video.GlobalDelay,
            ["EndsCleanly"] = video.EndOfFileSeen
        };

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(VideoDomain, (uint)index),
            RecordType = VideoRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(Path.GetFileNameWithoutExtension(video.Name).ToUpperInvariant()),
            FullName = null,
            Fields = fields
        };
    }

    private static void PopulateSounds(string dataRoot, RecordCollection records, SortedSet<string> packedFailures,
        CancellationToken cancellationToken)
    {
        if (DaggerfallSoundFile.OpenInDirectory(dataRoot, out var packedFailure) is not { } sounds)
        {
            if (packedFailure is not null)
            {
                packedFailures.Add(packedFailure);
            }

            return;
        }

        for (var i = 0; i < sounds.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(BuildSoundRecord(sounds, i));
        }
    }

    private static void PopulateMusic(string dataRoot, RecordCollection records, CancellationToken cancellationToken)
    {
        var path = Path.Combine(dataRoot, MusicArchiveName);
        if (!File.Exists(path))
        {
            return;
        }

        using var archive = ArchiveReader.Open(path);
        var index = 0;
        foreach (var entry in archive.ListFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = archive.ReadFile(entry.FullPath);
            records.GenericRecords.Add(BuildMusicRecord(index++, entry.Name, bytes));
        }
    }

    /// <summary>
    ///     Builds the record form of one DAGGER.SND sound. Identity is the archive index because
    ///     retail repeats one sound id.
    /// </summary>
    public static GenericEsmRecord BuildSoundRecord(DaggerfallSoundFile sounds, int index)
    {
        ArgumentNullException.ThrowIfNull(sounds);

        var id = sounds.SoundId(index);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["SoundId"] = (int)id,
            ["Samples"] = sounds.Samples(index).Length,
            ["Seconds"] = Math.Round(sounds.DurationSeconds(index), 3),
            ["Format"] = $"{DaggerfallSoundFile.SampleRate} Hz, {DaggerfallSoundFile.BitsPerSample}-bit unsigned, mono"
        };

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(SoundDomain, (uint)index),
            RecordType = SoundRecordType,
            EditorId = $"SOUND{id}",
            FullName = null,
            Fields = fields
        };
    }

    /// <summary>
    ///     Builds the record form of one MIDI.BSA entry: the song decoded the way FALL.EXE plays it
    ///     (<see cref="HmiFile" />), with its track table, note-ons, end tick and length in seconds at its
    ///     120 Hz timer, the global loop in seconds (null without one), the source name trailer and the first
    ///     declared BPM. A song the strict decoder refuses keeps its byte count and records the reason as
    ///     <c>DecodeError</c> rather than failing the whole install.
    /// </summary>
    public static GenericEsmRecord BuildMusicRecord(int index, string name, byte[]? bytes)
    {
        ArgumentNullException.ThrowIfNull(name);

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Bytes"] = bytes?.Length ?? 0
        };

        if (bytes is not null && HmiFile.IsHmi(bytes))
        {
            try
            {
                var song = HmiFile.Parse(bytes, name);
                fields["Tag"] = song.Tag;
                fields["Tracks"] = song.Tracks.Count;
                fields["LargestTrack"] = song.Tracks.Max(t => t.Length);
                fields["NoteOns"] = song.NoteOnCount;
                fields["EndTick"] = song.EndTick;
                fields["Seconds"] = Math.Round(song.TicksToSeconds(song.EndTick), 3);
                fields["LoopStartSeconds"] =
                    song.LoopStartTick is { } loopStart ? Math.Round(song.TicksToSeconds(loopStart), 3) : null;
                fields["LoopEndSeconds"] =
                    song.LoopEndTick is { } loopEnd ? Math.Round(song.TicksToSeconds(loopEnd), 3) : null;
                fields["SourceName"] = song.SourceName;
                fields["DeclaredBpm"] = song.DeclaredBpm is { } bpm ? (int)bpm : null;
            }
            catch (InvalidDataException ex)
            {
                fields["DecodeError"] = ex.Message;
            }
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(MusicDomain, (uint)index),
            RecordType = MusicRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(name),
            FullName = null,
            Fields = fields
        };
    }

    private static void PopulateQuests(string dataRoot, DaggerfallMapsFile? maps, RecordCollection records,
        CancellationToken cancellationToken)
    {
        // One operand-count table for the install (its COUNT.DAT, else the baked 1.07 table), and every quest loaded
        // before any record is built: the pairing note of a QBN without text looks at the text-only quests.
        var opcodes = DaggerfallQbnOpcodes.ForDataRoot(dataRoot);
        var quests = new List<DaggerfallQuestFile>();
        foreach (var name in DaggerfallQuestFile.EnumerateNames(dataRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            quests.Add(DaggerfallQuestFile.Load(dataRoot, name, opcodes));
        }

        if (quests.Count == 0)
        {
            return;
        }

        // One reference index for the install too, over the MAPS.BSA the location records were built from.
        var references = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, dataRoot, maps);
        var pairing = DaggerfallQuestPairing.Analyze(quests).ToDictionary(n => n.QuestName, StringComparer.Ordinal);
        var release = DaggerfallDialogueRelease.ForDataRoot(dataRoot);
        var entries = release.ReadConversations(dataRoot, quests.Select(q => q.Name).ToList(), cancellationToken)
            .Where(q => q.Steps.Count > 0).ToDictionary(q => q.Stem, q => q.Steps[0].MessageId, StringComparer.OrdinalIgnoreCase);
        var ids = quests.ToLookup(quest => QuestFormId(quest.Name));
        foreach (var quest in quests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int? entry = ids[QuestFormId(quest.Name)].Count() == 1 && entries.TryGetValue(quest.Name, out var id) ? id : null;
            records.GenericRecords.Add(BuildQuestRecord(quest, pairing.GetValueOrDefault(quest.Name), references, entry));
        }
    }

    /// <summary>
    ///     Builds the record form of one quest: its text messages, the QBN's size and header words, and from the decoded
    ///     program its record counts, its tasks (<c>Tasks</c>: the states actions name in slot 0;
    ///     <c>ScatteredTasks</c>: those whose actions are not one run in file order, <see cref="DaggerfallQuestView" />),
    ///     opcode census, diagnostics and the full listing (<c>Program</c>, the <see cref="DaggerfallQbnDumpWriter" />
    ///     text). With the install's <paramref name="references" />, the values the program points at are named from its
    ///     data, in the listing and in <c>References</c> (one <see cref="DaggerfallQuestReference.Summary" /> per value,
    ///     separated by "; "). A QBN that does not decode keeps its raw facts and says why.
    /// </summary>
    public static GenericEsmRecord BuildQuestRecord(DaggerfallQuestFile quest,
        DaggerfallQuestPairingNote? pairing = null, DaggerfallQuestReferenceIndex? references = null) =>
        BuildQuestRecord(quest, pairing, references, null);

    private static GenericEsmRecord BuildQuestRecord(DaggerfallQuestFile quest, DaggerfallQuestPairingNote? pairing,
        DaggerfallQuestReferenceIndex? references, int? dialogueEntry)
    {
        ArgumentNullException.ThrowIfNull(quest);

        var culture = CultureInfo.InvariantCulture;
        var view = DaggerfallQuestView.Build(quest, references);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Messages"] = quest.Text?.Records.Count ?? 0,
            ["CompiledBytes"] = quest.Compiled.Length
        };
        if (dialogueEntry is { } entry)
        {
            fields[DaggerfallDialogueView.EntryMessageField] = entry;
        }

        if (quest.Compiled.Length > 0)
        {
            fields["CompiledHeader"] = string.Join(" ",
                quest.CompiledHeader.Take(16).Select(w => w.ToString("X4", culture)));
        }

        if (quest.Program is { } program)
        {
            fields["Items"] = program.Items.Count;
            fields["Npcs"] = program.Npcs.Count;
            fields["Places"] = program.Places.Count;
            fields["Clocks"] = program.Clocks.Count;
            fields["Foes"] = program.Foes.Count;
            fields["States"] = program.States.Count;
            fields["Actions"] = program.Actions.Count;
            fields["Tasks"] = view.Tasks.Count;
            fields["ScatteredTasks"] = view.Tasks.Count(task => task.IsScattered);
            if (program.Symbols.Count > 0)
            {
                fields["Symbols"] = program.Symbols.Count;
            }

            fields["Opcodes"] = string.Join(", ", program.Actions
                .GroupBy(a => (int)a.Opcode)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key)
                .Select(g => string.Create(culture, $"{g.Key} {DaggerfallQbnOpcodes.NameOf(g.Key)}={g.Count()}")));
        }
        else if (quest.Program1995 is { } demo)
        {
            fields["Items"] = demo.Items.Count;
            fields["Npcs"] = demo.Npcs.Count;
            fields["Places"] = demo.Places.Count;
            fields["Topics"] = demo.Topics.Count;
            fields["Clocks"] = demo.Clocks.Count;
            fields["Foes"] = demo.Foes.Count;
            fields["States"] = demo.States.Count;
            fields["Actions"] = demo.Actions.Count;
            fields["Opcodes"] = string.Join(", ", demo.Actions.GroupBy(action => (action.Opcode, action.Name))
                .OrderByDescending(group => group.Count()).ThenBy(group => group.Key.Opcode)
                .Select(group => string.Create(culture, $"{group.Key.Opcode} {group.Key.Name}={group.Count()}")));
            var lines = DaggerfallQbn1995Listing.ReferenceLines(quest, demo);
            if (lines.Count > 0)
            {
                fields["References"] = string.Join("; ", lines);
            }
        }
        else if (quest.ProgramError is not null)
        {
            fields["ProgramError"] = quest.ProgramError;
        }

        if (quest.Diagnostics.Count > 0)
        {
            fields["Diagnostics"] = quest.Diagnostics.Count;
            fields["DiagnosticKinds"] = string.Join(", ", quest.Diagnostics
                .GroupBy(d => d.Kind)
                .OrderBy(g => g.Key)
                .Select(g => string.Create(culture, $"{g.Key}={g.Count()}")));
        }

        if (pairing?.ProbableSibling is { } sibling)
        {
            fields["ProbableText"] = string.Create(culture,
                $"{sibling}.QRC ({pairing.SiblingMacroHits} of {pairing.SiblingMacroCount} macros name records here; the game never attaches it)");
        }

        if (references is not null && view.References.Count > 0)
        {
            fields["References"] = string.Join("; ", view.References.Select(r => r.Summary));
        }

        string? first = null;
        foreach (var record in quest.Text?.Records ?? [])
        {
            var text = record.Subrecords.FirstOrDefault(s => s.Length > 0);
            if (text is null)
            {
                continue;
            }

            first ??= text;
            fields[$"Message{record.Id:D4}"] = ClassicRecordNaming.OneLine(text);
        }

        if (quest.Program is not null || quest.Program1995 is not null)
        {
            fields["Program"] = DaggerfallQbnDumpWriter.Write(view, pairing);
        }

        return new GenericEsmRecord
        {
            FormId = QuestFormId(quest.Name),
            RecordType = QuestRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(quest.Name),
            FullName = first is null ? null : ClassicRecordNaming.Summarize(first),
            Fields = fields
        };
    }

    /// <summary>
    ///     The FormID of the <c>DQST</c> record of a quest name (any case): <see cref="QuestDomain" /> and the name's
    ///     stable index. A quest page links a started quest by it.
    /// </summary>
    public static uint QuestFormId(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return ClassicFormIdScheme.Compose(QuestDomain, StableNameIndex(name));
    }

    /// <summary>
    ///     A quest's identity is its base name, so its stable index is a 24-bit FNV-1a hash of the
    ///     upper-cased name — the same scheme the Arena .INF records use.
    /// </summary>
    private static uint StableNameIndex(string name)
    {
        const uint offsetBasis = 2166136261;
        const uint prime = 16777619;

        var hash = offsetBasis;
        foreach (var character in name.ToUpperInvariant())
        {
            hash = (hash ^ character) * prime;
        }

        var folded = ((hash >> 24) ^ hash) & ClassicFormIdScheme.MaxIndex;
        return folded == 0 ? 1 : folded;
    }

    private static void PopulateBlocks(string dataRoot, RecordCollection records, CancellationToken cancellationToken)
    {
        var blocksPath = Path.Combine(dataRoot, DaggerfallBlocksFile.FileName);
        if (!File.Exists(blocksPath))
        {
            PopulateLooseBlocks(dataRoot, records, cancellationToken);
            return;
        }

        var blocks = DaggerfallBlocksFile.Open(blocksPath);
        for (var i = 0; i < blocks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(BuildBlockRecord(blocks, i));
        }
    }

    /// <summary>
    ///     An install without BLOCKS.BSA (the 1995 demos, which ship five loose RDB blocks each): one <c>DBLK</c> per
    ///     loose <c>*.RDB</c> and <c>*.RMB</c> of the data directory, in name order, its identity the position in that
    ///     order. Marked <c>Source</c> "loose"; a block that does not parse keeps its size and says why
    ///     (<c>DecodeError</c>) rather than failing the install.
    /// </summary>
    private static void PopulateLooseBlocks(string dataRoot, RecordCollection records,
        CancellationToken cancellationToken)
    {
        var paths = LooseBlockPaths(dataRoot);
        for (var i = 0; i < paths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(BuildLooseBlockRecord(i, Path.GetFileName(paths[i]),
                File.ReadAllBytes(paths[i])));
        }
    }

    /// <summary>
    ///     The loose <c>*.RDB</c> and <c>*.RMB</c> files of a data directory in name order, the order whose position
    ///     is a loose block's identity (<see cref="PopulateLooseBlocks" />); empty when the directory does not exist.
    /// </summary>
    private static List<string> LooseBlockPaths(string dataRoot)
    {
        if (!Directory.Exists(dataRoot))
        {
            return [];
        }

        return Directory.EnumerateFiles(dataRoot)
            .Where(static path => DaggerfallBlocksFile.TypeOf(Path.GetFileName(path)) is DaggerfallBlockType.Rdb
                or DaggerfallBlockType.Rmb)
            .OrderBy(static path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     The <c>DBLK</c> FormID of every block an install holds, by name (without regard to case), as
    ///     <see cref="PopulateBlocks" /> numbers them: BLOCKS.BSA's index when it exists, else the loose file's
    ///     position in name order (<see cref="LooseBlockPaths" />).
    /// </summary>
    /// <param name="dataRoot">The data directory.</param>
    /// <returns>The FormIDs by block name.</returns>
    internal static Dictionary<string, uint> BlockFormIds(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        var ids = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        var blocksPath = Path.Combine(dataRoot, DaggerfallBlocksFile.FileName);
        if (File.Exists(blocksPath))
        {
            var blocks = DaggerfallBlocksFile.Open(blocksPath);
            for (var i = 0; i < blocks.Count; i++)
            {
                ids.TryAdd(blocks.Name(i), ClassicFormIdScheme.Compose(BlockDomain, (uint)i));
            }

            return ids;
        }

        var paths = LooseBlockPaths(dataRoot);
        for (var i = 0; i < paths.Count; i++)
        {
            ids.TryAdd(Path.GetFileName(paths[i]), ClassicFormIdScheme.Compose(BlockDomain, (uint)i));
        }

        return ids;
    }

    /// <summary>
    ///     Builds the record form of one loose RDB or RMB file (an install without BLOCKS.BSA): the census
    ///     <see cref="BuildBlockRecord" /> gives an archived block, <c>Source</c> "loose", and a parse that fails kept
    ///     as <c>DecodeError</c>. Identity is the file's position in name order.
    /// </summary>
    /// <param name="index">The file's position among the loose blocks in name order.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="bytes">The file.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord BuildLooseBlockRecord(int index, string name, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(bytes);

        var type = DaggerfallBlocksFile.TypeOf(name);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Kind"] = type.ToString().ToUpperInvariant(),
            ["Bytes"] = bytes.Length,
            ["Source"] = "loose"
        };

        string? fullName = null;
        try
        {
            switch (type)
            {
                case DaggerfallBlockType.Rmb:
                    fullName = DescribeRmb(DaggerfallRmbBlock.Parse(bytes, name), fields);
                    break;
                case DaggerfallBlockType.Rdb:
                    DescribeRdb(DaggerfallRdbBlock.Parse(bytes, name), fields);
                    break;
            }
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentOutOfRangeException
                                          or IndexOutOfRangeException)
        {
            fields["DecodeError"] = error.Message;
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(BlockDomain, (uint)index),
            RecordType = BlockRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(name),
            FullName = fullName,
            Fields = fields
        };
    }

    /// <summary>Builds the record form of one BLOCKS.BSA entry. Identity is the archive index.</summary>
    public static GenericEsmRecord BuildBlockRecord(DaggerfallBlocksFile blocks, int index)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        var name = blocks.Name(index);
        var type = blocks.TypeAt(index);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Kind"] = type.ToString().ToUpperInvariant(),
            ["Bytes"] = blocks.RecordBytes(index).Length
        };

        string? fullName = null;
        switch (type)
        {
            case DaggerfallBlockType.Rmb:
                fullName = DescribeRmb(blocks.ParseRmb(index), fields);
                break;
            case DaggerfallBlockType.Rdb:
                DescribeRdb(blocks.ParseRdb(index), fields);
                break;
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(BlockDomain, (uint)index),
            RecordType = BlockRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(name),
            FullName = fullName,
            Fields = fields
        };
    }

    private static string? DescribeRmb(DaggerfallRmbBlock block, Dictionary<string, object?> fields)
    {
        var exteriors = block.SubRecords.Select(s => s.Exterior).ToList();
        var interiors = block.SubRecords.Select(s => s.Interior).ToList();
        fields["SubBlocks"] = block.SubRecords.Count;
        fields["Models"] = block.AllModels.Count();
        fields["Flats"] = exteriors.Sum(e => e.Flats.Count) + interiors.Sum(i => i.Flats.Count) + block.MiscFlats.Count;
        fields["People"] = exteriors.Sum(e => e.People.Count) + interiors.Sum(i => i.People.Count);
        fields["Doors"] = exteriors.Sum(e => e.Doors.Count) + interiors.Sum(i => i.Doors.Count);
        fields["Section3"] = exteriors.Sum(e => e.Section3.Count) + interiors.Sum(i => i.Section3.Count);
        fields["GroundTextures"] = block.GroundTiles.Select(t => t.TextureRecord).Distinct().Count();
        fields["Scenery"] = block.GroundScenery.Count(s => s.HasScenery);

        var buildingTypes = block.Buildings.Take(block.SubRecords.Count)
            .GroupBy(b => b.BuildingType)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.ToString(), StringComparer.Ordinal)
            .Select(g => $"{g.Key}={g.Count()}")
            .ToList();
        if (buildingTypes.Count > 0)
        {
            fields["BuildingTypes"] = string.Join(", ", buildingTypes);
        }

        return string.IsNullOrEmpty(block.HeaderName) ? null : block.HeaderName;
    }

    private static void DescribeRdb(DaggerfallRdbBlock block, Dictionary<string, object?> fields)
    {
        var objects = block.AllObjects.ToList();
        fields["DungeonType"] = block.Type.ToString();
        fields["Width"] = block.Width;
        fields["Height"] = block.Height;
        fields["ListsUsed"] = block.ObjectRoots.Count(r => r.Objects.Count > 0);
        fields["Objects"] = objects.Count;
        fields["Models"] = objects.Count(o => o.Type == DaggerfallRdbResourceType.Model);
        fields["Flats"] = objects.Count(o => o.Type == DaggerfallRdbResourceType.Flat);
        fields["Lights"] = objects.Count(o => o.Type == DaggerfallRdbResourceType.Light);
        fields["Actions"] = objects.Count(o => o.Model?.Action is not null);
        fields["ModelIds"] = objects
            .Select(o => o.Model)
            .OfType<DaggerfallRdbModelResource>()
            .Select(m => block.ModelReferences[m.ModelIndex].ModelIdNumber)
            .Where(id => id is not null)
            .Distinct()
            .Count();
    }

    /// <summary>
    ///     The region and location records, each location's map pixel in the install's own world (the size its
    ///     WOODS.WLD declares and tiles to, <see cref="DaggerfallWorldDimensions.ForDataRoot" />: the 1996 demos'
    ///     28 x 25, else retail's 1,000 x 500); returns the parsed archive (for the quests' references), or null.
    /// </summary>
    private static DaggerfallMapsFile? PopulateMaps(string dataRoot, RecordCollection records,
        CancellationToken cancellationToken)
    {
        var archivePath = Path.Combine(dataRoot, MapsArchiveName);
        if (!File.Exists(archivePath))
        {
            return null;
        }

        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, archivePath,
            DaggerfallWorldDimensions.ForDataRoot(dataRoot));
        foreach (var region in maps.Regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(BuildRegionRecord(region));
            foreach (var location in region.Locations)
            {
                records.GenericRecords.Add(BuildLocationRecord(region, location));
            }
        }

        return maps;
    }

    /// <summary>
    ///     The 1995 demos' region and location records (an install with no MAPS.BSA): one <c>DREG</c> and one
    ///     <c>DLOC</c> per MAPTABLE entry from the loose region tables
    ///     (<see cref="Daggerfall1995RegionTables.TryOpen" />). Tables that are present but do not read log one warning
    ///     and add nothing; no tables add nothing; a Z.CFG region outside the 62-region table (whose FormIDs
    ///     <see cref="LocationIndex" /> cannot compose) logs one warning and adds nothing.
    /// </summary>
    private static void PopulateDemoRegionTables(string dataRoot, RecordCollection records,
        CancellationToken cancellationToken)
    {
        var tables = Daggerfall1995RegionTables.TryOpen(dataRoot, out var reason);
        if (tables is null)
        {
            if (reason is not null)
            {
                Logger.Instance.Warn("Daggerfall records: the region tables do not read: " + reason + ".");
            }

            return;
        }

        if (tables.Config.Region >= DaggerfallMapsFile.RegionCount)
        {
            Logger.Instance.Warn(string.Create(CultureInfo.InvariantCulture,
                $"Daggerfall records: Z.CFG's region {tables.Config.Region} is outside the " +
                $"{DaggerfallMapsFile.RegionCount}-region table, so its tables make no DREG or DLOC record."));
            return;
        }

        var blocks = BlockFormIds(dataRoot);
        records.GenericRecords.Add(BuildDemoRegionRecord(tables));
        foreach (var exterior in tables.Exteriors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(BuildDemoLocationRecord(tables, exterior, blocks));
        }
    }

    /// <summary>
    ///     Builds the <c>DREG</c> of a 1995 demo's region tables: FormID the region + 1 in <see cref="RegionDomain" />,
    ///     EditorId <c>REGION058</c>, no name (the tables hold none; FALL.EXE's 74-byte region records are runtime
    ///     data).
    ///     <c>RegionTables</c> names the four files (the mark the views tell a 1995 record by), then the region index,
    ///     Z.CFG's three keys, the location and dungeon counts, the location types as raw numbers with their counts
    ///     (<c>Types</c>, "0=1, 5=1"), the authored world when it solves (<c>AuthoredWidth</c>, <c>AuthoredHeight</c>)
    ///     and the dungeons that name no location (<c>OrphanDungeons</c>, only when there are some).
    /// </summary>
    /// <param name="tables">The region tables, whose region is below 62.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord BuildDemoRegionRecord(Daggerfall1995RegionTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        var culture = CultureInfo.InvariantCulture;
        var region = tables.Config.Region;
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["RegionTables"] = string.Join(", ", tables.FileNames),
            ["RegionIndex"] = region,
            ["ConfigRegion"] = region,
            ["ConfigStartMap"] = tables.Config.StartMap
        };
        if (tables.Config.MapFile is { } mapFile)
        {
            fields["ConfigMapFile"] = new string(mapFile, 1);
        }

        fields["Locations"] = tables.Exteriors.Count;
        fields["Dungeons"] = tables.Dungeons.Count;
        fields["Types"] = string.Join(", ", tables.Exteriors
            .GroupBy(static exterior => exterior.Table.LocationType)
            .OrderBy(static group => group.Key)
            .Select(group => string.Create(culture, $"{group.Key}={group.Count()}")));
        if (tables.AuthoredWorld is { } world)
        {
            fields["AuthoredWidth"] = world.Width;
            fields["AuthoredHeight"] = world.Height;
        }

        var orphans = tables.OrphanDungeons().Count;
        if (orphans > 0)
        {
            fields["OrphanDungeons"] = orphans;
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(RegionDomain, (uint)region + 1),
            RecordType = RegionRecordType,
            EditorId = string.Create(culture, $"REGION{region:D3}"),
            FullName = null,
            Fields = fields
        };
    }

    /// <summary>
    ///     Builds the <c>DLOC</c> of one 1995 exterior: FormID <see cref="LocationIndex" />(region, table index) in
    ///     <see cref="LocationDomain" />, so its region links as a retail location's does; EditorId
    ///     <c>058_Westtale</c>, or <c>058_LOCATION1005</c> for a nameless one; its name or none. Fields in the tables'
    ///     own terms: where it is stored (<c>RegionTables</c>), its region, table index, location id and serial, its
    ///     raw type number, MAPTABLE bit 25 and name letter; its header X and Z (and MAPTABLE's when they differ), the
    ///     footprint FALL.EXE enters it within (exclusive bounds), its authored map pixel and world, its MAPINDEX key;
    ///     its block grid, doors and buildings, the building types as raw numbers with their counts; per RMB slot k
    ///     (row x W + column) the name FALL.EXE forms (<c>RmbBlock{k}</c>) or why none forms
    ///     (<c>RmbBlockReason{k}</c>), whether the install holds it (<c>RmbBlockShipped{k}</c>, only when it does) and
    ///     the count held (<c>RmbBlocksShipped</c>); and, for the exterior holding a dungeon
    ///     (<see cref="Daggerfall1995RegionTables.DungeonUnder" />), the dungeon: FALL.EXE's name, the stored one, its
    ///     location id, position, blocks and doors, and per block k its name, its stored cell, its start flag (only
    ///     when set) and the <c>DBLK</c> FormID of the block the install holds.
    /// </summary>
    /// <param name="tables">The region tables, whose region is below 62.</param>
    /// <param name="exterior">One of their exteriors.</param>
    /// <param name="blockFormIds">The install's block FormIDs by name (<see cref="BlockFormIds" />).</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord BuildDemoLocationRecord(Daggerfall1995RegionTables tables,
        Daggerfall1995Exterior exterior, IReadOnlyDictionary<string, uint> blockFormIds)
    {
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(exterior);
        ArgumentNullException.ThrowIfNull(blockFormIds);
        var culture = CultureInfo.InvariantCulture;
        var region = tables.Config.Region;
        var header = exterior.Header;
        var table = exterior.Table;
        var storedOffset = exterior.RecordOffset - 4L * tables.Exteriors.Count;
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["RegionTables"] = string.Create(culture,
                $"{tables.MapTableName} entry {exterior.TableIndex}, {tables.MapPItemName} record " +
                $"{exterior.TableIndex} at byte {exterior.RecordOffset} (stored offset {storedOffset})"),
            ["Region"] = region,
            ["TableIndex"] = exterior.TableIndex,
            ["LocationId"] = (int)header.LocationId,
            ["Serial"] = (int)(header.Serial & 0xFFFF),
            ["TypeNumber"] = table.LocationType,
            ["TableBit25"] = table.Bit25 ? 1 : 0,
            ["NameLetter"] = LetterText((byte)exterior.NameLetter),
            ["X"] = header.X,
            ["Z"] = header.Z
        };
        if (table.X != header.X || table.Z != header.Z)
        {
            fields["MapTableX"] = table.X;
            fields["MapTableZ"] = table.Z;
        }

        const int blockUnits = Daggerfall1995RegionTables.ExteriorBlockUnits;
        fields["FootprintX0"] = table.X - blockUnits;
        fields["FootprintX1"] = table.X + (table.BlocksWide + 1) * blockUnits;
        fields["FootprintZ0"] = table.Z - blockUnits;
        fields["FootprintZ1"] = table.Z + (table.BlocksHigh + 1) * blockUnits;
        if (tables.AuthoredPixel(exterior) is { } pixel && tables.AuthoredWorld is { } world)
        {
            fields["PixelColumn"] = pixel.Column;
            fields["PixelRow"] = pixel.Row;
            fields["AuthoredWidth"] = world.Width;
            fields["AuthoredHeight"] = world.Height;
        }

        if (exterior.MapIndexKey is { } key)
        {
            fields["MapIndexKey"] = key;
        }

        fields["BlocksWide"] = (int)header.Width;
        fields["BlocksHigh"] = (int)header.Height;
        fields["Doors"] = exterior.DoorCount;
        fields["Buildings"] = exterior.Buildings.Count;
        if (exterior.Buildings.Count > 0)
        {
            fields["BuildingTypes"] = string.Join(", ", exterior.Buildings
                .GroupBy(static building => building.Type)
                .OrderByDescending(static group => group.Count())
                .ThenBy(static group => group.Key)
                .Select(group => string.Create(culture, $"{group.Key}={group.Count()}")));
        }

        var shipped = 0;
        for (var k = 0; k < exterior.RmbBlocks.Count; k++)
        {
            var slot = exterior.RmbBlocks[k];
            if (slot.Name is { } blockName)
            {
                fields[string.Create(culture, $"RmbBlock{k:D2}")] = blockName;
                if (blockFormIds.ContainsKey(blockName))
                {
                    fields[string.Create(culture, $"RmbBlockShipped{k:D2}")] = true;
                    shipped++;
                }
            }
            else
            {
                fields[string.Create(culture, $"RmbBlockReason{k:D2}")] = slot.Reason;
            }
        }

        fields["RmbBlocksShipped"] = shipped;
        if (tables.DungeonUnder(exterior.TableIndex) is { } dungeon)
        {
            AddDemoDungeon(fields, dungeon, blockFormIds);
        }

        var name = header.Name;
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(LocationDomain, LocationIndex(region, exterior.TableIndex)),
            RecordType = LocationRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(name.Length > 0
                ? string.Create(culture, $"{region:D3}_{name}")
                : string.Create(culture, $"{region:D3}_LOCATION{header.LocationId}")),
            FullName = name.Length > 0 ? name : null,
            Fields = fields
        };
    }

    /// <summary>A 1995 dungeon's fields, on the location record that holds it.</summary>
    private static void AddDemoDungeon(Dictionary<string, object?> fields, Daggerfall1995Dungeon dungeon,
        IReadOnlyDictionary<string, uint> blockFormIds)
    {
        var culture = CultureInfo.InvariantCulture;
        fields["DungeonName"] = Daggerfall1995RegionTables.DungeonName;
        fields["DungeonNameStored"] = dungeon.Header.Name;
        fields["DungeonLocationId"] = (int)dungeon.Header.LocationId;
        fields["DungeonX"] = dungeon.Header.X;
        fields["DungeonZ"] = dungeon.Header.Z;
        fields["DungeonBlocks"] = dungeon.Blocks.Count;
        fields["DungeonDoors"] = dungeon.DoorCount;
        for (var k = 0; k < dungeon.Blocks.Count; k++)
        {
            var block = dungeon.Blocks[k];
            fields[string.Create(culture, $"DungeonBlock{k:D2}")] = block.Name.Name ?? block.Name.Reason;
            fields[string.Create(culture, $"DungeonBlockCell{k:D2}")] = string.Create(culture, $"{block.X}, {block.Z}");
            if (block.StartFlag)
            {
                fields[string.Create(culture, $"DungeonBlockStart{k:D2}")] = true;
            }

            if (block.Name.Name is { } blockName && blockFormIds.TryGetValue(blockName, out var formId))
            {
                fields[string.Create(culture, $"DungeonBlockRecord{k:D2}")] = formId;
            }
        }
    }

    /// <summary>A name letter's low byte as its character, or as hex when it is no printable character.</summary>
    private static string LetterText(byte letter)
    {
        return letter is > 0x20 and < 0x7F
            ? new string((char)letter, 1)
            : "0x" + letter.ToString("X2", CultureInfo.InvariantCulture);
    }

    private static void PopulateText(string dataRoot, RecordCollection records, CancellationToken cancellationToken)
    {
        var textPath = Path.Combine(dataRoot, DaggerfallTextFile.FileName);
        if (!File.Exists(textPath))
        {
            return;
        }

        var text = DaggerfallTextFile.Parse(File.ReadAllBytes(textPath));
        foreach (var record in text.Records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(BuildTextRecord(record));
        }
    }

    private static void PopulateBooks(string dataRoot, RecordCollection records, CancellationToken cancellationToken)
    {
        var booksDirectory = Path.Combine(dataRoot, BooksDirectoryName);
        if (!Directory.Exists(booksDirectory))
        {
            return;
        }

        var bookPaths = Directory.EnumerateFiles(booksDirectory)
            .Where(p => DaggerfallBookFile.IsBookFileName(Path.GetFileName(p)))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
        foreach (var path in bookPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(
                BuildBookRecord(DaggerfallBookFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path))));
        }
    }

    private static void PopulateMeshes(string dataRoot, RecordCollection records, SortedSet<string> packedFailures,
        CancellationToken cancellationToken)
    {
        if (DaggerfallArch3DFile.OpenInDirectory(dataRoot, out var packedFailure) is not { } meshes)
        {
            if (packedFailure is not null)
            {
                packedFailures.Add(packedFailure);
            }

            return;
        }

        for (var i = 0; i < meshes.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (meshes.TryParse(i, out var mesh, out _))
            {
                records.GenericRecords.Add(BuildMeshRecord(i, mesh));
            }
        }
    }

    /// <summary>Builds the record form of one ARCH3D mesh. Identity is the archive index (ten retail ids repeat).</summary>
    public static GenericEsmRecord BuildMeshRecord(int index, XnGineMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        var size = mesh.Size;
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["ObjectId"] = (int)mesh.ObjectId,
            ["Version"] = mesh.VersionTag,
            ["Points"] = mesh.Points.Count,
            ["Planes"] = mesh.Planes.Count,
            ["Triangles"] = mesh.Planes.Sum(p => Math.Max(0, p.Points.Count - 2)),
            ["Radius"] = mesh.RadiusUnits,
            ["SizeX"] = size.X,
            ["SizeY"] = size.Y,
            ["SizeZ"] = size.Z,
            ["ObjectData"] = mesh.ObjectDataCount,
            ["Textures"] = string.Join(", ", mesh.UniqueTextures.Select(t => $"{t.Archive:D3}:{t.Record}"))
        };

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(MeshDomain, (uint)index),
            RecordType = MeshRecordType,
            EditorId = $"MESH{mesh.ObjectId}",
            FullName = null,
            Fields = fields
        };
    }

    /// <summary>Builds the record form of one TEXT.RSC record.</summary>
    public static GenericEsmRecord BuildTextRecord(DaggerfallTextRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Id"] = record.Id,
            ["Variants"] = record.Subrecords.Count,
            ["Bytes"] = record.Raw.Length
        };

        var raw = record.Raw.Span;
        if (raw.IndexOf(DaggerfallTextTokens.InputCursor) >= 0)
        {
            fields["InputCursor"] = true;
        }

        for (var i = 0; i < record.Subrecords.Count; i++)
        {
            fields[$"Text{i:D2}"] = ClassicRecordNaming.OneLine(record.Subrecords[i]);
        }

        var first = record.Subrecords.FirstOrDefault(s => s.Length > 0);
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(TextDomain, (uint)record.Id),
            RecordType = TextRecordType,
            EditorId = $"TEXT{record.Id:D4}",
            FullName = first is null ? null : ClassicRecordNaming.Summarize(first),
            Fields = fields
        };
    }

    /// <summary>Builds the record form of one book.</summary>
    public static GenericEsmRecord BuildBookRecord(DaggerfallBookFile book)
    {
        ArgumentNullException.ThrowIfNull(book);

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Author"] = book.Author,
            ["Pages"] = book.Pages.Count,
            ["Price"] = book.Price,
            ["Unknown1"] = (int)book.Unknown1
        };

        if (book.IsNaughty)
        {
            fields["Naughty"] = true;
        }

        for (var i = 0; i < book.PageTexts.Count; i++)
        {
            fields[$"Page{i:D2}"] = ClassicRecordNaming.OneLine(book.PageTexts[i]);
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(BookDomain, (uint)book.Number),
            RecordType = BookRecordType,
            EditorId = Path.GetFileNameWithoutExtension(book.Name),
            FullName = book.Title,
            Fields = fields
        };
    }

    /// <summary>Builds the record form of one region.</summary>
    public static GenericEsmRecord BuildRegionRecord(DaggerfallRegion region)
    {
        ArgumentNullException.ThrowIfNull(region);

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["RegionIndex"] = region.Index,
            ["Locations"] = region.Locations.Count,
            ["Dungeons"] = region.Locations.Count(l => l.Dungeon is not null)
        };

        foreach (var group in region.Locations.GroupBy(l => l.LocationType).OrderBy(g => g.Key))
        {
            fields[group.Key.ToString()] = group.Count();
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(RegionDomain, (uint)region.Index + 1),
            RecordType = RegionRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(region.Name),
            FullName = region.Name,
            Fields = fields
        };
    }

    /// <summary>
    ///     Builds the record form of one location: its <c>MapX</c> and <c>MapY</c> in its world
    ///     (<see cref="DaggerfallLocation.World" />), which a location of a world other than retail's states as
    ///     <c>WorldSize</c> ("28 x 25, WOODS.WLD's declared size").
    /// </summary>
    public static GenericEsmRecord BuildLocationRecord(DaggerfallRegion region, DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(location);

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Region"] = region.Name,
            ["Type"] = location.LocationType.ToString(),
            ["MapX"] = location.MapPixelX,
            ["MapY"] = location.MapPixelY,
            ["Longitude"] = location.Longitude,
            ["Latitude"] = location.Latitude,
            ["WorldPixelId"] = location.WorldPixelId,
            ["LocationId"] = (int)location.LocationId,
            ["Discovered"] = location.Discovered,
            ["Key"] = location.Key,
            ["BlocksWide"] = (int)location.BlocksWide,
            ["BlocksHigh"] = (int)location.BlocksHigh,
            ["Doors"] = location.DoorCount,
            ["Buildings"] = location.Buildings.Count
        };

        if (location.Buildings.Count > 0)
        {
            fields["BuildingTypes"] = string.Join(", ", location.Buildings
                .GroupBy(b => b.BuildingType)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key.ToString(), StringComparer.Ordinal)
                .Select(g => $"{g.Key}={g.Count()}"));
        }

        if (location.PortTownAndUnknown != 0)
        {
            fields["ExteriorFlags"] = $"0x{location.PortTownAndUnknown:X2}";
        }

        if (location.DungeonType != DaggerfallDungeonType.None)
        {
            fields["DungeonType"] = location.DungeonType.ToString();
        }

        if (location.Dungeon is { } dungeon)
        {
            fields["DungeonBlocks"] = dungeon.Blocks.Count;
            fields["DungeonDoors"] = dungeon.DoorCount;
        }

        if (!location.World.IsRetail)
        {
            fields["WorldSize"] = location.World.ToString() + ", WOODS.WLD's declared size";
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(LocationDomain, LocationIndex(region.Index, location.Index)),
            RecordType = LocationRecordType,
            EditorId = ClassicRecordNaming.ToEditorId($"{region.Name}_{location.Name}"),
            FullName = location.Name,
            Fields = fields
        };
    }

    /// <summary>
    ///     A location's identity is its region and its position in that region's authored tables,
    ///     so the stable index is composed: region in the high byte, table index below. The largest
    ///     retail region holds 1,833 locations, far inside the 16-bit slot.
    /// </summary>
    public static uint LocationIndex(int regionIndex, int locationIndex)
    {
        if (regionIndex is < 0 or >= DaggerfallMapsFile.RegionCount)
        {
            throw new ArgumentOutOfRangeException(nameof(regionIndex), regionIndex,
                "Region index is outside the 62-region table.");
        }

        if (locationIndex is < 0 or > 0xFFFF)
        {
            throw new ArgumentOutOfRangeException(nameof(locationIndex), locationIndex,
                "Location index does not fit the 16-bit slot.");
        }

        return ((uint)regionIndex << 16) | (uint)locationIndex;
    }
}
