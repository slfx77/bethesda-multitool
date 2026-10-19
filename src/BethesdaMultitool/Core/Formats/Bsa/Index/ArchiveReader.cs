using BethesdaMultitool.Core.Formats.Archives;

namespace BethesdaMultitool.Core.Formats.Bsa.Index;

/// <summary>Selects an archive backend by content and returns an owned read handle.</summary>
public static class ArchiveReader
{
    /// <summary>The immutable dispatch capability passed explicitly to format readers.</summary>
    public static IArchiveOpener Opener { get; } = new ContentArchiveOpener();

    /// <summary>Opens a host file using the ordered archive probes.</summary>
    public static ArchiveHandle Open(string path)
    {
        return new ArchiveHandle(ArchiveProbe.Open(path));
    }

    /// <summary>Opens memory when a supported archive family claims its complete contents.</summary>
    internal static ArchiveHandle? TryOpenInMemory(byte[] bytes, string name)
    {
        return ArchiveProbe.TryOpenInMemory(bytes, name) is { } backend ? new ArchiveHandle(backend) : null;
    }

    private sealed class ContentArchiveOpener : IArchiveOpener
    {
        ArchiveHandle IArchiveOpener.Open(string path) => ArchiveReader.Open(path);

        ArchiveHandle? IArchiveOpener.TryOpenInMemory(byte[] bytes, string name) =>
            ArchiveReader.TryOpenInMemory(bytes, name);
    }
}
