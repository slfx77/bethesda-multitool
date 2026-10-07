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
        _nif = (byte[])nifBytes.Clone();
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
}
