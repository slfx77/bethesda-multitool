using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Stfs;

/// <summary>
///     Reads Savegame.dat out of an STFS package by the package's own checksums. The volume descriptor holds the SHA-1
///     of the top hash table, the top table that of every level 0 table, and a level 0 table that of up to 170 data
///     blocks, each with the number of the block that follows. A block is used only where a table names its SHA-1,
///     wherever in the file it lies. So a package whose pieces were copied back in the wrong order, as disk recovery
///     tools do, is put together again, and what the file lacks stays a gap instead of being filled with other data.
/// </summary>
internal readonly ref struct StfsChecksumReader
{
    private const int BlockSize = 0x1000;
    private const int BlocksPerTable = 170;
    private const int EntrySize = 24; // SHA-1, status, next block (24-bit big-endian)
    private const int NextBlockOffset = 21;
    private const int NoNextBlock = 0xFFFFFF;
    private const int TopTableHashOffset = 0x381; // volume descriptor (0x379) + 8

    private readonly ReadOnlySpan<byte> _data;
    private readonly StfsHeaderInfo _header;
    private readonly Dictionary<StfsBlockHash, int> _blocks; // checksum to file offset
    private readonly int[] _tables; // file offset of the level 0 table of each 170 blocks, or -1

    private StfsChecksumReader(ReadOnlySpan<byte> data, StfsHeaderInfo header, List<string> diagnostics)
    {
        _data = data;
        _header = header;
        _blocks = new Dictionary<StfsBlockHash, int>(data.Length / BlockSize);
        for (var offset = 0; offset + BlockSize <= data.Length; offset += BlockSize)
        {
            _blocks.TryAdd(StfsBlockHash.Of(data.Slice(offset, BlockSize)), offset);
        }

        _tables = new int[(header.TotalAllocatedBlocks + BlocksPerTable - 1) / BlocksPerTable];
        Array.Fill(_tables, -1);
        if (_blocks.TryGetValue(StfsBlockHash.Read(data[TopTableHashOffset..]), out var top))
        {
            for (var group = 0; group < _tables.Length; group++)
            {
                _tables[group] = _tables.Length == 1 ? top : Named(top, group);
            }
        }
        else
        {
            diagnostics.Add("The top hash table is missing; looking for the table that names the file table");
            RecognizeHomeTable();
        }

        diagnostics.Add($"Hash tables: {_tables.Count(static table => table >= 0)} of {_tables.Length} in the file");
    }

    /// <summary>
    ///     Reads the saved game, or gives null when no table names the file table, so the checksums say nothing.
    /// </summary>
    internal static StfsExtractionResult? TryRead(ReadOnlySpan<byte> data, StfsHeaderInfo header,
        List<string> diagnostics)
    {
        // A package with a third table level starts at 118 MB; no save is near that.
        if (header.TotalAllocatedBlocks is <= 0 or > BlocksPerTable * BlocksPerTable)
        {
            return null;
        }

        var reader = new StfsChecksumReader(data, header, diagnostics);
        return reader.FindSavegame(reader.Locate(header.FileTableBlockNumber)) is { } entry
            ? reader.Extract(entry, diagnostics)
            : null;
    }

    private StfsExtractionResult Extract(StfsFileEntry entry, List<string> diagnostics)
    {
        var payload = new byte[entry.FileSize];
        var gaps = new List<SaveGap>();
        var (block, first, moved) = (entry.StartBlock, -1, false);
        for (var position = 0; position < payload.Length; position += BlockSize)
        {
            var length = Math.Min(BlockSize, payload.Length - position);
            var offset = Locate(block);
            if (offset >= 0)
            {
                var place = StfsContainer.DataBlockToRawOffset(block);
                var inPlace = place + BlockSize <= _data.Length &&
                              _data.Slice(place, BlockSize).SequenceEqual(_data.Slice(offset, BlockSize));
                moved |= !inPlace;
                _data.Slice(offset, length).CopyTo(payload.AsSpan(position));
                if (position == 0)
                {
                    first = inPlace ? place : offset;
                }
            }
            else if (gaps.Count > 0 && gaps[^1].Offset + gaps[^1].Length == position)
            {
                gaps[^1] = gaps[^1] with { Length = gaps[^1].Length + length };
            }
            else
            {
                gaps.Add(new SaveGap(position, length));
            }

            block = entry.IsConsecutive ? block + 1 : Next(block);
        }

        var missing = gaps.Sum(static gap => gap.Length);
        diagnostics.Add($"Checksums confirmed {payload.Length - missing:N0} of {payload.Length:N0} bytes of " +
                        $"{entry.Filename}{(moved ? "; blocks were out of place and are put back" : "")}");
        if (first < 0)
        {
            return StfsExtractionResult.Fail("This save is damaged: the file does not hold its first block.",
                diagnostics, _header);
        }

        if (!payload.AsSpan().StartsWith("FO3SAVEGAME"u8))
        {
            return StfsExtractionResult.Fail("The package holds no Fallout 3 or New Vegas save.", diagnostics, _header);
        }

        return new StfsExtractionResult(payload, _header, entry, diagnostics,
            moved || missing > 0 ? StfsExtractionMethod.Checksums : StfsExtractionMethod.Standard)
        {
            Gaps = gaps,
            PayloadOffset = first
        };
    }

    /// <summary>Finds Savegame.dat in the file table block at a file offset (-1: the block is missing).</summary>
    private StfsFileEntry? FindSavegame(int fileTable)
    {
        for (var offset = fileTable; offset >= 0 && offset < fileTable + BlockSize; offset += StfsContainer.FileEntrySize)
        {
            if (StfsContainer.TryParseFileEntry(_data, offset) is { } entry &&
                entry.Filename.Equals("Savegame.dat", StringComparison.OrdinalIgnoreCase) &&
                entry.FileSize <= _header.TotalAllocatedBlocks * BlockSize)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>The file offset of the block that a data block's table entry names, or -1.</summary>
    private int Locate(int block)
    {
        return block >= 0 && block < _header.TotalAllocatedBlocks &&
               _tables[block / BlocksPerTable] is >= 0 and var table
            ? Named(table, block % BlocksPerTable)
            : -1;
    }

    private int Named(int table, int index)
    {
        return _blocks.GetValueOrDefault(StfsBlockHash.Read(_data[(table + index * EntrySize)..]), -1);
    }

    /// <summary>The block that follows in a file that is not stored in order, or -1.</summary>
    private int Next(int block)
    {
        if (block < 0 || block >= _header.TotalAllocatedBlocks ||
            _tables[block / BlocksPerTable] is not (>= 0 and var table))
        {
            return -1;
        }

        var offset = table + block % BlocksPerTable * EntrySize + NextBlockOffset;
        var next = (_data[offset] << 16) | (_data[offset + 1] << 8) | _data[offset + 2];
        return next == NoNextBlock ? -1 : next;
    }

    /// <summary>
    ///     Without the top table, the level 0 table of the file table still shows itself: it holds the checksum of a
    ///     block that lists Savegame.dat. The file may also hold pieces of another save, so that save must fill the
    ///     block count in this header, and two such tables rule each other out. The tables of later blocks have no
    ///     such tie to the header and stay missing.
    /// </summary>
    private void RecognizeHomeTable()
    {
        var home = _header.FileTableBlockNumber / BlocksPerTable;
        if (home >= _tables.Length)
        {
            return;
        }

        var found = -1;
        foreach (var table in _blocks.Values)
        {
            if (FillsPackage(table))
            {
                if (found >= 0)
                {
                    return;
                }

                found = table;
            }
        }

        _tables[home] = found;
    }

    /// <summary>Whether the table leads to a saved game that takes up the package; saves leave one block over.</summary>
    private bool FillsPackage(int table)
    {
        if (FindSavegame(Named(table, _header.FileTableBlockNumber % BlocksPerTable)) is not { } entry)
        {
            return false;
        }

        var blocks = (entry.FileSize + BlockSize - 1) / BlockSize + _header.FileTableBlockCount;
        return _header.TotalAllocatedBlocks - blocks is 0 or 1;
    }
}
