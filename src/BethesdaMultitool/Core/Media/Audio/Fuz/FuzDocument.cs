namespace BethesdaMultitool.Core.Media.Audio.Fuz;

/// <summary>One Skyrim FUZ voice container split into its LIP payload and its RIFF audio stream.</summary>
/// <remarks>
///     <para>
///         The container is a 12-byte header ("FUZE", a version word, the LIP length), the LIP bytes, then the audio
///         stream to the end of the file. Neither payload is decoded here: the bounded LIP decoder separately admits
///         the verified original Skyrim profile, and the audio is kept as the exact RIFF stream for a separate
///         playback adapter. A decoded grid does not establish Skyrim actor/morph binding or audio alignment.
///     </para>
///     <para>
///         Both payloads are copies of the source bytes, so the document never aliases a caller's buffer.
///     </para>
/// </remarks>
public sealed class FuzDocument
{
    private readonly byte[] _lip;
    private readonly byte[] _audio;

    /// <summary>Takes ownership of the reader's validated payload copies.</summary>
    internal FuzDocument(uint version, byte[] lip, byte[] audio, string audioFormType, string sourceHash,
        int encodedSize)
    {
        Version = version;
        _lip = lip;
        _audio = audio;
        AudioFormType = audioFormType;
        SourceHash = sourceHash;
        EncodedSize = encodedSize;
    }

    /// <summary>The container version word; 1 is the only value the reader accepts.</summary>
    public uint Version { get; }

    /// <summary>The byte offset of the LIP payload, immediately after the 12-byte header.</summary>
    public int LipOffset => FuzReader.HeaderLength;

    /// <summary>The LIP payload length the header declares; zero when the line carries no lip data.</summary>
    public int LipLength => _lip.Length;

    /// <summary>Whether the container carries any LIP bytes.</summary>
    public bool HasLip => _lip.Length > 0;

    /// <summary>The exact LIP payload bytes, undecoded.</summary>
    public ReadOnlyMemory<byte> Lip => _lip;

    /// <summary>The byte offset of the audio stream: the header plus the declared LIP length.</summary>
    public int AudioOffset => FuzReader.HeaderLength + _lip.Length;

    /// <summary>The audio stream length, from <see cref="AudioOffset" /> to the end of the container.</summary>
    public int AudioLength => _audio.Length;

    /// <summary>The exact audio stream bytes: a complete RIFF stream whose declared size ends at the container's end.</summary>
    public ReadOnlyMemory<byte> Audio => _audio;

    /// <summary>The RIFF form type of the audio stream, four Latin-1 characters (XWMA on every measured retail member).</summary>
    public string AudioFormType { get; }

    /// <summary>Uppercase SHA-256 of the complete container bytes.</summary>
    public string SourceHash { get; }

    /// <summary>The complete container length in bytes.</summary>
    public int EncodedSize { get; }
}
