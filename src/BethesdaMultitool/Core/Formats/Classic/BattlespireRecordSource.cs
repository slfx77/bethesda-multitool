using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Worlds.Battlespire;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Synthesizes browsable records from a Battlespire install: one <c>BMSH</c> per mesh in
///     <c>3D.BSA</c> and per loose <c>.3D</c> file, one <c>BTXT</c> per entry of <c>TXT.BSA</c>
///     (whose 254 records are plain tab-separated text), one <c>BLVL</c> per level in
///     <c>BS6.BSA</c>, and one <c>BIMG</c> per entry of <c>BSI.BSA</c> that holds an image (an entry may hold
///     several).
/// </summary>
/// <remarks>
///     <para>
///         <b>Links.</b> A record stores the form IDs of the records it names, composed here, never names for the views
///         to look up (ClassicRecordLinks, BattlespireRecordViews): a mesh's textures their BIMG
///         (<c>TextureNNNImage</c>, the entry GAME.EXE's first-match rule takes,
///         <see cref="BattlespireImageDirectory" />), a level's mesh list its BMSH (<c>MeshNNNRecord</c>, the readers'
///         source order, <see cref="BattlespireLevelContext" />), a drawn flat its sprite and a LEVELS.TXT line its sky
///         sheet (<c>FlatNNNImage</c>, <c>TableLineNImage</c>, by the six-character key GAME.EXE keys a name by).
///         <see cref="LinkTargets" /> enumerates them.
///     </para>
///     <para>
///         <b>Builds.</b> Every type's form ID is a position (<see cref="PositionNumberedTypes" />). Measured on the
///         Steam GAMEDATA and the 1997 CD's batspire\GameData (tools/bs_dirs.py of package BS-RECORD-VIEWS): 3D.BSA,
///         3D.BS6, BSI.BSA and TXT.BSA are byte-identical, and BS6.BSA lists the same 47 names at the same positions
///         (two entries, DMSC and BACKUP, differ in content: the CD's mesh lists hold one more name, <c>scgrate</c>),
///         so a BMSH of 3D.BSA, a BTXT, a BLVL and a BIMG keep their form IDs across the two. The CD ships no loose
///         <c>.3D</c> file (Steam 245), so its BMSH records stop at 3D.BSA's; its LEVELS.TXT holds lines 1 to 14 of
///         Steam's 17, the same text.
///     </para>
/// </remarks>
internal static class BattlespireRecordSource
{
    /// <summary>Domain byte for <c>BMSH</c> (mesh) records.</summary>
    public const byte MeshDomain = 0x20;

    /// <summary>Domain byte for <c>BTXT</c> (text) records.</summary>
    public const byte TextDomain = 0x21;

    /// <summary>The record signature used for a mesh.</summary>
    public const string MeshRecordType = "BMSH";

    /// <summary>The record signature used for a text entry.</summary>
    public const string TextRecordType = "BTXT";

    /// <summary>Domain byte for <c>BLVL</c> (level) records.</summary>
    public const byte LevelDomain = 0x22;

    /// <summary>The record signature used for a level.</summary>
    public const string LevelRecordType = "BLVL";

    /// <summary>Domain byte for <c>BIMG</c> (BSI image) records.</summary>
    public const byte ImageDomain = 0x23;

    /// <summary>The record signature used for a BSI.BSA image.</summary>
    public const string ImageRecordType = "BIMG";

    /// <summary>The mesh archive whose entries are BMSH records.</summary>
    public const string MeshArchiveName = "3D.BSA";

    /// <summary>The second mesh archive, searched after 3D.BSA; its entries are no records.</summary>
    public const string SecondMeshArchiveName = "3D.BS6";

    /// <summary>A loose <c>.3D</c> file's source.</summary>
    public const string LooseSource = "loose";

    /// <summary>The image archive whose entries are BIMG records.</summary>
    public const string ImageArchiveName = "BSI.BSA";

    /// <summary>The suffix of a stored field holding a BIMG form ID.</summary>
    public const string ImageSuffix = "Image";

    /// <summary>The suffix of a stored field holding a BMSH form ID.</summary>
    public const string RecordSuffix = "Record";

    /// <summary>
    ///     The largest BSI.BSA entry read for its headers: 16 MiB (Assumed; the largest retail entry decodes to 463,184
    ///     bytes, RACEPICK.BSI).
    /// </summary>
    public const int MaximumImageBytes = 16 * 1024 * 1024;

    /// <summary>
    ///     The types whose FormID is the record's position, not an identity the game keeps: <c>BLVL</c> (the entry's
    ///     place in BS6.BSA, <see cref="BuildLevelRecord" />), <c>BMSH</c> (its place in 3D.BSA, then the loose
    ///     <c>.3D</c> files by name, <see cref="BuildMeshRecord" />), <c>BTXT</c> (its place in TXT.BSA,
    ///     <c>BuildTextRecord</c>) and <c>BIMG</c> (its place in BSI.BSA, <see cref="BuildImageRecord" />). One
    ///     entry added to an archive moves every later id, so two builds pair these by position
    ///     (<see cref="ClassicPositionalIds" />).
    /// </summary>
    public static readonly IReadOnlySet<string> PositionNumberedTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        LevelRecordType,
        MeshRecordType,
        TextRecordType,
        ImageRecordType,
        BattlespireTalkRowRecords.RecordType
    };

    private const string TextArchiveName = "TXT.BSA";

    /// <summary>What joins the cells of a text record's first line in its name (<see cref="TitleOf" />).</summary>
    private const string TitleSeparator = "; ";

    /// <summary>What joins an item table's first key and its value in its name (<see cref="TitleOf" />).</summary>
    private const string KeySeparator = ": ";

    /// <summary>
    ///     What joins the parts of a stored talk start's list: the words a never-firing line skips, the runs of a
    ///     random start's shared numbers ("63, 65-67") and the earlier rows that hold them.
    /// </summary>
    private const string RunSeparator = ", ";

    /// <summary>What separates the words of a talk table's SET1 cell (a space or a line end).</summary>
    private static readonly char[] WordBreaks = [' ', '\r', '\n'];

    /// <summary>
    ///     The flag every refresh forces to 0 (<see cref="BattlespireTalkInstall.ForcedOffFlag" />), held so when a
    ///     talkcheck line's verdict is read.
    /// </summary>
    private static readonly Dictionary<uint, bool> ForcedOff = new()
    {
        [BattlespireTalkText.Hash(BattlespireTalkInstall.ForcedOffFlag)] = false
    };

    private const string LevelArchiveName = "BS6.BSA";

    /// <summary>
    ///     Reads <paramref name="dataRoot" /> (GAMEDATA) and appends every synthesized record: the meshes, texts and
    ///     levels as before, then the images. BSI.BSA's directory is read first, as the meshes and levels link into it.
    /// </summary>
    public static void Populate(string dataRoot, RecordCollection records,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(records);

        var images = ReadImages(dataRoot, cancellationToken);
        var context = new BattlespireLevelContext(images.Directory, ReadLevelTable(dataRoot));
        PopulateMeshes(dataRoot, records, context, cancellationToken);
        var texts = ReadTexts(dataRoot, cancellationToken);
        PopulateText(texts, records, cancellationToken);
        PopulateLevels(dataRoot, records, context, [.. texts.Select(static text => text.Name)], cancellationToken);
        records.GenericRecords.AddRange(images.Records);
    }

    /// <summary>
    ///     The stored link fields of a record (see the type remarks): every <c>...Image</c> and <c>...Record</c> field
    ///     whose value is a form ID, with the field's name. Each a uint the source composed; a field of another value
    ///     is none.
    /// </summary>
    /// <param name="record">A Battlespire record.</param>
    /// <returns>The fields and their targets, in stored order.</returns>
    public static IEnumerable<(string Field, uint Target)> LinkTargets(GenericEsmRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return record.Fields
            .Where(static pair => pair.Value is uint && (pair.Key.EndsWith(ImageSuffix, StringComparison.Ordinal) ||
                                                         pair.Key.EndsWith(RecordSuffix, StringComparison.Ordinal)))
            .Select(static pair => (Field: pair.Key, Target: (uint)pair.Value!));
    }

    /// <summary>A position as the records store it: <c>(x, y, z)</c>, invariant.</summary>
    public static string PositionText(Bs6Vector position)
    {
        return string.Create(CultureInfo.InvariantCulture, $"({position.X}, {position.Y}, {position.Z})");
    }

    private static string? Find(string dataRoot, string name)
    {
        return HostPath.TryResolveExisting(dataRoot, name) is { } path && File.Exists(path) ? path : null;
    }

    /// <summary>
    ///     LEVELS.TXT's lines (<see cref="BattlespireLevelTable" />), or null when GAMEDATA holds none that reads.
    /// </summary>
    private static List<BattlespireLevelRow>? ReadLevelTable(string dataRoot)
    {
        var path = Find(dataRoot, BattlespireLevelTable.FileName);
        if (path is null)
        {
            return null;
        }

        try
        {
            if (new FileInfo(path).Length > BattlespireLevelTable.MaximumBytes)
            {
                return null;
            }

            return [.. BattlespireLevelTable.Parse(File.ReadAllBytes(path)).Rows];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     BSI.BSA's directory and its BIMG records: one per entry that reads as at least one image
    ///     (<see cref="BuildImageRecord" />), numbered by its position. Retail: 2,599 entries, 2,591 records; ADR.TXT,
    ///     TMP.LST, CEL, SMP_BAK.BAT, CW.ERR, ARCH3.EXE, CHECK.TXT and BIP.BSI (8 bytes, no DATA chunk) are none. An
    ///     archive that does not open is read as none.
    /// </summary>
    private static (BattlespireImageDirectory Directory, List<GenericEsmRecord> Records) ReadImages(string dataRoot,
        CancellationToken cancellationToken)
    {
        var path = Find(dataRoot, ImageArchiveName);
        if (path is null)
        {
            return (BattlespireImageDirectory.None, []);
        }

        using (var archive = TryOpenArchive(path))
        {
            if (archive is null)
            {
                return (BattlespireImageDirectory.None, []);
            }

            var entries = archive.ListFiles();
            var names = new List<string>(entries.Count);
            var records = new List<GenericEsmRecord>();
            for (var index = 0; index < entries.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = entries[index];
                names.Add(entry.Name);
                try
                {
                    records.Add(BuildImageRecord(index, entry.Name,
                        archive.ExtractBounded(entry, MaximumImageBytes)));
                }
                catch (Exception error) when (error is IOException or InvalidDataException)
                {
                    // Not an image (a stray of the archive) or not readable: no record, its position kept.
                }
            }

            return (new BattlespireImageDirectory(names,
                records.Select(static record => (int)ClassicFormIdScheme.IndexOf(record.FormId))), records);
        }
    }

    /// <summary>The image archive opened, or null when it does not open as an archive (read as no images).</summary>
    private static ArchiveHandle? TryOpenArchive(string path)
    {
        try
        {
            return ArchiveReader.Open(path);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException
                                          or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Builds the record of one BSI.BSA entry, identity its position: its decoded size, its image count and each
    ///     image's BHDR fields (width +4, height +6, frames +14, frame period +0x10, draw scale +22;
    ///     <see cref="BsiFile.ReadHeaders" />, nothing decoded).
    /// </summary>
    /// <exception cref="InvalidDataException">The bytes are no BSI chunk stream, or hold no image.</exception>
    public static GenericEsmRecord BuildImageRecord(int index, string name, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(bytes);

        var headers = BsiFile.ReadHeaders(bytes, name);
        if (headers.Images.Count == 0)
        {
            throw new InvalidDataException($"{name} holds no image.");
        }

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Source"] = ImageArchiveName,
            ["Bytes"] = bytes.Length,
            ["Images"] = headers.Images.Count
        };
        for (var k = 0; k < headers.Images.Count; k++)
        {
            var image = headers.Images[k];
            var prefix = string.Create(CultureInfo.InvariantCulture, $"Image{k:D2}");
            fields[prefix + "Width"] = image.Width;
            fields[prefix + "Height"] = image.Height;
            fields[prefix + "Frames"] = image.FrameCount;
            fields[prefix + "Period"] = (int)BinaryPrimitives.ReadUInt16LittleEndian(
                bytes.AsSpan(image.HeaderOffset + 0x10));
            fields[prefix + "DrawScale"] = image.DrawScale;
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(ImageDomain, (uint)index),
            RecordType = ImageRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(Path.GetFileNameWithoutExtension(name).ToUpperInvariant()),
            FullName = null,
            Fields = fields
        };
    }

    private static void PopulateLevels(string dataRoot, RecordCollection records, BattlespireLevelContext context,
        IReadOnlyList<string> talkFiles, CancellationToken cancellationToken)
    {
        var path = Find(dataRoot, LevelArchiveName);
        if (path is null)
        {
            return;
        }

        using var archive = ArchiveReader.Open(path);
        var index = 0;
        foreach (var entry in archive.ListFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = archive.ReadFile(entry.FullPath);
            if (bytes is null)
            {
                index++;
                continue;
            }

            try
            {
                records.GenericRecords.Add(BuildLevelRecord(index, Bs6File.Parse(bytes, entry.Name), context,
                    talkFiles));
            }
            catch (InvalidDataException)
            {
                // Two retail entries are not levels: a text file and a truncated record.
            }

            index++;
        }
    }

    /// <summary>
    ///     Builds the record form of one level. Identity is its position in the archive. With a context it also stores
    ///     its LEVELS.TXT lines (each the line's fields and the BIMG of its sky sheet), its start marker
    ///     (<see cref="Bs6StartMarker" />), each mesh-list name with its placements and its BMSH, each light, and each
    ///     flat with its marker kind (<see cref="Bs6FlatRules" />) or, drawn, the BIMG of its sprite. Its talkers and
    ///     the objects that set talk flags are stored too (<see cref="AddTalkers" />), each talker linked to the BTXT of
    ///     the talk table its prefix opens when <paramref name="talkFiles" /> (TXT.BSA's names) is given. A level whose
    ///     RADI is half its BBOX's diagonal also stores <c>RadiusHalfDiagonal</c> (<see cref="IsHalfDiagonal" />).
    /// </summary>
    public static GenericEsmRecord BuildLevelRecord(int index, Bs6File level, BattlespireLevelContext? context = null,
        IReadOnlyList<string>? talkFiles = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        context ??= new BattlespireLevelContext();

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["MeshesListed"] = level.MeshNames.Count,
            ["MeshesPlaced"] = level.Objects.Count,
            ["Lights"] = level.Lights.Count,
            ["Flats"] = level.Flats.Count,
            ["Views"] = level.ViewCount,
            ["SnapGrids"] = level.SnapCount,
            ["Radius"] = level.Radius,
            ["Bits"] = $"0x{level.Bits:X}"
        };

        if (level.WaterLevel is { } water)
        {
            fields["WaterLevel"] = water;
        }

        if (level.BoundingBox is { } box)
        {
            fields["BoundsMin"] = PositionText(box.Min);
            fields["BoundsMax"] = PositionText(box.Max);
            if (IsHalfDiagonal(level.Radius, box.Min, box.Max))
            {
                fields["RadiusHalfDiagonal"] = true;
            }
        }

        if (level.TextureDirectory is { Length: > 0 } directory)
        {
            fields["AuthoredIn"] = directory;
        }

        var stem = Path.GetFileNameWithoutExtension(level.Name).ToUpperInvariant();
        AddTableLines(fields, context, stem);
        AddStart(fields, level);
        AddMeshes(fields, level, context);
        AddLights(fields, level);
        AddFlats(fields, level, context.Images);
        AddTalkers(fields, level, talkFiles);

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(LevelDomain, (uint)index),
            RecordType = LevelRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(stem),
            FullName = null,
            Fields = fields
        };
    }

    /// <summary>
    ///     Whether a level's RADI is half the diagonal of its BBOX, within 1, as it is on all 43 retail levels that
    ///     store both (L1's 393233 against 393233.15; measure/m1_bounds.py of package BS-RECORDS-POLISH). The view
    ///     says so only where the level's own numbers hold it, so a level that breaks the relation is never told it
    ///     holds.
    /// </summary>
    private static bool IsHalfDiagonal(int radius, Bs6Vector min, Bs6Vector max)
    {
        var x = (double)max.X - min.X;
        var y = (double)max.Y - min.Y;
        var z = (double)max.Z - min.Z;
        return Math.Abs((Math.Sqrt((x * x) + (y * y) + (z * z)) / 2) - radius) <= 1;
    }

    /// <summary>
    ///     The LEVELS.TXT lines naming the level: <c>TableLines</c> (stored only when a table was read, 0 when no line
    ///     names it), then per line <c>TableLineN</c> (its 1-based number), <c>TableLineNFields</c> (its fields as
    ///     <see cref="BattlespireLevelTable" /> splits them, joined by tabs) and <c>TableLineNImage</c> (the BIMG of
    ///     the sky sheet it turns on).
    /// </summary>
    private static void AddTableLines(Dictionary<string, object?> fields, BattlespireLevelContext context, string stem)
    {
        if (context.Table is null)
        {
            return;
        }

        var lines = context.LinesOf(stem);
        fields["TableLines"] = lines.Count;
        for (var j = 0; j < lines.Count; j++)
        {
            var row = lines[j];
            var prefix = string.Create(CultureInfo.InvariantCulture, $"TableLine{j}");
            fields[prefix] = row.Line;
            fields[prefix + "Fields"] = string.Join('\t', row.Fields);
            if (row.SkySheet is { } sky && BattlespireImageDirectory.KeyStem(sky) is { } key &&
                context.Images.IsRead && context.Images.RecordOf(context.Images.Find(key)) is { } image)
            {
                fields[prefix + ImageSuffix] = image;
            }
        }
    }

    /// <summary>
    ///     The FLAD GAME.EXE's LoadMap starts the player at (<see cref="Bs6StartMarker" />): its ordinal, IDNB, FILN
    ///     and position, and the value of the STRU record that chose it (0 or 666), when one did.
    /// </summary>
    private static void AddStart(Dictionary<string, object?> fields, Bs6File level)
    {
        if (Bs6StartMarker.Find(level) is not { } start || start.FlatOrdinal >= level.Flats.Count)
        {
            return;
        }

        var flat = level.Flats[start.FlatOrdinal];
        fields["StartFlat"] = start.FlatOrdinal;
        fields["StartId"] = flat.Id;
        fields["StartName"] = flat.FileName;
        fields["StartPosition"] = PositionText(flat.Position);
        if (start.RecordValue is { } value)
        {
            fields["StartRecord"] = value;
        }
    }

    /// <summary>
    ///     Each mesh-list name in LFIL order: <c>MeshNNN</c> (the name), <c>MeshNNNPlaced</c> (the OBJDs that index
    ///     it), <c>MeshNNNSource</c> and <c>MeshNNNRecord</c> (<see cref="BattlespireLevelContext.Mesh" />); and
    ///     <c>Unlisted</c>, the OBJDs whose index lies outside the list, when there are any (retail Steam: DMSC and
    ///     BACKUP, one each).
    /// </summary>
    private static void AddMeshes(Dictionary<string, object?> fields, Bs6File level, BattlespireLevelContext context)
    {
        var placed = new int[level.MeshNames.Count];
        var unlisted = 0;
        foreach (var placement in level.Objects)
        {
            if (placement.MeshIndex >= 0 && placement.MeshIndex < placed.Length)
            {
                placed[placement.MeshIndex]++;
            }
            else
            {
                unlisted++;
            }
        }

        if (unlisted > 0)
        {
            fields["Unlisted"] = unlisted;
        }

        for (var k = 0; k < level.MeshNames.Count; k++)
        {
            var prefix = string.Create(CultureInfo.InvariantCulture, $"Mesh{k:D3}");
            var name = level.MeshNames[k];
            fields[prefix] = name;
            fields[prefix + "Placed"] = placed[k];
            if (context.Mesh(name) is not { } source)
            {
                continue;
            }

            fields[prefix + "Source"] = source.Source;
            if (source.Record is { } record)
            {
                fields[prefix + RecordSuffix] = record;
            }
        }
    }

    /// <summary>
    ///     Each LITD in LITS order: <c>LightNNNId</c>, <c>LightNNNPosition</c>, <c>LightNNNBrightness</c>,
    ///     <c>LightNNNRadius</c>.
    /// </summary>
    private static void AddLights(Dictionary<string, object?> fields, Bs6File level)
    {
        for (var k = 0; k < level.Lights.Count; k++)
        {
            var light = level.Lights[k];
            var prefix = string.Create(CultureInfo.InvariantCulture, $"Light{k:D3}");
            fields[prefix + "Id"] = light.Id;
            fields[prefix + "Position"] = PositionText(light.Position);
            fields[prefix + "Brightness"] = light.Brightness;
            fields[prefix + "Radius"] = light.Radius;
        }
    }

    /// <summary>
    ///     Each FLAD in FLAS order: <c>FlatNNN</c> (its FILN), <c>FlatNNNId</c>, <c>FlatNNNPosition</c>, and either
    ///     <c>FlatNNNKind</c> (the marker test it matches, <see cref="Bs6FlatRules.MarkerRuleOf" />) or, for a flat
    ///     GAME.EXE draws, <c>FlatNNNImage</c> (the BIMG of its sprite: the FILN's six-character key, first match).
    ///     Then <c>DrawnFlats</c>, <c>Markers</c> and <c>MarkerKinds</c> ("monster1=80, stuff=16" in the loader's test
    ///     order).
    /// </summary>
    private static void AddFlats(Dictionary<string, object?> fields, Bs6File level, BattlespireImageDirectory images)
    {
        var kinds = new Dictionary<string, int>(StringComparer.Ordinal);
        var drawn = 0;
        for (var k = 0; k < level.Flats.Count; k++)
        {
            var flat = level.Flats[k];
            var prefix = string.Create(CultureInfo.InvariantCulture, $"Flat{k:D3}");
            fields[prefix] = flat.FileName;
            fields[prefix + "Id"] = flat.Id;
            fields[prefix + "Position"] = PositionText(flat.Position);
            if (Bs6FlatRules.MarkerRuleOf(flat.FileName) is { } rule)
            {
                fields[prefix + "Kind"] = rule.Name;
                kinds[rule.Name] = kinds.GetValueOrDefault(rule.Name) + 1;
                continue;
            }

            drawn++;
            if (images.IsRead && BattlespireImageDirectory.KeyStem(flat.FileName) is { } key &&
                images.RecordOf(images.Find(key)) is { } image)
            {
                fields[prefix + ImageSuffix] = image;
            }
        }

        fields["DrawnFlats"] = drawn;
        fields["Markers"] = level.Flats.Count - drawn;
        if (kinds.Count > 0)
        {
            fields["MarkerKinds"] = string.Join(", ", Bs6FlatRules.MarkerRules
                .Where(rule => kinds.ContainsKey(rule.Name))
                .Select(rule => string.Create(CultureInfo.InvariantCulture, $"{rule.Name}={kinds[rule.Name]}")));
        }
    }

    private static void PopulateMeshes(string dataRoot, RecordCollection records, BattlespireLevelContext context,
        CancellationToken cancellationToken)
    {
        var index = 0;
        var archivePath = Find(dataRoot, MeshArchiveName);
        if (archivePath is not null)
        {
            using var archive = BattlespireMeshArchive.Open(archivePath);
            for (var i = 0; i < archive.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                uint? record = null;
                if (archive.TryParse(i, out var mesh, out _))
                {
                    var built = BuildMeshRecord(index, archive.EntryName(i), MeshArchiveName, mesh, context.Images);
                    records.GenericRecords.Add(built);
                    record = built.FormId;
                }

                context.AddMesh(archive.EntryName(i), new BattlespireMeshSource(MeshArchiveName, record));
                index++;
            }
        }

        AddSecondArchive(dataRoot, context);
        if (!Directory.Exists(dataRoot))
        {
            return;
        }

        var loose = HostPath.EnumerateFiles(dataRoot, "*.3D")
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
        foreach (var path in loose)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileName(path);
            try
            {
                var built = BuildMeshRecord(index, name, null,
                    BattlespireMeshArchive.ParseLoose(File.ReadAllBytes(path), name), context.Images);
                records.GenericRecords.Add(built);
                context.AddMesh(name, new BattlespireMeshSource(LooseSource, built.FormId));
            }
            catch (InvalidDataException)
            {
                // A mesh this reader cannot parse is reported by the CLI, not silently recorded.
                context.AddMesh(name, new BattlespireMeshSource(LooseSource, null));
            }

            index++;
        }
    }

    /// <summary>
    ///     3D.BS6's entry names, searched after 3D.BSA's (its entries are no records); an archive that does not open
    ///     adds none.
    /// </summary>
    private static void AddSecondArchive(string dataRoot, BattlespireLevelContext context)
    {
        if (Find(dataRoot, SecondMeshArchiveName) is not { } path)
        {
            return;
        }

        try
        {
            foreach (var entry in XnGineBsaParser.Parse(path).Entries)
            {
                context.AddMesh(entry.Name, new BattlespireMeshSource(SecondMeshArchiveName, null));
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // No directory: a name only 3D.BS6 could hold resolves nowhere.
        }
    }

    /// <summary>TXT.BSA's entries in directory order (an unreadable entry as no bytes); none without the archive.</summary>
    private static List<(string Name, byte[] Bytes)> ReadTexts(string dataRoot, CancellationToken cancellationToken)
    {
        var texts = new List<(string Name, byte[] Bytes)>();
        var path = Find(dataRoot, TextArchiveName);
        if (path is null)
        {
            return texts;
        }

        using var archive = ArchiveReader.Open(path);
        foreach (var entry in archive.ListFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();
            texts.Add((entry.Name, archive.ReadFile(entry.FullPath) ?? []));
        }

        return texts;
    }

    private static void PopulateText(List<(string Name, byte[] Bytes)> texts, RecordCollection records,
        CancellationToken cancellationToken)
    {
        var tables = new Dictionary<int, BattlespireTalkRowRecords>();
        uint nextRow = 0;
        for (var index = 0; index < texts.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (name, bytes) = texts[index];
            if (BattlespireTalkTable.TryRead(name, bytes) is { } table)
            {
                tables.Add(index, new BattlespireTalkRowRecords(table, nextRow));
                nextRow = checked(nextRow + (uint)table.Rows.Count);
            }
        }

        for (var index = 0; index < texts.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (name, bytes) = texts[index];
            records.GenericRecords.Add(BuildTextRecord(index, name, bytes, texts, tables));
            if (tables.TryGetValue(index, out var table))
            {
                records.GenericRecords.AddRange(table.Records(index, name));
            }
        }
    }

    /// <summary>
    ///     Builds the record form of one mesh. Identity is its position in the enumeration. Each texture the planes
    ///     name, in first-use order, stores <c>TextureNNNKey</c> (the plane's dword) and <c>TextureNNNPlanes</c> (the
    ///     planes drawing it); a named key also <c>TextureNNN</c> (its stem, <see cref="BattlespireTextureName" />)
    ///     and, when BSI.BSA's directory was read and an entry matches (<see cref="BattlespireBsiLookup" />),
    ///     <c>TextureNNNEntry</c> and <c>TextureNNNImage</c> (that entry's BIMG). <c>ImagesRead</c> says whether a
    ///     directory was read.
    /// </summary>
    public static GenericEsmRecord BuildMeshRecord(int index, string name, string? archiveName, XnGineMesh mesh,
        BattlespireImageDirectory? images = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(mesh);
        images ??= BattlespireImageDirectory.None;

        var size = mesh.Size;
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Source"] = archiveName ?? LooseSource,
            ["Version"] = mesh.VersionTag,
            ["Points"] = mesh.Points.Count,
            ["Planes"] = mesh.Planes.Count,
            ["Triangles"] = mesh.Planes.Sum(p => Math.Max(0, p.Points.Count - 2)),
            ["Radius"] = mesh.RadiusUnits,
            ["SizeX"] = size.X,
            ["SizeY"] = size.Y,
            ["SizeZ"] = size.Z,
            ["Textures"] = mesh.UniqueTextures.Count,
            ["ImagesRead"] = images.IsRead
        };

        var planes = new Dictionary<uint, int>();
        foreach (var plane in mesh.Planes)
        {
            planes[plane.TextureKey] = planes.GetValueOrDefault(plane.TextureKey) + 1;
        }

        for (var i = 0; i < mesh.UniqueTextures.Count; i++)
        {
            var (archive, record) = mesh.UniqueTextures[i];
            var key = BattlespireTextureResolver.Key(archive, record);
            var prefix = string.Create(CultureInfo.InvariantCulture, $"Texture{i:D3}");
            fields[prefix + "Key"] = key;
            fields[prefix + "Planes"] = planes.GetValueOrDefault(key);
            if (BattlespireTextureName.Decode(key) is not { } stem)
            {
                continue;
            }

            fields[prefix] = stem;
            if (!images.IsRead)
            {
                continue;
            }

            var found = images.Find(stem);
            if (found < 0)
            {
                continue;
            }

            fields[prefix + "Entry"] = images.Names[found];
            if (images.RecordOf(found) is { } image)
            {
                fields[prefix + ImageSuffix] = image;
            }
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(MeshDomain, (uint)index),
            RecordType = MeshRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(Path.GetFileNameWithoutExtension(name).ToUpperInvariant()),
            FullName = null,
            Fields = fields
        };
    }

    /// <summary>
    ///     Builds the record form of one TXT.BSA entry, read as Windows-1252. The entries are tab-indented plain text,
    ///     so every line is surfaced; a talk table is named by the title GAME.EXE draws, any other entry by its first
    ///     non-empty line (<see cref="NameOf" />). An item table also stores each item's keys
    ///     (<see cref="BattlespireItemTable" />). A talk table (<c>XXnT.TXT</c>) stores its rows as GAME.EXE reads
    ///     them (<see cref="AddTalk" />); a talkcheck file
    ///     (<c>XXnB</c>, <c>M</c>, <c>F</c>) its starts in the game's order, each with what the game does with its
    ///     code, and the BTXT of the table it is read with (<see cref="AddStarts" />), when
    ///     <paramref name="archive" /> (TXT.BSA's entries in directory order) is given.
    /// </summary>
    public static GenericEsmRecord BuildTextRecord(int index, string name, byte[]? bytes,
        IReadOnlyList<(string Name, byte[] Bytes)>? archive = null)
    {
        return BuildTextRecord(index, name, bytes, archive, null);
    }

    private static GenericEsmRecord BuildTextRecord(int index, string name, byte[]? bytes,
        IReadOnlyList<(string Name, byte[] Bytes)>? archive, Dictionary<int, BattlespireTalkRowRecords>? tables)
    {
        ArgumentNullException.ThrowIfNull(name);

        // Windows-1252, as the designers' spreadsheets exported it: the only bytes from 0x80 in the retail .TXT entries
        // are its punctuation and one letter (0x85, 0x92, 0x93, 0x94, 0x96, 0xE9 over 34 entries), which Latin-1 read
        // as C1 control characters until BS-RECORD-VIEWS.
        var text = bytes is null ? string.Empty : EsmStringUtils.DecodeGameText(bytes);
        var lines = text.Split('\n')
            .Select(line => line.Replace("\r", string.Empty).Trim())
            .Where(line => line.Length > 0)
            .ToList();

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Bytes"] = bytes?.Length ?? 0,
            ["Lines"] = lines.Count
        };

        // ⚑ Four of the 253 text entries are the magical-item TABLE rather than prose or a dated
        // developer log, so those get their records parsed into fields instead of only lines.
        // ⚠ The gate is the item KEYS, not the presence of tabs: nine entries are dev logs whose
        // keys are dates, and gating on tabs would surface changelog lines as game data.
        var itemTable = BattlespireItemTable.LooksLikeItemTable(text);
        if (itemTable)
        {
            AddItems(fields, BattlespireItemTable.Parse(text));
        }

        string? drawnTitle = null;
        var rows = tables?.GetValueOrDefault(index);
        var talk = rows?.Table;
        if (tables is null && bytes is not null)
        {
            talk = BattlespireTalkTable.TryRead(name, bytes);
        }

        if (talk is not null)
        {
            AddTalk(fields, talk, rows);
            drawnTitle = talk.Title;
        }
        else if (bytes is not null && archive is not null && BattlespireTalkTable.IsCheckName(name))
        {
            AddStarts(fields, name, bytes, archive, tables);
        }

        for (var i = 0; i < lines.Count; i++)
        {
            fields[$"Line{i:D3}"] = lines[i];
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(TextDomain, (uint)index),
            RecordType = TextRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(name.ToUpperInvariant()),
            FullName = NameOf(drawnTitle, itemTable, lines),
            Fields = fields
        };
    }

    /// <summary>
    ///     A text record's display name. A talk table is named by the title GAME.EXE draws (line 1's column 2,
    ///     <see cref="BattlespireTalkTable.Title" />; talk doc 6.1), as its Title row and the Dialogue tab name it:
    ///     SR3T.TXT is "Seducer Oathkin" (72 of the 76 retail tables). Every other entry, and the four tables that draw
    ///     no title (GH2T, GH3T, TA1T, TF1T), by its first line (<see cref="TitleOf" />): the game draws no title for
    ///     them (measure/m6_fixpass.py of package BS-RECORDS-POLISH).
    /// </summary>
    private static string? NameOf(string? drawnTitle, bool itemTable, List<string> lines)
    {
        if (!string.IsNullOrWhiteSpace(drawnTitle))
        {
            return ClassicRecordNaming.Summarize(drawnTitle);
        }

        return lines.Count > 0 ? TitleOf(lines[0], itemTable) : null;
    }

    /// <summary>
    ///     A display name from a text's first non-empty line: the line's tab-separated cells, each trimmed, the empty
    ///     ones dropped, joined by "; " (SM1M.TXT's "Random Talk Tables; file SM1M.xls"), then summarized. An item
    ///     table's first line is its first item's Name key and that item's name, so a line of those two cells reads
    ///     as a key and its value (MG2_SPC.TXT's "Name: " and the item's name), never as two title cells. A stored tab
    ///     is a column break of the designers' spreadsheet, never text: kept, the header drew it as a wide gap, or as
    ///     nothing where it fell on a tab stop (look 118 ticket N5, DN1T's "Rathine TALKstandard"). Retail: 167 of the
    ///     254 first lines hold a tab (measure/m4_titles.py of package BS-RECORDS-POLISH).
    /// </summary>
    private static string TitleOf(string line, bool itemTable)
    {
        var cells = line.Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var joined = itemTable && cells.Length == 2
            ? cells[0] + KeySeparator + cells[1]
            : string.Join(TitleSeparator, cells);
        return ClassicRecordNaming.Summarize(joined);
    }

    /// <summary>
    ///     An item table's items: <c>Items</c>, then per item <c>ItemNNN</c> (its Name), <c>ItemNNNId</c> (its ID#,
    ///     only when present) and one <c>ItemNNN</c> + key field per other key it stores (retail: Item, Spell, App,
    ///     Adv, Uses, Level), the key's letters and digits kept.
    /// </summary>
    private static void AddItems(Dictionary<string, object?> fields, IReadOnlyList<BattlespireItemEntry> items)
    {
        fields["Items"] = items.Count;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var prefix = string.Create(CultureInfo.InvariantCulture, $"Item{i:D3}");
            fields[prefix] = item.Name;

            // ⚠ 13 of the 457 retail records carry NO id — the whole of ITEML2 and SITEML2 —
            // so the id is emitted only when present rather than defaulted to 0 or -1.
            if (item.Id is { } id)
            {
                fields[prefix + "Id"] = id;
            }

            foreach (var (key, value) in item.Fields)
            {
                var suffix = new string(key.Where(char.IsAsciiLetterOrDigit).ToArray());
                if (key is "Name" or "ID#" || suffix.Length == 0)
                {
                    continue;
                }

                fields.TryAdd(prefix + suffix, value);
            }
        }
    }

    /// <summary>
    ///     A talk table's rows as the game reads them (<see cref="BattlespireTalkTable" />): <c>TalkTitle</c> (the title
    ///     the game draws), <c>TalkColumns</c> (the header's cells as stored, joined by tabs), <c>TalkRows</c>, then per
    ///     row <c>TalkRowNNNN</c> (its cells from column 0, joined by tabs, a cell's line break kept),
    ///     <c>TalkRowNNNNLine</c> and, for a row over several lines, <c>TalkRowNNNNLastLine</c>. A row with a Replycode
    ///     also stores what a click on it reads where that differs from its own cells: <c>TalkRowNNNNAction</c> and
    ///     <c>TalkRowNNNNActionLine</c> (the action is column 9 counted from the SET1 cell's line), and
    ///     <c>TalkRowNNNNSet</c> and <c>TalkRowNNNNSetLine</c> (the flag set is SET1's first word, read past a short
    ///     line's end); a row whose SET1 lies past the end of the file stores only <c>TalkRowNNNNPastFile</c>.
    /// </summary>
    private static void AddTalk(Dictionary<string, object?> fields, BattlespireTalkTable talk,
        BattlespireTalkRowRecords? rows)
    {
        if (talk.Title.Length > 0)
        {
            fields["TalkTitle"] = talk.Title;
        }

        fields["TalkColumns"] = string.Join('\t', talk.Header);
        fields["TalkRows"] = talk.Rows.Count;
        for (var r = 0; r < talk.Rows.Count; r++)
        {
            var row = talk.Rows[r];
            var key = string.Create(CultureInfo.InvariantCulture, $"TalkRow{r:D4}");
            fields[key] = string.Join('\t', row.Cells);
            fields[key + "Line"] = row.Line;
            if (rows is not null)
            {
                fields[key + RecordSuffix] = rows.IdAt(r);
            }

            if (row.LastLine != row.Line)
            {
                fields[key + "LastLine"] = row.LastLine;
            }

            if (talk.ReplyOf(row) is not { } reply)
            {
                continue;
            }

            if (reply.SetPastFile)
            {
                // ZZ1T's last row ends the file before its SET1: the click reads SET1 and the action from memory past
                // the loaded buffer (VERIFY 2.4), so nothing of it is known; it is no other line's action.
                fields[key + "PastFile"] = true;
                continue;
            }

            if (!string.Equals(reply.Action.Cell.Trim(), row.Cell(9).Trim(), StringComparison.Ordinal))
            {
                fields[key + "Action"] = reply.Action.Cell.Trim();
                fields[key + "ActionLine"] = reply.Action.CellLine;
                if (RunsNoVerb(reply.Action))
                {
                    fields[key + "ActionNoVerb"] = true;
                }
            }

            var set = reply.Set?.Flag ?? string.Empty;
            if (!string.Equals(set, FirstFlag(row.Cell(10)), StringComparison.Ordinal))
            {
                fields[key + "Set"] = set;
                fields[key + "SetLine"] = reply.Set?.FlagLine ?? row.Line;
            }
        }
    }

    /// <summary>
    ///     Whether a click's action holds words but no verb the game's dispatch takes, so nothing happens: every call
    ///     of the chain matches no verb, and no stale buffer could make one (VERIFY 2.2: WR1A2D's "TRUE" matches none
    ///     of the 24 verbs). Retail: 5 of the 10 replies whose click reads another line's action (WR1A2D, ZN1A5A,
    ///     VM1A2D, SK3A1D, SK2A1D; measure/m6_fixpass.py of package BS-RECORDS-POLISH).
    /// </summary>
    private static bool RunsNoVerb(BattlespireTalkAction action)
    {
        return !action.ReadsPastFile && action.Calls.Count > 0 &&
               action.Calls.All(static call => call.Verb is null && call.StaleVerb is null);
    }

    /// <summary>A SET1 cell's first word without its leading <c>&amp;</c>, as sub_595ac hashes it; empty for none.</summary>
    private static string FirstFlag(string cell)
    {
        var words = cell.Split(WordBreaks, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return string.Empty;
        }

        return words[0].StartsWith('&') ? words[0][1..] : words[0];
    }

    /// <summary>
    ///     A talkcheck file's starts as the game reads them with the table its own prefix and sex letter open
    ///     (<see cref="BattlespireTalkFiles.Choose" />): <c>TalkTable</c> and <c>TalkTableRecord</c> (that table's name
    ///     and BTXT), <c>TalkLocals</c>
    ///     (the names its talkcheck lines declare), <c>TalkStarts</c>, then per start <c>TalkStartNNN</c> (its label as
    ///     stored), <c>TalkStartNNNKind</c> (talkcheck, talktable or random), <c>TalkStartNNNCode</c>,
    ///     <c>TalkStartNNNLine</c>, <c>TalkStartNNNOutcome</c> (conversation, status or missing) and, for a status line,
    ///     <c>TalkStartNNNStatus</c>; for a talkcheck line no flag can make true (SkelServe held at 0),
    ///     <c>TalkStartNNNNever</c> (the words the game skips in it, joined, when it holds no operand; else empty), and
    ///     for a range row that shares numbers with an earlier row, <see cref="AddShared" />'s fields. A file the game
    ///     never opens, because
    ///     a later entry of the directory takes its place (ZN1M and ZN1F before ZN1B), stores only
    ///     <c>TalkNeverRead</c>, the file read instead.
    /// </summary>
    private static void AddStarts(Dictionary<string, object?> fields, string name, byte[] bytes,
        IReadOnlyList<(string Name, byte[] Bytes)> archive, Dictionary<int, BattlespireTalkRowRecords>? tables)
    {
        var names = archive.Select(static entry => entry.Name).ToList();
        var sex = char.ToUpperInvariant(name[3]) == 'F' ? 'F' : 'M';
        var files = BattlespireTalkFiles.Choose(names, name[..3], sex);
        if (!string.Equals(files.Check, name, StringComparison.Ordinal))
        {
            fields["TalkNeverRead"] = files.Check ?? string.Empty;
            if (files.Check is { } selected)
            {
                fields["TalkInsteadRecord"] = ClassicFormIdScheme.Compose(TextDomain, (uint)names.IndexOf(selected));
            }

            return;
        }

        if (files.Table is not { } table)
        {
            return;
        }

        var tableIndex = names.IndexOf(table);
        fields["TalkTable"] = table;
        fields["TalkTableRecord"] = ClassicFormIdScheme.Compose(TextDomain, (uint)tableIndex);
        var rows = tables?.GetValueOrDefault(tableIndex);
        var tableText = rows?.Table.Text ?? new BattlespireTalkText(table, archive[tableIndex].Bytes);
        var conversation = BattlespireTalkConversation.Read(new BattlespireTalkText(name, bytes), tableText);
        if (conversation.Declared.Count > 0)
        {
            fields["TalkLocals"] = string.Join(", ", conversation.Declared);
        }

        fields["TalkStarts"] = conversation.Starts.Count;
        var taken = new Dictionary<(int Order, int Number), string>();
        for (var i = 0; i < conversation.Starts.Count; i++)
        {
            var start = conversation.Starts[i];
            var key = string.Create(CultureInfo.InvariantCulture, $"TalkStart{i:D3}");
            fields[key] = start.Label;
            fields[key + "Kind"] = start.Kind switch
            {
                BattlespireTalkStartKind.Talkcheck => "talkcheck",
                BattlespireTalkStartKind.TalkTable => "talktable",
                _ => "random"
            };
            fields[key + "Code"] = start.Code;
            if (rows?.AtLine(start.TableLine) is { } target)
            {
                fields[key + RecordSuffix] = target;
            }

            fields[key + "Line"] = start.Line;
            fields[key + "Outcome"] = start.Outcome switch
            {
                BattlespireTalkStartOutcome.Conversation => "conversation",
                BattlespireTalkStartOutcome.StatusLine => "status",
                _ => "missing"
            };
            if (start.Status is { } status)
            {
                fields[key + "Status"] = status;
            }

            // A talkcheck line no flag can make true never chooses (talk doc 7.1, 7.2): retail's eight are bare names
            // the game skips (SK1M's and SK1F's "SKNoTalk" and "ScampMad", MA3B's "FayEnemy", MA5B's and MA6B's
            // "FayvEnemy", XM1B's "XivAlly"; measure/m3_starts.py of package BS-RECORDS-POLISH). The skipped words
            // are why only when the cell holds no operand (no &name, no TRUE): the result starts false and nothing
            // sets it. A cell an operand makes false ("&SkelServe Foo", SkelServe held at 0) names none.
            if (start.Condition is { } condition && condition.Verdict(ForcedOff) == BattlespireTalkVerdict.Never)
            {
                fields[key + "Never"] = condition.Tokens.Any(static token =>
                    token.Kind is BattlespireTalkTokenKind.Flag or BattlespireTalkTokenKind.True)
                    ? string.Empty
                    : string.Join(RunSeparator, condition.SkippedWords);
            }

            if (start.Range is { } range)
            {
                AddShared(fields, key, start.Order, range, taken);
            }
        }
    }

    /// <summary>
    ///     A random start whose range holds numbers an earlier row of the same table holds: sub_59168's walk takes the
    ///     first row holding r, so they go to that row. Stores <c>TalkStartNNNShared</c> (the numbers, as runs in the
    ///     table's own notation, "63" or "63-65") and <c>TalkStartNNNSharedWith</c> (the earlier rows' ranges as
    ///     stored). Retail: SK1M's and SK1F's 63-76, whose 63 goes to 51-63 (look 118 ticket N7; measure/m3_starts.py).
    /// </summary>
    /// <param name="fields">The record's fields.</param>
    /// <param name="key">The start's field name.</param>
    /// <param name="order">The talktable row whose GotoRandom led to the table.</param>
    /// <param name="range">The start's range.</param>
    /// <param name="taken">The numbers the table's earlier rows hold, with the range of the row holding each.</param>
    private static void AddShared(Dictionary<string, object?> fields, string key, int order,
        BattlespireTalkRandomEntry range, Dictionary<(int Order, int Number), string> taken)
    {
        var shared = new List<int>();
        var holders = new List<string>();
        for (var r = Math.Max(range.Low, 1); r <= Math.Min(range.High, 100); r++)
        {
            if (!taken.TryGetValue((order, r), out var holder))
            {
                taken[(order, r)] = range.Range;
                continue;
            }

            shared.Add(r);
            if (!holders.Contains(holder))
            {
                holders.Add(holder);
            }
        }

        if (shared.Count == 0)
        {
            return;
        }

        var runs = new List<string>();
        var first = shared[0];
        for (var k = 1; k <= shared.Count; k++)
        {
            if (k < shared.Count && shared[k] == shared[k - 1] + 1)
            {
                continue;
            }

            var last = shared[k - 1];
            runs.Add(first == last
                ? first.ToString(CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{first}-{last}"));
            if (k < shared.Count)
            {
                first = shared[k];
            }
        }

        fields[key + "Shared"] = string.Join(RunSeparator, runs);
        fields[key + "SharedWith"] = string.Join(RunSeparator, holders);
    }

    /// <summary>
    ///     A level's talkers (STRU 0x6C under an OBJD or a FLAD, <see cref="BattlespireTalkInstall.RecordsOf" />):
    ///     <c>Talkers</c>, then per talker <c>TalkerNNN</c> (its prefix as stored), <c>TalkerNNNOwner</c>,
    ///     <c>TalkerNNNId</c>, a FLAD's <c>TalkerNNNSprite</c> and <c>TalkerNNNRecord</c>, the BTXT of the table its
    ///     prefix opens (<see cref="BattlespireTalkFiles.Choose" />, the male choice: the table is the same for both);
    ///     and the objects that set a talk flag when used (STRU 0x77): <c>TalkFlags</c>, then <c>TalkFlagNNN</c>,
    ///     <c>TalkFlagNNNOwner</c> and <c>TalkFlagNNNId</c>.
    /// </summary>
    private static void AddTalkers(Dictionary<string, object?> fields, Bs6File level, IReadOnlyList<string>? talkFiles)
    {
        var (talkers, flags) = BattlespireTalkInstall.RecordsOf(level);
        if (talkers.Count > 0)
        {
            fields["Talkers"] = talkers.Count;
        }

        for (var i = 0; i < talkers.Count; i++)
        {
            var talker = talkers[i];
            var key = string.Create(CultureInfo.InvariantCulture, $"Talker{i:D3}");
            fields[key] = talker.Prefix;
            fields[key + "Owner"] = talker.Owner;
            fields[key + "Id"] = talker.Id;
            if (talker.Sprite is { Length: > 0 } sprite)
            {
                fields[key + "Sprite"] = sprite;
            }

            if (talkFiles is not null && BattlespireTalkFiles.Choose(talkFiles, talker.Prefix, 'M').Table is { } table)
            {
                fields[key + RecordSuffix] = ClassicFormIdScheme.Compose(TextDomain, (uint)IndexOf(talkFiles, table));
            }
        }

        if (flags.Count > 0)
        {
            fields["TalkFlags"] = flags.Count;
        }

        for (var i = 0; i < flags.Count; i++)
        {
            var key = string.Create(CultureInfo.InvariantCulture, $"TalkFlag{i:D3}");
            fields[key] = flags[i].Flag;
            fields[key + "Owner"] = flags[i].Owner;
            fields[key + "Id"] = flags[i].Id;
        }
    }

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (var i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
