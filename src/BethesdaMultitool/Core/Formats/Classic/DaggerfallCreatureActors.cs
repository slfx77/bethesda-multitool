using System.Globalization;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Worlds.Daggerfall;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Creatures from FALL.EXE's texture-archive mapping, named by the installed archive headers; a name two
///     creatures share is told apart by the editor id (<see cref="TellSharedNamesApart" />).
/// </summary>
internal static class DaggerfallCreatureActors
{
    private const string NamePrefix = "TEXTURE.";
    private const string ArchiveField = "SpriteArchive";
    private const string CountField = "RecordCount";
    private const string Game = nameof(BethesdaGame.Daggerfall);

    public static IReadOnlyList<GenericEsmRecord> ReadRecords(string dataRoot, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Directory.Exists(dataRoot)) return [];

        var files = new SortedDictionary<int, string>();
        foreach (var path in Directory.EnumerateFiles(dataRoot).Order(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (TryGetArchive(Path.GetFileName(path), out var archive)) files.TryAdd(archive, path);
        }

        var records = new List<GenericEsmRecord>(files.Count);
        Span<byte> header = stackalloc byte[DaggerfallTextureFile.HeaderLength];
        foreach (var (archive, path) in files)
        {
            token.ThrowIfCancellationRequested();
            var fileName = NamePrefix + archive.ToString("D3", CultureInfo.InvariantCulture);
            try
            {
                using var stream = File.OpenRead(path);
                stream.ReadExactly(header);
                var (count, name) = DaggerfallTextureFile.ReadSetHeader(header, fileName);
                var id = archive - 255;
                records.Add(new GenericEsmRecord
                {
                    FormId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.CreatureDomain, (uint)id),
                    RecordType = DaggerfallRecordSource.CreatureRecordType,
                    EditorId = "CREATURE_" + id.ToString("D2", CultureInfo.InvariantCulture),
                    FullName = name.Length == 0 ? fileName : name,
                    Fields = new Dictionary<string, object?>
                    {
                        ["CreatureId"] = id, [ArchiveField] = fileName, [CountField] = count
                    }
                });
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Logger.Instance.Warn($"Could not read Daggerfall creature header {fileName}: {ex.Message}");
            }
        }

        return records;
    }

    public static ClassicActorList Build(IEnumerable<GenericEsmRecord> records)
    {
        var actors = new List<ClassicActor>();
        foreach (var record in records)
        {
            if (record.RecordType != DaggerfallRecordSource.CreatureRecordType ||
                record.Fields.GetValueOrDefault(ArchiveField) is not string archive || !TryGetArchive(archive, out _))
                continue;

            var stats = new List<ClassicActorStat> { new("Sprite archive", archive, true) };
            if (record.Fields.GetValueOrDefault(CountField) is int count)
                stats.Add(new ClassicActorStat("Records", count.ToString(CultureInfo.InvariantCulture), true));
            actors.Add(new ClassicActor(record.FormId, record.FullName ?? archive, record.EditorId ?? string.Empty,
                "Creature", stats) { Picture = new ClassicActorPicture(Game, archive) });
        }

        TellSharedNamesApart(actors);
        return new ClassicActorList(Game, actors);
    }

    /// <summary>
    ///     Adds the editor id to every name that two or more creatures carry, so that their rows can be told apart; a
    ///     name no other creature has stays as it is, and names compare ignoring case. The game ships two creatures
    ///     under one name: creature 34 (TEXTURE.289) and creature 40 (TEXTURE.295) are byte-identical archives whose
    ///     headers both read "Faery Dragon", and MONSTER.BSA keeps a configuration for each (ENEMY034.CFG "Dragonling"
    ///     and ENEMY040.CFG "dragonling", 28 of their 74 bytes different), so the list shows "Faery Dragon
    ///     (CREATURE_34)" and "Faery Dragon (CREATURE_40)". A creature without an editor id is told apart by its
    ///     archive.
    /// </summary>
    private static void TellSharedNamesApart(List<ClassicActor> actors)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var actor in actors)
        {
            counts[actor.Name] = counts.GetValueOrDefault(actor.Name) + 1;
        }

        for (var i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            var tag = actor.EditorId.Length > 0 ? actor.EditorId : actor.Picture?.Key;
            if (counts[actor.Name] > 1 && tag is not null)
            {
                actors[i] = actor with { Name = actor.Name + " (" + tag + ")" };
            }
        }
    }

    /// <summary>
    ///     Draws record 0, frame 0 with ART_PAL.COL or the demos' PAL.RAW and transparent index 0. For a Ghost or
    ///     Wraith the 1995 demo table shades a named preview background. Other installs use the translucent shade
    ///     approximation. Both use SHADE.000 and report the applicable caveat.
    /// </summary>
    public static ClassicActorPictureSet Draw(string installRoot, string key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!TryGetArchive(key, out var archive))
            throw new ArgumentException("Expected a Daggerfall creature texture archive.", nameof(key));

        const string frameKey = "r0f0";
        const string frameName = "Record 0, frame 0";
        var caption = key + " · " + frameName;
        try
        {
            var install = DaggerfallWorldInstall.LocateActorData(installRoot);
            var texture = ReadFile(install, key, DaggerfallSceneMemory.TextureFileBound);
            var (basePalette, usesRaw) = ReadPalette(install);
            var palette = basePalette.WithTransparentIndex(0);
            string[] caveats = [];
            if (DaggerfallSpectralTexels.IsSpectralArchive(archive))
            {
                var shade = ReadFile(install, DaggerfallSpectralTexels.ShadeFileName,
                    DaggerfallSpectralTexels.ShadeFileLength);
                palette = DaggerfallSpectralTexels.Preview(palette, shade, usesRaw && !install.HasMaps, out var note);
                caveats = [note];
            }

            var codec = new DaggerfallSceneTextureCodec(XnGineTextureCodec.Instance, token);
            var indices = codec.DecodeTextureRecordFrame0(texture, key, 0, BethesdaGame.Daggerfall, out var descriptor);
            var frame = new IndexedBitmap(descriptor.Width, descriptor.Height, indices).ToDecodedTexture(palette);
            token.ThrowIfCancellationRequested();
            ClassicActorFrame[] frames =
                [new ClassicActorFrame(frameKey, frameName, frame.Pixels, frame.Width, frame.Height, 0, null)];
            return new ClassicActorPictureSet(frames,
                caveats.Length == 0 ? caption : caption + ". " + string.Join("; ", caveats),
                ClassicActorPictureSource.StatusOf(frames, [], caveats));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                      or NotSupportedException or ArgumentException or IndexOutOfRangeException)
        {
            ClassicActorFrame[] missing = [new(frameKey, frameName, null, 0, 0, 0, ex.Message)];
            return new ClassicActorPictureSet(missing, caption + ". " + ex.Message,
                ClassicActorPictureSource.StatusOf(missing, [], []));
        }
    }

    /// <summary>Whether a name is an installed creature's texture archive (TEXTURE.255 to .297 but .294).</summary>
    /// <param name="fileName">The archive's file name, any case.</param>
    /// <returns>True for a creature archive.</returns>
    internal static bool IsCreatureArchive(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return TryGetArchive(fileName, out _);
    }

    private static bool TryGetArchive(string fileName, out int archive)
    {
        archive = 0;
        return fileName.Length == NamePrefix.Length + 3 && fileName.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase)
               && int.TryParse(fileName.AsSpan(NamePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out archive)
               && DaggerfallTextureDraws.CreatureArchiveNumbers.Contains(archive);
    }

    private static (Palette Palette, bool UsesRaw) ReadPalette(DaggerfallWorldInstall install)
    {
        if (TryReadFile(install, DaggerfallTexturePalette.ColFileName, Palette.ColFileLength) is { } col)
        {
            return (Palette.LoadDaggerfallCol(col), false);
        }

        if (TryReadFile(install, DaggerfallTexturePalette.RawFileName, DaggerfallPalRaw.Length) is { } raw)
        {
            return (DaggerfallPalRaw.Parse(raw), true);
        }

        throw new FileNotFoundException($"{DaggerfallTexturePalette.ColFileName} and {DaggerfallTexturePalette.RawFileName} are missing.");
    }

    /// <summary>Reads one file of the install whole, refusing it above a bound.</summary>
    /// <param name="install">The located install.</param>
    /// <param name="name">The file's name in the install's data root.</param>
    /// <param name="maximumBytes">The most the file may hold.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="FileNotFoundException">The install does not hold the file.</exception>
    /// <exception cref="InvalidDataException">The file exceeds the bound.</exception>
    internal static byte[] ReadFile(DaggerfallWorldInstall install, string name, long maximumBytes) =>
        TryReadFile(install, name, maximumBytes) ?? throw new FileNotFoundException(name + " is missing.");

    /// <summary>Reads the named file within its bound, or returns null when it is absent.</summary>
    /// <param name="install">The located install.</param>
    /// <param name="name">The basename under its data directory.</param>
    /// <param name="maximumBytes">The largest permitted source length.</param>
    /// <returns>The file bytes, or null when the file is absent.</returns>
    /// <exception cref="InvalidDataException">The file exceeds the source bound.</exception>
    internal static byte[]? TryReadFile(DaggerfallWorldInstall install, string name, long maximumBytes)
    {
        var path = install.FindFile(name);
        if (path is null) return null;
        using var stream = File.OpenRead(path);
        var length = stream.Length;
        if (length > maximumBytes)
            throw new InvalidDataException($"{name} exceeds the {maximumBytes}-byte source limit.");
        var bytes = new byte[checked((int)length)];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
