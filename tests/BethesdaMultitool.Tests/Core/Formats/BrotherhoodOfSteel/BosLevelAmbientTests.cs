using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The S10 static ambient (<see cref="BosLevelAmbient" />): Af is the level record's <c>+0xD3</c> unless the level's
///     own start-up script overwrites it, and the start-up vertex color is reported beside it. The table was read by the
///     V-ALPHA verifier (2026-10-12) and reconciled with the V-LIGHT verifier's first-visit start state (2026-10-13,
///     TestOutput/bos-vlight-verify-20261012, out/start_state.json): DOCKS_1, DOCKS_2, DOCKS_3 and MILL_2 set A = 0x80;
///     DOCKS_BOSS, MILL_BOSS, BRIDGE_2, RUINS_2, VTWAREHOUSE_BOSS, RESIDENCE_3 and CARB_5 keep the record's A and move the
///     color; CRATER_1, CRATER_2 and VTWAREHOUSE_1 are gated by a condition a first visit does not meet; CARB_1a's and
///     CARB_6's preStart writes are dead. A level is identified by its record key, the name hash of its long name. Records
///     are built here (BosLevelFixture) with the retail bytes V-LIGHT lists.
/// </summary>
public sealed class BosLevelAmbientTests
{
    /// <summary>The levels whose start-up scripts change A, with their records' A.</summary>
    private static readonly (string Name, int RecordAlpha, int Red, int Green, int Blue)[] Overridden =
        [("DOCKS_1", 0x64, 90, 90, 130), ("DOCKS_2", 0x64, 90, 90, 130), ("DOCKS_3", 0x64, 90, 90, 130),
            ("MILL_2", 0x6E, 80, 90, 74)];

    /// <summary>
    ///     V-LIGHT's out/start_state.json, every PS2 level: directory code, long name, the record's <c>+0xD0..+0xD3</c>
    ///     (B_record) and the first-visit start state (B_start). Copied from the verifier's file, not from the table.
    /// </summary>
    private static readonly (string Code, string LongName, int R, int G, int B, int A, int StartR, int StartG,
        int StartB, int StartA)[] VLightStartState =
    [
        ("TUTOR", "TUTORIAL", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("BAR", "BAR", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("CRTR_1", "CRATER_1", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("CRTR_2", "CRATER_2", 40, 40, 40, 0x64, 40, 40, 40, 0x64),
        ("CRTR_B", "CRATER_BOSS", 80, 80, 80, 0x64, 80, 80, 80, 0x64),
        ("MILL_1", "MILL_1", 118, 118, 115, 0x6E, 118, 118, 115, 0x6E),
        ("MILL_2", "MILL_2", 30, 40, 45, 0x6E, 80, 90, 74, 0x80),
        ("MILL_3", "MILL_3", 60, 70, 75, 0x6E, 60, 70, 75, 0x6E),
        ("MILL_4", "MILL_4", 30, 40, 45, 0x6E, 30, 40, 45, 0x6E),
        ("MILL_B", "MILL_BOSS", 60, 70, 75, 0x6E, 85, 95, 100, 0x6E),
        ("CRB_1a", "CARB_1a", 100, 100, 90, 0x80, 100, 100, 90, 0x80),
        ("CRB_1b", "CARB_1b", 75, 50, 45, 0x80, 75, 50, 45, 0x80),
        ("CRB_2", "CARB_2", 75, 50, 45, 0x80, 75, 50, 45, 0x80),
        ("CRB_3", "CARB_3", 75, 50, 45, 0x80, 75, 50, 45, 0x80),
        ("CRB_4", "CARB_4", 75, 50, 45, 0x80, 75, 50, 45, 0x80),
        ("CRB_5", "CARB_5", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("CRB_6", "CARB_6", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("WARE_1", "WAREHOUSE_1", 45, 55, 60, 0x6E, 45, 55, 60, 0x6E),
        ("WARE_2", "WAREHOUSE_2", 45, 55, 60, 0x6E, 45, 55, 60, 0x6E),
        ("WARE_3", "WAREHOUSE_3", 45, 55, 60, 0x6E, 45, 55, 60, 0x6E),
        ("WARE_B", "WAREHOUSE_BOSS", 45, 55, 60, 0x6E, 45, 55, 60, 0x6E),
        ("BRDG_1", "BRIDGE_1", 180, 140, 120, 0x80, 180, 140, 120, 0x80),
        ("BRDG_2", "BRIDGE_2", 128, 128, 128, 0x80, 180, 140, 120, 0x80),
        ("DCKS_1", "DOCKS_1", 40, 40, 60, 0x64, 90, 90, 130, 0x80),
        ("DCKS_2", "DOCKS_2", 40, 40, 60, 0x64, 90, 90, 130, 0x80),
        ("DCKS_3", "DOCKS_3", 40, 40, 60, 0x64, 90, 90, 130, 0x80),
        ("DCKS_B", "DOCKS_BOSS", 128, 128, 128, 0x80, 90, 90, 130, 0x80),
        ("PIT", "PIT", 90, 90, 130, 0x80, 90, 90, 130, 0x80),
        ("VTWR_1", "VTWAREHOUSE_1", 40, 40, 55, 0x80, 40, 40, 55, 0x80),
        ("VTWR_2", "VTWAREHOUSE_2", 40, 40, 55, 0x80, 40, 40, 55, 0x80),
        ("VTWR_B", "VTWAREHOUSE_BOSS", 40, 40, 50, 0x80, 95, 95, 102, 0x80),
        ("FACL_1", "FACILITIES_1", 50, 50, 50, 0x6E, 50, 50, 50, 0x6E),
        ("FACL_2", "FACILITIES_2", 50, 50, 50, 0x6E, 50, 50, 50, 0x6E),
        ("FACL_3", "FACILITIES_3", 50, 50, 50, 0x6E, 50, 50, 50, 0x6E),
        ("FACL_B", "FACILITIES_BOSS", 50, 50, 50, 0x6E, 50, 50, 50, 0x6E),
        ("GARDEN", "GARDEN", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("LAB_1", "LAB_1", 40, 40, 40, 0x80, 40, 40, 40, 0x80),
        ("LAB_1b", "LAB_1b", 40, 60, 40, 0x80, 40, 60, 40, 0x80),
        ("LAB_2a", "LAB_2a", 60, 60, 60, 0x80, 60, 60, 60, 0x80),
        ("LAB_2b", "LAB_2b", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("LAB_3a", "LAB_3a", 50, 50, 50, 0x80, 50, 50, 50, 0x80),
        ("LAB_3b", "LAB_3b", 40, 60, 40, 0x80, 40, 60, 40, 0x80),
        ("LAB_4", "LAB_4", 40, 60, 40, 0x80, 40, 60, 40, 0x80),
        ("LAB_Ba", "LAB_BOSSa", 60, 60, 60, 0x80, 60, 60, 60, 0x80),
        ("LAB_Bb", "LAB_BOSSb", 40, 60, 40, 0x80, 40, 60, 40, 0x80),
        ("RESD_1", "RESIDENCE_1", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("RESD_2", "RESIDENCE_2", 60, 60, 60, 0x78, 60, 60, 60, 0x78),
        ("RESD_3", "RESIDENCE_3", 128, 128, 128, 0x64, 30, 30, 40, 0x64),
        ("RESD_B", "RESIDENCE_BOSS", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("RINS_1", "RUINS_1", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("RINS_2", "RUINS_2", 128, 128, 128, 0x80, 85, 85, 85, 0x80),
        ("RINS_3", "RUINS_3", 70, 70, 70, 0x46, 70, 70, 70, 0x46),
        ("RINS_B", "RUINS_BOSS", 128, 128, 128, 0x80, 128, 128, 128, 0x80),
        ("t_gaz", "t_gaz", 128, 128, 128, 0x80, 128, 128, 128, 0x80)
    ];

    /// <summary>
    ///     ⚑ A level without a start-up script entry takes its record's four bytes: RESIDENCE_2's (60, 60, 60, 0x78) gives
    ///     Af 0x78 and the start color (60, 60, 60), source Record, no script.
    /// </summary>
    [Fact]
    public void Of_TakesTheRecordsAlphaOnAnOrdinaryLevel()
    {
        var ambient = BosLevelAmbient.Of(Record("RESIDENCE_2", 60, 60, 60, 0x78));

        Assert.Equal((60, 60, 60, 0x78),
            ((int)ambient.Red, (int)ambient.Green, (int)ambient.Blue, (int)ambient.RecordAlpha));
        Assert.Equal((60, 60, 60), Start(ambient));
        Assert.Equal(0x78, ambient.Alpha);
        Assert.Equal(BosLevelAmbientSource.Record, ambient.Source);
        Assert.Null(ambient.Script);
        Assert.True(ambient.RecordMatchesScript);
    }

    /// <summary>
    ///     ⚑ DOCKS_1, DOCKS_2 and DOCKS_3 (record 0x64) and MILL_2 (record 0x6E) draw at Af 0x80: their start-up scripts
    ///     overwrite the record, color included. Each entry names its calls, condition and sites.
    ///     ⛔ Control: the same bytes under the directory code DCKS_3 as the key (the code is not the long name) and under
    ///     CRATER_BOSS (a record of 0x64 whose script never writes the ambient) keep the record's 0x64.
    /// </summary>
    [Fact]
    public void Of_OverridesTheFourLevelsWhoseStartScriptsChangeA()
    {
        foreach (var (name, recordAlpha, red, green, blue) in Overridden)
        {
            var ambient = BosLevelAmbient.Of(Record(name, 40, 40, 60, (byte)recordAlpha));

            Assert.Equal(0x80, ambient.Alpha);
            Assert.Equal(recordAlpha, ambient.RecordAlpha);
            Assert.Equal((red, green, blue), Start(ambient));
            Assert.Equal(BosLevelAmbientSource.StartScript, ambient.Source);
            Assert.NotNull(ambient.Script);
            Assert.Equal(name, ambient.Script.LongName);
            Assert.True(ambient.Script.Applied);
            Assert.True(ambient.RecordMatchesScript);
            Assert.Contains("setGlobalAmbient", ambient.Script.Calls, StringComparison.Ordinal);
            Assert.Contains("site 0x", ambient.Script.Sites, StringComparison.Ordinal);
            Assert.Contains("overrides the record", ambient.Describe(), StringComparison.Ordinal);
        }

        // ⛔ Control: the directory code and a level of the same record A with no start-up write.
        Assert.Equal(0x64, BosLevelAmbient.Of(Record("DCKS_3", 40, 40, 60, 0x64)).Alpha);
        var boss = BosLevelAmbient.Of(Record("CRATER_BOSS", 80, 80, 80, 0x64));
        Assert.Equal((0x64, BosLevelAmbientSource.Record), (boss.Alpha, boss.Source));
    }

    /// <summary>
    ///     ⚑ MILL_BOSS (after its intro cutscene), RESIDENCE_3 (edison 0 on a first visit) and CARB_5 (its ambient ramp's
    ///     end, (126, 126, 126)) keep their records' A and move only the start color; the description says the A is kept.
    ///     ⛔ Control: the entries are applied, not ignored: a MILL_BOSS record holding another A (0x50) still draws at the
    ///     0x6E the script writes, and says the record differs.
    /// </summary>
    [Fact]
    public void Of_MovesOnlyTheColorWhereTheStartUpScriptKeepsA()
    {
        var mill = BosLevelAmbient.Of(Record("MILL_BOSS", 60, 70, 75, 0x6E));
        var residence = BosLevelAmbient.Of(Record("RESIDENCE_3", 128, 128, 128, 0x64));
        var carb = BosLevelAmbient.Of(Record("CARB_5", 128, 128, 128, 0x80));

        Assert.Equal((0x6E, (85, 95, 100)), ((int)mill.Alpha, Start(mill)));
        Assert.Equal((0x64, (30, 30, 40)), ((int)residence.Alpha, Start(residence)));
        Assert.Equal((0x80, (126, 126, 126)), ((int)carb.Alpha, Start(carb)));
        BosLevelAmbient[] colorOnly = [mill, residence, carb];
        Assert.All(colorOnly, static ambient =>
        {
            Assert.Equal(BosLevelAmbientSource.StartScript, ambient.Source);
            Assert.Contains("keeps the record's A", ambient.Describe(), StringComparison.Ordinal);
        });
        Assert.Contains("cutscenePost", mill.Script!.Calls, StringComparison.Ordinal);
        Assert.Contains("edison", residence.Script!.Condition, StringComparison.Ordinal);
        Assert.Contains("ramp's END is taken", carb.Script!.Condition, StringComparison.Ordinal);

        // ⛔ Control: a record whose A differs.
        var other = BosLevelAmbient.Of(Record("MILL_BOSS", 60, 70, 75, 0x50));
        Assert.Equal(0x6E, other.Alpha);
        Assert.False(other.RecordMatchesScript);
        Assert.Contains("overrides the record", other.Describe(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ CRATER_1 and CRATER_2 (quest_crater_mayor 3) and VTWAREHOUSE_1 (VTW2Power 2) write only under a condition a
    ///     first visit does not meet, and CARB_1a's and CARB_6's preStart writes are dead: each keeps its record's four
    ///     bytes (source Record) and names the alternative it does not take.
    ///     ⛔ Control: each alternative differs from the record's color, so taking it would show.
    /// </summary>
    [Fact]
    public void Of_KeepsTheRecordWhereTheWriteIsGatedOrDead()
    {
        (string Name, byte R, byte G, byte B, byte A, string Why)[] cases =
        [
            ("CRATER_1", 128, 128, 128, 0x80, "quest_crater_mayor"), ("CRATER_2", 40, 40, 40, 0x64, "quest_crater_mayor"),
            ("VTWAREHOUSE_1", 40, 40, 55, 0x80, "VTW2Power"), ("CARB_1a", 100, 100, 90, 0x80, "dead"),
            ("CARB_6", 128, 128, 128, 0x80, "dead")
        ];
        foreach (var (name, r, g, b, a, why) in cases)
        {
            var ambient = BosLevelAmbient.Of(Record(name, r, g, b, a));

            Assert.Equal((a, (r, g, b)), (ambient.Alpha, StartBytes(ambient)));
            Assert.Equal(BosLevelAmbientSource.Record, ambient.Source);
            Assert.NotNull(ambient.Script);
            var script = ambient.Script;
            Assert.False(script.Applied);
            Assert.Contains(why, script.Condition, StringComparison.Ordinal);
            Assert.Contains("a first visit does not take it", ambient.Describe(), StringComparison.Ordinal);

            // ⛔ Control: the alternative.
            Assert.NotEqual((r, g, b), (script.Value.Red, script.Value.Green, script.Value.Blue));
        }

        Assert.Equal(0x80, BosLevelAmbient.Of(Record("CRATER_2", 40, 40, 40, 0x64)).Script!.Value.Alpha);
    }

    /// <summary>
    ///     ⚑ A matching key whose record holds another A than the verified retail record is still overridden, and says so.
    /// </summary>
    [Fact]
    public void Of_ReportsARecordThatDiffersFromTheVerifiedOne()
    {
        var ambient = BosLevelAmbient.Of(Record("DOCKS_3", 40, 40, 60, 0x50));

        Assert.Equal(0x80, ambient.Alpha);
        Assert.False(ambient.RecordMatchesScript);
        Assert.Contains("this record differs", ambient.Describe(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The table reproduces V-LIGHT's first-visit start state on all 54 PS2 levels (the Xbox's records and scripts are
    ///     the same): A on every level, the color on every level but CARB_5, where V-LIGHT leaves the record and states
    ///     the ramp beside it while the table takes the ramp's end, (126, 126, 126); A is 0x80 at every point of it.
    ///     ⛔ Control: the comparison can fail: the records alone (the V-ALPHA reading of the color) disagree with
    ///     V-LIGHT's start color on exactly 10 levels.
    /// </summary>
    [Fact]
    public void Of_ReproducesTheVLightFirstVisitStartState()
    {
        var failures = new List<string>();
        foreach (var row in VLightStartState)
        {
            var ambient = BosLevelAmbient.Of(Record(row.LongName, (byte)row.R, (byte)row.G, (byte)row.B, (byte)row.A));
            var expected = row.LongName == "CARB_5" ? (126, 126, 126) : (row.StartR, row.StartG, row.StartB);
            if (ambient.Alpha != row.StartA || Start(ambient) != expected)
            {
                failures.Add($"{row.Code}: {ambient.Describe()}");
            }
        }

        Assert.Empty(failures);

        // ⛔ Control: the records' colors.
        Assert.Equal(10, VLightStartState.Count(static row =>
            (row.R, row.G, row.B, row.A) != (row.StartR, row.StartG, row.StartB, row.StartA)));
    }

    /// <summary>
    ///     ⚑ The table holds sixteen levels with distinct keys, eleven applied, four of them changing A (DOCKS_1, DOCKS_2,
    ///     DOCKS_3, MILL_2); every key is the long name's name hash and every entry names its calls, condition and site.
    /// </summary>
    [Fact]
    public void Scripts_HoldSixteenDistinctLevels()
    {
        var scripts = BosLevelAmbient.Scripts;

        Assert.Equal(16, scripts.Count);
        Assert.Equal(16, scripts.Select(static script => script.Key).Distinct().Count());
        Assert.Equal(11, scripts.Count(static script => script.Applied));
        Assert.Equal(["DOCKS_1", "DOCKS_2", "DOCKS_3", "MILL_2"], scripts
            .Where(static script => script.Applied && script.Value.Alpha != script.RecordAlpha)
            .Select(static script => script.LongName).ToArray());
        Assert.All(scripts, static script =>
        {
            Assert.Equal(BosNameHash.Compute(script.LongName), script.Key);
            Assert.False(string.IsNullOrWhiteSpace(script.Calls));
            Assert.False(string.IsNullOrWhiteSpace(script.Condition));
            Assert.Contains("site 0x", script.Sites, StringComparison.Ordinal);
        });
    }

    /// <summary>The start color as ints.</summary>
    private static (int Red, int Green, int Blue) Start(BosLevelAmbient ambient)
    {
        return (ambient.StartRed, ambient.StartGreen, ambient.StartBlue);
    }

    /// <summary>The start color as bytes.</summary>
    private static (byte Red, byte Green, byte Blue) StartBytes(BosLevelAmbient ambient)
    {
        return (ambient.StartRed, ambient.StartGreen, ambient.StartBlue);
    }

    /// <summary>A level record keyed by <paramref name="longName" /> whose <c>+0xD0..+0xD3</c> hold the given bytes.</summary>
    private static BosLevelRecord Record(string longName, byte red, byte green, byte blue, byte alpha)
    {
        var payload = BosLevelFixture.LevelRecord(BosNameHash.Compute(longName), []);
        payload[BosLevelAmbient.ColorOffset] = red;
        payload[BosLevelAmbient.ColorOffset + 1] = green;
        payload[BosLevelAmbient.ColorOffset + 2] = blue;
        payload[BosLevelAmbient.AlphaOffset] = alpha;
        return BosLevelRecord.Parse(payload, longName + ".DDF");
    }
}
