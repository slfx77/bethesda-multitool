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

/// <summary>Creatures from FALL.EXE's texture-archive mapping, named by the installed archive headers.</summary>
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

        return new ClassicActorList(Game, actors);
    }

    public static ClassicActorPictureSet Draw(string installRoot, string key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!TryGetArchive(key, out _))
            throw new ArgumentException("Expected a Daggerfall creature texture archive.", nameof(key));

        const string frameKey = "r0f0";
        const string frameName = "Record 0, frame 0";
        var caption = key + " · " + frameName;
        try
        {
            var install = DaggerfallWorldInstall.Locate(installRoot);
            var texture = ReadFile(install, key, DaggerfallSceneMemory.TextureFileBound);
            var palette = Palette.LoadDaggerfallCol(ReadFile(install, "ART_PAL.COL", Palette.ColFileLength))
                .WithTransparentIndex(0);
            var codec = new DaggerfallSceneTextureCodec(XnGineTextureCodec.Instance, token);
            var indices = codec.DecodeTextureRecordFrame0(texture, key, 0, BethesdaGame.Daggerfall, out var descriptor);
            var frame = new IndexedBitmap(descriptor.Width, descriptor.Height, indices).ToDecodedTexture(palette);
            token.ThrowIfCancellationRequested();
            return new ClassicActorPictureSet(
                [new ClassicActorFrame(frameKey, frameName, frame.Pixels, frame.Width, frame.Height, 0, null)],
                caption, "drawn");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                      or NotSupportedException or ArgumentException or IndexOutOfRangeException)
        {
            ClassicActorFrame[] missing = [new(frameKey, frameName, null, 0, 0, 0, ex.Message)];
            return new ClassicActorPictureSet(missing, caption + ". " + ex.Message,
                ClassicActorPictureSource.StatusOf(missing, [], []));
        }
    }

    private static bool TryGetArchive(string fileName, out int archive)
    {
        archive = 0;
        return fileName.Length == NamePrefix.Length + 3 && fileName.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase)
               && int.TryParse(fileName.AsSpan(NamePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out archive)
               && DaggerfallTextureDraws.CreatureArchiveNumbers.Contains(archive);
    }

    private static byte[] ReadFile(DaggerfallWorldInstall install, string name, long maximumBytes)
    {
        var path = install.FindFile(name) ?? throw new FileNotFoundException(name + " is missing.");
        using var stream = File.OpenRead(path);
        var length = stream.Length;
        if (length > maximumBytes)
            throw new InvalidDataException($"{name} exceeds the {maximumBytes}-byte source limit.");
        var bytes = new byte[checked((int)length)];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
