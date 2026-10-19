namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Texture names compared as the Oblivion PSP game compares them: the ASCII letters a to z folded to upper case on both
///     sides, every other character compared as is.
/// </summary>
/// <remarks>
///     <para>
///         <b>Read from the EBOOT</b> (2007-1-31; placed-objects verifier VERDICT.txt claim 14 and correction C2): the
///         dictionary find 0x218E6C -> 0x21963C compares names with 0x218DE0, which upper-cases ASCII a..z on both sides.
///         Latin-1 letters above 0x7F are NOT folded, which is why this is not <see cref="StringComparer.OrdinalIgnoreCase" />
///         (that folds them too).
///     </para>
///     <para>
///         Measured over the six builds (2026-10-19): folding changes no retail resolution, world or placed (every world
///         reference and every placed name resolves, or fails, the same way under the exact and the folded rule, and none
///         becomes ambiguous), so the rule is a correction of the rule, not of the retail counts.
///     </para>
/// </remarks>
internal sealed class OblivionPspTextureNameComparer : IEqualityComparer<string>
{
    private const int CaseDistance = 'a' - 'A';

    private OblivionPspTextureNameComparer()
    {
    }

    /// <summary>The comparer.</summary>
    public static OblivionPspTextureNameComparer Instance { get; } = new();

    /// <summary>A character as the game compares it: a to z upper-cased, every other character unchanged.</summary>
    /// <param name="value">The character.</param>
    /// <returns>The folded character.</returns>
    public static char Fold(char value)
    {
        return value is >= 'a' and <= 'z' ? (char)(value - CaseDistance) : value;
    }

    /// <inheritdoc />
    public bool Equals(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return true;
        }

        if (x is null || y is null || x.Length != y.Length)
        {
            return false;
        }

        for (var index = 0; index < x.Length; index++)
        {
            if (Fold(x[index]) != Fold(y[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public int GetHashCode(string obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var hash = new HashCode();
        foreach (var character in obj)
        {
            hash.Add(Fold(character));
        }

        return hash.ToHashCode();
    }
}
