using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Synthetic Stormhold and Dawnstar installs WITH view pictures, for the 3D scene tests: the two-arm installs of
///     <see cref="TravelsWorldTestData" /> plus the plain pictures of <see cref="TravelsSceneTestPictures" /> (every
///     picture at its specified size, the wall sheets and the gate opaque in known rectangles), as a JAR or as the
///     directory it was unpacked into.
/// </summary>
/// <remarks>
///     <para>
///         <b>Stormhold</b>: <c>floor3.png</c> and <c>newwallsnok.png</c> loose beside the tables. <b>Dawnstar</b>:
///         <c>imgfiles.lmp</c> holds the placeholder <c>icon.png</c> the plain install held, then the five pictures in
///         the order of the game's picture table. The plain pictures compress far below the lump's 65,535-byte member
///         limit (a big-endian u16 length).
///     </para>
///     <para>
///         <b>The art these pictures give</b> (worked out in <c>TravelsSceneArtTests</c>): Stormhold, every map, a wall
///         139 units high with the eye at 139 x 29 / 36 = 111.972 and no gate; Dawnstar's town a wall 133 high, its
///         dungeons a wall 131 high (eye 131 x 30 / 40 = 98.25) and a gate from Y 3 to 131.
///     </para>
///     <para>
///         <b>The one-way install</b> (<see cref="StormholdOneWayDirectory" />): the two-arm rows with map 3's south
///         link removed (<see cref="OneWayRows" />), so map 2 shows map 3 beyond its north edge as a neighbor whose
///         facing edge does not lead back (design d20 D17). The layout still places map 3 through map 2's north link,
///         and map 3's return code 3 still carves its south passage: the generator takes the row's codes, not its
///         links.
///     </para>
///     <para>
///         <b>The hub one-way install</b> (<see cref="StormholdHubOneWayDirectory" />): the two-arm rows with map 2's
///         south link removed (<see cref="HubOneWayRows" />), so the hub shows map 2 beyond its north edge as a
///         neighbor whose facing edge does not lead back, across a hub edge, where the step rule's place (8 cells
///         south of the layout's) is not the layout place. The layout still places map 2 through the hub's north
///         link, and map 2's return code 3 still carves its south passage.
///     </para>
/// </remarks>
internal static class TravelsSceneTestInstalls
{
    /// <summary>The placeholder member the plain Dawnstar lump held.</summary>
    private static readonly byte[] IconPlaceholder = [0x50, 0x48];

    /// <summary>
    ///     The two-arm rows (<see cref="TravelsWorldTestData.TwoArmRows" />) with map 3's south link removed: its row
    ///     becomes [4, -1, -1, -1, 1, 3], so the link from map 2 north into map 3 is one-way.
    /// </summary>
    /// <returns>A new array the caller may change.</returns>
    public static sbyte[][] OneWayRows()
    {
        var rows = TravelsWorldTestData.TwoArmRows();
        rows[2][2] = -1;
        return rows;
    }

    /// <summary>
    ///     The two-arm rows (<see cref="TravelsWorldTestData.TwoArmRows" />) with map 2's south link removed: its row
    ///     becomes [3, 21, -1, -1, 1, 3], so the link from the hub north into map 2 is one-way.
    /// </summary>
    /// <returns>A new array the caller may change.</returns>
    public static sbyte[][] HubOneWayRows()
    {
        var rows = TravelsWorldTestData.TwoArmRows();
        rows[1][2] = -1;
        return rows;
    }

    /// <summary>A Stormhold install with its two pictures, as the unpacked directory.</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static TravelsWorldTestData.Install StormholdDirectory()
    {
        return TravelsWorldTestData.WriteDirectory(StormholdFiles(TravelsWorldTestData.TwoArmRows()));
    }

    /// <summary>
    ///     A Stormhold install with its two pictures over the one-way rows (<see cref="OneWayRows" />), as the unpacked
    ///     directory.
    /// </summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static TravelsWorldTestData.Install StormholdOneWayDirectory()
    {
        return TravelsWorldTestData.WriteDirectory(StormholdFiles(OneWayRows()));
    }

    /// <summary>
    ///     A Stormhold install with its two pictures over the hub one-way rows (<see cref="HubOneWayRows" />), as the
    ///     unpacked directory.
    /// </summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static TravelsWorldTestData.Install StormholdHubOneWayDirectory()
    {
        return TravelsWorldTestData.WriteDirectory(StormholdFiles(HubOneWayRows()));
    }

    /// <summary>A Stormhold install with its two pictures, as a JAR.</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static TravelsWorldTestData.Install StormholdJar()
    {
        return TravelsWorldTestData.WriteJar(StormholdFiles(TravelsWorldTestData.TwoArmRows()));
    }

    /// <summary>A Dawnstar install with its five pictures in <c>imgfiles.lmp</c>, as a JAR.</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static TravelsWorldTestData.Install DawnstarJar()
    {
        return TravelsWorldTestData.WriteJar(DawnstarFiles());
    }

    /// <summary>A Dawnstar install with its five pictures in <c>imgfiles.lmp</c>, as the unpacked directory.</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static TravelsWorldTestData.Install DawnstarDirectory()
    {
        return TravelsWorldTestData.WriteDirectory(DawnstarFiles());
    }

    /// <summary>
    ///     A Dawnstar install with its five view pictures and the named object pictures (pattern PNGs appended to
    ///     <c>imgfiles.lmp</c> by <see cref="TravelsObjectTestPictures.WithObjectPictures" />), as the unpacked
    ///     directory. It holds no object table.
    /// </summary>
    /// <param name="pictures">The object pictures: name, width and height.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static TravelsWorldTestData.Install DawnstarDirectoryWithObjectPictures(
        IReadOnlyList<(string Name, int Width, int Height)> pictures)
    {
        return TravelsWorldTestData.WriteDirectory(
            TravelsObjectTestPictures.WithObjectPictures(DawnstarFiles(), TravelsViewGame.Dawnstar, pictures));
    }

    /// <summary>Every file of the pictured Stormhold install over a set of rows.</summary>
    /// <param name="rows">The 37 rows of <c>geomin.dat</c>.</param>
    private static Dictionary<string, byte[]> StormholdFiles(sbyte[][] rows)
    {
        var files = TravelsWorldTestData.StormholdFiles(TravelsWorldTestData.Geomin(rows));
        var pictures = TravelsSceneTestPictures.Stormhold(named: false);
        foreach (var spec in TravelsViewGame.Stormhold.Pictures)
        {
            files[spec.Name] = TravelsSceneTestPictures.Png(pictures[spec.Name]);
        }

        return files;
    }

    /// <summary>Every file of the pictured Dawnstar install.</summary>
    private static Dictionary<string, byte[]> DawnstarFiles()
    {
        var files = TravelsWorldTestData.DawnstarFiles(
            TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()));
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false);
        var members = new List<(string Name, byte[] Bytes)> { ("icon.png", IconPlaceholder) };
        foreach (var spec in TravelsViewGame.Dawnstar.Pictures)
        {
            members.Add((spec.Name, TravelsSceneTestPictures.Png(pictures[spec.Name])));
        }

        files[TravelsPictureStore.DawnstarPictureLump] = TravelsWorldTestData.Lump(members);
        return files;
    }
}
