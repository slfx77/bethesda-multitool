using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Parsing;

namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

/// <summary>Resolves original plugin ownership from a complete Fallout TES4 master table.</summary>
public static class DialoguePluginIdentity
{
    /// <summary>Resolves plugin-local FormID ownership only from a complete Fallout plugin header.</summary>
    /// <param name="path">The original FO3/FNV plugin path, never a reconstructed dump or allocated output identity.</param>
    /// <param name="formId">The original plugin-local record identity.</param>
    /// <returns>The declared master or owning plugin filename; null for incomplete headers or invalid indices.</returns>
    /// <exception cref="IOException">The source cannot be opened or its header changes while being read.</exception>
    public static string? ResolveOwner(string path, uint formId)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length < 24) return null;
        var prefix = new byte[24];
        stream.ReadExactly(prefix);
        var little = prefix.AsSpan(0, 4).SequenceEqual("TES4"u8);
        var big = prefix.AsSpan(0, 4).SequenceEqual("4SET"u8);
        if (!little && !big) return null;
        var size = big ? BinaryPrimitives.ReadUInt32BigEndian(prefix.AsSpan(4)) : BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(4));
        if (size > 4 * 1024 * 1024 || size > stream.Length - 24) return null;
        var bytes = new byte[24 + checked((int)size)];
        prefix.CopyTo(bytes, 0);
        stream.ReadExactly(bytes.AsSpan(24));
        var header = EsmParser.ParseFileHeader(bytes);
        if (header is null) return null;
        var index = formId >> 24;
        if (index < header.Masters.Count) return header.Masters[(int)index];
        return index == header.Masters.Count ? Path.GetFileName(path) : null;
    }

}
