using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The two key folds of the Oblivion PSP string databases, against pairs of a stored name and the key it names. Every
///     pair is Measured (the line of <c>TestOutput/mobile-20261111/PSP-SDB/measure/</c> or
///     <c>TestOutput/mobile-20261111/PSP-CONV/measure/</c> named beside it) unless it says it was worked by hand. The
///     controls: the add fold fails the June pairs, the exclusive-or fold fails the later pairs, and a fold without the
///     mask fails a later pair whose unmasked value has the top bit set.
/// </summary>
public sealed class OblivionPspKeyHashTests
{
    /// <summary>
    ///     The later builds' fold on Measured pairs. Catches another multiplier, a seed other than 0, a missing or wrong
    ///     mask (the pairs whose unmasked fold has the top bit set, below), and a fold over UTF-16 or lower-cased bytes.
    /// </summary>
    [Theory]
    // Worked by hand: ((82 x 33) + 97) x 33 + 116 = 92,615; the key and its text "Rat Room." are strings-2007-4-27.txt:1.
    [InlineData("Rat", 0x000169C7u)]
    // NOTES.md "Who names the keys": SAS, Rc2, Rat and others all give 000169C7.
    [InlineData("SAS", 0x000169C7u)]
    // NOTES.md lines 95-96 (2007-4-27 examples).
    [InlineData("Hub2_Malif_s1", 0x01E0D3BCu)]
    [InlineData("Text_Rhalta_7_1", 0x061B3746u)]
    [InlineData("RP1_PQ1_TITLE", 0x0679A7E5u)]
    [InlineData("HU1_SQ1_QL1", 0x079483AFu)]
    [InlineData("playerstats_endurance", 0x016B0470u)]
    [InlineData("race_darkelf", 0x026C69D3u)]
    [InlineData("wpn_glassbow", 0x031C6E36u)]
    // s1-s5.txt line 40 (S1a|2007-1-31|5CE6DEED|Rhalta_2).
    [InlineData("Rhalta_2", 0x5CE6DEEDu)]
    // m1-m7.txt line 135 (M7s|2007-4-27|003EA7BD|skillup_restoration).
    [InlineData("skillup_restoration", 0x003EA7BDu)]
    // m1-m7.txt line 143 (M7s|2007-4-27|0B3FE23F|msg_box_back).
    [InlineData("msg_box_back", 0x0B3FE23Fu)]
    // m1-m7.txt lines 58, 60, 61, 28 (M3s lines).
    [InlineData("pHT1", 0x003EA7BDu)]
    [InlineData("Scamp", 0x0615E674u)]
    [InlineData("chest", 0x073A3E37u)]
    [InlineData("DUMMY", 0x04FE704Cu)]
    // PSP-CONV/measure/key-names-pack-2007-4-27.txt line 51.
    [InlineData("Demo3_AC1_TW2_CH3_S1", 0x00B2FA28u)]
    public void AddFold31_GivesTheLaterBuildsKeys(string name, uint key)
    {
        Assert.Equal(key, OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, name));
        Assert.Equal(key, OblivionPspKeyHash.AddFold31(OblivionPspStringFixtures.Ascii(name)));
    }

    /// <summary>
    ///     The June 2006 fold on Measured pairs: the three names of j1-j3.txt lines 6 to 8 (J2n: their computed keys ARE
    ///     June keys, though the June pack and boot file do not store the names) and net_waiting (j1-j3.txt line 9,
    ///     june-names.txt line 8). Catches the add fold used for June (it gives other values), a mask (F3A72074 and
    ///     B1C3F467 have the top bit set) and another seed.
    /// </summary>
    [Theory]
    [InlineData("main_title", 0xF3A72074u)]
    [InlineData("pause_title", 0x6CEC470Du)]
    [InlineData("msg_box_back", 0xB1C3F467u)]
    [InlineData("net_waiting", 0x09B4BFEBu)]
    // j1-j3.txt lines 10 and 11 (J2n: stored in the June pack).
    [InlineData("main_start", 0xF3BA8CD4u)]
    [InlineData("main_load", 0xAA57CC92u)]
    public void XorFold32_GivesTheJuneKeys(string name, uint key)
    {
        Assert.Equal(key, OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.XorFold32, name));
        Assert.Equal(key, OblivionPspKeyHash.XorFold32(OblivionPspStringFixtures.Ascii(name)));
    }

    /// <summary>
    ///     One name, two rules, two Measured keys: msg_box_back is 0B3FE23F in the later builds (m1-m7.txt line 143) and
    ///     B1C3F467 in June (j1-j3.txt line 8). A reader that uses one fold for both members fails one of the two; and the
    ///     June key has its top bit set, so a reader that masks the June fold fails too.
    /// </summary>
    [Fact]
    public void TheTwoFolds_GiveTheTwoBuildsKeysOfOneName()
    {
        var name = OblivionPspStringFixtures.Ascii("msg_box_back");

        Assert.Equal(0x0B3FE23Fu, OblivionPspKeyHash.AddFold31(name));
        Assert.Equal(0xB1C3F467u, OblivionPspKeyHash.XorFold32(name));
        Assert.NotEqual(0x09B4BFEBu, OblivionPspKeyHash.AddFold31(OblivionPspStringFixtures.Ascii("net_waiting")));
        Assert.True(OblivionPspKeyHash.XorFold32(OblivionPspStringFixtures.Ascii("main_title")) > 0x7FFFFFFFu);
    }

    /// <summary>
    ///     The mask control: Rhalta_2's unmasked add fold has the top bit set (worked by hand to 3,706,117,869 =
    ///     0xDCE6DEED; the test's own two-line fold checks that first), and its key is 0x5CE6DEED (s1-s5.txt line 40). A
    ///     fold without the mask gives 0xDCE6DEED and fails.
    /// </summary>
    [Fact]
    public void AddFold31_ClearsTheTopBit()
    {
        uint unmasked = 0;
        foreach (var b in OblivionPspStringFixtures.Ascii("Rhalta_2"))
        {
            unmasked = unchecked((unmasked * 33) + b);
        }

        Assert.Equal(0xDCE6DEEDu, unmasked);
        Assert.Equal(0x5CE6DEEDu, OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "Rhalta_2"));
    }

    /// <summary>
    ///     The rule comes from the member's name, ignoring case. Catches a rule guessed from anything else, a
    ///     case-sensitive comparison, and a prefix or substring match (Strings.db, String.dbx).
    /// </summary>
    [Theory]
    [InlineData("String.db", OblivionPspKeyRule.XorFold32)]
    [InlineData("STRING.DB", OblivionPspKeyRule.XorFold32)]
    [InlineData("English__United_States_.sdb", OblivionPspKeyRule.AddFold31)]
    [InlineData("x.SDB", OblivionPspKeyRule.AddFold31)]
    internal void RuleFor_TakesTheRuleFromTheName(string name, OblivionPspKeyRule rule)
    {
        Assert.Equal(rule, OblivionPspKeyHash.RuleFor(name));
    }

    /// <summary>Names that are no string database have no rule (a prefix or extension match would give one).</summary>
    [Theory]
    [InlineData("Strings.db")]
    [InlineData("String.dbx")]
    [InlineData("English.sdbx")]
    [InlineData("GlobalStream")]
    public void RuleFor_AnyOtherName_HasNone(string name)
    {
        Assert.Null(OblivionPspKeyHash.RuleFor(name));
    }

    /// <summary>
    ///     A name with a character above 0x7F is refused, never folded through some encoding (which would silently give a
    ///     key no stored ASCII name can give).
    /// </summary>
    [Fact]
    public void KeyOf_ANonAsciiName_IsRefused()
    {
        var name = "caf" + (char)0xE9;

        Assert.Throws<ArgumentException>(() => OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, name));
    }
}
