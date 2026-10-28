using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BethesdaMultitool.Core.Media.Audio.Lip;

/// <summary>An immutable, explicitly selected FNV PC head-target settings snapshot, or the witnessed engine defaults.</summary>
/// <remarks>
///     Scatter 004D5570 multiplies modifier indices 14/15/16 by the Pitch/Roll/Yaw INI objects at
///     011C6528/011C6534/011C651C before queue interpolation. This reader accepts one complete, unambiguous
///     Audio section; it does not infer installation precedence, fill missing keys, or change a game INI.
///     The retained independent 3/5/7 witness distinguishes the axis mapping from the equal 2.0 defaults.
/// </remarks>
internal sealed class FnvSpeechHeadSettings
{
    /// <summary>A bounded settings input; game payloads cannot be mistaken for an unbounded text source.</summary>
    internal const int MaximumBytes = 1024 * 1024;

    /// <summary>The source of values is explicit even when a selected file also happens to contain 2/2/2.</summary>
    internal const string SelectedIniProfileId = "fnv-pc-1.4-witnessed-head-selected-ini";

    /// <summary>The witnessed defaults, independent of any selected installation.</summary>
    internal static FnvSpeechHeadSettings Defaults { get; } = new(2f, 2f, 2f, null, null);

    /// <summary>Takes ownership of finite values and the same-read input identity; only defaults or parsing construct instances.</summary>
    private FnvSpeechHeadSettings(float pitch, float roll, float yaw, string? sourcePath, string? sourceSha256)
    {
        Pitch = pitch;
        Roll = roll;
        Yaw = yaw;
        SourcePath = sourcePath;
        SourceSha256 = sourceSha256;
    }

    /// <summary>Multiplier for channel 30, modifier 14, before interpolation.</summary>
    internal float Pitch { get; }

    /// <summary>Multiplier for channel 31, modifier 15, before interpolation.</summary>
    internal float Roll { get; }

    /// <summary>Multiplier for channel 32, modifier 16, before interpolation.</summary>
    internal float Yaw { get; }

    /// <summary>The explicit input's absolute path; null denotes engine defaults, not an inferred file.</summary>
    internal string? SourcePath { get; }

    /// <summary>SHA-256 of the exact bytes parsed, including encoding and comments; null denotes engine defaults.</summary>
    internal string? SourceSha256 { get; }

    /// <summary>The arithmetic/source policy; effective values and file identity are retained separately.</summary>
    internal string ProfileId => SourcePath is null ? FnvPcSpeechHeadMotion.ProfileId : SelectedIniProfileId;

    /// <summary>Reads one bounded original input once; later playback does not reopen or observe mutations of the file.</summary>
    /// <param name="path">The explicitly selected INI path, without automatic game-directory discovery.</param>
    /// <param name="cancellationToken">Cancels reading and parsing before a snapshot is returned.</param>
    /// <returns>Finite explicit settings and provenance from the same read.</returns>
    /// <exception cref="IOException">The input cannot be read consistently.</exception>
    /// <exception cref="NotSupportedException">The input exceeds the text limit.</exception>
    /// <exception cref="InvalidDataException">The selected settings are incomplete, ambiguous or malformed.</exception>
    internal static async Task<FnvSpeechHeadSettings> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length > MaximumBytes)
        {
            throw new NotSupportedException("The selected head-settings INI exceeds the 1 MiB read limit.");
        }
        var bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes.AsMemory(), cancellationToken).ConfigureAwait(false);
        if (await stream.ReadAsync(new byte[1], cancellationToken).ConfigureAwait(false) != 0)
        {
            throw new IOException("The selected head-settings INI changed length while it was read.");
        }
        return Parse(bytes, fullPath, cancellationToken);
    }

    /// <summary>Parses the supported explicit subset and hashes those exact bytes; unrelated settings are never applied.</summary>
    /// <param name="bytes">A complete input, borrowed only for the duration of this call.</param>
    /// <param name="sourcePath">The selected input's path, recorded as an absolute locator.</param>
    /// <param name="cancellationToken">Cancels before publishing values or provenance.</param>
    /// <returns>An immutable settings snapshot with no borrowed input buffer.</returns>
    /// <exception cref="InvalidDataException">The selected settings are missing, duplicated, nonfinite or malformed.</exception>
    /// <exception cref="NotSupportedException">The input exceeds the bounded reader's limit.</exception>
    internal static FnvSpeechHeadSettings Parse(ReadOnlySpan<byte> bytes, string sourcePath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        if (bytes.Length > MaximumBytes)
        {
            throw new NotSupportedException("The selected head-settings INI exceeds the 1 MiB read limit.");
        }
        var text = Decode(bytes);
        if (text.Contains('\0'))
        {
            throw new InvalidDataException("The selected head-settings INI contains unsupported NUL text.");
        }
        float? pitch = null, roll = null, yaw = null;
        var inAudio = false;
        var seenAudio = false;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            cancellationToken.ThrowIfCancellationRequested();
            line = line.Trim();
            if (line.Length == 0 || line[0] is ';' or '#') continue;
            if (line[0] == '[')
            {
                if (line[^1] != ']') throw new InvalidDataException("The selected INI has a malformed section header.");
                inAudio = line[1..^1].Trim().Equals("Audio", StringComparison.OrdinalIgnoreCase);
                if (inAudio && seenAudio)
                    throw new InvalidDataException("The selected INI has ambiguous repeated Audio sections.");
                seenAudio |= inAudio;
                continue;
            }
            if (!inAudio) continue;
            var separator = line.IndexOf('=');
            if (separator < 1) throw new InvalidDataException("The selected Audio section has a malformed setting.");
            var name = line[..separator].Trim();
            var raw = line[(separator + 1)..].Trim();
            if (name.Equals("fDialogueHeadPitchExaggeration", StringComparison.OrdinalIgnoreCase))
                ReadValue(raw, ref pitch, name);
            else if (name.Equals("fDialogueHeadRollExaggeration", StringComparison.OrdinalIgnoreCase))
                ReadValue(raw, ref roll, name);
            else if (name.Equals("fDialogueHeadYawExaggeration", StringComparison.OrdinalIgnoreCase))
                ReadValue(raw, ref yaw, name);
        }
        if (pitch is null || roll is null || yaw is null)
            throw new InvalidDataException("The selected INI must explicitly provide each of the three Audio head-exaggeration settings exactly once.");
        cancellationToken.ThrowIfCancellationRequested();
        return new FnvSpeechHeadSettings(pitch.Value, roll.Value, yaw.Value, Path.GetFullPath(sourcePath),
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    /// <summary>Accepts finite signed Float32 values without clamping or assuming duplicate-key precedence.</summary>
    private static void ReadValue(string text, ref float? destination, string name)
    {
        if (destination.HasValue) throw new InvalidDataException("The selected INI repeats " + name + ".");
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !float.IsFinite(value))
            throw new InvalidDataException("The selected INI requires a finite invariant Float32 value for " + name + ".");
        destination = value;
    }

    /// <summary>Accepts BOM-labelled Unicode and the original single-byte INI format; setting names/numbers are ASCII.</summary>
    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            if (bytes.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) return new UTF8Encoding(false, true).GetString(bytes[3..]);
            if (bytes.StartsWith(new byte[] { 0xFF, 0xFE })) return new UnicodeEncoding(false, false, true).GetString(bytes[2..]);
            if (bytes.StartsWith(new byte[] { 0xFE, 0xFF })) return new UnicodeEncoding(true, false, true).GetString(bytes[2..]);
            return Encoding.Latin1.GetString(bytes);
        }
        catch (DecoderFallbackException failure)
        {
            throw new InvalidDataException("The selected INI has malformed BOM-labelled text.", failure);
        }
    }
}
