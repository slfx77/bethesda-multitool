namespace BethesdaMultitool.Core.Formats.Fallout;

/// <summary>
///     A Fallout art id ("FID"), the number a placed object and a prototype carry to name their art,
///     decoded the way <c>art_get_name</c> decodes it (the Fallout CD's <c>FALLOUTW.EXE</c> <c>FUN_00418b8c</c>, the
///     installs' <c>FUN_00418bfc</c>; the Fallout 2 CD's <c>FALLOUT2.EXE</c> <c>FUN_00419428</c>):
///     <list type="bullet">
///         <item>bits 0-11: a 0-BASED line in the type's <c>ART\&lt;TYPE&gt;\&lt;TYPE&gt;.LST</c>;</item>
///         <item>bits 12-15: a critter's weapon code (a head's variant);</item>
///         <item>bits 16-23: a critter's animation code;</item>
///         <item>bits 24-27: the art type — 0 items, 1 critters, 2 scenery, 3 walls, 4 tiles, 5 misc, 6 interface, 7 inventory, 8 heads, 9 backgrounds, 10 skilldex;</item>
///         <item>bits 28-30: a critter's ROTATION FIELD: 0, or a direction PLUS ONE naming that direction's split file.</item>
///     </list>
///     A critter's file is <c>&lt;base&gt;&lt;first&gt;&lt;second&gt;.frm</c>: the WEAPON (or series) letter FIRST and
///     the animation letter second, from <see cref="TryGetCodeLetters" />, so the standing, unarmed critter every map
///     places is <c>&lt;base&gt;aa.frm</c>, a standing critter holding weapon 1 <c>&lt;base&gt;da.frm</c>, and an
///     r-series critter (animation 0x30-0x3F) <c>&lt;base&gt;r&lt;letter&gt;.frm</c>. A rotation field r asks for
///     <c>.fr&lt;r - 1&gt;</c> in place of <c>.frm</c> (<c>art_get_name</c> prints <c>r + 0x2F</c>); the game sets one
///     only for the b series (<see cref="IsSplitAnimation" />), the one series <c>CRITTER.DAT</c> stores split
///     by direction. Before the name is built, eight animations take the critter's ALIAS line (<see cref="WithAlias" />).
///     ⚠ The same 12-bit index is what a map's tile word holds (<c>tile &amp; 0xFFF</c>) — the tile renderer builds
///     its art id from it directly, so a tile word indexes <c>ART\TILES\TILES.LST</c> 0-based and NOT
///     <c>PROTO\TILES\TILES.LST</c>: tile prototype N's own art index is N-1 on only 1,111 of Fallout 1's 1,622 and
///     2,594 of Fallout 2's 3,102, so a prototype-routed lookup would draw a third of the floors with the wrong tile.
/// </summary>
internal static class FalloutArtId
{
    /// <summary>The art families in type order.</summary>
    private static readonly string[] Directories =
        ["ITEMS", "CRITTERS", "SCENERY", "WALLS", "TILES", "MISC", "INTRFACE", "INVEN", "HEADS", "BACKGRND", "SKILLDEX"];

    /// <summary>The art type index: tiles are 4, walls 3.</summary>
    public const int TileType = 4;

    /// <summary>Critters take their file name from an animation and weapon code.</summary>
    public const int CritterType = 1;

    /// <summary>
    ///     The direction in which a standing critter faces the viewer: south-east. Directions run clockwise from 0,
    ///     north-east, so 0 and 5 show a critter's back.
    /// </summary>
    public const int SouthEast = 2;

    /// <summary>The last of the six directions.</summary>
    public const int LastDirection = 5;

    /// <summary>The largest weapon code a critter file is named for; above it the game names no file.</summary>
    public const int LastWeaponCode = 10;

    private const uint IndexMask = 0xFFF;

    private const uint RotationMask = 0x7u << 28;

    /// <summary>The 0-based list index.</summary>
    public static int Index(uint fid)
    {
        return (int)(fid & IndexMask);
    }

    /// <summary>The art type, 0-10.</summary>
    public static int Type(uint fid)
    {
        return (int)((fid >> 24) & 0xF);
    }

    /// <summary>The rotation field, 0-7: 0 for the whole <c>.frm</c>, else the split direction plus one.</summary>
    public static int Rotation(uint fid)
    {
        return (int)((fid & RotationMask) >> 28);
    }

    /// <summary>The direction the rotation field names (the field less one), or null when the field is 0.</summary>
    public static int? Direction(uint fid)
    {
        var rotation = Rotation(fid);
        return rotation == 0 ? null : rotation - 1;
    }

    /// <summary>
    ///     The same art id asking for one direction's split file, the way <c>art_id</c> stores it: the rotation field is
    ///     the direction plus one (the caller read, <c>FUN_0041299c</c>, passes the object's rotation + 1), so
    ///     direction 0 asks for <c>.fr0</c>.
    /// </summary>
    public static uint WithDirection(uint fid, int direction)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(direction);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(direction, LastDirection);
        return (fid & ~RotationMask) | ((uint)(direction + 1) << 28);
    }

    /// <summary>A critter's weapon code, bits 12-15.</summary>
    public static int WeaponCode(uint fid)
    {
        return (int)((fid >> 12) & 0xF);
    }

    /// <summary>A critter's animation code, bits 16-23.</summary>
    public static int AnimationCode(uint fid)
    {
        return (int)((fid >> 16) & 0xFF);
    }

    /// <summary>
    ///     Whether <c>art_id</c> (<c>FALLOUTW.EXE</c> <c>FUN_00419258</c>, <c>FALLOUT2.EXE</c> <c>FUN_00419c88</c>) gives a
    ///     critter animation a rotation field: 0x14-0x23, the b series (letters <c>ba</c>-<c>bp</c>), all but
    ///     0x21. Every other animation is one whole <c>.frm</c> of six directions.
    /// </summary>
    public static bool IsSplitAnimation(int animation)
    {
        return animation is >= 0x14 and <= 0x23 and not 0x21;
    }

    /// <summary>
    ///     The art ids <c>art_id</c> composes for a critter's animation shown facing <paramref name="direction" />, in the
    ///     order it tries them (it keeps the first whose file exists, and the last when none does): for a split animation
    ///     (<see cref="IsSplitAnimation" />) that direction's file, then <c>.fr0</c> (six Fallout CD stems ship only
    ///     that one), then the whole <c>.frm</c>; for every other critter animation and every other type the id without
    ///     a rotation field alone.
    /// </summary>
    public static uint[] ArtIdsFacing(uint fid, int direction)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(direction);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(direction, LastDirection);
        var whole = fid & ~RotationMask;
        if (Type(fid) != CritterType || !IsSplitAnimation(AnimationCode(fid)))
        {
            return [whole];
        }

        return direction == 0
            ? [WithDirection(fid, 0), whole]
            : [WithDirection(fid, direction), WithDirection(fid, 0), whole];
    }

    /// <summary>
    ///     Whether a critter animation takes its file from the critter's ALIAS line rather than its own: 0x1B, 0x1D, 0x1E,
    ///     0x21, 0x37, 0x39, 0x3A and 0x40, the codes <c>FUN_004190c4</c> (<c>FALLOUT2.EXE</c> <c>FUN_004199d4</c>)
    ///     tests before <c>art_get_name</c> builds a name.
    /// </summary>
    public static bool UsesAlias(int animation)
    {
        return animation is 0x1B or 0x1D or 0x1E or 0x21 or 0x37 or 0x39 or 0x3A or 0x40;
    }

    /// <summary>
    ///     The alias line a critter list entry names: the number after its first comma, read as <c>art_init</c> reads it
    ///     (<c>atoi</c>: leading white space, a sign, then digits; none reads 0), or null for an entry without a comma.
    ///     ⚠ The game gives an entry without a comma a default critter's line (Fallout's <c>hmjmps</c>, Fallout 2's
    ///     <c>hmwarr</c>); that is not applied here, and only line 0, <c>reserv</c>, lacks a comma in either retail list.
    /// </summary>
    public static int? AliasLine(string listEntry)
    {
        ArgumentNullException.ThrowIfNull(listEntry);
        var comma = listEntry.IndexOf(',');
        if (comma < 0)
        {
            return null;
        }

        var position = comma + 1;
        while (position < listEntry.Length && listEntry[position] is ' ' or '\t' or '\n' or '\v' or '\f' or '\r')
        {
            position++;
        }

        var negative = false;
        if (position < listEntry.Length && listEntry[position] is '+' or '-')
        {
            negative = listEntry[position] == '-';
            position++;
        }

        long value = 0;
        while (position < listEntry.Length && char.IsAsciiDigit(listEntry[position]) && value <= int.MaxValue)
        {
            value = value * 10 + (listEntry[position] - '0');
            position++;
        }

        return (int)Math.Clamp(negative ? -value : value, int.MinValue, int.MaxValue);
    }

    /// <summary>
    ///     The art id the game names a file for: a critter id whose animation <see cref="UsesAlias" /> with its line
    ///     replaced by the alias line its own list entry names (<see cref="AliasLine" />, masked to 12 bits as
    ///     <c>FUN_004190c4</c> masks it); any other id, a line past the list and an entry without an alias unchanged.
    /// </summary>
    public static uint WithAlias(uint fid, IReadOnlyList<string> listNames)
    {
        ArgumentNullException.ThrowIfNull(listNames);
        var index = Index(fid);
        if (Type(fid) != CritterType || !UsesAlias(AnimationCode(fid)) || index >= listNames.Count)
        {
            return fid;
        }

        return AliasLine(listNames[index]) is { } alias ? (fid & ~IndexMask) | ((uint)alias & IndexMask) : fid;
    }

    /// <summary>
    ///     The two letters a critter's animation and weapon codes add to its base name, first then second, as
    ///     <c>FUN_00418a78</c> (the Fallout CD; the installs' <c>FUN_00418ae8</c>) and <c>FALLOUT2.EXE</c>
    ///     <c>FUN_00419314</c> write them; the two games' functions are the same instruction for instruction. With w the
    ///     weapon letter, <c>'c' + weapon</c> (weapon 1 is <c>d</c>):
    ///     <list type="bullet">
    ///         <item>a weapon code above 10: no file (the game returns -1);</item>
    ///         <item>0x26-0x2F: w then <c>'c' + animation - 0x26</c>, and no file unarmed;</item>
    ///         <item>0x24 <c>ch</c>, 0x25 <c>cj</c>, 0x40 <c>na</c>;</item>
    ///         <item>0x30 and above: <c>r</c> then <c>animation + 0x31</c> as a byte (0x30 <c>ra</c>, 0x3F <c>rp</c>);</item>
    ///         <item>0x14-0x23: <c>b</c> then <c>'a' + animation - 0x14</c>;</item>
    ///         <item>0x12: <c>dm</c> with weapon 1, <c>gm</c> with weapon 4, else <c>as</c>;</item>
    ///         <item>0x0D: w then <c>e</c> when armed, else <c>an</c>;</item>
    ///         <item>every other code: w (armed animations 0 and 1 only, else <c>a</c>) then <c>'a' + animation</c>.</item>
    ///     </list>
    ///     A second letter that would be NUL (animation 0xCF) names no file, where the game's <c>%c</c> would end the name.
    /// </summary>
    public static bool TryGetCodeLetters(int animation, int weapon, out char first, out char second)
    {
        first = '\0';
        second = '\0';
        if (weapon is < 0 or > LastWeaponCode || animation is < 0 or > 0xFF)
        {
            return false;
        }

        var weaponLetter = (char)('c' + weapon);
        switch (animation)
        {
            case >= 0x26 and <= 0x2F:
                if (weapon == 0)
                {
                    return false;
                }

                first = weaponLetter;
                second = (char)('c' + animation - 0x26);
                return true;
            case 0x24:
                first = 'c';
                second = 'h';
                return true;
            case 0x25:
                first = 'c';
                second = 'j';
                return true;
            case 0x40:
                first = 'n';
                second = 'a';
                return true;
            case >= 0x30:
                first = 'r';
                second = (char)((animation + 0x31) & 0xFF);
                return second != '\0';
            case >= 0x14:
                first = 'b';
                second = (char)('a' + animation - 0x14);
                return true;
            case 0x12:
                (first, second) = weapon switch
                {
                    1 => ('d', 'm'),
                    4 => ('g', 'm'),
                    _ => ('a', 's')
                };
                return true;
            case 0x0D:
                (first, second) = weapon > 0 ? (weaponLetter, 'e') : ('a', 'n');
                return true;
            default:
                first = animation < 2 && weapon > 0 ? weaponLetter : 'a';
                second = (char)('a' + animation);
                return true;
        }
    }

    /// <summary>The <c>ART\</c> subdirectory of a type, or null for a type past the table.</summary>
    public static string? DirectoryFor(int type)
    {
        return type >= 0 && type < Directories.Length ? Directories[type] : null;
    }

    /// <summary>The <c>.LST</c> that names a type's art, relative to the data root.</summary>
    public static string? ListPathFor(int type)
    {
        var directory = DirectoryFor(type);
        return directory is null ? null : $"ART/{directory}/{directory}.LST";
    }

    /// <summary>
    ///     The file name the game builds for an art id, given the list entry the id's line names (for a critter, the
    ///     line <see cref="WithAlias" /> gives): a critter's entry is a base name that gets its two code letters
    ///     (<see cref="TryGetCodeLetters" />) and <c>.frm</c>, or <c>.fr&lt;field - 1&gt;</c> when the id carries a
    ///     rotation field; it yields nothing where the game names no file. Every other type uses the entry as is. One
    ///     name, as <c>art_get_name</c> builds one: no other file stands in when it is absent.
    /// </summary>
    public static IEnumerable<string> FileNamesFor(uint fid, string listEntry)
    {
        ArgumentNullException.ThrowIfNull(listEntry);
        return EnumerateFileNames(fid, listEntry);
    }

    private static IEnumerable<string> EnumerateFileNames(uint fid, string listEntry)
    {
        if (Type(fid) != CritterType)
        {
            yield return listEntry;
            yield break;
        }

        // Fallout 2 appends alias and run metadata after the base name (for example "hapowr,21,1").
        var comma = listEntry.IndexOf(',');
        var stem = Path.GetFileNameWithoutExtension((comma < 0 ? listEntry : listEntry[..comma]).Trim());
        if (string.IsNullOrWhiteSpace(stem) ||
            !TryGetCodeLetters(AnimationCode(fid), WeaponCode(fid), out var first, out var second))
        {
            yield break;
        }

        var rotation = Rotation(fid);
        yield return rotation == 0
            ? $"{stem}{first}{second}.frm"
            : $"{stem}{first}{second}.fr{(char)('0' + rotation - 1)}";
    }
}
