namespace BethesdaMultitool.Core.Formats.Bsa.Index;

/// <summary>Archive-opening capability supplied by a caller to a format reader.</summary>
public interface IArchiveOpener
{
    /// <summary>Returns a new owned handle; the receiving reader disposes it.</summary>
    ArchiveHandle Open(string path);

    /// <summary>
    /// Returns an owned handle over the supplied bytes, or null when no family claims them.
    /// The handle retains the bytes for its lifetime. No temporary host file is required.
    /// </summary>
    ArchiveHandle? TryOpenInMemory(byte[] bytes, string name);
}
