namespace BethesdaMultitool.Core.Games.Sources;

/// <summary>The format a program file's first bytes name; None for anything else.</summary>
internal enum ExecutableFormat
{
    /// <summary>No program format: the file is something else, too short or unreadable.</summary>
    None,

    /// <summary>A DOS or Windows program: <c>MZ</c> (a PE starts with the DOS stub).</summary>
    Mz,

    /// <summary>An original Xbox program: <c>XBEH</c>.</summary>
    Xbe,

    /// <summary>An Xbox 360 program: <c>XEX2</c>.</summary>
    Xex,

    /// <summary>A PlayStation 3 program: <c>SCE\0</c> (the signed EBOOT.BIN).</summary>
    Ps3Self,

    /// <summary>An ELF image: <c>\x7FELF</c> (the PSP boot images of Oblivion PSP).</summary>
    Elf,

    /// <summary>A Symbian application: UID1 0x10000079, stored <c>79 00 00 10</c> (Shadowkey's 6r51.app).</summary>
    SymbianApp
}

/// <summary>Reads the program format of a file from its first bytes, never from its name.</summary>
internal static class ExecutableFormats
{
    /// <summary>The most bytes a format needs.</summary>
    private const int HeadLength = 4;

    /// <summary>MZ (DOS and PE), XBEH, XEX2, SCE\0, \x7FELF, or a Symbian UID1 of 0x10000079 (79 00 00 10).</summary>
    /// <param name="head">The file's first bytes (two are enough for MZ, four for the others).</param>
    /// <returns>The format, or <see cref="ExecutableFormat.None" />.</returns>
    internal static ExecutableFormat Classify(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 2 && head[0] == (byte)'M' && head[1] == (byte)'Z')
        {
            return ExecutableFormat.Mz;
        }

        if (head.Length < HeadLength)
        {
            return ExecutableFormat.None;
        }

        var first = head[..HeadLength];
        if (first.SequenceEqual("XBEH"u8))
        {
            return ExecutableFormat.Xbe;
        }

        if (first.SequenceEqual("XEX2"u8))
        {
            return ExecutableFormat.Xex;
        }

        if (first.SequenceEqual(Ps3SelfMagic))
        {
            return ExecutableFormat.Ps3Self;
        }

        if (first.SequenceEqual(ElfMagic))
        {
            return ExecutableFormat.Elf;
        }

        return first.SequenceEqual(SymbianAppUid1)
            ? ExecutableFormat.SymbianApp
            : ExecutableFormat.None;
    }

    /// <summary><c>SCE\0</c>, the PlayStation 3 signed program header.</summary>
    private static ReadOnlySpan<byte> Ps3SelfMagic => [0x53, 0x43, 0x45, 0x00];

    /// <summary><c>\x7FELF</c>.</summary>
    private static ReadOnlySpan<byte> ElfMagic => [0x7F, 0x45, 0x4C, 0x46];

    /// <summary>The Symbian application UID1 0x10000079, little-endian.</summary>
    private static ReadOnlySpan<byte> SymbianAppUid1 => [0x79, 0x00, 0x00, 0x10];

    /// <summary>
    ///     Reads up to 4 bytes; None on a missing or short file or on IOException, UnauthorizedAccessException,
    ///     NotSupportedException.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <returns>The format its first bytes name.</returns>
    internal static ExecutableFormat Detect(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return ExecutableFormat.None;
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> head = stackalloc byte[HeadLength];
            var read = stream.ReadAtLeast(head, HeadLength, throwOnEndOfStream: false);
            return Classify(head[..read]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return ExecutableFormat.None;
        }
    }
}
