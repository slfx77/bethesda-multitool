using BethesdaMultitool.Core.Formats.Bink2;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>A loose Bink 2 movie a command reads as it needs it: the largest has 812,881,948 bytes.</summary>
internal sealed class Bink2Input : IDisposable
{
    private readonly FileStream _stream;

    private Bink2Input(FileStream stream, Bink2File movie)
    {
        _stream = stream;
        Movie = movie;
    }

    /// <summary>The parsed movie; it reads from the file until this is disposed.</summary>
    internal Bink2File Movie { get; }

    /// <summary>True for bytes that start as a Bink 2 movie does, of any version.</summary>
    /// <param name="bytes">A whole file, or its start.</param>
    internal static bool HasSignature(ReadOnlySpan<byte> bytes) => bytes.StartsWith("KB2"u8);

    /// <summary>Opens a loose Bink 2 movie, or returns null for a missing file or another format.</summary>
    /// <param name="path">The file named on the command line.</param>
    /// <exception cref="InvalidDataException">The file starts as a Bink 2 movie but is not a whole one.</exception>
    /// <exception cref="NotSupportedException">The movie's version is not supported.</exception>
    internal static Bink2Input? TryOpen(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        FileStream? stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            Span<byte> head = stackalloc byte[4];
            var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            if (!HasSignature(head[..read]))
            {
                return null;
            }

            var input = new Bink2Input(stream, Bink2File.Parse(stream, Path.GetFileName(path)));
            stream = null;
            return input;
        }
        finally
        {
            stream?.Dispose();
        }
    }

    /// <summary>Closes the file.</summary>
    public void Dispose() => _stream.Dispose();
}
