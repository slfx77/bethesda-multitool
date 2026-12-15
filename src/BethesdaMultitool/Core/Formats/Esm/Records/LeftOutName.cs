namespace BethesdaMultitool.Core.Formats.Esm.Records;

/// <summary>The display name of a record that a definitions-only scan left out of the record list.</summary>
/// <param name="FormId">The record. Never zero.</param>
/// <param name="RecordType">The record's signature.</param>
/// <param name="FullName">The FULL subrecord as stored: text, or a string ID in a localized plugin.</param>
internal readonly record struct LeftOutName(uint FormId, string RecordType, byte[] FullName);
