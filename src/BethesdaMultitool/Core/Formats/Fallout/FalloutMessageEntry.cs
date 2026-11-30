namespace BethesdaMultitool.Core.Formats.Fallout;

/// <summary>
///     One <c>{number}{speech}{text}</c> entry of a Fallout <c>.MSG</c> file, as stored: a number may stand on more
///     than one entry of a file (<see cref="FalloutMessageFile.ReadEntries" /> gives every copy, in file order).
/// </summary>
/// <param name="Number">The entry's number (the first field).</param>
/// <param name="Speech">
///     The second field, trimmed: a speech file's name (<c>SOUND\SPEECH\&lt;head&gt;\&lt;field&gt;.ACM</c> names it for
///     2,038 of 2,043 and 1,006 of 1,011 such entries on the CDs, DESIGN-F12 M3), empty for most entries.
/// </param>
/// <param name="Text">The third field, trimmed, its line ends as stored.</param>
internal sealed record FalloutMessageEntry(int Number, string Speech, string Text);
