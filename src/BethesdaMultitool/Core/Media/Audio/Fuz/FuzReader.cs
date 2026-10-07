using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BethesdaMultitool.Core.Media.Audio.Fuz;

/// <summary>Reads Skyrim FUZ voice containers with bounded allocation and exact consumption.</summary>
/// <remarks>
///     <para>
///         Layout: the ASCII magic "FUZE", a little-endian version word, a little-endian LIP length L, L LIP bytes, then
///         a RIFF audio stream that runs to the end of the container. Every rule here was measured by an independent
///         byte scan of the retail Skyrim and Skyrim Special Edition voice archives (150,830 members, 2026-10-05): the
///         magic and version 1 on all of them, a RIFF header at exactly 12 + L on all of them, and a RIFF size that ends
///         exactly at the end of the member on all of them. The audio is never located by searching for "RIFF", so LIP
///         bytes that happen to contain that text cannot move the boundary.
///     </para>
///     <para>
///         Anything outside that profile fails explicitly: another magic, another version, a LIP length that overruns
///         the member, an audio stream that is not RIFF, or a RIFF size that leaves bytes over or runs short.
///     </para>
/// </remarks>
public static class FuzReader
{
    /// <summary>The fixed header length: magic, version and LIP length.</summary>
    public const int HeaderLength = 12;

    /// <summary>The only container version measured in the retail archives.</summary>
    public const uint SupportedVersion = 1;

    /// <summary>The accepted container size bound; the largest measured retail member is 136,665 bytes.</summary>
    public const int MaximumEncodedBytes = 16 * 1024 * 1024;

    /// <summary>The length of a RIFF header: "RIFF", the size word and the form type.</summary>
    private const int RiffHeaderLength = 12;

    /// <summary>Splits one complete container, copying both payloads.</summary>
    /// <param name="bytes">The complete FUZ bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The validated document.</returns>
    /// <exception cref="InvalidDataException">The bytes are truncated, mislabeled or do not tile exactly.</exception>
    /// <exception cref="NotSupportedException">The container is oversized or declares an unmeasured version.</exception>
    public static FuzDocument Read(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (bytes.Length > MaximumEncodedBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"FUZ input exceeds the {MaximumEncodedBytes}-byte limit."));
        }

        if (bytes.Length < HeaderLength)
        {
            throw new InvalidDataException("FUZ input is shorter than its 12-byte header.");
        }

        if (!bytes[..4].SequenceEqual("FUZE"u8))
        {
            throw new InvalidDataException("FUZ input does not start with the FUZE magic.");
        }

        var version = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        if (version != SupportedVersion)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"FUZ version {version} is not supported; every measured retail member is version {SupportedVersion}."));
        }

        var lipLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        if (lipLength > (uint)(bytes.Length - HeaderLength))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"FUZ declares {lipLength} LIP bytes but only {bytes.Length - HeaderLength} follow the header."));
        }

        var audioOffset = HeaderLength + (int)lipLength;
        var audio = bytes[audioOffset..];
        if (audio.Length < RiffHeaderLength || !audio[..4].SequenceEqual("RIFF"u8))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"FUZ audio at byte {audioOffset} (12 + the declared LIP length) does not open a RIFF stream."));
        }

        var riffSize = BinaryPrimitives.ReadUInt32LittleEndian(audio[4..]);
        if (riffSize + 8L != audio.Length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"FUZ audio declares a {riffSize + 8L}-byte RIFF stream but {audio.Length} bytes follow the LIP payload."));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var formType = Encoding.Latin1.GetString(audio.Slice(8, 4));
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        return new FuzDocument(version, bytes.Slice(HeaderLength, (int)lipLength).ToArray(), audio.ToArray(), formType,
            hash, bytes.Length);
    }

    /// <summary>Reads a size-bounded file, verifies its observed length, and releases the stream before splitting it.</summary>
    /// <param name="path">The FUZ file path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The validated document.</returns>
    /// <exception cref="NotSupportedException">The file exceeds <see cref="MaximumEncodedBytes" />.</exception>
    /// <exception cref="IOException">The file length changed while it was read.</exception>
    public static async Task<FuzDocument> ReadFileAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length > MaximumEncodedBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"FUZ file exceeds the {MaximumEncodedBytes}-byte limit."));
        }

        var bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        var extra = new byte[1];
        if (await stream.ReadAsync(extra, cancellationToken).ConfigureAwait(false) != 0)
        {
            throw new IOException("FUZ file length changed while being read.");
        }

        return Read(bytes, cancellationToken);
    }
}
