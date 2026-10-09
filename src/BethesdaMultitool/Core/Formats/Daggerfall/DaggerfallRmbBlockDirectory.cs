using BethesdaMultitool.Core.Formats.Xngine.Bsa;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     BLOCKS.BSA's directory as FALL.EXE searches it for an exterior block: <c>bsa_find(BLOCKS, name, 8)</c> compares the
///     first <see cref="DaggerfallRmbBlockName.SignificantCharacters" /> characters of the requested name and of each entry
///     name, folding only A to Z to lower case on both sides, stopping at a NUL, and takes the FIRST match in directory
///     order (RE-30, read at 0x1E774..0x1E799, 0x12FCE..0x1311A and strnicmp 0xA0E82; the verifier ran the shipped
///     <c>bsa_find</c> over the real directory and got the same index as this rule on 45,425 of 45,425 retail slots).
/// </summary>
/// <remarks>
///     An entry whose name is shorter than eight characters never matches an eight-character request (the NUL ends it
///     first). The only eight-character collisions in retail BLOCKS.BSA are its 187 RDB and RDI pairs, which no exterior
///     name reaches, so on retail the eight-character lookup and a full-name lookup agree on every slot (measured by both
///     the investigator and the verifier); the full entry name found here is what a reader then asks the classic companions
///     for. Only the directory is read (<see cref="XnGineBsaParser.Parse" />), never a payload.
/// </remarks>
internal sealed class DaggerfallRmbBlockDirectory
{
    private readonly Dictionary<string, string> _firstByKey = new(StringComparer.Ordinal);
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Indexes a directory's entry names, in directory order.</summary>
    /// <param name="entryNames">The entry names as the directory lists them.</param>
    public DaggerfallRmbBlockDirectory(IEnumerable<string> entryNames)
    {
        ArgumentNullException.ThrowIfNull(entryNames);
        var count = 0;
        foreach (var name in entryNames)
        {
            if (name is null)
            {
                throw new ArgumentNullException(nameof(entryNames), "BLOCKS.BSA listed a null entry name.");
            }

            count++;
            _names.Add(name);
            if (name.Length >= DaggerfallRmbBlockName.SignificantCharacters)
            {
                _firstByKey.TryAdd(Key(name), name);
            }
        }

        Count = count;
    }

    /// <summary>The number of directory entries indexed.</summary>
    public int Count { get; }

    /// <summary>Reads BLOCKS.BSA's directory (no payload is read).</summary>
    /// <param name="blocksPath">The archive's path.</param>
    /// <returns>The directory.</returns>
    /// <exception cref="InvalidDataException">The file is not an XnGine BSA.</exception>
    /// <exception cref="IOException">The file does not read.</exception>
    public static DaggerfallRmbBlockDirectory Open(string blocksPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blocksPath);
        return new DaggerfallRmbBlockDirectory(XnGineBsaParser.Parse(blocksPath).Entries.Select(static entry => entry.Name));
    }

    /// <summary>The entry the game's lookup finds for a block name (see the type remarks), or null on a miss.</summary>
    /// <param name="name">The requested name; only its first eight characters count.</param>
    /// <returns>The entry's full name as the directory lists it, or null.</returns>
    public string? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Length >= DaggerfallRmbBlockName.SignificantCharacters &&
               _firstByKey.TryGetValue(Key(name), out var entry)
            ? entry
            : null;
    }

    /// <summary>Whether the directory lists an entry of exactly this name (case-insensitive).</summary>
    /// <param name="name">The entry name.</param>
    /// <returns>True when listed.</returns>
    public bool Contains(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _names.Contains(name);
    }

    /// <summary>The first eight characters with only A to Z folded, as the game's strnicmp folds them.</summary>
    private static string Key(string name)
    {
        return string.Create(DaggerfallRmbBlockName.SignificantCharacters, name, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                var c = source[i];
                span[i] = c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;
            }
        });
    }
}
