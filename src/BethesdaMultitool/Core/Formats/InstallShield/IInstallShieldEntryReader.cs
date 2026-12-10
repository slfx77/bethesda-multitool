namespace BethesdaMultitool.Core.Formats.InstallShield;

/// <summary>Positioned access to the stored bytes and chunk layout of an InstallShield entry.</summary>
internal interface IInstallShieldEntryReader
{
    long Length { get; }

    long ExpandedSize { get; }

    bool IsCompressed { get; }

    int ChunkSize { get; }

    void Read(long position, Span<byte> destination);

    InvalidDataException Corrupt(string reason);
}
