namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     How an Oblivion PSP string database's keys are computed from a text's ASCII id name. Measured from the data of
///     the six prototype builds (keys against names stored in the pack and the boot file); nobody read the game's program.
///     The rule is taken from the member's NAME (<see cref="OblivionPspKeyHash.RuleFor" />), never guessed from the keys.
/// </summary>
internal enum OblivionPspKeyRule
{
    /// <summary>The five later builds' <c>.sdb</c> members: <c>h = h * 33 + b</c> (32-bit wrap, start 0), then <c>h &amp; 0x7FFFFFFF</c>.</summary>
    AddFold31,

    /// <summary>The June 2006 build's <c>String.db</c>: <c>h = (h * 33) ^ b</c> (32-bit wrap, start 0), no mask.</summary>
    XorFold32
}

/// <summary>
///     The two key folds of the Oblivion PSP string databases (<see cref="OblivionPspKeyRule" />). A key names a text; the
///     text's id name, folded byte by byte, gives the key. Measured: in the later builds the add fold with the top bit
///     cleared, in the June 2006 build the exclusive-or fold over all 32 bits; the add fold names none of the June keys.
/// </summary>
internal static class OblivionPspKeyHash
{
    /// <summary>The June 2006 build's one string database member.</summary>
    public const string JuneMemberName = "String.db";

    /// <summary>The extension of the later builds' per-language string database members.</summary>
    public const string LaterMemberExtension = ".sdb";

    private const uint Multiplier = 33;
    private const uint AddFoldMask = 0x7FFFFFFF;

    /// <summary>The later builds' fold: <c>h = h * 33 + b</c> over the bytes (32-bit wrap, start 0), then the top bit cleared.</summary>
    /// <param name="asciiName">The id name's bytes.</param>
    /// <returns>The key, never above 0x7FFFFFFF.</returns>
    public static uint AddFold31(ReadOnlySpan<byte> asciiName)
    {
        uint value = 0;
        foreach (var b in asciiName)
        {
            value = unchecked((value * Multiplier) + b);
        }

        return value & AddFoldMask;
    }

    /// <summary>The June 2006 build's fold: <c>h = (h * 33) ^ b</c> over the bytes (32-bit wrap, start 0), no mask.</summary>
    /// <param name="asciiName">The id name's bytes.</param>
    /// <returns>The key, all 32 bits.</returns>
    public static uint XorFold32(ReadOnlySpan<byte> asciiName)
    {
        uint value = 0;
        foreach (var b in asciiName)
        {
            value = unchecked(value * Multiplier) ^ b;
        }

        return value;
    }

    /// <summary>The key <paramref name="rule" /> gives the bytes <paramref name="asciiName" />.</summary>
    /// <param name="rule">The member's key rule.</param>
    /// <param name="asciiName">The id name's bytes.</param>
    /// <returns>The key.</returns>
    public static uint KeyOf(OblivionPspKeyRule rule, ReadOnlySpan<byte> asciiName)
    {
        return rule switch
        {
            OblivionPspKeyRule.AddFold31 => AddFold31(asciiName),
            OblivionPspKeyRule.XorFold32 => XorFold32(asciiName),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "Unknown key rule.")
        };
    }

    /// <summary>The key <paramref name="rule" /> gives the ASCII name <paramref name="name" />.</summary>
    /// <param name="rule">The member's key rule.</param>
    /// <param name="name">The id name: ASCII characters only.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException">The name holds a character above 0x7F.</exception>
    public static uint KeyOf(OblivionPspKeyRule rule, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var bytes = new byte[name.Length];
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (c > (char)0x7F)
            {
                throw new ArgumentException(
                    $"An id name is ASCII; character {i} of '{name}' is U+{(int)c:X4}.", nameof(name));
            }

            bytes[i] = (byte)c;
        }

        return KeyOf(rule, bytes);
    }

    /// <summary>
    ///     The key rule of a pack member by its name: <see cref="JuneMemberName" /> (ignoring case) is
    ///     <see cref="OblivionPspKeyRule.XorFold32" />, a name ending <see cref="LaterMemberExtension" /> (ignoring case)
    ///     is <see cref="OblivionPspKeyRule.AddFold31" />, any other name has none.
    /// </summary>
    /// <param name="memberName">The pack entry's name.</param>
    /// <returns>The rule, or null when the member is no string database.</returns>
    public static OblivionPspKeyRule? RuleFor(string memberName)
    {
        ArgumentNullException.ThrowIfNull(memberName);
        if (string.Equals(memberName, JuneMemberName, StringComparison.OrdinalIgnoreCase))
        {
            return OblivionPspKeyRule.XorFold32;
        }

        return memberName.EndsWith(LaterMemberExtension, StringComparison.OrdinalIgnoreCase)
            ? OblivionPspKeyRule.AddFold31
            : null;
    }
}
