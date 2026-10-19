using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     A world's sky inputs resolved as RG.EXE resolves them (<see cref="RedguardSkySettings" />): SYSTEM.INI through
///     RG.EXE's own integer reader, the resolution through SetScreenRes's map, the scale raise, the switches tested against
///     1, the rotate chain, the background's low byte and the declines (the 2026-10-15 verdict's Q1 and C1, the 2026-10-19
///     verdict's items 1, 2 and 6).
/// </summary>
public sealed class RedguardSkySettingsTests
{
    private const string Island =
        "[world]\r\nworld_map[1]=MAPS\\ISLAND.rgm\r\nworld_palette[1]=3DART\\island.COL\r\nworld_haze[1]=001\r\n" +
        "world_sky[1]=system\\sky61.GXA\r\nworld_background[1]=2\r\n";

    private const string Necrisle =
        "[world]\r\nworld_palette[6]=3DART\\necro.COL\r\nworld_haze[6]=6\r\nworld_sky[6]=system\\necrosky.GXA\r\n" +
        "world_background[6]=171\r\nworld_sky_xrotate[6]=3\r\nworld_sky_yrotate[6]=20\r\nworld_sky_xrotate[6]=9\r\n";

    /// <summary>
    ///     The shipped inputs: 320 x 400 (resolution 2), scale 256, drifting, rotates 3 and 40 from SYSTEM.INI, HAZE.001,
    ///     background 2; world 6 declares its own rotates (3 and 20, the first of two declarations winning) and HAZE.006;
    ///     <c>28</c> and <c>001</c> both name three-digit tables.
    /// </summary>
    [Fact]
    public void ShippedInputs_ResolveAsRgExeResolvesThem()
    {
        var island = Read(Island, 1, RedguardSkyTestData.ShippedSystemIni);
        Assert.Equal(RedguardScreenMode.Mode320x400, island.ScreenMode);
        Assert.Equal(2, island.Resolution);
        Assert.Equal(256, island.ScreenScale);
        Assert.True(island.Drifts);
        Assert.False(island.SkyDisabled);
        Assert.True(island.DrawsBand);
        Assert.Equal((3, 40), (island.XRotate, island.YRotate));
        Assert.Equal((RedguardSkyRotateSource.SystemIni, RedguardSkyRotateSource.SystemIni),
            (island.XRotateSource, island.YRotateSource));
        Assert.Equal(("system\\sky61.GXA", "3DART\\island.COL", "HAZE.001", "3dart\\HAZE.001"),
            (island.SkyPath, island.PalettePath, island.HazeFileName, island.HazePath));
        Assert.Equal(2, island.Background);

        var necrisle = Read(Necrisle, 6, RedguardSkyTestData.ShippedSystemIni);
        Assert.Equal((3, 20), (necrisle.XRotate, necrisle.YRotate));
        Assert.Equal((RedguardSkyRotateSource.World, RedguardSkyRotateSource.World),
            (necrisle.XRotateSource, necrisle.YRotateSource));
        Assert.Equal(("HAZE.006", 171), (necrisle.HazeFileName, (int)necrisle.Background));
        Assert.Equal("HAZE.028", RedguardShadeTable.HazeFileName(28));
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardShadeTable.HazeFileName(1000));
    }

    /// <summary>
    ///     [screen] resolution through SetScreenRes: 0 and anything outside 0 to 4 open 320 x 200, 1 and 3 640 x 480, 2
    ///     320 x 400, and 4 opens no picture (declined with RG.EXE's reason); an absent key reads 0. The [3dfx]
    ///     resolution=7 never wins, before or after [screen].
    /// </summary>
    [Fact]
    public void Resolution_MapsThroughSetScreenRes()
    {
        (int Value, RedguardScreenMode? Mode)[] table =
        [
            (0, RedguardScreenMode.Mode320x200), (1, RedguardScreenMode.Mode640x480),
            (2, RedguardScreenMode.Mode320x400), (3, RedguardScreenMode.Mode640x480), (4, null),
            (5, RedguardScreenMode.Mode320x200), (-1, RedguardScreenMode.Mode320x200),
            (7, RedguardScreenMode.Mode320x200)
        ];
        foreach (var (value, mode) in table)
        {
            var settings = TryRead(Island, 1,
                "[screen]\r\nresolution=" + value.ToString(CultureInfo.InvariantCulture) + "\r\n", out var reason);
            Assert.Equal(mode, settings?.ScreenMode);
            Assert.Equal(mode is null ? RedguardScreenModes.NoPictureReason : null, reason);
        }

        Assert.Equal(RedguardScreenMode.Mode320x200, Read(Island, 1, "[xngine]\r\nsky_move=1\r\n").ScreenMode);
        Assert.Equal(RedguardScreenMode.Mode320x400,
            Read(Island, 1, "[3dfx]\r\nresolution=7\r\n[screen]\r\nresolution=2\r\n").ScreenMode);
        Assert.Equal(RedguardScreenMode.Mode320x200, Read(Island, 1, "[3dfx]\r\nresolution=1\r\n").ScreenMode);
    }

    /// <summary>screen_scale below 128 (an absent key reads 0) is raised to 128; 256 stays; above 256 is declined.</summary>
    [Fact]
    public void ScreenScale_IsRaisedTo128_AndDeclinedAbove256()
    {
        Assert.Equal(128, Read(Island, 1, "[screen]\r\nresolution=2\r\n").ScreenScale);
        Assert.Equal(128, Read(Island, 1, "[xngine]\r\nscreen_scale=100\r\n").ScreenScale);
        Assert.Equal(129, Read(Island, 1, "[xngine]\r\nscreen_scale=129\r\n").ScreenScale);
        Assert.Equal(256, Read(Island, 1, "[xngine]\r\nscreen_scale=256\r\n").ScreenScale);
        Assert.Null(TryRead(Island, 1, "[xngine]\r\nscreen_scale=257\r\n", out var reason));
        Assert.Contains("257", reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     sky_move drifts only when it reads 1 (2 and -1 do not, [V] C1; <c>yes</c> reads 1 through RG.EXE's reader);
    ///     sky_disable closes the sky only when it reads 1, leaving MainLoop's clear.
    /// </summary>
    [Fact]
    public void SkyMoveAndSkyDisable_AreTestedAgainstOne()
    {
        Assert.True(Read(Island, 1, "[xngine]\r\nsky_move=1\r\n").Drifts);
        Assert.False(Read(Island, 1, "[xngine]\r\nsky_move=2\r\n").Drifts);
        Assert.False(Read(Island, 1, "[xngine]\r\nsky_move=-1\r\n").Drifts);
        Assert.True(Read(Island, 1, "[xngine]\r\nsky_move=yes\r\n").Drifts);
        Assert.False(Read(Island, 1, "[xngine]\r\nsky_disable=1\r\n").DrawsBand);
        Assert.True(Read(Island, 1, "[xngine]\r\nsky_disable=2\r\n").DrawsBand);
    }

    /// <summary>
    ///     The rotate chain: the world's non-zero value, else SYSTEM.INI's non-zero value, else 3 across and 63 down; a
    ///     rotate above 127 in magnitude is outside the proved domain and declines the band with its reason, int.MinValue
    ///     included (WORLD.INI's -2147483648, or SYSTEM.INI's 2147483648 through atoi's 32-bit wrap), which has no
    ///     magnitude in 32 bits and must not throw.
    /// </summary>
    [Fact]
    public void Rotates_FollowTheChain()
    {
        var defaults = Read(Island, 1, "[screen]\r\nresolution=2\r\n");
        Assert.Equal((3, 63), (defaults.XRotate, defaults.YRotate));
        Assert.Equal((RedguardSkyRotateSource.Default, RedguardSkyRotateSource.Default),
            (defaults.XRotateSource, defaults.YRotateSource));

        var zeroWorld = Read(Island + "world_sky_xrotate[1]=0\r\n", 1, "[xngine]\r\nsky_xrotate=5\r\n");
        Assert.Equal((5, RedguardSkyRotateSource.SystemIni), (zeroWorld.XRotate, zeroWorld.XRotateSource));

        Assert.Null(TryRead(Island + "world_sky_yrotate[1]=128\r\n", 1, RedguardSkyTestData.ShippedSystemIni,
            out var reason));
        Assert.Contains("128", reason, StringComparison.Ordinal);
        Assert.NotNull(TryRead(Island + "world_sky_yrotate[1]=-127\r\n", 1, RedguardSkyTestData.ShippedSystemIni,
            out _));

        Assert.Null(TryRead(Island + "world_sky_xrotate[1]=-2147483648\r\n", 1, RedguardSkyTestData.ShippedSystemIni,
            out reason));
        Assert.Contains("-2147483648 and 40 (WORLD.INI, SYSTEM.INI)", reason, StringComparison.Ordinal);
        Assert.Null(TryRead(Island, 1, "[xngine]\r\nsky_xrotate=2147483648\r\n", out reason));
        Assert.Contains("-2147483648 and 63 (SYSTEM.INI, default)", reason, StringComparison.Ordinal);
    }

    /// <summary>world_background is kept as its low byte (0xAE69B stores a byte): 300 reads 44, -1 reads 255, absent 0.</summary>
    [Fact]
    public void Background_IsTheLowByte()
    {
        const string world = "[world]\r\nworld_palette[2]=3DART\\catacomb.COL\r\n";
        Assert.Equal(0, Read(world, 2, RedguardSkyTestData.ShippedSystemIni).Background);
        Assert.Equal(44, Read(world + "world_background[2]=300\r\n", 2, RedguardSkyTestData.ShippedSystemIni).Background);
        Assert.Equal(255, Read(world + "world_background[2]=-1\r\n", 2, RedguardSkyTestData.ShippedSystemIni).Background);
    }

    /// <summary>
    ///     A world without world_sky draws the clear (not a decline); a world without world_palette, a value RG.EXE's unread
    ///     readers might take differently, or a HAZE number past three digits declines with its reason.
    /// </summary>
    [Fact]
    public void Declines_SayWhy()
    {
        var clear = Read("[world]\r\nworld_palette[2]=3DART\\catacomb.COL\r\nworld_haze[2]=002\r\n", 2,
            RedguardSkyTestData.ShippedSystemIni);
        Assert.False(clear.DrawsBand);
        Assert.Null(clear.SkyPath);

        Assert.Null(TryRead("[world]\r\nworld_sky[3]=system\\sky61.GXA\r\n", 3, RedguardSkyTestData.ShippedSystemIni,
            out var reason));
        Assert.Contains("world_palette", reason, StringComparison.Ordinal);
        Assert.Null(TryRead(Island.Replace("world_haze[1]=001", "world_haze[1]=1x", StringComparison.Ordinal), 1,
            RedguardSkyTestData.ShippedSystemIni, out reason));
        Assert.Contains("'1x'", reason, StringComparison.Ordinal);
        Assert.Null(TryRead(Island.Replace("world_haze[1]=001", "world_haze[1]=1000", StringComparison.Ordinal), 1,
            RedguardSkyTestData.ShippedSystemIni, out reason));
        Assert.Contains("1000", reason, StringComparison.Ordinal);
    }

    private static RedguardSkySettings Read(string worldIni, int index, string systemIni)
    {
        var settings = TryRead(worldIni, index, systemIni, out var reason);
        Assert.True(settings is not null, reason);
        return settings;
    }

    private static RedguardSkySettings? TryRead(string worldIni, int index, string systemIni, out string? reason)
    {
        var world = RedguardWorldIni.Parse(worldIni).Worlds.Single(candidate => candidate.Index == index);
        return RedguardSkySettings.TryRead(world, Encoding.ASCII.GetBytes(systemIni), out reason);
    }
}
