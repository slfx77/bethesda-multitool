namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>The dates of the game, whose months have the lengths of ours in a year without a leap day.</summary>
internal static class OblivionCalendar
{
    private static readonly (string Name, int Days)[] Months =
    [
        ("Morning Star", 31), ("Sun's Dawn", 28), ("First Seed", 31), ("Rain's Hand", 30), ("Second Seed", 31),
        ("Midyear", 30), ("Sun's Height", 31), ("Last Seed", 31), ("Hearthfire", 30), ("Frostfall", 31),
        ("Sun's Dusk", 30), ("Evening Star", 31)
    ];

    /// <summary>A date such as <c>27 Last Seed, 3E433</c>; the month counts from 0.</summary>
    public static string Describe(int year, int month, int day) => month >= 0 && month < Months.Length
        ? FormattableString.Invariant($"{day} {Months[month].Name}, 3E{year}")
        : FormattableString.Invariant($"{day}/{month}, 3E{year}");

    /// <summary>The date of a day that counts from 1 at the year's start.</summary>
    public static string Describe(int year, int dayOfYear)
    {
        var day = dayOfYear;
        for (var month = 0; month < Months.Length; month++)
        {
            if (day <= Months[month].Days)
            {
                return Describe(year, month, day);
            }

            day -= Months[month].Days;
        }

        return FormattableString.Invariant($"day {dayOfYear}, 3E{year}");
    }
}
