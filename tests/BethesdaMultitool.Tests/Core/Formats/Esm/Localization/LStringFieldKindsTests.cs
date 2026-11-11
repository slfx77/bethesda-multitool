using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Localization;

/// <summary>
///     The table each localized string field reads (<see cref="LStringFieldKinds" />): every signed lstring member of
///     the generated Skyrim, Fallout 4 and Fallout 76 schemas against a golden map. The map is the verifier's census
///     (NG-LSTRINGS verify/census_*.json, summed over the 11 retail plugins): for each pair the one table that holds
///     its nonzero ids (Fallout 4 MESG FULL's two ids, which the Japanese DLSTRINGS copy also holds, count as STRINGS,
///     the read rule's table). Pairs that no retail id tests take the read class rule and are named beside each list.
/// </summary>
public class LStringFieldKindsTests
{
    // Fallout4 Strings: 78 pairs; the read rule alone (no retail id any table holds):
    // AACT FULL, EYES FULL, FACT FNAM, FACT MNAM, FLOR RNAM, TREE FULL.
    private static readonly string[] Fallout4Strings =
    [
        "AACT FULL", "ACTI ATTX", "ACTI FULL", "ALCH DNAM", "ALCH FULL", "AMMO FULL", "AMMO ONAM", "ARMO FULL",
        "AVIF ANAM", "AVIF FULL", "BOOK FULL", "BPTD BPTN", "CELL FULL", "CLAS FULL", "CLFM FULL", "CMPO FULL",
        "CONT FULL", "DIAL FULL", "DOOR CNAM", "DOOR FULL", "DOOR ONAM", "ENCH FULL", "EXPL FULL", "EYES FULL",
        "FACT FNAM", "FACT FULL", "FACT MNAM", "FLOR ATTX", "FLOR FULL", "FLOR RNAM", "FLST FULL", "FURN ATTX",
        "FURN FULL", "HAZD FULL", "HDPT FULL", "INFO RNAM", "INGR FULL", "INNR WNAM", "KEYM FULL", "KYWD FULL",
        "LCTN FULL", "LIGH FULL", "LSCR DESC", "LVLI ONAM", "MESG FULL", "MESG ITXT", "MESG NNAM", "MGEF DNAM",
        "MGEF FULL", "MISC FULL", "MSTT FULL", "NOTE FULL", "NPC_ ATTX", "NPC_ FULL", "NPC_ SHRT", "OMOD FULL",
        "PERK FULL", "PROJ FULL", "QUST FULL", "QUST NNAM", "RACE FULL", "REGN RDMP", "SCOL FULL", "SNCT FULL",
        "SPEL FULL", "STAT FULL", "TACT FULL", "TERM BTXT", "TERM FULL", "TERM ITXT", "TERM NAM0", "TERM RNAM",
        "TERM UNAM", "TERM WNAM", "TREE FULL", "WATR FULL", "WEAP FULL", "WRLD FULL"
    ];

    // Fallout4 DlStrings: 16 pairs; the read rule alone (no retail id any table holds):
    // AMMO DESC, BOOK CNAM, CLAS DESC, SPEL DESC.
    private static readonly string[] Fallout4DlStrings =
    [
        "ALCH DESC", "AMMO DESC", "ARMO DESC", "AVIF DESC", "BOOK CNAM", "BOOK DESC", "CLAS DESC", "COBJ DESC",
        "COLL DESC", "MESG DESC", "OMOD DESC", "PERK DESC", "QUST CNAM", "RACE DESC", "SPEL DESC", "WEAP DESC"
    ];

    // Fallout4 IlStrings: 1 pair.
    private static readonly string[] Fallout4IlStrings =
    [
        "INFO NAM1"
    ];

    // Fallout76 Strings: 119 pairs; the read rule alone (no retail id any table holds):
    // AACT FULL, EYES FULL, FLOR RNAM, INFO BNAM, LVPC ONAM, TREE FULL, WATR FULL.
    private static readonly string[] Fallout76Strings =
    [
        "AACT FULL", "ACTI ATTX", "ACTI FULL", "ALCH DNAM", "ALCH FULL", "AMMO FULL", "AMMO ONAM", "ARMO FULL",
        "AVIF ANAM", "AVIF FULL", "AVTR FULL", "BOOK FULL", "BPTD BPTN", "CELL FULL", "CHAL FULL", "CHAL MNAM",
        "CLAS FULL", "CLFM FULL", "CMPO FULL", "CNCY FULL", "CNCY SNAM", "COBJ HNAM", "COEN FULL", "COEN NNAM",
        "CONT FULL", "CPRD FULL", "CSEN FULL", "DIAL FULL", "DIST FULL", "DMGT FULL", "DOOR CNAM", "DOOR FULL",
        "DOOR ONAM", "ECAT FULL", "EMOT ACTV", "EMOT FULL", "ENCH FULL", "ENTM FULL", "ENTM NNAM", "EXPL FULL",
        "EYES FULL", "FACT FNAM", "FACT FULL", "FACT MNAM", "FLOR ATTX", "FLOR FULL", "FLOR RNAM", "FLST FULL",
        "FURN ATTX", "FURN FULL", "HAZD FULL", "HDPT FULL", "IDLE FULL", "INFO BNAM", "INFO RNAM", "INGR FULL",
        "INNR WNAM", "KEYM FULL", "KYWD FULL", "LCTN FULL", "LGDI FULL", "LIGH FULL", "LOUT FULL", "LSCR DESC",
        "LSCR LSST", "LVLI ONAM", "LVLN ONAM", "LVPC ONAM", "MESG FULL", "MESG ITXT", "MESG NNAM", "MGEF DNAM",
        "MGEF FULL", "MISC FULL", "MSTT FULL", "NOTE FULL", "NPC_ ATTX", "NPC_ FULL", "NPC_ SHRT", "OMOD FULL",
        "PACH FULL", "PERK FULL", "PKIN FULL", "PLYT ANAM", "PLYT BNAM", "PMFT FULL", "PPAK FULL", "PROJ FULL",
        "QMDL QMOT", "QUST FULL", "QUST NAM1", "QUST NNAM", "QUST PBLT", "QUST PBRT", "QUST PEWR", "QUST QRWT",
        "RACE FULL", "RACE SNAM", "REGN RDMP", "SCOL FULL", "SNCT FULL", "SPEL FULL", "STAT FULL", "TACT FULL",
        "TERM BTXT", "TERM FULL", "TERM ITXT", "TERM NAM0", "TERM RNAM", "TERM UNAM", "TERM WNAM", "TREE FULL",
        "TXST FULL", "UTIL FULL", "VTYP FULL", "WATR FULL", "WEAP FULL", "WRLD FULL", "WSPR FULL"
    ];

    // Fallout76 DlStrings: 32 pairs; the read rule alone (no retail id any table holds):
    // AMMO DESC, CLAS DESC, CSEN DESC, KEYM DESC, PPAK DESC, UTIL DESC.
    private static readonly string[] Fallout76DlStrings =
    [
        "ALCH DESC", "AMMO DESC", "ARMO DESC", "ASTM DESC", "AVIF DESC", "BOOK CNAM", "BOOK DESC", "CLAS DESC",
        "CNCY DESC", "COBJ DESC", "COEN DESC", "COLL DESC", "CPRD DESC", "CSEN DESC", "DIST DESC", "ENTM DESC",
        "EXPL DESC", "KEYM DESC", "LOUT DESC", "MESG DESC", "MISC DESC", "OMOD DESC", "PCRD DESC", "PERK DESC",
        "PPAK DESC", "QUST CNAM", "QUST DESC", "RACE DESC", "SPEL DESC", "UTIL DESC", "WEAP DESC", "WSPR DESC"
    ];

    // Fallout76 IlStrings: 1 pair.
    private static readonly string[] Fallout76IlStrings =
    [
        "INFO NAM1"
    ];

    // Skyrim Strings: 58 pairs; the read rule alone (no retail id any table holds):
    // MSTT FULL.
    private static readonly string[] SkyrimStrings =
    [
        "ACTI FULL", "ACTI RNAM", "ALCH FULL", "AMMO FULL", "APPA FULL", "ARMO FULL", "AVIF FULL", "BOOK FULL",
        "BPTD BPTN", "CELL FULL", "CLAS FULL", "CLFM FULL", "CONT FULL", "DIAL FULL", "DOOR FULL", "ENCH FULL",
        "EXPL FULL", "EYES FULL", "FACT FNAM", "FACT FULL", "FACT MNAM", "FLOR FULL", "FLOR RNAM", "FURN FULL",
        "HAZD FULL", "HDPT FULL", "INFO RNAM", "INGR FULL", "KEYM FULL", "LCTN FULL", "LIGH FULL", "LSCR DESC",
        "MESG FULL", "MESG ITXT", "MGEF DNAM", "MGEF FULL", "MISC FULL", "MSTT FULL", "NPC_ FULL", "NPC_ SHRT",
        "PERK FULL", "PROJ FULL", "QUST FULL", "QUST NNAM", "RACE FULL", "REGN RDMP", "SCRL FULL", "SHOU FULL",
        "SLGM FULL", "SNCT FULL", "SPEL FULL", "TACT FULL", "TREE FULL", "WATR FULL", "WEAP FULL", "WOOP FULL",
        "WOOP TNAM", "WRLD FULL"
    ];

    // Skyrim DlStrings: 17 pairs; the read rule alone (no retail id any table holds):
    // ALCH DESC, AMMO DESC, APPA DESC, CLAS DESC.
    private static readonly string[] SkyrimDlStrings =
    [
        "ALCH DESC", "AMMO DESC", "APPA DESC", "ARMO DESC", "AVIF DESC", "BOOK CNAM", "BOOK DESC", "CLAS DESC",
        "COLL DESC", "MESG DESC", "PERK DESC", "QUST CNAM", "RACE DESC", "SCRL DESC", "SHOU DESC", "SPEL DESC",
        "WEAP DESC"
    ];

    // Skyrim IlStrings: 1 pair.
    private static readonly string[] SkyrimIlStrings =
    [
        "INFO NAM1"
    ];

    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void EveryGeneratedLStringPair_HasTheReadTable(BethesdaGame game)
    {
        var golden = Golden(game);
        var walked = GeneratedPairs(game);

        var missing = walked.Where(pair => !golden.ContainsKey(pair)).Order(StringComparer.Ordinal).ToArray();
        Assert.True(missing.Length == 0, $"{game}: pairs the golden map does not list: {string.Join(", ", missing)}");
        var stale = golden.Keys.Where(pair => !walked.Contains(pair)).Order(StringComparer.Ordinal).ToArray();
        Assert.True(stale.Length == 0, $"{game}: golden pairs no generated schema holds: {string.Join(", ", stale)}");

        var wrong = walked
            .Where(pair => LStringFieldKinds.For(game, pair[..4], pair[5..]) != golden[pair])
            .Order(StringComparer.Ordinal)
            .Select(pair => $"{pair} = {LStringFieldKinds.For(game, pair[..4], pair[5..])}, read {golden[pair]}")
            .ToArray();
        Assert.True(wrong.Length == 0, $"{game}: {string.Join("; ", wrong)}");
    }

    /// <summary>
    ///     The near miss: the kind by signature (DESC and CNAM from .DLSTRINGS, NAM1 from .ILSTRINGS, else .STRINGS)
    ///     differs from the golden map on exactly these pairs, so the golden map can fail a signature rule.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4, "DOOR CNAM,LSCR DESC")]
    [InlineData(BethesdaGame.Fallout76, "DOOR CNAM,LSCR DESC,QUST NAM1")]
    [InlineData(BethesdaGame.Skyrim, "LSCR DESC")]
    public void KindBySignature_MissesTheLoaderClassPairs(BethesdaGame game, string expected)
    {
        var golden = Golden(game);
        var differ = GeneratedPairs(game)
            .Where(pair => BySignature(pair[5..]) != golden[pair])
            .Order(StringComparer.Ordinal);

        Assert.Equal(expected, string.Join(",", differ));
    }

    /// <summary>
    ///     TERM DESC is not a generated pair, so the golden map cannot reach it. BGSTerminal::Load's DESC site calls the
    ///     .STRINGS loader (investigator tag only; Inferred, no retail value). Near miss: the generic DESC case, which
    ///     every other record takes.
    /// </summary>
    [Fact]
    public void TermDesc_IsStrings_WhereTheGenericDescriptionIsDl()
    {
        Assert.Equal(LStringKind.Strings, LStringFieldKinds.For(BethesdaGame.Fallout4, "TERM", "DESC"));
        Assert.Equal(LStringKind.Strings, LStringFieldKinds.For(BethesdaGame.Fallout76, "TERM", "DESC"));
        Assert.Equal(LStringKind.DlStrings, LStringFieldKinds.For(BethesdaGame.Fallout4, "MESG", "DESC"));
        Assert.Equal(LStringKind.DlStrings, LStringFieldKinds.For(BethesdaGame.Fallout76, "ENTM", "DESC"));
    }

    /// <summary>
    ///     SF-SCHEMA R-D7 (S9): Starfield takes Fallout 4's loader classes. Measured over Starfield.esm (C13, C12): INFO
    ///     NAM1 in .ILSTRINGS, BOOK DESC in .DLSTRINGS, LCTN FULL, NPC_ FULL and GMST <c>s</c> DATA in .STRINGS, each id in
    ///     no other table. LSCR DESC follows Fallout 4's class (Inferred). Near miss: HEAD returned null for Starfield, and
    ///     the kind by signature would give LSCR DESC .DLSTRINGS.
    /// </summary>
    [Fact]
    public void Starfield_TakesFallout4sLoaderClasses()
    {
        Assert.Equal(LStringKind.IlStrings, LStringFieldKinds.For(BethesdaGame.Starfield, "INFO", "NAM1"));
        Assert.Equal(LStringKind.DlStrings, LStringFieldKinds.For(BethesdaGame.Starfield, "BOOK", "DESC"));
        Assert.Equal(LStringKind.Strings, LStringFieldKinds.For(BethesdaGame.Starfield, "LCTN", "FULL"));
        Assert.Equal(LStringKind.Strings, LStringFieldKinds.For(BethesdaGame.Starfield, "NPC_", "FULL"));
        Assert.Equal(LStringKind.Strings, LStringFieldKinds.For(BethesdaGame.Starfield, "GMST", "DATA"));
        Assert.Equal(LStringKind.Strings, LStringFieldKinds.For(BethesdaGame.Starfield, "LSCR", "DESC"));
        Assert.NotEqual(BySignature("DESC"), LStringFieldKinds.For(BethesdaGame.Starfield, "LSCR", "DESC"));
        foreach (var (record, subrecord) in new[] { ("INFO", "NAM1"), ("BOOK", "DESC"), ("LSCR", "DESC") })
        {
            Assert.Equal(LStringFieldKinds.For(BethesdaGame.Fallout4, record, subrecord),
                LStringFieldKinds.For(BethesdaGame.Starfield, record, subrecord));
        }
    }

    [Theory]
    [InlineData(BethesdaGame.Unknown)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void OtherGames_HaveNoRule(BethesdaGame game)
    {
        Assert.Null(LStringFieldKinds.For(game, "INFO", "NAM1"));
        Assert.Null(LStringFieldKinds.For(game, "MESG", "DESC"));
        Assert.Null(LStringFieldKinds.For(game, "WEAP", "FULL"));
    }

    [Fact]
    public void NotFoundDisplay_IsTheEngineLiteralWithTableAndId()
    {
        Assert.Equal("LOOKUP FAILED!", LStringFieldKinds.NotFoundText);
        Assert.Equal("LOOKUP FAILED! (.ILSTRINGS 0x00001F90)",
            LStringFieldKinds.NotFoundDisplay(0x1F90, LStringKind.IlStrings));
        Assert.Equal("LOOKUP FAILED! (.STRINGS 0x0000000C)", LStringFieldKinds.NotFoundDisplay(12, LStringKind.Strings));
        Assert.Equal("LOOKUP FAILED! (.DLSTRINGS 0xFFFFFFFF)",
            LStringFieldKinds.NotFoundDisplay(uint.MaxValue, LStringKind.DlStrings));
    }

    private static LStringKind BySignature(string subrecordSignature)
    {
        return subrecordSignature switch
        {
            "DESC" or "CNAM" => LStringKind.DlStrings,
            "NAM1" => LStringKind.IlStrings,
            _ => LStringKind.Strings
        };
    }

    private static Dictionary<string, LStringKind> Golden(BethesdaGame game)
    {
        var (strings, dl, il) = game switch
        {
            BethesdaGame.Fallout4 => (Fallout4Strings, Fallout4DlStrings, Fallout4IlStrings),
            BethesdaGame.Fallout76 => (Fallout76Strings, Fallout76DlStrings, Fallout76IlStrings),
            BethesdaGame.Skyrim => (SkyrimStrings, SkyrimDlStrings, SkyrimIlStrings),
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, null)
        };
        var map = new Dictionary<string, LStringKind>(StringComparer.Ordinal);
        foreach (var pair in strings)
        {
            map.Add(pair, LStringKind.Strings);
        }

        foreach (var pair in dl)
        {
            map.Add(pair, LStringKind.DlStrings);
        }

        foreach (var pair in il)
        {
            map.Add(pair, LStringKind.IlStrings);
        }

        return map;
    }

    /// <summary>Every (record, subrecord) pair typed as a signed lstring in the game's schema, "REC SIGN".</summary>
    private static HashSet<string> GeneratedPairs(BethesdaGame game)
    {
        var records = EsmSchemas.ForGame(game);
        Assert.NotNull(records);
        var pairs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            foreach (var signature in SignedLStrings(record.Members))
            {
                pairs.Add($"{record.Signature} {signature}");
            }
        }

        return pairs;
    }

    private static IEnumerable<string> SignedLStrings(IEnumerable<MemberDef> members)
    {
        foreach (var member in members)
        {
            switch (member)
            {
                case FieldDef { Type: PrimType.LString, Signature: { Length: 4 } signature }:
                    yield return signature;
                    break;
                case StructDef structDef:
                    foreach (var nested in SignedLStrings(structDef.Members))
                    {
                        yield return nested;
                    }

                    break;
                case ArrayDef array:
                    foreach (var nested in SignedLStrings([array.Element]))
                    {
                        yield return nested;
                    }

                    break;
                case UnionDef union:
                    foreach (var nested in SignedLStrings(union.Variants))
                    {
                        yield return nested;
                    }

                    break;
            }
        }
    }
}
