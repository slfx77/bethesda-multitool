using BethesdaMultitool.Core.Semantic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>
///     The order of a Morrowind folder (<see cref="Tes3LoadOrderRule" />, ours): dependency, then modification time in
///     whole seconds, then the release order of the game's own masters, then ordinal name; each adjacent pair with the
///     key that decided it. Synthetic files, no disk.
/// </summary>
public sealed class Tes3LoadOrderRuleTests
{
    private static readonly string[] Morrowind = ["Morrowind.esm"];
    private static readonly string[] NoMasters = [];
    private static readonly DateTime Noon = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    ///     The Steam install's three masters, written within 0.37 s (2026-06-15 18:47:11.000, .005, .361, measured
    ///     November 16): Morrowind (dependency), Tribunal, Bloodmoon (same second: release order). Near miss: the
    ///     sub-second times, which give Bloodmoon, Morrowind, Tribunal.
    /// </summary>
    [Fact]
    public void TheSteamInstallLoadsMorrowindTribunalBloodmoon()
    {
        var at = new DateTime(2026, 6, 15, 18, 47, 11, DateTimeKind.Utc);
        var result = Resolve(
            Candidate("Bloodmoon.esm", true, Morrowind, at.AddTicks(7_233)),
            Candidate("Morrowind.esm", true, NoMasters, at.AddTicks(53_577)),
            Candidate("Tribunal.esm", true, Morrowind, at.AddTicks(3_618_502)));

        AssertOrder(result, ["Morrowind.esm", "Tribunal.esm", "Bloodmoon.esm"],
            [Tes3LoadOrderKey.Dependency, Tes3LoadOrderKey.ReleaseOrder]);
    }

    /// <summary>An expansion older than its master still loads after it. Near miss: time first.</summary>
    [Fact]
    public void DependencyBeatsTime()
    {
        var result = Resolve(
            Candidate("Bloodmoon.esm", true, Morrowind, Noon.AddYears(-1)),
            Candidate("Morrowind.esm", true, NoMasters, Noon));

        AssertOrder(result, ["Morrowind.esm", "Bloodmoon.esm"], [Tes3LoadOrderKey.Dependency]);
    }

    /// <summary>Two files in the same second tie and fall to release order. Near miss: sub-second time.</summary>
    [Fact]
    public void TheSameSecondFallsToReleaseOrder()
    {
        var result = Resolve(
            Candidate("Bloodmoon.esm", true, NoMasters, Noon.AddMilliseconds(100)),
            Candidate("Tribunal.esm", true, NoMasters, Noon.AddMilliseconds(900)));

        AssertOrder(result, ["Tribunal.esm", "Bloodmoon.esm"], [Tes3LoadOrderKey.ReleaseOrder]);
    }

    /// <summary>Two seconds apart, time decides even against release order. Near miss: release order first.</summary>
    [Fact]
    public void TwoSecondsApartFollowTime()
    {
        var result = Resolve(
            Candidate("Tribunal.esm", true, NoMasters, Noon.AddSeconds(2)),
            Candidate("Bloodmoon.esm", true, NoMasters, Noon));

        AssertOrder(result, ["Bloodmoon.esm", "Tribunal.esm"], [Tes3LoadOrderKey.ModificationTime]);
    }

    /// <summary>A plugin loads after the masters, even an older one. Near miss: time across the two kinds.</summary>
    [Fact]
    public void APluginLoadsAfterTheMasters()
    {
        var result = Resolve(
            Candidate("Mod.esp", false, NoMasters, Noon.AddYears(-5)),
            Candidate("Alpha.esm", true, NoMasters, Noon));

        AssertOrder(result, ["Alpha.esm", "Mod.esp"], [Tes3LoadOrderKey.MasterBeforePlugin]);
    }

    /// <summary>Names outside the game's own masters, in one second, fall to ordinal name.</summary>
    [Fact]
    public void OtherNamesFallToOrdinalName()
    {
        var result = Resolve(
            Candidate("Zeta.esm", true, NoMasters, Noon),
            Candidate("Alpha.esm", true, NoMasters, Noon.AddMilliseconds(500)));

        AssertOrder(result, ["Alpha.esm", "Zeta.esm"], [Tes3LoadOrderKey.Name]);
    }

    /// <summary>
    ///     A named master absent from the folder is reported and does not hold its file back: the later keys place
    ///     it. Near miss: the file waiting forever, or dropped.
    /// </summary>
    [Fact]
    public void AMissingMasterIsReportedAndTheFileKeepsItsPlace()
    {
        var result = Resolve(
            Candidate("Mod.esm", true, ["Absent.esm"], Noon),
            Candidate("Morrowind.esm", true, NoMasters, Noon.AddSeconds(5)));

        AssertOrder(result, ["Mod.esm", "Morrowind.esm"], [Tes3LoadOrderKey.ModificationTime]);
        Assert.Equal(["Absent.esm"], result.MissingMasters);
    }

    private static Tes3LoadOrderCandidate Candidate(string name, bool isMaster, string[] masters, DateTime modified)
    {
        return new Tes3LoadOrderCandidate(name, isMaster, masters, modified);
    }

    private static Tes3LoadOrderResult Resolve(params Tes3LoadOrderCandidate[] files)
    {
        return Tes3LoadOrderRule.Resolve([.. files]);
    }

    private static void AssertOrder(Tes3LoadOrderResult result, string[] names, Tes3LoadOrderKey[] keys)
    {
        Assert.Equal(names, result.Order.Select(file => file.FileName));
        Assert.Equal(keys, result.DecidingKeys);
    }
}
