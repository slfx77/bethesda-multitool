using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>The header of an Oblivion save.</summary>
/// <param name="SaveNumber">The save's number.</param>
/// <param name="PlayerName">The character's name; Oblivion Remastered stores the key of a text here.</param>
/// <param name="Level">The character's level.</param>
/// <param name="Place">Where the character stands; Oblivion Remastered stores the key of a text here.</param>
/// <param name="Days">How many days have passed in the game.</param>
/// <param name="PlayedTime">How long the character has been played.</param>
/// <param name="SavedTime">When the game saved, in the computer's local time; null when it is no valid time.</param>
/// <param name="Picture">The picture; Oblivion Remastered keeps its own elsewhere.</param>
internal sealed record OblivionSaveHeader(uint SaveNumber, string PlayerName, int Level, string Place, float Days,
    TimeSpan PlayedTime, DateTime? SavedTime, SaveScreenshot? Picture)
{
    public static OblivionSaveHeader Read(OblivionSaveReader reader)
    {
        var header = new OblivionSaveHeader(reader.UInt32(), reader.ByteText(), reader.UInt16(), reader.ByteText(),
            reader.Single(), TimeSpan.FromMilliseconds(reader.UInt32()), ReadTime(reader), ReadPicture(reader));
        return reader.Left == 0
            ? header
            : throw new InvalidDataException($"The save's header ends {reader.Left} bytes before its stated size.");
    }

    /// <summary>Windows' SYSTEMTIME: year, month, weekday, day, hour, minute, second, millisecond.</summary>
    private static DateTime? ReadTime(OblivionSaveReader reader)
    {
        var parts = new int[8];
        for (var index = 0; index < parts.Length; index++)
        {
            parts[index] = reader.UInt16();
        }

        return parts is [> 0 and < 10000, >= 1 and <= 12, _, >= 1, < 24, < 60, < 60, < 1000] &&
               parts[3] <= DateTime.DaysInMonth(parts[0], parts[1])
            ? new DateTime(parts[0], parts[1], parts[3], parts[4], parts[5], parts[6], DateTimeKind.Local)
            : null;
    }

    /// <summary>The picture's length, then its width, height and three bytes for each pixel, top row first.</summary>
    private static SaveScreenshot? ReadPicture(OblivionSaveReader reader)
    {
        var length = reader.UInt32();
        if (length == 0)
        {
            return null;
        }

        var (width, height) = (reader.UInt32(), reader.UInt32());
        var pixels = reader.Take(length - 2L * sizeof(uint));
        return width > 0 && (ulong)width * height * 3 == (ulong)pixels.Length
            ? new SaveScreenshot((int)width, (int)height, pixels.ToArray())
            : throw new InvalidDataException($"A picture of {width} x {height} does not take {pixels.Length} bytes.");
    }
}
