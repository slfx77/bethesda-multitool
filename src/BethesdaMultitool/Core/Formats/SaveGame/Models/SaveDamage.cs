using System.Globalization;

namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>A stretch of a saved game that its file does not hold, in bytes from the start of the save.</summary>
public readonly record struct SaveGap(int Offset, int Length);

/// <summary>
///     What a damaged save lacks. The sections are read up to their first gap, so nothing that was read comes from
///     other data.
/// </summary>
/// <param name="TotalBytes">The size of the whole save.</param>
/// <param name="Gaps">The missing stretches, in ascending order.</param>
public sealed record SaveDamage(int TotalBytes, IReadOnlyList<SaveGap> Gaps)
{
    /// <summary>How many bytes of the save are missing.</summary>
    public int MissingBytes => Gaps.Sum(static gap => gap.Length);

    /// <summary>The end of the whole stretch from <paramref name="offset" /> on, or the offset itself in a gap.</summary>
    internal int IntactEnd(int offset)
    {
        foreach (var gap in Gaps)
        {
            if (offset < gap.Offset)
            {
                return gap.Offset;
            }

            if (offset < gap.Offset + gap.Length)
            {
                return offset;
            }
        }

        return TotalBytes;
    }

    /// <summary>One English sentence for reports and the command line.</summary>
    internal string Describe()
    {
        var places = Gaps.Count == 1 ? "in one place" : $"in {Gaps.Count} places, the first";
        return string.Create(CultureInfo.InvariantCulture,
            $"{MissingBytes:N0} of {TotalBytes:N0} bytes are missing or overwritten, {places} from byte " +
            $"{Gaps[0].Offset:N0}.");
    }
}
