using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData.DayNight;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.DayNight;

/// <summary>
///     Lights a script turns on and off by playing an animation of their model (owner report of December 21: they shone at
///     every hour). The scripts have the shape of New Vegas's own three kinds, with other names and hours.
/// </summary>
public sealed class HourGroupScheduleTests
{
    private const string TwoStates = """
        scn GlowScript
        float t
        Begin GameMode
            if (GetDisabled == 0)
                set t to GetCurrentTime
                if (t > 21 || t < 5)
                    if (IsAnimPlaying Left != 1)
                        PlayGroup Left 0 ; on
                    endif
                elseif t < 21 && t > 5
                    PlayGroup Right 0
                endif
            endif
        End
        """;

    private const string WarmUp = """
        scn SignScript
        short lit
        Begin OnLoad
            PlayGroup Backward 1
        End
        Begin GameMode
            if lit
                if GetCurrentTime < 20 || GetCurrentTime > 23
                    PlayGroup Backward 1
                elseif flicker == 0
                    PlayGroup SpecialIdle 1
                endif
            else
                if GetCurrentTime > 20 && GetCurrentTime < 23
                    PlayGroup Forward 1
                endif
            endif
        End
        """;

    [Fact]
    public void AScriptPlaysOnAtNightAndOffByDay()
    {
        var schedule = Schedule(TwoStates);

        Assert.Equal(["Right"], schedule.GroupsAt(12f));
        Assert.Equal(["Left"], schedule.GroupsAt(22f));
        Assert.Equal(["Left"], schedule.GroupsAt(2f));
        Assert.Same(schedule.GroupsAt(22f), schedule.GroupsAt(2f)); // one stretch around midnight
    }

    [Fact]
    public void ASignThatWarmsUpHoldsBothItsGroups()
    {
        var schedule = Schedule(WarmUp);

        Assert.Equal(["Backward"], schedule.GroupsAt(12f));
        Assert.Equal(["SpecialIdle", "Forward"], schedule.GroupsAt(21.5f));
    }

    [Theory]
    [InlineData("Begin GameMode\nif DoOnce == 0\nPlayGroup Left 0\nelse\nPlayGroup Right 0\nendif\nEnd")] // no hour
    [InlineData("Begin GameMode\nif GetCurrentTime > 20 && Lamp\nLampRef.PlayGroup Left 0\nelse\nLampRef.PlayGroup Right 0\nendif\nEnd")]
    [InlineData("Begin OnActivate\nif GetCurrentTime > 20\nPlayGroup Left 0\nelse\nPlayGroup Right 0\nendif\nEnd")]
    [InlineData("Begin GameMode\nif GetCurrentTime > 20\nPlayGroup Left 0\nendif\nEnd")] // never another state
    public void AScriptThatDoesNotFollowTheHourHasNoSchedule(string script)
    {
        Assert.Null(HourGroupSchedule.Build(HourScheduleScriptParser.ParsePlayGroups(script)));
    }

    [Fact]
    public void AModelSettlesInTheGroupThatRepeats_ElseInTheLast()
    {
        var on = new NifMaterialGlowAnimation(default, 1f, null, null);
        var off = new NifMaterialGlowAnimation(default, 2f, null, null);
        var groups = new NifHourGroups<NifMaterialGlowAnimation>("x",
            new Dictionary<string, bool> { ["Forward"] = false, ["SpecialIdle"] = true, ["Left"] = false, ["Right"] = false },
            new Dictionary<string, NifMaterialGlowAnimation> { ["SpecialIdle"] = on, ["Right"] = off });

        Assert.Same(on, groups.Settled(["SpecialIdle", "Forward"]));
        Assert.Same(off, groups.Settled(["Left", "Right"]));
        Assert.Null(groups.Settled(["Left"])); // plays, but leaves this material alone
        Assert.Null(groups.Settled(["Backward"])); // not in the model
    }

    [Fact]
    public void APlayOnceGroupStandsAtItsEnd_AtAnyClock()
    {
        var clock = new NifControllerClock(1f, 0f, 0f, 0.3f, NifCycleType.Clamp).Settled();
        Assert.Equal((0.3f, 0.3f, 0.3f), (clock.Map(0f), clock.Map(100f), clock.RestTime));
        var loop = new NifControllerClock(1f, 0f, 0f, 2f, NifCycleType.Loop);
        Assert.Equal(loop, loop.Settled());
    }

    [Fact]
    public void AScheduledModelChangesStateWithTheHour_UnlessAnUnscriptedBaseSharesIt()
    {
        var script = new ScriptRecord { FormId = 0x10, SourceText = TwoStates };
        var glow = new ActivatorRecord { FormId = 0x20, ModelPath = @"strip\glow.nif", Script = 0x10 };
        var placed = new PlacedReference { FormId = 0x30, BaseFormId = 0x20, ModelPath = @"strip\glow.nif" };
        var alone = new CellRecord { FormId = 1, PlacedObjects = [placed] };
        var shared = new CellRecord
        {
            FormId = 2,
            PlacedObjects = [placed, placed with { FormId = 0x31, BaseFormId = 0x21, ModelPath = "Strip/GLOW.nif" }]
        };

        var schedule = DayNightRefSchedule.Build([script], [alone], [glow], []);
        var store = new DayNightRefStateStore();
        store.Apply(schedule, 12f);
        var noon = store.Version;
        Assert.Equal(["Right"], store.GroupsOf(@"meshes\strip\glow.nif"));
        store.Apply(schedule, 13f);
        Assert.Equal(noon, store.Version); // the same state redraws nothing
        store.Apply(schedule, 22f);
        Assert.Equal(["Left"], store.GroupsOf(@"MESHES\Strip\Glow.nif"));
        Assert.NotEqual(noon, store.Version);
        Assert.Null(store.GroupsOf(null));

        Assert.Null(DayNightRefSchedule.Build([script], [shared], [glow], []));
    }

    private static HourGroupSchedule Schedule(string script)
    {
        return Assert.IsType<HourGroupSchedule>(
            HourGroupSchedule.Build(HourScheduleScriptParser.ParsePlayGroups(script)));
    }
}
