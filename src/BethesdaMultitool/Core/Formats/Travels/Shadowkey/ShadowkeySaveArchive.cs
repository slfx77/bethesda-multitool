using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

internal sealed record ShadowkeySaveMember(string Name, long Offset, int Length);

/// <summary>The Shadowkey BigFile directory, whose stored offsets are relative to byte four.</summary>
internal static class ShadowkeySaveArchive
{
    internal const string CharacterMember = "character.dat";
    private const int MaximumMembers = 256;
    internal const int MaximumStateBytes = 256 * 1024;

    internal static bool IsSave(string path)
    {
        if (!HasSaveExtension(path)) return false;

        try
        {
            using var input = File.OpenRead(path);
            _ = ReadDirectory(input);
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool HasSaveExtension(string path) =>
        Path.GetExtension(path).Equals(".sav", StringComparison.OrdinalIgnoreCase);

    internal static IReadOnlyList<ShadowkeySaveMember> ReadDirectory(Stream input)
    {
        using var reader = new BinaryReader(input, Encoding.ASCII, leaveOpen: true);
        try
        {
            return ReadDirectory(reader);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("The Shadowkey save directory ends inside an entry.", error);
        }
    }

    private static List<ShadowkeySaveMember> ReadDirectory(BinaryReader reader)
    {
        var input = reader.BaseStream;
        if (reader.ReadUInt32() != input.Length || input.Length < 8)
        {
            throw new InvalidDataException("The Shadowkey save length does not describe a nonempty archive.");
        }

        var count = reader.ReadInt32();
        if (count is < 1 or > MaximumMembers)
        {
            throw new InvalidDataException($"Invalid Shadowkey save member count {count}.");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var members = new List<ShadowkeySaveMember>(count);
        for (var i = 0; i < count; i++)
        {
            var length = reader.ReadInt16();
            if (length < 6)
            {
                throw new InvalidDataException("A Shadowkey save member name is too short.");
            }

            var bytes = reader.ReadBytes(length);
            if (bytes.Length != length || bytes[^1] != 0 || !IsMemberName(bytes.AsSpan(0, bytes.Length - 1)))
            {
                throw new InvalidDataException("A Shadowkey save member has an invalid name.");
            }

            var name = Encoding.ASCII.GetString(bytes, 0, bytes.Length - 1);
            if (!name.EndsWith(".dat", StringComparison.OrdinalIgnoreCase) || !names.Add(name))
            {
                throw new InvalidDataException($"Unexpected or duplicate Shadowkey save member '{name}'.");
            }

            var offset = (long)reader.ReadInt32() + sizeof(uint);
            var size = reader.ReadInt32();
            if (size is < 1 or > MaximumStateBytes)
            {
                throw new InvalidDataException($"Invalid Shadowkey save member length for '{name}'.");
            }

            members.Add(new(name, offset, size));
        }

        var end = input.Position;
        foreach (var member in members)
        {
            if (member.Offset != end || member.Length > input.Length - end)
            {
                throw new InvalidDataException($"'{member.Name}' does not fit its declared position in the Shadowkey save.");
            }

            end += member.Length;
        }

        if (end != input.Length || !names.Contains(CharacterMember))
        {
            throw new InvalidDataException("The Shadowkey save requires character.dat and an exact member layout.");
        }

        return members;
    }

    private static bool IsMemberName(ReadOnlySpan<byte> name)
    {
        foreach (var character in name)
        {
            if (character is < 32 or > 126 or (byte)'/' or (byte)'\\' or (byte)':') return false;
        }

        return true;
    }
}
