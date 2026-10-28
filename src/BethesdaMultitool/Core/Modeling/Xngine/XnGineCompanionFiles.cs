using System.Globalization;
using System.Security.Cryptography;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     The companion files one XnGine read loads (cut-1c plan section 5): each name is resolved once through the read
///     context's <see cref="ModelCompanionResolver" /> (blocking on it, as the NIF reader does), read once and kept for
///     the rest of the read, within one byte allowance for the whole read.
/// </summary>
/// <remarks>
///     <para>
///         Outcomes: exactly one occurrence is read; none is "not found"; several are "ambiguous" (never an arbitrary pick);
///         a resolver that refuses the name (Shared's default resolver throws <see cref="ArgumentException" /> for anything
///         but a basename, and the readers pass basenames) and an occurrence that cannot be opened are reported with their
///         message. A file that would take the read past <see cref="AllowanceBytes" /> is not read. Every failure is
///         remembered with its reason and whether the resolver answered the name at all (<see cref="Answers" />), so a name
///         is asked for once.
///     </para>
///     <para>
///         The allowance is the model workflow's 64 MiB companion allowance
///         (<see cref="ClassicModelCompanions.CompanionAllowanceBytes" />): the most one retail mesh loads is 2,502,121 bytes
///         (Redguard CATACOMB.ROB PIBLRMTP, 15 TEXTURE files plus WORLD.INI and its palette; slice-7 receipt
///         <c>measure_slice7_textures.json</c>). A BMT per-item cache may supply the same raw bytes to nested mesh reads,
///         after each read resolves the name and applies its own allowance. Other cache implementations retain the
///         original per-read behavior. No decoded texture or palette interpretation is shared here.
///     </para>
/// </remarks>
internal sealed class XnGineCompanionFiles
{
    private readonly Dictionary<string, bool> _answers = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationToken _cancellationToken;
    private readonly ModelReadContext _context;
    private readonly Dictionary<string, (XnGineCompanionFile? File, string? Reason, bool Answered)> _files =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ModelSourceItem _owner;

    /// <summary>Creates the store for one read.</summary>
    /// <param name="owner">The model occurrence whose companions are resolved.</param>
    /// <param name="context">The read context (its resolver).</param>
    /// <param name="allowanceBytes">The most bytes the read loads in all.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    public XnGineCompanionFiles(ModelSourceItem owner, ModelReadContext context, long allowanceBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(allowanceBytes);
        _owner = owner;
        _context = context;
        AllowanceBytes = allowanceBytes;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The most bytes the read loads in all.</summary>
    public long AllowanceBytes { get; }

    /// <summary>The bytes loaded so far.</summary>
    public long BytesRead { get; private set; }

    /// <summary>Every file loaded so far, in load order.</summary>
    public List<XnGineCompanionFile> Loaded { get; } = [];

    /// <summary>Resolves and reads a companion once (see the type remarks).</summary>
    /// <param name="name">The source-native basename.</param>
    /// <param name="reason">Why nothing was read, or null.</param>
    /// <returns>The file, or null with <paramref name="reason" />.</returns>
    public XnGineCompanionFile? TryRead(string name, out string? reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _cancellationToken.ThrowIfCancellationRequested();
        if (!_files.TryGetValue(name, out var known))
        {
            known = Load(name);
            _files[name] = known;
        }

        reason = known.Reason;
        return known.File;
    }

    /// <summary>
    ///     Whether the resolver answers a name with at least one occurrence, read or not: a name <see cref="TryRead" /> asked
    ///     for reports that resolution, any other is resolved now without reading anything, and a refused name is not
    ///     answered. The Battlespire texture lookup asks it of GAME.EXE's findfirst patterns (<c>BattlespireBsiLookup</c>), to
    ///     tell a pattern no entry matches from a source that serves no BSI.BSA directory. The answer is remembered.
    /// </summary>
    /// <param name="name">The source-native name or pattern.</param>
    public bool Answers(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _cancellationToken.ThrowIfCancellationRequested();
        if (_files.TryGetValue(name, out var known))
        {
            return known.Answered;
        }

        if (!_answers.TryGetValue(name, out var answered))
        {
            answered = Resolve(name, out _) is { Count: > 0 };
            _answers[name] = answered;
        }

        return answered;
    }

    /// <summary>The resolver's occurrences of a name, or null with the reason when the resolver refuses it.</summary>
    private IReadOnlyList<ModelSourceItem>? Resolve(string name, out string? refusal)
    {
        try
        {
            refusal = null;
            return _context.CompanionResolver(_owner, name, _cancellationToken).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException error)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"the companion resolver refused {name}: {error.Message}");
            return null;
        }
    }

    private (XnGineCompanionFile? File, string? Reason, bool Answered) Load(string name)
    {
        var culture = CultureInfo.InvariantCulture;
        if (Resolve(name, out var refusal) is not { } found)
        {
            return (null, refusal, false);
        }

        if (found.Count == 0)
        {
            return (null, string.Create(culture, $"{name} was not found"), false);
        }

        if (found.Count > 1)
        {
            var candidates = string.Join(", ", found.Take(4).Select(static f => f.Reference.Path));
            return (null, string.Create(culture, $"{name} is ambiguous: {found.Count} candidates ({candidates})"), true);
        }

        var item = found[0];
        var remaining = AllowanceBytes - BytesRead;
        if (item.Length > remaining)
        {
            return (null, string.Create(culture,
                $"{name} holds {item.Length} bytes, more than the {remaining} left of the read's {AllowanceBytes}-byte companion allowance"),
                true);
        }

        var cache = (_context.CacheScope as BethesdaModelReadCache)?.Classic;
        if (cache?.Find(item) is { } known && known.Bytes.LongLength <= remaining)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var reused = known with { RequestedName = name, Item = item };
            BytesRead += reused.Bytes.LongLength;
            Loaded.Add(reused);
            return (reused, null, true);
        }

        byte[] bytes;
        try
        {
            using var stream = item.OpenReadAsync(_cancellationToken).AsTask().GetAwaiter().GetResult();
            bytes = ReadBounded(stream, remaining);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or
                                          UnauthorizedAccessException or ArgumentException)
        {
            return (null, string.Create(culture, $"{name} could not be read: {error.Message}"), true);
        }

        if (bytes.LongLength > remaining)
        {
            return (null, string.Create(culture,
                $"{name} holds more than the {remaining} bytes left of the read's {AllowanceBytes}-byte companion allowance"),
                true);
        }

        BytesRead += bytes.LongLength;
        var file = new XnGineCompanionFile(name, item, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        cache?.Remember(file);
        Loaded.Add(file);
        return (file, null, true);
    }

    /// <summary>Reads at most <paramref name="limit" /> + 1 bytes, so an over-limit file is seen without reading it all.</summary>
    private byte[] ReadBounded(Stream stream, long limit)
    {
        // Classic sources return an ordinary private MemoryStream at offset zero. Its independent copy avoids a
        // scratch array, repeated MemoryStream growth and another final copy; custom/streaming sources keep the loop.
        if (stream.GetType() == typeof(MemoryStream) && stream.Position == 0 && stream.Length <= limit)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var bytes = ((MemoryStream)stream).ToArray();
            stream.Position = stream.Length;
            _cancellationToken.ThrowIfCancellationRequested();
            return bytes;
        }

        using var output = new MemoryStream();
        var buffer = new byte[64 * 1024];
        while (output.Length <= limit)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var want = (int)Math.Min(buffer.Length, limit - output.Length + 1);
            var count = stream.Read(buffer, 0, want);
            if (count == 0)
            {
                break;
            }

            output.Write(buffer, 0, count);
        }

        return output.ToArray();
    }
}
