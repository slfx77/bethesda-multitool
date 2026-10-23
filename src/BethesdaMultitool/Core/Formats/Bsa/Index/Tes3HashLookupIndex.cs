using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;

namespace BethesdaMultitool.Core.Formats.Bsa.Index;

/// <summary>
///     The path index of a nameless Morrowind Xbox archive (<see cref="BsaHeader.IsNameless" />), which stores no path
///     to look up: a key is first matched against the entries' listing names (<c>unknown_</c>, hash and payload
///     extension, <see cref="BsaFileRecord.FullPath" />), then read as the stored identity the listing used before the
///     payload extension was added (<c>unknown_</c> and exactly sixteen hex digits, which a caller may have kept), then
///     hashed with <see cref="Tes3BsaHash" /> and matched against the stored hashes, which is how the game finds a
///     file. So any path the game would find resolves, a name a listing derived
///     (<see cref="Naming.Tes3ArchiveNamer" />) included, without that listing being built.
///     <para>
///         The dictionary's keys, values and count are the listing names only; <see cref="ContainsKey" /> and
///         <see cref="TryGetValue" /> answer for every path that hashes to an entry. A hash two paths reach
///         (<c>meshes\snow.nif</c> and <c>meshes\xvaw.nif</c>) answers both with the one entry, as the game would.
///     </para>
/// </summary>
internal sealed class Tes3HashLookupIndex : IReadOnlyDictionary<string, BsaFileRecord>
{
    private const string StoredIdentityPrefix = "unknown_";
    private const int StoredIdentityDigits = 16;

    private readonly Dictionary<ulong, BsaFileRecord> _byHash;
    private readonly IReadOnlyDictionary<string, BsaFileRecord> _listed;

    /// <summary>Indexes <paramref name="records" /> by stored hash beside the listing-name index.</summary>
    internal Tes3HashLookupIndex(IReadOnlyDictionary<string, BsaFileRecord> listed, IEnumerable<BsaFileRecord> records)
    {
        _listed = listed;
        _byHash = new Dictionary<ulong, BsaFileRecord>();
        foreach (var record in records)
        {
            _byHash.TryAdd(record.NameHash, record);
        }
    }

    public BsaFileRecord this[string key] =>
        TryGetValue(key, out var record) ? record : throw new KeyNotFoundException($"No entry hashes as '{key}'.");

    public IEnumerable<string> Keys => _listed.Keys;

    public IEnumerable<BsaFileRecord> Values => _listed.Values;

    public int Count => _listed.Count;

    public bool ContainsKey(string key)
    {
        return TryGetValue(key, out _);
    }

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out BsaFileRecord value)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _listed.TryGetValue(key, out value)
               || (TryReadStoredIdentity(key) is { } stored && _byHash.TryGetValue(stored, out value))
               || _byHash.TryGetValue(Tes3BsaHash.Compute(key), out value);
    }

    public IEnumerator<KeyValuePair<string, BsaFileRecord>> GetEnumerator()
    {
        return _listed.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>
    ///     The hash an extension-less stored identity (<c>unknown_00020336BB500695</c>, either case) names, or null.
    /// </summary>
    private static ulong? TryReadStoredIdentity(string key)
    {
        return key.Length == StoredIdentityPrefix.Length + StoredIdentityDigits &&
               key.StartsWith(StoredIdentityPrefix, StringComparison.OrdinalIgnoreCase) &&
               ulong.TryParse(key.AsSpan(StoredIdentityPrefix.Length), NumberStyles.AllowHexSpecifier,
                   CultureInfo.InvariantCulture, out var hash)
            ? hash
            : null;
    }
}
