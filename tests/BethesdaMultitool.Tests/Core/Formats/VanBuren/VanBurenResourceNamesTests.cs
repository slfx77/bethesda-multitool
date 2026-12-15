using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.Level2D;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     The authored file names of a <c>.grp</c>'s members: the name <c>resource.rht</c> gives and the extension that
///     the game's own table has for its type number. The build is synthetic, written here.
/// </summary>
public sealed class VanBurenResourceNamesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-van-buren-names-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>The types the build uses, each with the extension F3.exe maps to it.</summary>
    /// <param name="type">The type number.</param>
    /// <param name="extension">The extension.</param>
    [Theory]
    [InlineData(300, "dlg")]
    [InlineData(400, "8")]
    [InlineData(600, "skl")]
    [InlineData(700, "gr2")]
    [InlineData(800, "ini")]
    [InlineData(1100, "wav")]
    [InlineData(1200, "amx")]
    [InlineData(1300, "map")]
    [InlineData(1400, "crt")]
    [InlineData(1500, "veg")]
    [InlineData(1600, "int")]
    [InlineData(1700, "rle")]
    [InlineData(1800, "itm")]
    [InlineData(1900, "psf")]
    [InlineData(2000, "gsf")]
    [InlineData(2100, "gls")]
    [InlineData(2200, "sco")]
    [InlineData(2300, "pce")]
    [InlineData(2400, "wea")]
    [InlineData(2500, "arm")]
    [InlineData(2600, "dor")]
    [InlineData(2700, "use")]
    [InlineData(3500, "amo")]
    [InlineData(3600, "con")]
    [InlineData(3700, "tok")]
    public void AType_HasTheGamesExtension(uint type, string extension)
    {
        var path = Build("Group", ("A", type, [1, 2, 3]));

        Assert.Equal(["A." + extension], Names(path));
    }

    /// <summary>
    ///     A model and a picture are told by their first bytes. A member keeps its positional name when its type has no
    ///     extension, when its bytes are no picture though its type says so, when the index leaves it out, and when an
    ///     earlier member has the name in another case. The archive backend lists the same names, in the same order,
    ///     and reads each member under its name.
    /// </summary>
    [Fact]
    public void TwoTypes_AreToldByTheirBytes_AndTheRestKeepTheirPositions()
    {
        byte[] bitmap = [.. "BM"u8, 18, 0, 0, 0, .. new byte[12]];
        var picture = new byte[21];
        picture[2] = 2;
        picture[12] = picture[14] = 1;
        picture[16] = 24;
        var path = Build("Group", ("Cow", 100, [.. "B3D 1.1 "u8, 1]), ("Cow", 200, picture), ("Edge", 200, bitmap),
            ("Source", 100, "a text model"u8.ToArray()), ("Odd", 9999, "ODD!"u8.ToArray()),
            ("Broken", 200, "text"u8.ToArray()), (null, 300, "FREE"u8.ToArray()), ("COW", 100, [.. "B3D 1.1 "u8, 2]),
            ("a/b", 300, "SLAH"u8.ToArray()));

        string[] expected =
        [
            "Cow.b3d", "Cow.tga", "Edge.bmp", "Source.g3d", "00004.ODD", "00005.TEXT", "00006.FREE", "00007.B3D",
            "00008.SLAH"
        ];
        Assert.Equal(expected, Names(path));
        using var backend = new VanBurenGrpBackend(path);
        var listed = backend.ListFiles();
        Assert.Equal(expected, listed.Select(static entry => entry.Name));
        Assert.Equal([".b3d", ".tga", ".bmp"], listed.Take(3).Select(static entry => entry.Extension));
        Assert.Equal(bitmap, backend.Extract(listed[2]));
    }

    /// <summary>
    ///     Positions are all there is without <c>resource.rht</c>, and with one that names a position the archive does
    ///     not have: it is another build's, so none of its names is taken.
    /// </summary>
    [Fact]
    public void WithoutItsOwnIndex_AnArchiveIsListedByPosition()
    {
        var path = Build("Group", ("A", 300, "ONE"u8.ToArray()), ("B", 300, "TWO"u8.ToArray()));
        Assert.Equal(["A.dlg", "B.dlg"], Names(path));

        File.WriteAllBytes(path, VanBurenSyntheticInstall.Archive(["ONE"u8.ToArray()]));
        Assert.Equal(["00000.ONE"], Names(path));

        File.WriteAllBytes(path, VanBurenSyntheticInstall.Archive(["ONE"u8.ToArray(), "TWO"u8.ToArray()]));
        File.Delete(Path.Combine(_folder, VanBurenResourceIndex.FileName));
        Assert.Equal(["00000.ONE", "00001.TWO"], Names(path));
    }

    /// <summary>A listed name leads back to its record: by name, type and archive, ignoring case.</summary>
    [Fact]
    public void Find_ReadsAListedNameBack()
    {
        var index = VanBurenResourceIndex.Parse(VanBurenSyntheticInstall.ResourceIndex([
            ("Maps", 0, 1300, "Mark"), ("Maps", 1, 400, "Mark"), ("Maps", 2, 200, "Mark"), ("Maps", 3, 100, "Mark"),
            ("Tiles", 0, 1700, "Mark")
        ]), VanBurenResourceIndex.FileName);

        Assert.Equal(0, VanBurenResourceNames.Find(index, "maps", "mark.MAP")?.Index);
        Assert.Equal(1, VanBurenResourceNames.Find(index, "Maps", "Mark.8")?.Index);
        Assert.Equal(2, VanBurenResourceNames.Find(index, "Maps", "Mark.bmp")?.Index);
        Assert.Equal(3, VanBurenResourceNames.Find(index, "Maps", "Mark.g3d")?.Index);
        Assert.Null(VanBurenResourceNames.Find(index, "Maps", "Mark.rle"));
        Assert.Null(VanBurenResourceNames.Find(index, "Maps", "Mark"));
        Assert.Null(VanBurenResourceNames.Find(index, "Maps", "Other.8"));
    }

    /// <summary>
    ///     A level opens under its authored name, <c>.map</c> as a Fallout 1 or 2 map's, with the walk grid its header
    ///     names; the larger grid listed first is another level's. A <c>.map</c> that is neither game's has no view.
    /// </summary>
    [Fact]
    public void ALevel_OpensUnderItsAuthoredName()
    {
        var path = Build("Maps", ("Other", 1700, Grid(5, 4)), ("zz_Level", 1300, Level("Mark")),
            ("Mark", 1700, Grid(3, 2)), ("Stray", 1300, new byte[300]));
        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true,
            cancellationToken: TestContext.Current.CancellationToken);
        var level = Assert.Single(session.Root.Children, static node => node.Name == "zz_Level.map");
        var stray = Assert.Single(session.Root.Children, static node => node.Name == "Stray.map");

        Assert.Equal((AssetNodeKind.Map, true), (level.Kind, AssetLevel2DSource.CanOpen(level)));
        var source = Assert.IsType<VanBurenMapLevel2DSource>(AssetLevel2DSource.TryOpen(session, level,
            TestContext.Current.CancellationToken));
        Assert.Equal("Mark", source.DisplayName);
        Assert.Equal([Level2DLayer.Floor, Level2DLayer.Overlay], source.Layers);
        var floor = Assert.NotNull(source.Render(Level2DLayer.Floor));
        Assert.Equal((3 * source.Scale, 2 * source.Scale), (floor.Width, floor.Height));
        Assert.Null(AssetLevel2DSource.TryOpen(session, stray, TestContext.Current.CancellationToken));
    }

    private static string[] Names(string path)
    {
        return [.. VanBurenGrpArchive.Open(path, out _).Entries.Select(static entry => entry.Name)];
    }

    /// <summary>Writes one archive and the index naming its members, a null name left out; returns its path.</summary>
    private string Build(string group, params (string? Name, uint Type, byte[] Payload)[] members)
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "data")).FullName, group + ".grp");
        var payloads = members.Select(static member => member.Payload).ToList();
        File.WriteAllBytes(path, VanBurenSyntheticInstall.Archive(payloads));
        var records = members
            .Select((member, at) => (Group: group, Index: (uint)at, member.Type, Name: member.Name ?? string.Empty))
            .Where(static record => record.Name.Length > 0).ToList();
        File.WriteAllBytes(Path.Combine(_folder, VanBurenResourceIndex.FileName),
            VanBurenSyntheticInstall.ResourceIndex(records));
        return path;
    }

    /// <summary>A walk grid of one run.</summary>
    private static byte[] Grid(uint width, uint height)
    {
        return [.. Dwords(width, height, width * height), 1];
    }

    /// <summary>An <c>EMAP</c> of version 0, whose header is a zero dword and four names, and its camera.</summary>
    private static byte[] Level(string stem)
    {
        return
        [
            .. Chunk("EMAP", [.. Dwords(0), .. Text(stem + ".8"), .. Text(stem + ".rle"), .. Text(string.Empty),
                .. Text(string.Empty)]),
            .. Chunk("ECAM", new byte[16])
        ];
    }

    private static byte[] Chunk(string tag, byte[] body)
    {
        return [.. Encoding.ASCII.GetBytes(tag), .. Dwords(0, (uint)(12 + body.Length)), .. body];
    }

    private static byte[] Text(string text)
    {
        return [(byte)text.Length, 0, .. Encoding.ASCII.GetBytes(text)];
    }

    private static byte[] Dwords(params uint[] values)
    {
        var bytes = new byte[values.Length * 4];
        for (var at = 0; at < values.Length; at++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at * 4), values[at]);
        }

        return bytes;
    }
}
