namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>Whether an Oblivion PSP install's boot file was read, and if not, why.</summary>
internal enum OblivionPspBootFileState
{
    /// <summary>The boot file's bytes were read.</summary>
    Read,

    /// <summary>The pack was opened by itself (a loose <c>GR.ARC</c>): there is no install around it to ask.</summary>
    NoInstall,

    /// <summary>The install holds neither <c>PSP_GAME/SYSDIR/EBOOT.BIN</c> nor <c>PSP_GAME/SYSDIR/BOOT.BIN</c>.</summary>
    Absent,

    /// <summary>The boot file is larger than the reader's bound; nothing was read.</summary>
    TooLarge
}

/// <summary>
///     The install's boot file as bytes, or why it was not read. Its bytes are data: they are searched for runs of name
///     characters only; nothing decodes them, no instruction is decoded and no structure of the file is followed.
/// </summary>
/// <param name="State">Whether the file was read.</param>
/// <param name="Name">The file's name (<c>EBOOT.BIN</c> or <c>BOOT.BIN</c>) when one was found, else null.</param>
/// <param name="Length">The file's length in bytes when one was found (read or too large), else 0.</param>
/// <param name="Bytes">The file's bytes when <paramref name="State" /> is Read, else null.</param>
internal sealed record OblivionPspBootFile(OblivionPspBootFileState State, string? Name, long Length, byte[]? Bytes);
