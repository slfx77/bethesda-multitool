using System.Globalization;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>A SoundFont bank's identity, as a render's receipt and the status line name it.</summary>
/// <param name="Name">The bank's name.</param>
/// <param name="Sha256">The file's SHA-256, lower-case hex.</param>
/// <param name="Length">The file's length in bytes.</param>
/// <param name="Provenance">Where it came from.</param>
internal sealed record GeneralMidiBankIdentity(string Name, string Sha256, long Length, string Provenance);

/// <summary>
///     The SoundFont 2 bank General MIDI renders play (TestOutput/quiet-music-investigation-20261020/DESIGN.md section
///     3, S2; owner decision D3: C5-A): GeneralUser GS 2.0.3 BETA by S. Christian Collins (License v2.0), the bank of
///     the game captures C, D and H, committed with the author's <c>LICENSE.txt</c> and <c>README.md</c> at
///     <c>data/GeneralUser-GS/</c> (owner decision of 2026-10-22) and shipped as a separate file in each publish folder
///     that renders music, beside the executable: <c>GeneralUser-GS/GeneralUser-GS.sf2</c> with both documents, copied
///     there by the build and checked against <see cref="ShippedSha256" />. It is never downloaded and never embedded
///     in the executable, and no setting chooses another bank: a user's own bank is option C5-C, which was not chosen,
///     so the file beside the executable is the only source and a missing or different file is refused by name.
/// </summary>
internal sealed class GeneralMidiBank
{
    /// <summary>The folder beside the executable that holds the bank and its license and readme.</summary>
    public const string ShippedDirectoryName = "GeneralUser-GS";

    /// <summary>The bank's file name.</summary>
    public const string ShippedFileName = "GeneralUser-GS.sf2";

    /// <summary>The bank's name (its INFO INAM).</summary>
    public const string ShippedName = "GeneralUser GS 2.0.3 BETA";

    /// <summary>The bank's length in bytes.</summary>
    public const long ShippedLength = 32_319_396;

    /// <summary>The bank's SHA-256: the file the captures C, D and H played.</summary>
    public const string ShippedSha256 = "9575028c7a1f589f5770fccc8cff2734566af40cd26ed836944e9a5152688cfe";

    /// <summary>Where the shipped bank comes from, as a receipt states it.</summary>
    public const string ShippedProvenance =
        "shipped beside BethesdaMultitool as GeneralUser-GS/GeneralUser-GS.sf2 with its LICENSE.txt and README.md, checked against the pinned SHA-256 (the bank of the game captures C, D and H)";

    private readonly byte[] _bytes;

    private GeneralMidiBank(GeneralMidiBankIdentity identity, byte[] bytes)
    {
        Identity = identity;
        _bytes = bytes;
    }

    /// <summary>The bank's identity.</summary>
    public GeneralMidiBankIdentity Identity { get; }

    /// <summary>The shipped bank's path under <paramref name="baseDirectory" />.</summary>
    /// <param name="baseDirectory">The executable's folder.</param>
    /// <returns>The path.</returns>
    public static string ShippedPath(string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(baseDirectory);
        return Path.Combine(baseDirectory, ShippedDirectoryName, ShippedFileName);
    }

    /// <summary>Loads the bank that ships beside the executable (<see cref="AppContext.BaseDirectory" />).</summary>
    /// <returns>The bank.</returns>
    /// <exception cref="FileNotFoundException">The bank is not there.</exception>
    /// <exception cref="InvalidDataException">The file there is not the pinned bank.</exception>
    public static GeneralMidiBank LoadShipped()
    {
        return LoadShipped(AppContext.BaseDirectory);
    }

    /// <summary>Loads the shipped bank from <paramref name="baseDirectory" />, checked against its pinned length and SHA-256.</summary>
    /// <param name="baseDirectory">The executable's folder.</param>
    /// <returns>The bank.</returns>
    /// <exception cref="FileNotFoundException">The bank is not there.</exception>
    /// <exception cref="InvalidDataException">The file there is not the pinned bank.</exception>
    public static GeneralMidiBank LoadShipped(string baseDirectory)
    {
        return LoadPinned(ShippedPath(baseDirectory));
    }

    /// <summary>
    ///     Loads the bank at <paramref name="path" />, checked against the shipped bank's pinned length and SHA-256
    ///     (the file beside the executable, or the copy committed at <c>data/GeneralUser-GS/</c>).
    /// </summary>
    /// <param name="path">The bank file.</param>
    /// <returns>The bank.</returns>
    /// <exception cref="FileNotFoundException">The bank is not there.</exception>
    /// <exception cref="InvalidDataException">The file there is not the pinned bank.</exception>
    public static GeneralMidiBank LoadPinned(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(string.Create(CultureInfo.InvariantCulture,
                $"{ShippedName} was not found at {path}: General MIDI renders play the bank that ships beside BethesdaMultitool ({ShippedDirectoryName}/{ShippedFileName}, with its LICENSE.txt and README.md), and BethesdaMultitool never downloads one."),
                path);
        }

        var length = new FileInfo(path).Length;
        if (length != ShippedLength)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{path} holds {length:N0} bytes, not the {ShippedLength:N0} of {ShippedName}: General MIDI renders play only the pinned bank."));
        }

        var bytes = File.ReadAllBytes(path);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (!string.Equals(sha256, ShippedSha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{path} is not {ShippedName} (SHA-256 {sha256}, expected {ShippedSha256}): General MIDI renders play only the pinned bank."));
        }

        return new GeneralMidiBank(new GeneralMidiBankIdentity(ShippedName, sha256, bytes.Length, ShippedProvenance),
            bytes);
    }

    /// <summary>A bank from its bytes, with no pin: a test's synthetic bank.</summary>
    /// <param name="bytes">The SoundFont 2 file; the bank keeps the array.</param>
    /// <param name="name">Its name.</param>
    /// <param name="provenance">Where it came from.</param>
    /// <returns>The bank.</returns>
    public static GeneralMidiBank FromBytes(byte[] bytes, string name, string provenance)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(provenance);
        return new GeneralMidiBank(
            new GeneralMidiBankIdentity(name, Convert.ToHexStringLower(SHA256.HashData(bytes)), bytes.Length,
                provenance), bytes);
    }

    /// <summary>A read-only stream over the bank's bytes.</summary>
    /// <returns>The stream; the caller disposes it.</returns>
    public Stream OpenRead()
    {
        return new MemoryStream(_bytes, false);
    }
}
