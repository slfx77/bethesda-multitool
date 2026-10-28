using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Coded fixtures for the Battlespire environment tests (sky sheet, water plane, haze, under water), written from the
///     rules of docs/formats/battlespire-game-exe-sky-water-20261027.md, sharing no code with the readers: texels and table
///     entries encode their own coordinates, so a wrong texel, level or table shows in the color it gives.
/// </summary>
/// <remarks>
///     <para>
///         <b>Sky</b>: 256 x 256, texel (v, u) = 2 ((u + 3 v) mod 128), every texel even; HTBL row 31 word k =
///         <see cref="SkyWord" />(k) = 0x7C00 | k (red 31, green k &gt;&gt; 5, blue k &amp; 31), row r &lt; 31 word k =
///         (r &lt;&lt; 10) | k, so a draw from any other row shows a red below 31. <b>Water</b>: 128 x 128, 8 frames, frame f
///         texel (v, u) = 2 (((u + 3 v + f) mod 12) + 1), 2 to 24 even as WATER2's, period 142, tint slot 1. Neither
///         texture is symmetric in u and v: swapping them (a mirrored x axis does) changes the sky slot unless v - u is a
///         multiple of 64 and the water's tint level unless it is a multiple of 6 (review findings R-2 and PB-1).
///         <b>Tables</b> (red's entry for any input, green's and blue's for input i): the line's haze level l gives red l,
///         green i, blue i (<see cref="LineHaze" />: red becomes the level); the under-water haze gives red 31 - l
///         (<see cref="UnderHaze" />); the tint level m gives red 0, green i, blue m (<see cref="Tint" />: green kept, blue
///         becomes the level).
///     </para>
///     <para>
///         <b>Install</b> (<see cref="CreateInstall" />), under GAMEDATA: BS6.BSA holding DRY.BS6, MISTY.BS6, SKYLV.BS6,
///         INSIDE.BS6 and DEEPER.BS6 (each a block at the origin and a start FLAD at (10, -40, 10), so the start drops to the
///         block's top at y 0 and the eye stands at y -72; SKYLV also WATR 300 and a door OBJD 1 (IDNB 50) with a kind-100
///         zone record INSIDE, ambient code 4, water 5000; the sub-levels INSIDE and DEEPER, which no line names, each a door
///         OBJD 1 (IDNB 60) whose record names 'skylv' (code 4, no water) and 'inside' (code 6, no water): DEEPER's record is
///         a sub-level's, so it is no reached record); 3D.BSA holding BLOCK.3D; BSI.BSA holding, in directory order,
///         WALL.BSI, SKY1X.BSI (the coded sky), SKY1.BSI (a uniform sky of texel 4) and WATER2.BSI (the coded water), so
///         GAME.EXE's findfirst SKY1*.BSI takes SKY1X.BSI; loose HAZE.555 (the line's coded haze), HAZE.666 (the
///         under-water coded haze) and water.001 in lower case (the coded tint). No HAZE.333 and no HAZE.444. LEVELS.TXT
///         (<see cref="LevelTable" />):
///         line 1 DRY (no sky, no water), line 2 MISTY (sky1.bsi with haze 333, which the install lacks), line 3 SKYLV (sky
///         and water, haze 555), lines 4 to 6 a missing level, line 7 SKYLV again (sky, 'Y', haze 555, far 3500, 'C': the
///         water is off on line 7).
///     </para>
/// </remarks>
internal static class BattlespireEnvironmentTestData
{
    /// <summary>The synthetic install's LEVELS.TXT, tab-separated as the retail file is.</summary>
    public const string LevelTable =
        "dry.bs6\t\tLv1\t\t1336\tNNF\txxxx\t\t555\t1024\tnodes.l1\t1500\t4096\t80\tDry hall\r\n" +
        "misty.bs6\t\tLv2\t\t1024\tNNF\tsky1.bsi\t333\t4000\tnodes.l3\t1000\t2048\t55\tMisty hall\r\n" +
        "skylv.bs6\t\tLv3\t\t1336\tNYF\tsky1.bsi\t555\t4000\tnodes.l2\t1500\t2048\t80\tSky lake\r\n" +
        "gone.bs6\t\tLv4\t\t1336\tNYF\txxxx\t\t555\t3500\tnodes.l4\t1500\t3072\t60\tMissing four\r\n" +
        "gone.bs6\t\tLv5\t\t2000\tNYC\txxxx\t\t444\t31000\tnodes.l5\t2500\t6000\t60\tMissing five\r\n" +
        "gone.bs6\t\tLv6\t\t1336\tNYF\txxxx\t\t555\t3500\tnodes.l6\t1500\t3072\t60\tMissing six\r\n" +
        "skylv.bs6\t\tLv7\t\t3500\tNYC\tsky1.bsi\t555\t31000\tnodes.l8\t2000\t6000\t100\tSky lake (top)\r\n";

    /// <summary>SKYLV's water level.</summary>
    public const int LakeWater = 300;

    /// <summary>The zone record's sub-level, ambient code and water.</summary>
    public const string ZoneName = "INSIDE";

    /// <summary>The zone record's ambient code (ambient 1,024).</summary>
    public const int ZoneAmbientCode = 4;

    /// <summary>The zone record's water level.</summary>
    public const int ZoneWater = 5000;

    /// <summary>The vertical field of view every test lens uses: 60 degrees, the world viewer's.</summary>
    public const double FieldOfView = Math.PI / 3;

    /// <summary>A sky texel of the coded sky (see the type remarks).</summary>
    public static byte SkyTexel(int u, int v)
    {
        return (byte)(2 * ((u + 3 * v) % 128));
    }

    /// <summary>The coded HTBL row 31 word for slot k (see the type remarks).</summary>
    public static ushort SkyWord(int slot)
    {
        return (ushort)(0x7C00 | slot);
    }

    /// <summary>A water texel of the coded water (see the type remarks).</summary>
    public static byte WaterTexel(int frame, int u, int v)
    {
        return (byte)(2 * ((u + 3 * v + frame) % 12 + 1));
    }

    /// <summary>The coded line haze at level l: red l, green and blue as given.</summary>
    public static ushort LineHaze(int level, ushort color)
    {
        return (ushort)((level << 10) | (color & 0x3FF));
    }

    /// <summary>The coded under-water haze at level l: red 31 - l, green and blue as given.</summary>
    public static ushort UnderHaze(int level, ushort color)
    {
        return (ushort)(((31 - level) << 10) | (color & 0x3FF));
    }

    /// <summary>The coded tint at level m: red 0, green as given, blue m.</summary>
    public static ushort Tint(int level, ushort color)
    {
        return (ushort)((color & 0x3E0) | level);
    }

    /// <summary>The coded sky's one frame, row major.</summary>
    public static byte[] SkyFrame()
    {
        var texels = new byte[256 * 256];
        for (var v = 0; v < 256; v++)
        {
            for (var u = 0; u < 256; u++)
            {
                texels[v * 256 + u] = SkyTexel(u, v);
            }
        }

        return texels;
    }

    /// <summary>The coded HTBL row 31.</summary>
    public static ushort[] SkyRow31()
    {
        return [.. Enumerable.Range(0, 128).Select(static slot => SkyWord(slot))];
    }

    /// <summary>The coded HTBL: row r word k = (r &lt;&lt; 10) | k below row 31, row 31 word k = <see cref="SkyWord" />(k).</summary>
    public static byte[] LightRamp()
    {
        var bytes = new byte[8192];
        for (var row = 0; row < 32; row++)
        {
            for (var slot = 0; slot < 128; slot++)
            {
                var word = row == 31 ? SkyWord(slot) : (ushort)((row << 10) | slot);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan((row * 128 + slot) * 2), word);
            }
        }

        return bytes;
    }

    /// <summary>The coded HICL: word k = row 31's word k shifted left one bit, as every retail HICL holds it.</summary>
    public static byte[] HighColor()
    {
        var bytes = new byte[256];
        for (var slot = 0; slot < 128; slot++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(slot * 2), (ushort)(SkyWord(slot) << 1));
        }

        return bytes;
    }

    /// <summary>The coded water's eight frames, row major.</summary>
    public static byte[][] WaterFrames()
    {
        var frames = new byte[8][];
        for (var frame = 0; frame < frames.Length; frame++)
        {
            frames[frame] = new byte[128 * 128];
            for (var v = 0; v < 128; v++)
            {
                for (var u = 0; u < 128; u++)
                {
                    frames[frame][v * 128 + u] = WaterTexel(frame, u, v);
                }
            }
        }

        return frames;
    }

    /// <summary>A 12,288-byte table whose dword for (channel, level, input) is the given value.</summary>
    public static byte[] Table(Func<int, int, int, uint> value)
    {
        var bytes = new byte[12_288];
        for (var channel = 0; channel < 3; channel++)
        {
            for (var level = 0; level < 32; level++)
            {
                for (var input = 0; input < 32; input++)
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(
                        bytes.AsSpan(channel * 0x1000 + level * 128 + input * 4), value(channel, level, input));
                }
            }
        }

        return bytes;
    }

    /// <summary>The coded line haze table's bytes (<see cref="LineHaze" />).</summary>
    public static byte[] LineHazeBytes()
    {
        return Table(static (channel, level, input) => channel switch
        {
            0 => (uint)level << 10,
            1 => (uint)input << 5,
            _ => (uint)input
        });
    }

    /// <summary>The coded under-water haze table's bytes (<see cref="UnderHaze" />).</summary>
    public static byte[] UnderHazeBytes()
    {
        return Table(static (channel, level, input) => channel switch
        {
            0 => (uint)(31 - level) << 10,
            1 => (uint)input << 5,
            _ => (uint)input
        });
    }

    /// <summary>The coded tint table's bytes (<see cref="Tint" />).</summary>
    public static byte[] TintBytes()
    {
        return Table(static (channel, level, input) => channel switch
        {
            0 => 0u,
            1 => (uint)input << 5,
            _ => (uint)level
        });
    }

    /// <summary>A parsed table.</summary>
    public static BattlespireColorTables Parsed(byte[] bytes)
    {
        return BattlespireColorTables.TryRead(bytes) ?? throw new InvalidOperationException("The fixture is a table.");
    }

    /// <summary>The coded sky as a BSI file: one 256 x 256 image, flags 2, period 71, tint 0, an HTBL.</summary>
    public static byte[] SkyBsi()
    {
        return XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(256, 256, [SkyFrame()],
            new byte[768], HighColor(), LightRamp(), Flags: 2, Period: 71));
    }

    /// <summary>A uniform sky of texel 4 as a BSI file (the entry an exact-name rule would take).</summary>
    public static byte[] UniformSkyBsi()
    {
        var texels = new byte[256 * 256];
        texels.AsSpan().Fill(4);
        return XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(256, 256, [texels],
            new byte[768], HighColor(), LightRamp(), Flags: 2, Period: 71));
    }

    /// <summary>The coded water as a BSI file: one 128 x 128 image of 8 frames, flags 2, period 142, tint slot 1.</summary>
    public static byte[] WaterBsi()
    {
        return XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(128, 128, WaterFrames(),
            new byte[768], new byte[256], null, Flags: 2, Period: 142, Tint: 1));
    }

    /// <summary>A level: a block at the origin, a start FLAD 40 above it, optionally a water level and a door zone record.</summary>
    public static byte[] Level(int? water, bool zone)
    {
        var builder = new Bs6TestLevelBuilder { Water = water };
        builder.AddMesh("block");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0)).AddFlat(2, "start", (10, -40, 10));
        if (zone)
        {
            builder.AddObjectWithStruct(50, 0, (500, 0, 500), (0, 0, 0), Bs6ZoneRecord.Kind,
                ZonePayload(ZoneName, ZoneAmbientCode, ZoneWater, 0));
        }

        return builder.Build();
    }

    /// <summary>
    ///     A sub-level: a block at the origin, a start FLAD 40 above it, and a door OBJD (IDNB 60) holding one door zone
    ///     record that names another level.
    /// </summary>
    public static byte[] SubLevel(string target, int ambientCode, int water)
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("block");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0)).AddFlat(2, "start", (10, -40, 10));
        builder.AddObjectWithStruct(60, 0, (500, 0, 500), (0, 0, 0), Bs6ZoneRecord.Kind,
            ZonePayload(target, ambientCode, water, 0));
        return builder.Build();
    }

    /// <summary>A zone record's RAWD: the name NUL-padded to 18 bytes, then the ambient code, water and haze flag.</summary>
    public static byte[] ZonePayload(string name, int ambientCode, int water, int hazeFlag, int length = 30)
    {
        var payload = new byte[length];
        Encoding.ASCII.GetBytes(name, payload.AsSpan(0, Math.Min(name.Length, 17)));
        if (length >= 22)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(0x12), ambientCode);
        }

        if (length >= 26)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(0x16), water);
        }

        if (length >= 30)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(0x1A), hazeFlag);
        }

        return payload;
    }

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static BattlespireWorldTestData.Install CreateInstall()
    {
        var install = new BattlespireWorldTestData.Install();
        using var containers = new ClassicContainerFixture();
        install.Copy(containers.WriteNamedBsa(
            ("DRY.BS6", Level(null, false), false),
            ("MISTY.BS6", Level(null, false), false),
            ("SKYLV.BS6", Level(LakeWater, true), false),
            ("INSIDE.BS6", SubLevel("skylv", 4, 10_000), false),
            ("DEEPER.BS6", SubLevel("inside", 6, 10_000), false)), "GAMEDATA/BS6.BSA");
        install.Copy(containers.WriteNamedBsa(("BLOCK.3D", BattlespireWorldTestData.Block(), false)),
            "GAMEDATA/3D.BSA");
        install.Copy(containers.WriteNamedBsa(
            ("WALL.BSI", Bs6SceneTestSupport.Sprite(), false),
            ("SKY1X.BSI", SkyBsi(), false),
            ("SKY1.BSI", UniformSkyBsi(), false),
            ("WATER2.BSI", WaterBsi(), false)), "GAMEDATA/BSI.BSA");
        install.Write("GAMEDATA/HAZE.555", LineHazeBytes());
        install.Write("GAMEDATA/HAZE.666", UnderHazeBytes());
        install.Write("GAMEDATA/water.001", TintBytes());
        install.Write("GAMEDATA/LEVELS.TXT", Encoding.ASCII.GetBytes(LevelTable));
        return install;
    }

    /// <summary>The settings of a line of <see cref="LevelTable" /> over a level with the given water.</summary>
    public static BattlespireEnvironmentSettings Settings(int line, int? water)
    {
        var row = BattlespireLevelTable.Parse(LevelTable).Rows.Single(row => row.Line == line);
        return BattlespireEnvironmentSettings.From(row, Bs6File.Parse(Level(water, false), "LEVEL.BS6"));
    }

    /// <summary>A renderer over line 3 (sky and water at y 300) from the coded inputs; HAZE.666 optional.</summary>
    public static BattlespireEnvironmentRenderer LakeRenderer(bool underWaterHaze = true)
    {
        return BattlespireEnvironmentRenderer.Create(Settings(3, LakeWater), CodedSky(), CodedWater(),
            Parsed(LineHazeBytes()), underWaterHaze ? Parsed(UnderHazeBytes()) : null, Parsed(TintBytes()), []);
    }

    /// <summary>A renderer over line 7 (the sky alone: no water on line 7) from the coded inputs.</summary>
    public static BattlespireEnvironmentRenderer TopRenderer()
    {
        return BattlespireEnvironmentRenderer.Create(Settings(7, LakeWater), CodedSky(), null,
            Parsed(LineHazeBytes()), Parsed(UnderHazeBytes()), null, []);
    }

    /// <summary>The coded sky texture.</summary>
    public static BattlespireSkyTexture CodedSky()
    {
        return new BattlespireSkyTexture("SKY1X.BSI", 256, 256, [SkyFrame()], 71, SkyRow31());
    }

    /// <summary>The coded water texture.</summary>
    public static BattlespireWaterTexture CodedWater()
    {
        return new BattlespireWaterTexture("WATER2.BSI", WaterFrames(), 142, 1);
    }

    /// <summary>
    ///     A camera at an eye in the game frame (world units, y down) looking along yaw and pitch in degrees: the document
    ///     forward (sin yaw cos pitch, sin pitch, -cos yaw cos pitch), the capture command's convention, up hint world up.
    /// </summary>
    public static CameraFrame Camera(double eyeX, double eyeY, double eyeZ, double yawDegrees, double pitchDegrees,
        int width, int height)
    {
        var yaw = yawDegrees * Math.PI / 180;
        var pitch = pitchDegrees * Math.PI / 180;
        var forward = new Vector3((float)(Math.Sin(yaw) * Math.Cos(pitch)), (float)Math.Sin(pitch),
            (float)(-Math.Cos(yaw) * Math.Cos(pitch)));
        var pose = new CameraPose(Document(eyeX, eyeY, eyeZ), forward, Vector3.UnitY);
        return new CameraFrame(pose, CameraLens.Perspective((float)FieldOfView, 16f, 1e9f), width / (float)height);
    }

    /// <summary>A game-frame point (world units, y down) in document coordinates: (256 x, -256 y, -256 z).</summary>
    public static Vector3 Document(double x, double y, double z)
    {
        return new Vector3((float)(x * 256), (float)(-y * 256), (float)(-z * 256));
    }

    /// <summary>A direction of a pose in the game frame.</summary>
    public static (double X, double Y, double Z) Game(Vector3 direction)
    {
        return (direction.X, -(double)direction.Y, -(double)direction.Z);
    }
}
