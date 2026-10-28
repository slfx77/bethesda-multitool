using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena.Generation;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>One sky object the loader placed: its file, its ring direction and, for a cloud, its header row.</summary>
/// <param name="FileName">The image file (a family's, a cloud's or the volcano's).</param>
/// <param name="Dx">The ring direction's x (10,000 units out, <see cref="ArenaSkyTrig.Ring" />).</param>
/// <param name="Dz">The ring direction's z.</param>
/// <param name="Row">A cloud's screen row, r &amp; 63; null for a horizon image or the volcano.</param>
internal sealed record ArenaSkyObject(string FileName, short Dx, short Dz, int? Row);

/// <summary>
///     ACD.EXE's horizon and cloud loader (2294:08B9, 09BA; verifier claim re-15: 1,386 of 1,386 runs against the game's
///     own lists, offsets, directions, rows and file bytes), run at exterior entry and at every light-row change from the
///     location's seed (the record's +0x34 dword, [A56]).
/// </summary>
/// <remarks>
///     <para>
///         The random state starts at the seed (the game saves and restores its own around the call) and the shared page is
///         0xFFFF bytes, its only free page. The volcano first (292B:029A, Morrowind only, <see cref="ArenaSkyRules.Volcano" />);
///         then (r &amp; 3) + 2 horizon attempts from the climate's family; then, only in clear weather (BB09 = 0), the
///         state plus the date byte (32-bit) and 7 cloud attempts of CLOUD01 to CLOUD17. Each attempt draws n = r % N (0
///         meaning N); the whole file is allocated in the page, or the attempt is skipped with no further draw when it does
///         not fit; then, for a cloud only, its row r &amp; 63; then its angle r &amp; 0x1FF and the ring direction.
///     </para>
///     <para>
///         Near misses the verifier ran (runs differing of 1,386): clouds without the date 924, no page limit 827, no draw
///         for the cloud row 462. A seed of 0 (every High Rock location, whose record's +0x34 word is gy x province) keeps
///         the generator at 0 until the date is added (V-7).
///     </para>
/// </remarks>
internal static class ArenaSkyLoader
{
    /// <summary>Places the sky objects of a location (see the type remarks).</summary>
    /// <param name="trig">The executable's trigonometry (the ring directions).</param>
    /// <param name="seed">The location record's +0x34 dword.</param>
    /// <param name="climate">The climate [A50], 0 to 7.</param>
    /// <param name="province">The province [A46].</param>
    /// <param name="x">The province-local x [A48].</param>
    /// <param name="y">The province-local y [A4A].</param>
    /// <param name="weather">The weather byte BB09.</param>
    /// <param name="date">The date byte CCA8, 0 to 31.</param>
    /// <param name="fileLength">A file's length in bytes, or null when the install holds no such file.</param>
    /// <returns>The volcano (or null), the horizon images and the clouds, in list order.</returns>
    /// <exception cref="FileNotFoundException">A file the loader opens is missing (the game would not run).</exception>
    /// <exception cref="InvalidDataException">The volcano does not fit the page (no retail file comes close).</exception>
    public static (ArenaSkyObject? Volcano, IReadOnlyList<ArenaSkyObject> Horizon, IReadOnlyList<ArenaSkyObject> Clouds)
        Load(ArenaSkyTrig trig, uint seed, int climate, int province, int x, int y, byte weather, int date,
            Func<string, int?> fileLength)
    {
        ArgumentNullException.ThrowIfNull(trig);
        ArgumentNullException.ThrowIfNull(fileLength);
        var random = new ArenaRandom(seed);
        var free = ArenaSkyRules.PageBytes;
        ArenaSkyObject? volcano = null;
        if (ArenaSkyRules.Volcano(province, x, y) is { } placed)
        {
            var length = Require(fileLength, placed.FileName);
            if (length > free)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{placed.FileName} is {length:N0} bytes, more than the {free:N0}-byte page the loader allocates it " +
                    $"in; what ACD.EXE does then was not examined."));
            }

            free -= length;
            var (dx, dz) = trig.Ring(placed.Angle);
            volcano = new ArenaSkyObject(placed.FileName, dx, dz, null);
        }

        var (pattern, count) = ArenaSkyRules.HorizonFamily(climate);
        var horizon = new List<ArenaSkyObject>();
        var attempts = (random.Next() & 3) + 2;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            Attempt(horizon, pattern, count, false);
        }

        var clouds = new List<ArenaSkyObject>();
        if (weather == 0)
        {
            random = new ArenaRandom(unchecked(random.State + (uint)date));
            for (var attempt = 0; attempt < ArenaSkyRules.CloudAttempts; attempt++)
            {
                Attempt(clouds, ArenaSkyRules.CloudPattern, ArenaSkyRules.CloudFiles, true);
            }
        }

        return (volcano, horizon.AsReadOnly(), clouds.AsReadOnly());

        void Attempt(List<ArenaSkyObject> list, string familyPattern, int files, bool cloud)
        {
            var number = random.Next() % files;
            var name = ArenaSkyRules.FamilyFileName(familyPattern, number == 0 ? files : number);
            var length = Require(fileLength, name);
            if (length > free)
            {
                return;
            }

            free -= length;
            int? row = cloud ? random.Next() & ArenaSkyRules.CloudRowMask : null;
            var (dx, dz) = trig.Ring(random.Next() & 0x1FF);
            list.Add(new ArenaSkyObject(name, dx, dz, row));
        }
    }

    private static int Require(Func<string, int?> fileLength, string name)
    {
        return fileLength(name) ?? throw new FileNotFoundException("The install holds no " + name + ".", name);
    }
}
