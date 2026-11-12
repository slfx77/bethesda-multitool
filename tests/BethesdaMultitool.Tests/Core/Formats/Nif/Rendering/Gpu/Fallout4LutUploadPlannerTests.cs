using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Pins <see cref="Fallout4LutUploadPlanner" /> (FO4-IMGSPACE2 section 4, review F2): GPU volumes are keyed by the
///     table object, never by path, and a library change retires the previous library's volumes.
/// </summary>
public sealed class Fallout4LutUploadPlannerTests
{
    private const string Name = @"Effects\LUTs\Same.dds";

    /// <summary>
    ///     One library, the same table in two slots and over two frames: one upload. Near miss: a planner that uploads
    ///     per slot or per frame.
    /// </summary>
    [Fact]
    public void OneLibrary_TheSameTableUploadsOnce()
    {
        var library = new Fallout4LutLibrary(_ => Fallout4ColorLookupTableTests.BuildStrip(0x40, 0, 24, 256, 16, 0x80));
        var binding = library.Resolve(new Fallout4LutBlend(Name, 0.5f, Name, 0.5f, null, 0f, null, 0f));
        var planner = new Fallout4LutUploadPlanner();

        var first = planner.Plan(library, binding);
        var second = planner.Plan(library, library.Resolve(new Fallout4LutBlend(Name, 0.5f, Name, 0.5f, null, 0f, null, 0f)));

        Assert.Equal(2, first.Uploads.Count);
        Assert.Same(binding[0].Table, first.Uploads[0]);
        Assert.Same(Fallout4ColorLookupTable.Identity, first.Uploads[1]);
        Assert.Empty(first.Retired);
        Assert.Empty(second.Uploads);
        Assert.Empty(second.Retired);
    }

    /// <summary>
    ///     Two libraries whose <c>readRaw</c> return different bytes for the same path: two uploads, and the first
    ///     library's volume is retired when the second library's frame comes; the identity volume is neither uploaded
    ///     again nor retired. Near miss: a cache keyed by path draws the first install's table under the second.
    /// </summary>
    [Fact]
    public void TwoLibraries_TheSamePathUploadsTwiceAndRetiresTheFirst()
    {
        var firstBytes = Fallout4ColorLookupTableTests.BuildStrip(0x40, 0, 24, 256, 16, 0x80);
        var secondBytes = Fallout4ColorLookupTableTests.BuildStrip(0x40, 0, 24, 256, 16, 0x80);
        secondBytes[0x80] = 0x7F;
        var firstLibrary = new Fallout4LutLibrary(_ => firstBytes);
        var secondLibrary = new Fallout4LutLibrary(_ => secondBytes);
        var blend = new Fallout4LutBlend(Name, 0.75f, null, 0.25f, null, 0f, null, 0f);
        var planner = new Fallout4LutUploadPlanner();

        var firstBinding = firstLibrary.Resolve(blend);
        var firstPlan = planner.Plan(firstLibrary, firstBinding);
        var secondBinding = secondLibrary.Resolve(blend);
        var secondPlan = planner.Plan(secondLibrary, secondBinding);

        Assert.NotSame(firstBinding[0].Table, secondBinding[0].Table);
        Assert.Equal(0x7F, secondBinding[0].Table!.Texels[2]);
        Assert.Equal(2, firstPlan.Uploads.Count);
        Assert.Same(firstBinding[0].Table, firstPlan.Uploads[0]);
        Assert.Same(Fallout4ColorLookupTable.Identity, firstPlan.Uploads[1]);
        Assert.Empty(firstPlan.Retired);
        Assert.Same(secondBinding[0].Table, Assert.Single(secondPlan.Uploads));
        Assert.Same(firstBinding[0].Table, Assert.Single(secondPlan.Retired));

        var back = planner.Plan(firstLibrary, firstBinding);
        Assert.Same(firstBinding[0].Table, Assert.Single(back.Uploads));
        Assert.Same(secondBinding[0].Table, Assert.Single(back.Retired));
    }

    /// <summary>
    ///     A target without a library: its named slots are Missing and bind the identity, so the only upload is the
    ///     identity volume, once.
    /// </summary>
    [Fact]
    public void NoLibrary_UploadsOnlyTheIdentityOnce()
    {
        var planner = new Fallout4LutUploadPlanner();
        var binding = Fallout4LutLibrary.ResolveWithoutLibrary(Fallout4LutBlend.Single(Name));

        var first = planner.Plan(null, binding);
        var second = planner.Plan(null, binding);

        Assert.Same(Fallout4ColorLookupTable.Identity, Assert.Single(first.Uploads));
        Assert.Empty(second.Uploads);
        Assert.Empty(second.Retired);
    }
}
