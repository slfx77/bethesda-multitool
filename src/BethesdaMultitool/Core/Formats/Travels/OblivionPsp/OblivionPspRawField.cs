namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Stored bytes of an Oblivion PSP block resource record whose meaning is not known, kept by their place so that a
///     record can show them as stored.
/// </summary>
/// <param name="Record">The record the bytes belong to (<c>State</c>, <c>Quest</c>).</param>
/// <param name="Offset">The bytes' offset inside that record.</param>
/// <param name="Bytes">The bytes as stored.</param>
internal sealed record OblivionPspRawField(string Record, int Offset, ReadOnlyMemory<byte> Bytes);
