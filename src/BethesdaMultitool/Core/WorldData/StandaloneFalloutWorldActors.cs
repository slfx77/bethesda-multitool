using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>Indexes uniquely owned Fallout NPC bases from the world's existing single-plugin scan.</summary>
internal static class StandaloneFalloutWorldActors
{
    internal static WorldActorCatalog? TryCreate(string path, EsmRecordScanResult scan, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var game = scan.Game;
        if (game is not (BethesdaGame.Fallout4 or BethesdaGame.Fallout76) || scan.PluginMasterCount != 0 || scan.IsTes3)
            return null;

        var file = new FileInfo(path);
        if (!file.Exists || scan.PluginFileName is { } name && !name.Equals(file.Name, StringComparison.OrdinalIgnoreCase))
            return null;

        var candidates = new Dictionary<uint, DetectedMainRecord?>();
        foreach (var record in scan.MainRecords)
        {
            token.ThrowIfCancellationRequested();
            if (record.FormId is 0 or > 0xFFFFFF || record.IsBigEndian || record.HeaderSize != 24 ||
                (record.Flags & 0x20) != 0 || !NpcAppearanceIndexBuilder.IsAppearanceRecord(record.RecordType, game))
                continue;
            if (!candidates.TryAdd(record.FormId, record))
                candidates[record.FormId] = null;
        }

        // A deleted record, a conflicting type or a clamped source slot also makes this identity ambiguous.
        // Look only for collisions with appearance records. A world can contain millions of unrelated REFRs.
        foreach (var record in scan.MainRecords)
        {
            token.ThrowIfCancellationRequested();
            if (record.FormId >> 24 == 0xFF) continue;
            var id = record.FormId & 0xFFFFFF;
            if (candidates.TryGetValue(id, out var candidate) && candidate is not null && !ReferenceEquals(record, candidate))
                candidates[id] = null;
        }

        var records = candidates.Values.OfType<DetectedMainRecord>().ToArray();
        var actors = records.Where(record => record.RecordType == "NPC_").ToArray();
        if (actors.Length == 0) return null;
        var actorNames = actors.ToDictionary(actor => actor.Offset, _ => (string?)null);
        foreach (var editorId in scan.EditorIds)
        {
            token.ThrowIfCancellationRequested();
            if (actorNames.ContainsKey(editorId.Offset))
                actorNames[editorId.Offset] = editorId.Name;
        }

        var versions = actors.Select(actor => new LoadOrderRecordVersion(file.Name, file.FullName, actor.FormId,
            actor.FormId, actor.RecordType, actorNames[actor.Offset], actor.Flags, actor.Offset));
        var length = file.Length;
        var lastWrite = file.LastWriteTimeUtc;
        return new WorldActorCatalog(versions, ct => OpenAppearance(file.FullName, length, lastWrite, game, records, ct));
    }

    // Both the GUI and profiler can release their original mappings before an actor is first requested.
    // Reopen only for this decode, using the same physical records; the resolver owns the decoded values.
    private static NpcAppearanceResolver OpenAppearance(string path, long length, DateTime lastWrite, BethesdaGame game,
        DetectedMainRecord[] records, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length != length || File.GetLastWriteTimeUtc(path) != lastWrite)
            throw new IOException($"The actor source changed. Reopen {Path.GetFileName(path)}.");
        using var mapping = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read,
            HandleInheritability.None, leaveOpen: true);
        using var view = mapping.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        var header = new byte[16];
        foreach (var record in records)
        {
            token.ThrowIfCancellationRequested();
            if (record.Offset < 0 || record.Offset > length - record.HeaderSize - record.DataSize ||
                view.ReadArray(record.Offset, header, 0, header.Length) != header.Length ||
                Encoding.ASCII.GetString(header, 0, 4) != record.RecordType ||
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)) != record.DataSize ||
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8)) != record.Flags ||
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12)) != record.FormId)
                throw new InvalidDataException($"The actor record at {record.Offset:X} no longer matches {Path.GetFileName(path)}.");
        }
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(view), length, records, false, game,
            cancellationToken: token, localizedStrings: LocalizedStringTables.TryLoad(path));
        resolver.DescribeSingleSource(path);
        return resolver;
    }
}
