using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     <see cref="BosPs2Sound" /> over hand-built sections (<see cref="BosPs2SoundFixture" />), whose samples are known
///     exactly: the rate and channels each form gets, where a sound ends, which side of a stereo stream is the left
///     one, and the sections that are refused.
/// </summary>
public sealed class BosPs2SoundTests
{
    /// <summary>
    ///     A mono stream of 130 audible blocks, two units long: the zero block and the audible ones are the sound (131
    ///     times 28 samples), the end mark and the fill are not, and it plays at pitch 0x7FE.
    /// </summary>
    [Fact]
    public void MonoStream_PlaysAtTheSpeechSlotsPitchAndStopsBeforeItsMark()
    {
        var section = BosPs2SoundFixture.Mono(130, 1);

        var sound = Read(section, "ruby_idle_01.va1");
        var samples = sound.Decode(TestContext.Current.CancellationToken);

        Assert.Equal(4096, section.Length);
        Assert.Equal((true, 1, (bool?)false, 23976.5625, 23977),
            (sound.IsStream, sound.Channels, sound.Loops, sound.ExactSampleRate, sound.SampleRate));
        Assert.Equal((131 * 28, 131 * 28), (sound.FrameCount, samples.Length));
        Assert.Equal(131 * 28 / 23976.5625, sound.DurationSeconds);
        Assert.All(samples.Take(28), static sample => Assert.Equal(0, sample));
        Assert.All(samples.Skip(28), static sample => Assert.Equal(4096, sample));
    }

    /// <summary>
    ///     A stereo stream of 100 audible blocks a side, so each side crosses its 64-block unit: 48,000 Hz, and the
    ///     bytes the stream opens with are the RIGHT channel. Near miss: the sides in stored order, which swaps them.
    /// </summary>
    [Fact]
    public void StereoStream_OpensWithItsRightSide()
    {
        var section = BosPs2SoundFixture.Stereo(100, 2, 15);

        var sound = Read(section, "mx_main_menu.va1");
        var samples = sound.Decode(TestContext.Current.CancellationToken);

        Assert.Equal((true, 2, (bool?)false, 48000d),
            (sound.IsStream, sound.Channels, sound.Loops, sound.ExactSampleRate));
        Assert.Equal((101 * 28, 101 * 28 * 2), (sound.FrameCount, samples.Length));
        Assert.Equal(0xFF, section[18]);
        for (var frame = 28; frame < sound.FrameCount; frame++)
        {
            Assert.Equal((8192, -4096), (samples[frame * 2], samples[frame * 2 + 1]));
        }
    }

    /// <summary>A loop's last block carries flag 3 and is audio, in one channel and in two.</summary>
    [Fact]
    public void Loops_KeepTheirLastBlock()
    {
        var mono = Read(BosPs2SoundFixture.Mono(10, 3, true), "a.va1");
        var stereo = Read(BosPs2SoundFixture.Stereo(70, 3, 4, true), "b.va1");

        Assert.Equal(((bool?)true, 1, 11 * 28), (mono.Loops, mono.Channels, mono.FrameCount));
        Assert.Equal(((bool?)true, 2, 71 * 28), (stereo.Loops, stereo.Channels, stereo.FrameCount));
        Assert.Equal(12288, mono.Decode(TestContext.Current.CancellationToken)[^1]);
        Assert.Equal([(short)12288, (short)16384], stereo.Decode(TestContext.Current.CancellationToken)[^2..]);
    }

    /// <summary>A <c>VAGp</c> file plays at its own header's rate, and its end mark is not audio.</summary>
    [Fact]
    public void VagFile_PlaysAtItsHeadersRate()
    {
        var section = BosPs2SoundFixture.Vag(18000, 5, 1);

        var sound = Read(section, "fs_jump.vag");

        Assert.Equal((false, 1, 18000, 6 * 28), (sound.IsStream, sound.Channels, sound.SampleRate, sound.FrameCount));
        Assert.Equal(4096, sound.Decode(TestContext.Current.CancellationToken)[^1]);
        Assert.True(BosPs2Sound.IsHead(section.AsSpan(0, 48), section.Length, "fs_jump.vag"));
        Assert.False(BosPs2Sound.IsHead(section.AsSpan(0, 48), section.Length + 16, "fs_jump.vag"));
    }

    /// <summary>
    ///     What is refused, each a near miss of a stream: two marks that do not lie one unit apart (two sounds in one
    ///     section, the shape of a voice bank), no mark, a filter the SPU2 lacks, and a section that is not whole
    ///     units. The first still has a stream's opening; only its name, <c>.vat</c>, tells a voice bank's head.
    /// </summary>
    [Fact]
    public void OtherSections_AreRefused()
    {
        byte[] bank = [.. BosPs2SoundFixture.Mono(1100, 1), .. BosPs2SoundFixture.Mono(90, 2)];
        var unmarked = BosPs2SoundFixture.Mono(200, 1);
        unmarked[201 * 16 + 1] = 0;
        var foreign = BosPs2SoundFixture.Mono(200, 1);
        foreign[16 * 16] = 0x50;

        Refused(bank, "x", "2 end marks");
        Refused(unmarked, "x", "0 end marks");
        Refused(foreign, "x", "neither a VAGp file nor");
        Refused(BosPs2SoundFixture.Mono(200, 1)[..^16], "x", "neither a VAGp file nor");
        Refused(new byte[4096], "x", "neither a VAGp file nor");
        Assert.True(BosPs2Sound.IsHead(bank.AsSpan(0, BosPs2Sound.HeadLength), bank.Length, "#811BE827"));
        Assert.False(BosPs2Sound.IsHead(bank.AsSpan(0, BosPs2Sound.HeadLength), bank.Length, "lab_bossa.vat"));
        Assert.False(BosPs2Sound.IsHead(bank.AsSpan(0, 80), bank.Length, "#811BE827"));
    }

    /// <summary>A filter past the head's reach is caught when the section is read.</summary>
    [Fact]
    public void AForeignBlockPastTheHead_IsRefusedWhenRead()
    {
        var section = BosPs2SoundFixture.Mono(1100, 1);
        section[1050 * 16] = 0x0D;

        Assert.True(BosPs2Sound.IsHead(section.AsSpan(0, BosPs2Sound.HeadLength), section.Length, "x"));
        Refused(section, "x", "no PS2 encoder writes");
    }

    private static BosPs2Sound Read(byte[] section, string name)
    {
        Assert.True(BosPs2Sound.TryRead(section, name, out var sound, out var error), error);
        Assert.Empty(error);
        Assert.Equal(name, sound.Name);
        return sound;
    }

    private static void Refused(byte[] section, string name, string reason)
    {
        Assert.False(BosPs2Sound.TryRead(section, name, out _, out var error));
        Assert.Contains(reason, error, StringComparison.Ordinal);
    }
}
