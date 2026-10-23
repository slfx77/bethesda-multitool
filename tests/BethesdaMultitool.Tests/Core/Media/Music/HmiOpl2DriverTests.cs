using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using Xunit;
using static BethesdaMultitool.Tests.Core.Media.Music.HmiOpl2DriverFixture;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     <see cref="HmiOpl2Driver" />'s rules (fmmidi.com, read and verified: TestOutput/re-batch-20261022/
///     fm-driver-rules/REPORT.md rules 1.1 to 1.13; the prototype's D1 to D14) on MADE-UP tables and banks
///     (<see cref="HmiOpl2DriverFixture" />; the real ones are install data, pinned in HmiOpl2DriverRetailTests). Each
///     expected write was derived by hand from the rule text (the package's receipts/scripts/driver_synthetic.py
///     recomputes the load-bearing values from the rules alone, without the model, and asserts the validated Python
///     prototype gives the same: receipts/out/driver_synthetic.txt), and each test names the near miss it rules out,
///     computed here from the near miss's own rule: the ones capture E's DRO scored (highest free voice, no shared
///     kill slots, the linear law, a CC 7 of 128 read as 0) and the ones the driver report scored (CC 121 keeping the
///     volume, CC 123 respecting sustain, d not recomputed, the drum record's own connection, the first matching voice
///     only).
/// </summary>
public sealed class HmiOpl2DriverTests
{
    // melodic record 0 converted (hand, from the raw fields): M20 66, M40 63, M60 EF, M80 59, C0 0A, ME0 01, C20 B6,
    // C40 99, C60 D3, C80 A7, CE0 02
    private const int Record0Carrier40 = 0x99;
    private const int Record0Modulator40 = 0x63;

    [Fact]
    public void Fixture_IsTheMadeUpDataThePrototypeRan()
    {
        Assert.Equal(ImageSha256, Sha256(ImageBytes()));
        Assert.Equal(HotImageSha256, Sha256(ImageBytes(hot: true)));
        Assert.Equal(MelodicSha256, Sha256(BankBytes(drum: false)));
        Assert.Equal(DrumSha256, Sha256(BankBytes(drum: true)));
    }

    [Fact]
    public void Boot_WritesTheTestRegisterOnce_ThenB0ToB8AndBdTwice_AndNever0x08()
    {
        // D2 (0x1C59..0x1C65 once; 0x1CB4 from 0x1C77 and 0xA39): report 1.12's corrected count, 21 writes
        var driver = Run([]);
        var boot = driver.Writes.Select(static w => $"{w.Register:X2}={w.Value:X2}").ToList();
        var expected = new List<string> { "01=20" };
        for (var pass = 0; pass < 2; pass++)
        {
            expected.AddRange(Enumerable.Range(0, 9).Select(static v => $"B{v}=00"));
            expected.Add("BD=C0");
        }

        Assert.Equal(expected, boot);
        Assert.All(driver.Writes, static w => Assert.Equal(HmiOpl2Driver.BootTick, w.Tick));
        Assert.All(driver.Writes, static w => Assert.Equal(OplWriteCause.Init, w.Cause));

        // near miss: 0x01 written with each pass (the report's earlier reading) would write it twice
        Assert.Single(driver.Writes, static w => w.Register == 0x01);
        Assert.DoesNotContain(driver.Writes, static w => w.Register == 0x08);

        // the Init phase on a fresh driver writes nothing (no voice sounds); A1 is logged
        Assert.Equal(1, driver.Log.Count(HmiOpl2DriverLogKey.FirstSong));
    }

    [Fact]
    public void NoteOn_FmRecord_KillsInstrumentLevelThenFrequency_InTheDriversOrder()
    {
        // D6 voice 0 (slots 0 and 3), D7 kill x5 (fresh shadows: 0x0F), D8 the record, D9 the carrier TL, D10 F[48]
        var driver = Run([M(1, 0x90, 60, 100)]);
        var expected = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            expected.Add($"1:{2 * i} 83=0F");
            expected.Add($"1:{2 * i + 1} 80=0F");
        }

        expected.AddRange(
        [
            "1:10 20=66", "1:11 40=63", "1:12 60=EF", "1:13 80=59", "1:14 C0=0A", "1:15 E0=01", "1:16 23=B6",
            "1:17 63=D3", "1:18 83=A7", "1:19 E3=02", "1:20 43=9A", "1:21 A0=50", "1:22 B0=11", "1:23 B0=31",
        ]);
        Assert.Equal(expected, SongWrites(driver));
        var causes = driver.Writes.Where(static w => w.Tick == 1).Select(static w => w.Cause).ToList();
        Assert.Equal(OplWriteCause.KillCarrier, causes[0]);
        Assert.Equal(OplWriteCause.KillModulator, causes[1]);
        Assert.Equal(
        [
            OplWriteCause.RestoreModulator20, OplWriteCause.RestoreModulator40, OplWriteCause.RestoreModulator60,
            OplWriteCause.RestoreModulator80, OplWriteCause.RestoreC0, OplWriteCause.RestoreModulatorE0,
            OplWriteCause.RestoreCarrier20, OplWriteCause.RestoreCarrier60, OplWriteCause.RestoreCarrier80,
            OplWriteCause.RestoreCarrierE0, OplWriteCause.LevelCarrier, OplWriteCause.FrequencyA0,
            OplWriteCause.FrequencyKeyOff, OplWriteCause.FrequencyKeyOn,
        ], causes.Skip(10));

        // D9 by hand: x = ((127 << 7) / 127 x 100) >> 7 = 100, V = vol[50] = 2, TL = (8192 - 124 x (64 - 25)) >> 7 =
        // 26 | KSL 0x80 = 0x9A. Near misses: the linear law (V = 63 - x / 2 = 13: 0xA0) and velocity ignored (0x99)
        Assert.Equal(0x9A, TotalLevel(Volume(50), Record0Carrier40));
        Assert.NotEqual(0x9A, TotalLevel(63 - 50, Record0Carrier40));
        Assert.NotEqual(0x9A, TotalLevel(Volume(LevelIndex(127, 127) >> 1), Record0Carrier40));
        Assert.Equal(1, driver.Log.Count(HmiOpl2DriverLogKey.VolumeFromCc121));
        Assert.Equal(1, driver.Log.Count(HmiOpl2DriverLogKey.RetuneGate));
    }

    [Fact]
    public void Voice_TheLowestFreeVoice_NotTheHighestRoundRobinOrMostRecentlyFreed()
    {
        // D6 (0x1ED7): voices 0, 1, 2 keyed; 0 then 1 freed; the next note takes 0
        var driver = Run(
        [
            M(1, 0x90, 60, 100), M(1, 0x90, 62, 100), M(1, 0x90, 64, 100), M(2, 0x80, 60, 0), M(3, 0x80, 62, 0),
            M(4, 0x90, 65, 100),
        ]);
        var note = driver.Writes.Where(static w => w.Tick == 4).ToList();
        Assert.All(note, static w => Assert.Equal(0, w.Voice));
        Assert.Equal(["43=9A", "A0=C1", "B0=11", "B0=31"], RegisterValues(driver, 4).TakeLast(4));

        // near misses: highest free (voice 8), round-robin after voice 2 (voice 3), most recently freed (voice 1)
        Assert.DoesNotContain(note, static w => w.Register is 0xA8 or 0xA3 or 0xA1);
        Assert.Equal("83=AF", RegisterValues(driver, 4)[0]); // the kill reads the carrier's programmed SL|RR (A7 | 0F)
    }

    [Fact]
    public void Steal_TakesTheFirstUnbentChannelsLowestVoice_ThenFallsBackToChannelMod9()
    {
        // D6 steal (0x1ED7..0x1F7B; 1.5): channel 1 holds voices 0-4 and bends (flag set, center: the re-tune writes
        // A0/B0 again); channel 2 holds 5-8. A note on channel 3 takes voice 5 (channel 2's lowest), keyed off first
        var messages = new List<(long, byte[])>();
        messages.AddRange(Enumerable.Range(60, 5).Select(static k => M(1, 0x91, (byte)k, 100)));
        messages.AddRange(Enumerable.Range(60, 4).Select(static k => M(1, 0x92, (byte)k, 100)));
        messages.AddRange([M(2, 0xE1, 0, 64), M(3, 0x93, 72, 100), M(4, 0xE2, 0, 64), M(4, 0xE3, 0, 64),
            M(5, 0x9C, 48, 100)]);
        var driver = Run(messages);

        Assert.Equal(["A0=50", "B0=31", "A1=65", "B1=31", "A2=7A", "B2=31", "A3=90", "B3=31", "A4=A8", "B4=31"],
            RegisterValues(driver, 2));
        var steal = driver.Writes.Where(static w => w.Tick == 3).ToList();
        Assert.Equal(new OplWrite(3, 0, 0xB5, 0x11, OplWriteCause.StealKeyOff, 5), steal[0]);
        Assert.All(steal, static w => Assert.Equal(5, w.Voice));

        // every holding channel (1, 2, 3) has bent: a note on channel 12 takes voice 12 - 9 = 3
        var fallback = driver.Writes.Where(static w => w.Tick == 5).ToList();
        Assert.Equal(new OplWrite(5, 0, 0xB3, 0x11, OplWriteCause.StealKeyOff, 3), fallback[0]);
        Assert.Equal(2, driver.Log.Count(HmiOpl2DriverLogKey.Steal));

        // near misses: the search without the flag filter, the oldest voice and voice 0 all take voice 0; "voice =
        // the new note's channel" and "channel mod 9" take voice 3 for the channel 3 note (on channel 5 both would
        // have taken voice 5, as the rule does)
        Assert.DoesNotContain(steal, static w => w.Voice == 0);
        Assert.DoesNotContain(steal, static w => w.Voice == 3);
        Assert.DoesNotContain(fallback, static w => w.Voice == 0);
    }

    [Fact]
    public void Kill_SharedSlots16To21_LastWriterWins()
    {
        // D7 (1.12): voice 6's slots 16 and 19 share bytes with the F-number-low shadows of voices 0 and 3
        var driver = Run(
        [
            M(1, 0x90, 60, 100), M(1, 0x90, 62, 100), M(1, 0x90, 64, 100), M(1, 0x90, 65, 100), M(1, 0x90, 67, 100),
            M(1, 0x90, 69, 100), M(2, 0x90, 71, 100), M(3, 0x80, 71, 0), M(4, 0x90, 72, 100), M(5, 0x80, 60, 0),
            M(6, 0x90, 61, 100), M(7, 0x80, 72, 0), M(8, 0x90, 73, 100),
        ]);

        // tick 2: voice 6 never programmed: carrier 0x93 = voice 3's A0 (key 65: C1) | 0F, modulator 0x90 = voice 0's
        // A0 (50) | 0F; near miss "no shared slots": both 0F
        Assert.Equal(["93=CF", "90=5F"], RegisterValues(driver, 2).Take(2));

        // tick 4: voice 6's programming wrote both bytes last: C80 A7 | 0F, M80 59 | 0F
        Assert.Equal(["93=AF", "90=5F"], RegisterValues(driver, 4).Take(2));

        // tick 8: voice 0 re-keyed at tick 6 (key 61: A0 65) after voice 6's programming: modulator 65 | 0F
        Assert.Equal(["93=AF", "90=6F"], RegisterValues(driver, 8).Take(2));
        Assert.Equal(10, driver.Writes.Count(static w => w.Tick == 8 && w.Cause is OplWriteCause.KillCarrier
            or OplWriteCause.KillModulator));
    }

    [Fact]
    public void Level_ACc7Of128LevelsAs127_NotAs0()
    {
        // D9: (129 x v) >> 7 == v below 128; near miss: 128 through a 7-bit mask is 0 (x 0, V 62: TL 0xBE)
        var driver = Run([M(1, 0xB0, 7, 127), M(1, 0x90, 60, 100), M(2, 0x80, 60, 0), M(3, 0xB0, 7, 128),
            M(3, 0x90, 60, 100)]);
        var carrier = driver.Writes.Where(static w => w.Cause == OplWriteCause.LevelCarrier).Select(static w => w.Value)
            .ToList();
        Assert.Equal(2, carrier.Count);
        Assert.All(carrier, static level => Assert.Equal(0x9A, level));
        Assert.Equal(0xBE, TotalLevel(Volume(0), Record0Carrier40));
        Assert.DoesNotContain((byte)0xBE, carrier);
        Assert.Equal(1, driver.Log.Count(HmiOpl2DriverLogKey.DataByte128));
        Assert.Equal(1, driver.Log.Details(HmiOpl2DriverLogKey.DataByte128)["CC 7"]);
    }

    [Fact]
    public void Level_AnAdditiveRecordLevelsItsModulatorFirst_NotOnlyTheCarrier()
    {
        // D8/D9 (1.1, 1.2): program 3 has connection 1: C0 = FB << 1 | 1 = 01; at velocity 40 (x 40, V 28) the
        // modulator 0x38 becomes 0x3B and the carrier 0x68 becomes 0x72; near miss "modulator never scaled": no 0x40
        var driver = Run([M(1, 0xC1, 3), M(1, 0x91, 60, 40)]);
        var values = RegisterValues(driver, 1);
        Assert.Equal("C0=01", values[14]);
        Assert.Equal(["40=3B", "43=72", "A0=50", "B0=11", "B0=31"], values.TakeLast(5));
        Assert.Equal(0x3B, driver.Writes.Single(static w => w.Cause == OplWriteCause.LevelModulator).Value);
        Assert.Equal(0x3B, TotalLevel(Volume(20), 0x38));
        Assert.Equal(1, driver.Log.Details(HmiOpl2DriverLogKey.AdditiveRecord)["melodic"]);
    }

    [Fact]
    public void Level_AVolumeByteAbove64_IsRefused_NotGuessed()
    {
        // D9: past V = 64 the note-on's and CC 7's forms of the rule differ (0x247E..0x2481); the hot image's V[63]
        // is 65 and velocity 127 at volume 127 reaches index 63
        var refusal = Assert.Throws<NotSupportedException>(() => Run([M(1, 0x90, 60, 127)], hot: true));
        Assert.Contains("Level index 63 reads 65", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Drum_PitchIsTheNameEntrysByte2_NotTheKey()
    {
        // D10 (1.8): key 40's name byte 2 is 44: F[32] = 0xA14; near miss F[key - 12] = F[28] = 0x9A8
        var driver = Run([M(1, 0x99, 40, 100)]);
        Assert.Equal(["A0=14", "B0=0A", "B0=2A"], RegisterValues(driver, 1).TakeLast(3));
        Assert.Equal(0xA14, Frequency(Pitch(40) - 12));
        Assert.NotEqual(0x14, Frequency(40 - 12) & 0xFF);
        Assert.Equal(1, driver.Log.Count(HmiOpl2DriverLogKey.VolumeFromImage)); // channel 9 keeps the image's 127
    }

    [Fact]
    public void Drum_ModulatorFollowsChannel9sMelodicProgram_NotTheDrumRecord()
    {
        // D9 (0x13BC..0x13E0): channel 9 on program 3 (connection 1) levels drum key 40's modulator (its own record
        // has connection 0): D9 over EA; near miss "the drum record's own connection" writes no modulator level
        var additive = Run([M(1, 0xC9, 3), M(1, 0x99, 40, 40)]);
        Assert.Equal(["40=EA", "43=2B"], RegisterValues(additive, 1).TakeLast(5).Take(2));
        Assert.Equal(1, additive.Log.Count(HmiOpl2DriverLogKey.DrumModulator));

        // key 45's own record has connection 1 (C0 09), but channel 9's program 0 is FM: the carrier only
        var fm = Run([M(1, 0x99, 45, 40)]);
        Assert.Equal("C0=09", RegisterValues(fm, 1)[14]);
        Assert.DoesNotContain(fm.Writes, static w => w.Cause == OplWriteCause.LevelModulator);
        Assert.Equal(1, fm.Log.Details(HmiOpl2DriverLogKey.AdditiveRecord)["drum"]);
    }

    [Fact]
    public void Bend_CenterRetuneAndBothDirections_WithTheOctaveBranches()
    {
        // D11 (1.6): a center bend sets the flag; key 58 (n 46, A#): d = F[48] - F[46] = 0x2FC > 0x2CF, so the base
        // becomes (0xC00 + 0x400) | B[1] = 0x112A and d = F[48] - 0x112A = 0x26: at center 0x112A. MSB 96 (k 500):
        // 0x112A + 0x26 x 500 / 1000 = 0x113D. Key 60 re-tuned at MSB 96: F[50] - F[48] = 0x2A: 0x1165. MSB 32 (k
        // 484) down from key 60: F[48] - F[46] = 0x2FC > 0x2CF, so d = (0x150 - B[1]) & 0x3FF = 0x26: 0x113E.
        var driver = Run(
        [
            M(1, 0xE0, 0, 64), M(2, 0x90, 58, 100), M(3, 0xE0, 0, 96), M(4, 0x80, 58, 0), M(5, 0x90, 60, 100),
            M(6, 0xE0, 0, 32),
        ]);
        var bends = driver.Writes.Where(static w => w.Cause is OplWriteCause.BendA0 or OplWriteCause.BendB0)
            .Select(static w => $"{w.Tick}:{w.Register:X2}={w.Value:X2}").ToList();
        Assert.Equal(["2:A0=2A", "2:B0=31", "3:A0=3D", "3:B0=31", "5:A0=65", "5:B0=31", "6:A0=3E", "6:B0=31"], bends);

        // near misses: range 1 (no octave branch at center: F[46] = 0xE54, A0 54), d not recomputed (0x112A + 0x2FC
        // x 500 / 1000 = 0x12A8), no octave branch down (0x1150 - 0x2FC x 484 / 1000 = 0xFDF)
        Assert.Equal(0x2FC, Frequency(48) - Frequency(46));
        Assert.Equal(0x12A8, 0x112A + 0x2FC * 500 / 1000);
        Assert.Equal(0xFDF, Frequency(48) - 0x2FC * 484 / 1000);
        Assert.DoesNotContain("2:A0=54", bends);
        Assert.DoesNotContain("3:A0=A8", bends);
        Assert.DoesNotContain("6:A0=DF", bends);
        Assert.Equal(3, driver.Log.Count(HmiOpl2DriverLogKey.BendNonCenter));
    }

    [Fact]
    public void KeyOff_EveryVoiceOfTheKeyAndChannel_NotTheFirstOnly()
    {
        // D12 (0x1F9E): key 60 struck twice (voices 0 and 1); one note-off releases both
        var driver = Run([M(1, 0x90, 60, 100), M(1, 0x90, 60, 80), M(2, 0x80, 60, 0)]);
        Assert.Equal(["B0=11", "B1=11"], RegisterValues(driver, 2));
        Assert.All(driver.Writes.Where(static w => w.Tick == 2),
            static w => Assert.Equal(OplWriteCause.KeyOff, w.Cause));
    }

    [Fact]
    public void Sustain_HeldNoteOffsPlayLastFirst_AndThe33rdActsAtOnce()
    {
        // D12 (1.9): two note-offs held, CC 64 = 0 plays them last first (voice 1, then voice 0; near miss FIFO)
        var lifo = Run([M(1, 0xB0, 64, 127), M(1, 0x90, 60, 100), M(1, 0x90, 62, 100), M(2, 0x80, 60, 0),
            M(2, 0x80, 62, 0), M(3, 0xB0, 64, 0)]);
        Assert.Empty(RegisterValues(lifo, 2));
        Assert.Equal(["B1=11", "B0=11"], RegisterValues(lifo, 3));
        Assert.Equal(2, lifo.Log.Count(HmiOpl2DriverLogKey.Sustain));

        // 32 note-offs of silent keys fill channel 0's queue; the 33rd (key 60, voice 0) acts at once; near miss an
        // unbounded queue would hold it to tick 35
        var messages = new List<(long, byte[])> { M(1, 0x90, 60, 100), M(1, 0xB0, 64, 127) };
        messages.AddRange(Enumerable.Range(0, 32).Select(static i => M(2 + i, 0x80, (byte)(90 + i), 0)));
        messages.AddRange([M(34, 0x80, 60, 0), M(35, 0xB0, 64, 0)]);
        var overflow = Run(messages);
        Assert.Equal(["B0=11"], RegisterValues(overflow, 34));
        Assert.Empty(RegisterValues(overflow, 35));
        Assert.Equal(32, overflow.Log.Count(HmiOpl2DriverLogKey.Sustain));
        Assert.Equal(1, overflow.Log.Count(HmiOpl2DriverLogKey.SustainOverflow));
    }

    [Fact]
    public void Cc121_ResetsTheVolumeTo127_NotKeepingTheLastCc7()
    {
        // D13 (1.3): CC 7 64 then CC 121: the next note levels at 127 (0x9A); near miss "CC 7 kept" levels at 64
        // (x 50, V 11: 0xA6)
        var driver = Run([M(1, 0xB0, 7, 64), M(2, 0xB0, 121, 0), M(3, 0x90, 60, 100)]);
        Assert.Equal("43=9A", RegisterValues(driver, 3)[20]);
        Assert.Equal(0xA6, TotalLevel(Volume(LevelIndex(64, 100) >> 1), Record0Carrier40));
    }

    [Fact]
    public void Cc121_OnChannelCSetsVoiceCsVelocityTo127_WhateverThatVoicePlays()
    {
        // D13 (1.3 quirk): the store at 0x274C + 4c lands in the voice-velocity array. A channel 3 note at velocity 50
        // takes voice 0; CC 121 on channel 0 sets voice 0's velocity to 127; CC 7 = 100 on channel 3 re-levels voice 0
        // at velocity 127 (x 99: 0x9A); near miss "the velocity kept" (x 39: 0xAB)
        var driver = Run([M(1, 0x93, 60, 50), M(2, 0xB0, 121, 0), M(3, 0xB3, 7, 100)]);
        Assert.Equal(["43=9A"], RegisterValues(driver, 3));
        Assert.Equal(OplWriteCause.VolumeCarrier, driver.Writes[^1].Cause);
        Assert.Equal(0xAB, TotalLevel(Volume(LevelIndex(100, 50) >> 1), Record0Carrier40));
    }

    [Fact]
    public void Cc123_KeysOffTheChannelsVoices_IgnoringSustain()
    {
        // D13 (1.4): sustain held, CC 123 releases both voices at once; near miss "respects sustain" writes nothing
        var driver = Run([M(1, 0x90, 60, 100), M(1, 0x90, 62, 100), M(1, 0xB0, 64, 127), M(2, 0xB0, 123, 0)]);
        Assert.Equal(["B0=11", "B1=11"], RegisterValues(driver, 2));
        Assert.All(driver.Writes.Where(static w => w.Tick == 2),
            static w => Assert.Equal(OplWriteCause.AllNotesOffKeyOff, w.Cause));
        Assert.Equal(2, driver.Log.Count(HmiOpl2DriverLogKey.Cc123Live));
    }

    [Fact]
    public void ProgramChange_UnderAVoice_ALaterCc7TestsTheNewProgramsConnection()
    {
        // D5 (1.10): program 3 (connection 1) stored under a program 0 voice; CC 7 = 100 (x 78, V 9) re-levels the
        // modulator over program 0's TL shadow (0x63: 0x67) and the carrier (0x9E); near miss "the old program": no
        // modulator write
        var driver = Run([M(1, 0x90, 60, 100), M(2, 0xC0, 3), M(3, 0xB0, 7, 100)]);
        Assert.Empty(RegisterValues(driver, 2));
        Assert.Equal(["40=67", "43=9E"], RegisterValues(driver, 3));
        Assert.Equal(0x67, TotalLevel(Volume(LevelIndex(100, 100) >> 1), Record0Modulator40));
        Assert.Equal(1, driver.Log.Count(HmiOpl2DriverLogKey.ProgramLive));
        Assert.Equal(1, driver.Log.Count(HmiOpl2DriverLogKey.Cc7Live));
    }

    [Fact]
    public void IgnoredMessages_WriteNothing_AndAreLoggedByKind()
    {
        // D4/D13/D14: CC 11, poly aftertouch and channel pressure change nothing (1.7); a drum bend is ignored
        var driver = Run([M(1, 0x90, 60, 100), M(2, 0xB0, 11, 64), M(2, 0xA0, 60, 64), M(2, 0xD0, 64),
            M(3, 0xE9, 0, 80)]);
        Assert.Empty(RegisterValues(driver, 2));
        Assert.Empty(RegisterValues(driver, 3));
        Assert.Equal(1, driver.Log.Details(HmiOpl2DriverLogKey.IgnoredController)["CC 11"]);
        Assert.Equal(1, driver.Log.Details(HmiOpl2DriverLogKey.IgnoredStatus)["status 0xA0"]);
        Assert.Equal(1, driver.Log.Details(HmiOpl2DriverLogKey.IgnoredStatus)["status 0xD0"]);
        Assert.Equal(1, driver.Log.Count(HmiOpl2DriverLogKey.IgnoredDrumBend));
    }

    [Fact]
    public void UnconvertedRecord125_PlaysItsRawBytes_AndARecordPastTheBankIsRefused()
    {
        // D3 (0xD68..0xD7A): record 125 is not converted; the driver writes its raw AdLib fields as register bytes
        var driver = Run([M(1, 0xC0, 125), M(1, 0x90, 60, 100)]);
        Assert.Equal(["20=01", "40=02", "60=0D", "80=02", "C0=00", "E0=02", "23=00", "63=0E", "83=04", "E3=03"],
            RegisterValues(driver, 1).Skip(10).Take(10));
        Assert.Equal(2, driver.Log.Details(HmiOpl2DriverLogKey.UnconvertedRecord)["melodic"]);

        var refusal = Assert.Throws<NotSupportedException>(() => Run([M(1, 0xC0, 0x80), M(1, 0x90, 60, 100)]));
        Assert.Contains("record 128 is past", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Play_OrdersByTickPhaseOrderSub_AndBootsWithTheInitPhase()
    {
        // HmiPlayback.Messages in any order: Play sorts them as the engine sends them and boots with the Init phase
        var init = InitPhase();
        var song = new List<HmiPlayedMessage>
        {
            new(2, HmiPlayer.ReleasePhase, 1, 0, [0x90, 60, 0]),
            new(1, HmiPlayer.TrackPhase, 0, 0, [0x90, 60, 100]),
            new(2, HmiPlayer.TrackPhase, 2, 0, [0x90, 62, 100]),
        };
        var played = HmiOpl2Driver.Play(Image(), Melodic(), Drum(), [.. song, .. init]);
        var expected = Run([M(1, 0x90, 60, 100), M(2, 0x90, 60, 0), M(2, 0x90, 62, 100)]);
        Assert.Equal(expected.Writes, played.Writes);

        // near miss: the list order as given (the release after the note it follows) keys voice 1, not voice 0
        Assert.Equal(0, played.Writes.Last(static w => w.Cause == OplWriteCause.FrequencyKeyOn).Voice);
    }

    [Fact]
    public void Refusals_AreNamed()
    {
        Assert.Contains("shorter than its status",
            Assert.Throws<NotSupportedException>(() => Run([M(1, 0x90, 60)])).Message, StringComparison.Ordinal);
        var bytes = ImageBytes();
        bytes[0x2EE5] = 22;
        Assert.Contains("past the 22 operator offsets",
            Assert.Throws<NotSupportedException>(() => new HmiOpl2Driver(HmiDriverImage.FromImage(bytes), Melodic(),
                Drum())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Boot_ASecondBootIsRefused()
    {
        // every bank load after the first is the drum one (D3): a second boot would load MELODIC.BNK as the drum bank
        var driver = Run([M(1, 0x90, 60, 100)]);
        var writes = driver.Writes.Count;
        var refusal = Assert.Throws<InvalidOperationException>(() => driver.Boot(InitPhase()));
        Assert.Contains("already booted", refusal.Message, StringComparison.Ordinal);
        Assert.Equal(writes, driver.Writes.Count);
    }

    [Theory]
    [InlineData(HmiDriverImage.ChannelVolumeArray + 4 * 5, "channel volume is 256")]
    [InlineData(HmiDriverImage.VoiceVelocityArray + 4 * 8, "voice velocity is 256")]
    public void Constructor_AnInitialChannelVolumeOrVoiceVelocityAboveAByte_IsRefused(uint offset, string message)
    {
        // the level rule (D9) is stated for byte values; 0xFF is the largest the image may hold
        var bytes = ImageBytes();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)offset), 0xFF);
        Assert.Empty(new HmiOpl2Driver(HmiDriverImage.FromImage(bytes), Melodic(), Drum()).Writes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)offset), 0x100);
        var refusal = Assert.Throws<NotSupportedException>(() =>
            new HmiOpl2Driver(HmiDriverImage.FromImage(bytes), Melodic(), Drum()));
        Assert.Contains(message, refusal.Message, StringComparison.Ordinal);
    }

    // D9 by hand: x from a volume and a velocity
    private static int LevelIndex(int volume, int velocity)
    {
        return ((volume << 7) / 127 * velocity >> 7) & 0xFF;
    }

    // D9 by hand: the TL byte for a volume-table byte V over a TL shadow
    private static int TotalLevel(int volumeByte, int shadow)
    {
        var total = (0x2000 - ((64 - volumeByte) << 1) * (64 - (shadow & 0x3F))) >> 7;
        return (total & 0xFF) | (shadow & 0xC0);
    }
}
