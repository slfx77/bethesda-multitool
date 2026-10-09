using System.Text;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     The 32-bit texture key a Battlespire mesh plane carries at header +2, and its meaning:
///     a <b>base-40 encoding of the BSI file's stem</b>, up to six characters, most significant
///     first. Read off <c>GAME.EXE</c> (DOS/4GW flat image, addresses as in
///     <c>tools/GhidraProject/ClassicRE/GAME.EXE.decompiled.txt</c>):
///     <list type="bullet">
///         <item>
///             <c>FUN_00075154</c> — the ENCODER. Walks the name until <c>.</c> or NUL (at most six
///             characters); each character's index in the alphabet is multiplied by a place value
///             that starts at <c>0x61A8000 = 40^5</c> and divides by <c>0x28 = 40</c> per position;
///             positions after the name's end contribute index <c>0x27 = 39</c>. A character
///             outside the 39 legal ones reports "TEXTURE FILE ERROR - The texture file %s has
///             an illegal character" and yields -2.
///         </item>
///         <item>
///             <c>FUN_00073fc8</c> / <c>FUN_00075324</c> — the DECODER. Divides by the same place
///             values, stops at digit 39 and indexes the alphabet at flat <c>0x000F4E18</c>. The texture
///             bind's <c>FUN_00073fc8</c> then appends <c>*.BSI</c> (0x740A3) and takes the FIRST BSI.BSA
///             entry, in directory order, that the pattern matches (<see cref="BattlespireBsiLookup" />,
///             verified 2026-10-09), not <c>STEM.BSI</c>.
///         </item>
///         <item>
///             <c>FUN_0008a139</c> — the texture cache: a binary tree keyed by this 32-bit value
///             (root <c>DAT_00421FA8</c>), so the mesh stores the KEY and the name is only
///             reconstructed on a cache miss.
///         </item>
///         <item>
///             <c>FUN_00087E40</c> — the mesh loader reads the plane field as ONE dword
///             (<c>*(uint*)(plane + 2)</c>) and skips planes at or above <c>0xFFF00000</c>;
///             <c>FUN_00073C6C</c> binds high word <c>0xFFFF</c> as a SOLID COLOR instead of a texture
///             (0x73C9D), and <c>0xFFF0</c> the same way in the hi-color mode 0x10 retail runs (0x73CAA),
///             storing the low word verbatim as the plane's fill word (0x73CDE; <see cref="FillColor" />).
///         </item>
///     </list>
///     <para>
///         The alphabet at <c>0x000F4E18</c> is <c>0123456789abcdefghijklmnopqrstuvwxyz~_#%</c> —
///         40 symbols, of which the last (<c>%</c>, index 39) is the terminator the encoder pads
///         with and never a legal name character. Names are case-folded: the alphabet is lower
///         case while the archive stores <c>WALL35.BSI</c>.
///     </para>
///     <para>
///         ⚑ Measured on the full retail population (2026-09-08): of the 7,945 loose planes 7,807
///         decode to a stem BSI.BSA holds and 138 are color planes; 3D.BSA's 134,754 planes give
///         133,477 + 933 color + 344 that decode to twelve legal names no entry carries exactly
///         (<c>strut0</c>, <c>presto</c>, <c>keyhol</c>, <c>wwheel</c> and the eight hand keys
///         <c>hand00</c>, 01, 02, 03, 05, 07, 08 and 09); 3D.BS6's 123,235 give 122,323 + 568 + the
///         same 344. Re-encoding every decoded name reproduces its key exactly. A random 32-bit value
///         decodes to a name the archive holds with probability about 2,592 / 40^6 ≈ 6e-7, so 689
///         distinct hits out of 701 distinct non-color keys is not chance: that is what would have
///         falsified this reading. GAME.EXE's own lookup (<see cref="BattlespireBsiLookup" />) resolves
///         the first four of the twelve by a longer name and draws the eight hand keys as a white fill.
///     </para>
///     <para>
///         ⛔ This CORRECTS the five readings the backlog board refuted (direct BSI index, the
///         Daggerfall archive/record split, entry index + frame, a (file, record) split at every
///         shift, and nine hash families): the field is a 32-bit dword, not a u16, and it names
///         the texture rather than indexing anything. "+2 determines +4" held because the high
///         word is the name's first two-and-a-bit characters and the low word the rest.
///     </para>
/// </summary>
internal static class BattlespireTextureName
{
    /// <summary>The 40-symbol alphabet at flat <c>0x000F4E18</c> in GAME.EXE; index 39 terminates.</summary>
    public const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyz~_#%";

    /// <summary>Characters a name may use: the alphabet without its terminator.</summary>
    public const int Radix = 40;

    /// <summary>Longest name the six base-40 places can hold.</summary>
    public const int MaxLength = 6;

    /// <summary>Digit that ends a name shorter than six characters.</summary>
    public const int Terminator = Radix - 1;

    /// <summary>Place value of the first character: <c>40^5 = 0x61A8000</c>, as GAME.EXE initializes it.</summary>
    public const uint FirstPlace = 102_400_000;

    /// <summary>
    ///     Keys at or above this are not names but SOLID-COLOR planes: the mesh loader
    ///     (<c>FUN_00087E40</c>) skips their texture set-up and <c>FUN_00073C6C</c> assigns a color
    ///     from the low word. Retail uses only the <c>0xFFFF</c> high word (1,639 planes over
    ///     twelve distinct keys); <c>0xFFF0</c> takes the same verbatim path in the hi-color mode
    ///     0x10 retail runs (0x73CAA, verified 2026-10-09) and appears in no file.
    ///     <para>
    ///         ⚠ BMT treats every key from here up as solid. GAME.EXE's bind tests only those two high
    ///         words, so a key from 0xFFF1xxxx to 0xFFFExxxx would reach its name lookup with a
    ///         leading digit past the alphabet instead; no retail plane carries one.
    ///     </para>
    /// </summary>
    public const uint SolidColorThreshold = 0xFFF0_0000;

    /// <summary>
    ///     The fill word GAME.EXE gives a plane whose stem no BSI.BSA entry matches
    ///     (<see cref="BattlespireBsiLookup" />): <c>FUN_00073C6C</c> stores 0xFFFE at 0x73E0A in the
    ///     hi-color mode 0x10 retail runs (0xFF00 in mode 0), the same word the encoder's illegal-name
    ///     key 0xFFFFFFFE (-2, 0x752AE) carries. It draws <see cref="FillColor" />(0xFFFE) =
    ///     x555(0x7FFF), white. Retail: the eight hand keys of EPUNCH.3D.
    /// </summary>
    public const ushort UnresolvedFillWord = 0xFFFE;

    /// <summary>Whether a plane key is a color plane rather than a texture name.</summary>
    public static bool IsSolidColor(uint key)
    {
        return key >= SolidColorThreshold;
    }

    /// <summary>
    ///     Decodes a plane key into its BSI stem (lower case, no extension), or null when the key
    ///     is a color plane or its leading digit lies outside the alphabet (keys from
    ///     <c>40^6 = 0xF4240000</c> up to the color threshold, which no name can produce).
    /// </summary>
    public static string? Decode(uint key)
    {
        if (IsSolidColor(key))
        {
            return null;
        }

        var name = new StringBuilder(MaxLength);
        var remaining = key;
        var place = FirstPlace;
        for (var i = 0; i < MaxLength; i++)
        {
            var digit = remaining / place;
            if (digit == Terminator)
            {
                break;
            }

            if (digit > Terminator)
            {
                return null;
            }

            name.Append(Alphabet[(int)digit]);
            remaining %= place;
            place /= Radix;
        }

        // Six terminator digits (0xF423FFFF) is a legal encoding of nothing; the game would ask
        // BSI.BSA for ".bsi", so it resolves to no texture rather than to an empty name.
        return name.Length == 0 ? null : name.ToString();
    }

    /// <summary>
    ///     Encodes a stem the way <c>FUN_00075154</c> does: at most six characters, stopping at the
    ///     first <c>.</c>, case-folded, padded with the terminator digit. The extension is ignored
    ///     so <c>WALL35.BSI</c> and <c>wall35</c> encode alike.
    /// </summary>
    /// <exception cref="ArgumentException">A character is not one of the 39 legal ones.</exception>
    public static uint Encode(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        uint key = 0;
        var place = FirstPlace;
        var length = name.IndexOf('.');
        if (length < 0)
        {
            length = name.Length;
        }

        // The game reads six characters at most and never complains about a seventh; a longer stem
        // simply truncates, as WALL35 does not but a hypothetical KEYHOLE4 would (to "keyhol").
        length = Math.Min(length, MaxLength);
        for (var i = 0; i < MaxLength; i++)
        {
            uint digit;
            if (i < length)
            {
                var c = char.ToLowerInvariant(name[i]);
                var index = Alphabet.IndexOf(c);
                if (index < 0 || index == Terminator)
                {
                    throw new ArgumentException(
                        $"Texture name '{name}' has an illegal character '{name[i]}' (GAME.EXE would refuse it too).",
                        nameof(name));
                }

                digit = (uint)index;
            }
            else
            {
                digit = Terminator;
            }

            key += digit * place;
            place /= Radix;
        }

        return key;
    }

    /// <summary>
    ///     The color of a solid-color plane as 8-bit RGB: <see cref="FillColor" /> of the key's
    ///     low word, the word GAME.EXE stores as the plane's fill.
    /// </summary>
    public static (byte R, byte G, byte B) SolidColor(uint key)
    {
        return FillColor((ushort)(key & 0xFFFF));
    }

    /// <summary>
    ///     The color GAME.EXE draws for a solid fill word, as 8-bit RGB: the word shifted right one
    ///     bit and read x555, red in bits 10-14, green 5-9, blue 0-4, each channel widened by the bit
    ///     replication every Battlespire x555 color takes (<see cref="BsiDisplayPalette.ExpandX555" />;
    ///     that widening is BMT's, Assumed, since the game holds no 8-bit value).
    ///     <para>
    ///         ⚑ The shift and the channel order are the game's (reverse engineered and independently
    ///         verified 2026-10-09): in the hi-color mode 0x10 retail runs, <c>FUN_00073C6C</c>
    ///         stores the low word VERBATIM as the fill word (0x73CDE; the
    ///         <c>DAT_00419E60[low &gt;&gt; 1]</c> lookup at 0x73D28 runs only in mode 0), and the
    ///         fill writer 0x8C094 decodes it as channels (w &gt;&gt; 11, w &gt;&gt; 6, w &gt;&gt; 1)
    ///         through the HAZE.555 light tables onto an x555 frame buffer, which at full light is
    ///         exactly x555(w &gt;&gt; 1) on all twelve retail words (0x297E draws (5, 5, 31); read
    ///         verbatim it would be (10, 11, 30)). ⛔ The channel order was an assumption carried over
    ///         from IMAGE.RAW until then; it is confirmed. Every retail word is even (bit 0 clear on
    ///         1,639 of 1,639 color planes), the convention of the BSI HICL. Not reproduced: the raw
    ///         writer 0x8BF5C, which stores the word itself, draws when the light reaches the 0x3F00
    ///         cap and, by an engine quirk at 0x8C142..0x8C151, on the spans after the first.
    ///     </para>
    /// </summary>
    public static (byte R, byte G, byte B) FillColor(ushort word)
    {
        return BsiDisplayPalette.ExpandX555(word >> 1);
    }
}
