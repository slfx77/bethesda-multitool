using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Finds and loads the levels of a Fallout: Brotherhood of Steel disc tree, either console (implementation plan S1;
///     docs/formats/bos-level-worlds.md sections 1 and 2).
///     <para>
///         A level is a directory <c>&lt;root&gt;/&lt;chapter&gt;/&lt;code&gt;/</c> holding <c>&lt;code&gt;.DDF</c>
///         (case-insensitive: <c>DATA/C1/BAR/BAR.DDF</c> on the PS2, <c>resx/c1/BAR/BAR.ddf</c> on the Xbox). Loading
///         one reads the <c>.DDF</c> (bounded by <see cref="MaxDataFileLength" />), requires exactly one class-8 level
///         record, opens the resident clumps from streams (header and table only), chooses the console from content
///         (<see cref="BosPlatform" />), resolves the record's slots in the console's load order, parses the world
///         (slot 0), and finds the long name and the texture pack in the <c>_T</c> clump without reading the pack.
///     </para>
///     <para>
///         ⚑ Measured 2026-10-11 (scripts/census_long_names.py, census_worlds.py, census_pack_and_record.py): the PS2
///         build tree holds 54 levels (C1 21, C2 10, C3 22, T 1) and all 54 load; the Xbox tree holds the same 54
///         directories and 53 load, LAB_2b refused because its disc ships no world (its slot-0 tag is in no resident
///         clump and its <c>_T</c> clump holds only <c>lab_2b.hsh</c>, spec 1.2). Every level record has its world,
///         placement list and script in <c>&lt;code&gt;.CLP</c>; no tag is in two resident clumps.
///         <c>ALL.DDF</c> is not a level: it holds 85 class-8 records (spec 1.6), and <see cref="TryReadLevelRecord" />
///         says so.
///     </para>
///     <para>
///         Load order searched (spec 1.4): PS2 <c>global</c>, <c>inventry</c>, <c>&lt;code&gt;</c>,
///         <c>&lt;code&gt;_S</c>, <c>global_s</c>; Xbox the same plus <c>global_x</c> and <c>inv_swap</c>. The player
///         clumps (between the level clump and <c>_S</c> on the PS2) depend on the chosen character and are not
///         searched; no level slot resolves into one. Not thread-safe: it caches opened global clumps.
///     </para>
/// </summary>
internal sealed class BosLevelLocator
{
    /// <summary>Largest <c>.DDF</c> read (1 MiB; the largest retail level file is 260,096 bytes).</summary>
    public const int MaxDataFileLength = 1 << 20;

    /// <summary>Largest world section read (64 MiB; the largest retail world is 3,269,344 bytes).</summary>
    public const int MaxWorldSectionLength = 64 << 20;

    /// <summary>Largest section read to tell the console from a texture (the retail water textures are 5,456 / 5,176 bytes).</summary>
    private const int MaxProbeSectionLength = 1 << 20;

    private const string DataFileExtension = ".ddf";

    private static readonly string[] Ps2Globals = ["global.clp", "inventry.clp"];
    private static readonly string[] Ps2LateGlobals = ["global_s.clp"];
    private static readonly string[] XboxLateGlobals = ["global_s.clp", "global_x.clp", "inv_swap.clp"];

    private readonly Dictionary<string, BosClumpFile?> _clumps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly IBosFileTree _tree;

    /// <summary>Indexes <paramref name="tree" /> and finds its level directories.</summary>
    public BosLevelLocator(IBosFileTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        _tree = tree;
        foreach (var path in tree.EnumerateFiles())
        {
            _files.TryAdd(path.Replace('\\', '/'), path);
        }

        Levels = FindLevels(_files.Values);
    }

    /// <summary>Indexes a loose directory (a staged build or an extracted disc) and finds its levels.</summary>
    public BosLevelLocator(string directory) : this(new BosDirectoryTree(directory))
    {
    }

    /// <summary>Every level directory, ordered by data root, chapter and code (ordinal, ignoring case).</summary>
    public IReadOnlyList<BosLevelDirectory> Levels { get; }

    /// <summary>The tree's own spelling of <paramref name="path" />, matched ignoring case, or null.</summary>
    public string? Resolve(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _files.GetValueOrDefault(path.Replace('\\', '/'));
    }

    /// <summary>
    ///     Reads the one level record of a <c>.DDF</c>, refusing a file that is not one level's: a master table with
    ///     several level records (<c>ALL.DDF</c>: 85) or a file with none.
    /// </summary>
    public static bool TryReadLevelRecord(ReadOnlySpan<byte> dataFile, string name, out BosLevelRecord record,
        out string reason)
    {
        record = null!;
        if (!BosDataFile.TryParse(dataFile, name, out var file, out reason))
        {
            return false;
        }

        BosDataRecord? only = null;
        var count = 0;
        foreach (var candidate in file.Records)
        {
            if (candidate.Type == BosLevelRecord.LevelClass)
            {
                only = candidate;
                count++;
            }
        }

        if (count > 1)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{name}: master table, not a level ({count} level records: open a level's own .DDF).");
            return false;
        }

        if (only is not { } level)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{name}: holds no level record (class 8), so it is not a level.");
            return false;
        }

        return BosLevelRecord.TryParse(BosDataFile.Read(dataFile, level), name, out record, out reason);
    }

    /// <summary>Loads one level, reporting why rather than throwing. See the class remarks for the steps.</summary>
    public bool TryLoad(BosLevelDirectory level, out BosLevel loaded, out string reason)
    {
        ArgumentNullException.ThrowIfNull(level);
        loaded = null!;
        var diagnostics = new List<string>();
        if (!TryReadBounded(level.DataFilePath, MaxDataFileLength, out var dataFile, out reason) ||
            !TryReadLevelRecord(dataFile, level.DataFilePath, out var record, out reason))
        {
            return false;
        }

        var levelClumpPath = Resolve(Sibling(level, level.Code + ".clp"));
        if (levelClumpPath is null || OpenClump(levelClumpPath, diagnostics) is not { } levelClump)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{level.DirectoryPath}: no readable {level.Code}.CLP beside the level file. {string.Join(' ', diagnostics)}");
            return false;
        }

        // The world is read once: from the level clump when it is there (every retail level), for the platform
        // choice and the parse alike.
        var worldTag = record.Slots[BosLevelRecord.WorldSlot].Tag;
        byte[]? worldBytes = null;
        if (worldTag != 0 && levelClump.TryFind(worldTag, out var local))
        {
            if (!TryReadWorld(levelClumpPath, local, out var bytes, out reason))
            {
                return false;
            }

            worldBytes = bytes;
        }

        var platform = DetectPlatform(worldBytes, levelClumpPath, levelClump, record);

        // An undecided console searches the Xbox order, the longer of the two (it adds global_x and inv_swap).
        var residents = Residents(level, platform ?? BosPlatform.Xbox, diagnostics);
        var slots = record.ResolveSlots(residents);
        var world = slots[BosLevelRecord.WorldSlot];
        if (!world.IsResolved || world.ClumpPath is not { } worldClumpPath)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{level.DirectoryPath}: {DiscName(platform)} disc ships no world for {level.Code} (slot 0 tag 0x{worldTag:X8} is in no resident clump).");
            return false;
        }

        if (worldBytes is null || !string.Equals(worldClumpPath, levelClumpPath, StringComparison.OrdinalIgnoreCase))
        {
            if (!TryReadWorld(worldClumpPath, world.Section, out var home, out reason))
            {
                return false;
            }

            worldBytes = home;
            if (platform is null && BosWorldFile.TryDetectPlatform(worldBytes, out var detected, out _))
            {
                platform = detected;
            }
        }

        if (platform is not { } console)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{level.DirectoryPath}: neither the world's elements nor the slot-7 water texture tell the console apart.");
            return false;
        }

        if (!BosWorldFile.TryParse(worldBytes, console, worldClumpPath, out var parsed, out reason))
        {
            return false;
        }

        Diagnose(slots, parsed, diagnostics);
        var (longName, textureClumpPath, pack, source) = FindPack(level, record, parsed, diagnostics);
        loaded = new BosLevel
        {
            Directory = level,
            Platform = console,
            Record = record,
            Slots = slots,
            WorldClumpPath = worldClumpPath,
            WorldSection = world.Section,
            World = parsed,
            LongName = longName,
            TextureClumpPath = textureClumpPath,
            TexturePack = pack,
            PackSource = source,
            Diagnostics = diagnostics
        };
        reason = string.Empty;
        return true;
    }

    private static List<BosLevelDirectory> FindLevels(IEnumerable<string> files)
    {
        var levels = new List<BosLevelDirectory>();
        foreach (var path in files)
        {
            var normalized = path.Replace('\\', '/');
            if (!normalized.EndsWith(DataFileExtension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var segments = normalized.Split('/');
            if (segments.Length < 3)
            {
                continue;
            }

            var code = segments[^2];
            if (!BosLevelLongName.Stem(segments[^1]).Equals(code, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dataRoot = string.Join('/', segments[..^3]);
            var directory = string.Join('/', segments[..^1]);
            levels.Add(new BosLevelDirectory(dataRoot, segments[^3], code, directory, normalized));
        }

        levels.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.DataFilePath, b.DataFilePath));
        return levels;
    }

    private static string Sibling(BosLevelDirectory level, string file)
    {
        return level.DirectoryPath + "/" + file;
    }

    private static string InRoot(BosLevelDirectory level, string file)
    {
        return level.DataRoot.Length == 0 ? file : level.DataRoot + "/" + file;
    }

    private static string DiscName(BosPlatform? platform)
    {
        return platform switch
        {
            BosPlatform.Ps2 => "the PS2",
            BosPlatform.Xbox => "the Xbox",
            _ => "this"
        };
    }

    /// <summary>
    ///     The console from content: the world's elements when the level clump holds the world, else the slot-7 water
    ///     texture's format (a PS2 <c>.tex</c> or an Xbox P8 texture, never both on retail), else unknown.
    /// </summary>
    private BosPlatform? DetectPlatform(byte[]? world, string levelClumpPath, BosClumpFile levelClump,
        BosLevelRecord record)
    {
        if (world is not null && BosWorldFile.TryDetectPlatform(world, out var fromWorld, out _))
        {
            return fromWorld;
        }

        var waterTag = record.Slots[BosLevelRecord.WaterTextureSlot].Tag;
        if (waterTag == 0 || !levelClump.TryFind(waterTag, out var waterSection) ||
            waterSection.Size > MaxProbeSectionLength || _tree.OpenRead(levelClumpPath) is not { } stream)
        {
            return null;
        }

        using (stream)
        {
            var texture = BosClumpFile.ReadSection(stream, waterSection);
            var xbox = BosXboxTexture.IsTexture(texture);
            var ps2 = BosTexture.IsTexture(texture);
            if (xbox == ps2)
            {
                return null;
            }

            return xbox ? BosPlatform.Xbox : BosPlatform.Ps2;
        }
    }

    /// <summary>The resident clumps in the console's load order (spec 1.4), absent ones skipped.</summary>
    private List<BosResidentClump> Residents(BosLevelDirectory level, BosPlatform platform, List<string> diagnostics)
    {
        var order = new List<string>();
        order.AddRange(Ps2Globals.Select(file => InRoot(level, file)));
        order.Add(Sibling(level, level.Code + ".clp"));
        order.Add(Sibling(level, level.Code + "_s.clp"));
        var late = platform == BosPlatform.Ps2 ? Ps2LateGlobals : XboxLateGlobals;
        order.AddRange(late.Select(file => InRoot(level, file)));

        var residents = new List<BosResidentClump>();
        foreach (var wanted in order)
        {
            if (Resolve(wanted) is { } path && OpenClump(path, diagnostics) is { } clump)
            {
                residents.Add(new BosResidentClump(path, clump));
            }
        }

        return residents;
    }

    private BosClumpFile? OpenClump(string path, List<string> diagnostics)
    {
        if (_clumps.TryGetValue(path, out var cached))
        {
            return cached;
        }

        BosClumpFile? clump = null;
        using (var stream = _tree.OpenRead(path))
        {
            if (stream is null)
            {
                diagnostics.Add(string.Create(CultureInfo.InvariantCulture, $"{path}: listed but could not be opened."));
            }
            else if (!BosClumpFile.TryOpen(stream, path, out clump, out var error))
            {
                diagnostics.Add(error);
                clump = null;
            }
        }

        _clumps[path] = clump;
        return clump;
    }

    private bool TryReadWorld(string clumpPath, BosClumpSection section, out byte[] bytes, out string reason)
    {
        bytes = [];
        if (section.Size > MaxWorldSectionLength)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{clumpPath}: the {section.Size}-byte world section is larger than the {MaxWorldSectionLength}-byte bound.");
            return false;
        }

        using var stream = _tree.OpenRead(clumpPath);
        if (stream is null)
        {
            reason = string.Create(CultureInfo.InvariantCulture, $"{clumpPath}: could not be opened.");
            return false;
        }

        bytes = BosClumpFile.ReadSection(stream, section);
        reason = string.Empty;
        return true;
    }

    private bool TryReadBounded(string path, int maximum, out byte[] bytes, out string reason)
    {
        bytes = [];
        using var stream = _tree.OpenRead(path);
        if (stream is null)
        {
            reason = string.Create(CultureInfo.InvariantCulture, $"{path}: could not be opened.");
            return false;
        }

        if (stream.Length > maximum)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{path}: {stream.Length} bytes is larger than the {maximum}-byte bound for a level file.");
            return false;
        }

        bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        reason = string.Empty;
        return true;
    }

    /// <summary>
    ///     The long name and the texture pack from the <c>_T</c> clump (header and table only): by the long name when
    ///     one verifies, else by the world's own cell table, with a diagnostic saying which.
    /// </summary>
    private (string? LongName, string? Path, BosClumpSection? Pack, BosLevelPackSource Source) FindPack(
        BosLevelDirectory level, BosLevelRecord record, BosWorldFile world, List<string> diagnostics)
    {
        var path = Resolve(Sibling(level, level.Code + "_t.clp"));
        if (path is null || OpenClump(path, diagnostics) is not { } textureClump)
        {
            diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
                $"{level.DirectoryPath}: no readable {level.Code}_T.CLP, so the level has no long name and no texture pack."));
            return (null, path, null, BosLevelPackSource.None);
        }

        var longName = BosLevelLongName.Resolve(record.Key, textureClump, level.Code);
        if (longName is not null && textureClump.TryFind(BosLevelLongName.PackKey(longName), out var named))
        {
            return (longName, path, named, BosLevelPackSource.LongName);
        }

        var packLength = world.PackLengthFromCells();
        BosClumpSection? match = null;
        var matches = 0;
        foreach (var section in textureClump.Sections)
        {
            if (packLength > 0 && section.Size == packLength)
            {
                match = section;
                matches++;
            }
        }

        if (matches == 1 && match is { } byCells)
        {
            diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
                $"{level.DirectoryPath}: no long-name candidate verifies by both hashes; the texture pack (section 0x{byCells.Tag:X8}) was located by the world's own cell table."));
            return (null, path, byCells, BosLevelPackSource.CellTable);
        }

        diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
            $"{level.DirectoryPath}: no long-name candidate verifies and {matches} sections of the _T clump match the world's cell table, so the texture pack is not located."));
        return (null, path, null, BosLevelPackSource.None);
    }

    private static void Diagnose(IReadOnlyList<BosLevelSlotResolution> slots, BosWorldFile world,
        List<string> diagnostics)
    {
        foreach (var slot in slots)
        {
            if (slot.Slot.IsLookedUp && !slot.Slot.IsEmpty && !slot.IsResolved)
            {
                diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Slot {slot.Slot.Index} (type {slot.Slot.Type}) tag 0x{slot.Slot.Tag:X8} is in no resident clump."));
            }
            else if (slot.Homes > 1)
            {
                diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Slot {slot.Slot.Index}'s tag 0x{slot.Slot.Tag:X8} is in {slot.Homes} resident clumps; the first in load order ({slot.ClumpPath}) is used."));
            }
        }

        if (!world.Census.IsClean)
        {
            diagnostics.Add(string.Create(CultureInfo.InvariantCulture, $"World region census: {world.Census.Describe()}."));
        }

        var tree = world.KdTree;
        if (tree.ElementsInNoLeaf > 0 || tree.ElementsInSeveralLeaves > 0)
        {
            diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
                $"kd-tree: {tree.ElementsInNoLeaf} elements in no leaf and {tree.ElementsInSeveralLeaves} in several."));
        }

        var broken = 0;
        foreach (var split in tree.Splits)
        {
            if (!split.HoldsBounds || !split.WaterBitAgrees)
            {
                broken++;
            }
        }

        if (broken > 0)
        {
            diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
                $"kd-tree: {broken} of {tree.Splits.Count} splits break the bound or water rule."));
        }
    }
}
