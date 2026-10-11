namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     One record file an actor service was built from: its full path and the length and write time it had when the
///     service was attached, and, once <see cref="ActorSourceContent" /> has read it in full, the SHA-256 of its bytes.
///     The length and write time only detect a change while the file is hashed; the persistent identity is the hash.
/// </summary>
/// <param name="FullPath">The fully qualified path.</param>
/// <param name="Length">The length in bytes when the file was stated.</param>
/// <param name="LastWriteTicks">The UTC last write time in ticks when the file was stated.</param>
/// <param name="Sha256">Lowercase hexadecimal SHA-256 of the whole file, or null before it is hashed.</param>
internal sealed record ActorRecordFile(string FullPath, long Length, long LastWriteTicks, string? Sha256 = null);
