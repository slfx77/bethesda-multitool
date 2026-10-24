using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>The explicit inputs for one rig part: the source NIF and TRI bytes, where they came from, and optional choices.</summary>
/// <remarks>
///     Both byte arrays are copied, so the hashes the rig reports are of exactly the bytes it bound. Locators are the
///     caller's own source names (an archive and member, or a file path); the rig never infers a source from a name.
/// </remarks>
public sealed class ActorSpeechPartSource
{
    private readonly byte[] _nif;
    private readonly byte[] _tri;

    /// <summary>Copies one part's sources.</summary>
    /// <param name="kind">The face part.</param>
    /// <param name="nifBytes">The complete source NIF.</param>
    /// <param name="nifLocator">Where the NIF came from, for reports.</param>
    /// <param name="triBytes">The complete source TRI.</param>
    /// <param name="triLocator">Where the TRI came from, for reports.</param>
    /// <param name="geometryBlockIndex">
    ///     An explicitly selected geometry-data block, or null to accept only the unique block whose indexed topology
    ///     matches the TRI.
    /// </param>
    /// <param name="shape">The actor's FaceGen shape for this part, or null for the TRI's unshaped coordinates.</param>
    /// <exception cref="ArgumentNullException">A byte array is null.</exception>
    /// <exception cref="ArgumentException">A locator is blank or the kind is undefined.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The explicit block index is negative.</exception>
    public ActorSpeechPartSource(ActorSpeechPartKind kind, byte[] nifBytes, string nifLocator, byte[] triBytes,
        string triLocator, int? geometryBlockIndex = null, ActorSpeechShape? shape = null)
        : this(kind, nifBytes, nifLocator, triBytes, triLocator, geometryBlockIndex, shape, copyNif: true)
    {
    }

    private ActorSpeechPartSource(ActorSpeechPartKind kind, byte[] nifBytes, string nifLocator, byte[] triBytes,
        string triLocator, int? geometryBlockIndex, ActorSpeechShape? shape, bool copyNif)
    {
        ArgumentNullException.ThrowIfNull(nifBytes);
        ArgumentNullException.ThrowIfNull(triBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(nifLocator);
        ArgumentException.ThrowIfNullOrWhiteSpace(triLocator);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentException("The part kind is not defined.", nameof(kind));
        }

        if (geometryBlockIndex is { } index)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(geometryBlockIndex));
        }

        Kind = kind;
        _nif = copyNif ? (byte[])nifBytes.Clone() : nifBytes;
        NifLocator = nifLocator;
        _tri = (byte[])triBytes.Clone();
        TriLocator = triLocator;
        GeometryBlockIndex = geometryBlockIndex;
        Shape = shape;
    }

    /// <summary>The face part.</summary>
    public ActorSpeechPartKind Kind { get; }

    /// <summary>The copied NIF bytes.</summary>
    public ReadOnlyMemory<byte> NifBytes => _nif;

    /// <summary>Where the NIF came from.</summary>
    public string NifLocator { get; }

    /// <summary>The copied TRI bytes.</summary>
    public ReadOnlyMemory<byte> TriBytes => _tri;

    /// <summary>Where the TRI came from.</summary>
    public string TriLocator { get; }

    /// <summary>The explicitly selected geometry-data block, or null for the unique topology match.</summary>
    public int? GeometryBlockIndex { get; }

    /// <summary>The actor's FaceGen shape for this part, or null.</summary>
    public ActorSpeechShape? Shape { get; }

    /// <summary>The owned NIF array, for the binding adapter that requires a byte array.</summary>
    internal byte[] NifArray => _nif;

    /// <summary>The selected physical HDPT owner and unmodified EDID/morph references.</summary>
    internal NpcHeadPartSource? HeadPart { get; init; }

    /// <summary>The exact authored-name child whose geometry-data block this source retains.</summary>
    internal int? ShapeBlockIndex { get; init; }

    /// <summary>Takes the loader's one exclusively owned baked NIF; every carrier borrows that immutable array.
    /// The independently read TRI is still copied before publication.</summary>
    internal static ActorSpeechPartSource CreateAuthoredBaked(ActorSpeechPartKind kind, byte[] ownedBakedNif,
        string nifLocator, byte[] tri, string triLocator, NpcHeadPartSource headPart, int shape, int data) =>
        new(kind, ownedBakedNif, nifLocator, tri, triLocator, data, null, copyNif: false)
        { HeadPart = headPart, ShapeBlockIndex = shape };

    /// <summary>Matches the original TESV EDID child lookup, then proves explicit shape-to-data ownership.</summary>
    internal static (int Shape, int Data)? FindBakedGeometry(byte[] nifBytes, string? editorId,
        CancellationToken cancellationToken = default, NifInfo? parsedNif = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(editorId) || editorId.Any(character => character is < ' ' or > '~'))
        {
            throw new NotSupportedException("An original Skyrim expression HDPT requires an unmodified printable ASCII EDID.");
        }
        var nif = parsedNif ?? NifParser.Parse(nifBytes);
        if (nif is null || nif.IsBigEndian || nif.BinaryVersion != 0x14020007 || nif.UserVersion != 12 || nif.BsVersion != 83)
        {
            throw new NotSupportedException("Authored expression children require the original Skyrim LE NIF profile.");
        }
        var children = new Dictionary<int, List<int>>();
        var geometry = new Dictionary<int, int>();
        NifSceneGraphWalker.ClassifyBlocks(nifBytes, nif, children, geometry, preserveDismemberPartitions: true);
        if (nif.Blocks.Count == 0) throw new NotSupportedException("The baked actor has no original geometry root.");
        var footerOffset = nif.Blocks.Max(block => checked(block.DataOffset + block.Size));
        var roots = NifFooterReader.Read(nifBytes, false, footerOffset, nif.Blocks.Count).Roots;
        if (roots.Count != 1) throw new NotSupportedException("The baked actor has no unique original scene root.");
        var reachable = new HashSet<int>();
        var pending = new Stack<int>();
        pending.Push(roots[0]);
        while (pending.TryPop(out var index))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ((uint)index >= (uint)nif.Blocks.Count) throw new InvalidDataException("The baked child graph has an invalid block reference.");
            if (!reachable.Add(index)) continue;
            if (children.TryGetValue(index, out var descendants))
                foreach (var child in descendants) pending.Push(child);
        }
        var matches = reachable.Where(index => (children.ContainsKey(index) || geometry.ContainsKey(index)) &&
            string.Equals(NifBlockParsers.ReadBlockName(nifBytes, nif.Blocks[index], nif), editorId,
                StringComparison.Ordinal)).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        if (matches.Length == 0) return null;
        if (matches.Length != 1 || !geometry.TryGetValue(matches[0], out var data))
        {
            throw new NotSupportedException("The authored HDPT EDID has no unique geometry child in the selected baked NIF.");
        }
        return (matches[0], data);
    }
}
