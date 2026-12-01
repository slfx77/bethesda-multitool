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
    ///     <see cref="BuildTextRecord" />) and <c>BIMG</c> (its place in BSI.BSA, <see cref="BuildImageRecord" />). One
    ///     entry added to an archive moves every later id, so two builds pair these by position
    ///     (<see cref="ClassicPositionalIds" />).
    /// </summary>
    public static readonly IReadOnlySet<string> PositionNumberedTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        LevelRecordType,
        MeshRecordType,
        TextRecordType,
        ImageRecordType
    };

    private const string TextArchiveName = "TXT.BSA";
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
        PopulateText(dataRoot, records, cancellationToken);
        PopulateLevels(dataRoot, records, context, cancellationToken);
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
        CancellationToken cancellationToken)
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
                records.GenericRecords.Add(BuildLevelRecord(index, Bs6File.Parse(bytes, entry.Name), context));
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
    ///     flat with its marker kind (<see cref="Bs6FlatRules" />) or, drawn, the BIMG of its sprite.
    /// </summary>
    public static GenericEsmRecord BuildLevelRecord(int index, Bs6File level, BattlespireLevelContext? context = null)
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

    private static void PopulateText(string dataRoot, RecordCollection records, CancellationToken cancellationToken)
    {
        var path = Find(dataRoot, TextArchiveName);
        if (path is null)
        {
            return;
        }

        using var archive = ArchiveReader.Open(path);
        var index = 0;
        foreach (var entry in archive.ListFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(BuildTextRecord(index++, entry.Name, archive.ReadFile(entry.FullPath)));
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
    ///     so the first non-empty line becomes the display name and every line is surfaced. An item table also stores
    ///     each item's keys (<see cref="BattlespireItemTable" />), a talk table its title, header and rows as stored
    ///     (<see cref="BattlespireTalkTable" />, provisional until BS-TALK-READ): <c>TalkTitle</c>,
    ///     <c>TalkColumns</c> and each <c>TalkRowNNNN</c> as cells joined by tabs, at their column positions.
    /// </summary>
    public static GenericEsmRecord BuildTextRecord(int index, string name, byte[]? bytes)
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
        if (BattlespireItemTable.LooksLikeItemTable(text))
        {
            AddItems(fields, BattlespireItemTable.Parse(text));
        }

        if (BattlespireTalkTable.TryParse(text) is { } talk)
        {
            AddTalk(fields, talk);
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
            FullName = lines.Count > 0 ? ClassicRecordNaming.Summarize(lines[0]) : null,
            Fields = fields
        };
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

    /// <summary>A talk table's title, header and rows as stored (see <see cref="BuildTextRecord" />).</summary>
    private static void AddTalk(Dictionary<string, object?> fields, BattlespireTalkTable talk)
    {
        if (talk.Title.Count > 0)
        {
            fields["TalkTitle"] = string.Join("; ", talk.Title);
        }

        fields["TalkColumns"] = string.Join('\t', talk.Columns);
        fields["TalkRows"] = talk.Rows.Count;
        for (var r = 0; r < talk.Rows.Count; r++)
        {
            var key = string.Create(CultureInfo.InvariantCulture, $"TalkRow{r:D4}");
            fields[key] = string.Join('\t', talk.Rows[r].Cells);
        }
    }
}
