using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     A Brotherhood of Steel level's frame clear as Shared's screen-space background
///     (<see cref="IScreenBackgroundSource" />): the black both consoles clear the 3D view to every frame before the world
///     draws, which is what the void past a level's edge shows (docs/formats/bos-level-worlds.md 17.4).
/// </summary>
/// <remarks>
///     <para>
///         <b>PS2</b> (<c>SLUS_205.39</c>). The loop FUN_0012D750 calls 0x0018A720 at 0x0012DEFC, which calls the frame
///         set-up 0x0018C3D0, before the root object's update (0x0012DF18) and the world draw (0x0012DF78). The set-up's
///         one A+D packet draws twenty flat, untextured, unblended and unfogged 64 x 448 sprites over the whole
///         1,280 x 448 target at Z 0 (PRIM 6; TEST_1 0x387F4, depth test ALWAYS) in the color RGBAQ: gray 48 while
///         [0x0020AB28] is set, else the gray lerp of [0x00209FAC] to [0x00209FB0] by the camera's +0x38, then the tints of
///         the flag word [0x0020A39C], and black while the level warm-up [0x00209FB8], the flag [0x00209FC0] (meaning not
///         established) or the loading flag [0x0020AB70] is set. No retail store reaches 0x00209FAC..0x00209FB3,
///         0x0020A39C or 0x0020AB28 and .sdata holds 0 in all four words (two independent scans, each finding the known
///         writers of the neighboring words as its control), so RGBAQ is 0x80000000: black. The shipped function, run in
///         an R5900 interpreter, writes 0x80000000 on the retail data at camera z 0, -300 and 1,000, and the gray or a
///         tint whenever a control sets one of those inputs. It reads no level data, so every level clears to black.
///     </para>
///     <para>
///         <b>Xbox</b> (<c>default.xbe</c>). FUN_00090070 calls the device Clear 0x000A9EA0 (no rectangles, flags 0xF3,
///         Z 1.0, stencil 0) before the root update and the world draw 0x0008D810, with the color
///         [0x00655A8C] &lt;&lt; 16 | [0x00655A88] &lt;&lt; 8 | [0x00655A84]. The three words lie in .data's zero-filled
///         tail, and a raw-byte search of all 28 sections finds only their three reads (control: the writers of 0x00655A90
///         and 0x00655A64), so the Xbox clear is black too.
///     </para>
///     <para>
///         Nothing gives the void another color on either console: the clear's PRIM 6 leaves FGE clear, as every PRIM the
///         level spec records does, so fog never colors a cleared pixel; past the far plane is the clear; and the PS2
///         display copy 0x0018A950 keeps a black pixel black (its additive term [0x0020AB4C] is 0 in the data and moves
///         only toward a target the fade setter 0x0018B7B0 writes, which all 13 call sites pass 0). Investigation and
///         binding verification: <c>TestOutput/owner-notes-20261021/bos-background/REPORT.md</c>.
///     </para>
///     <para>
///         <b>Image.</b> One opaque black texel, which Shared stretches over the whole viewport unfiltered, under one
///         constant content key whatever the viewport, camera and frame; no clock (zero frames a second, first frame 0).
///         Stateless, so a live view and a capture share <see cref="Instance" />.
///     </para>
///     <para>
///         <b>The pane's counter.</b> Shared's world presenter seeds its background counter with the
///         <see cref="FirstFrame" /> of the first source a shown scene declares (a scene without one leaves it unseeded),
///         never resets it and never advances it for a source at zero frames a second (WorldSceneBackgroundCounter, Shared
///         d0d30834), and a Maps pane keeps one presenter for every entry and source it shows (ClassicWorldMapPane). So
///         when a Brotherhood of Steel level is shown in a pane before any Redguard world that declares a background (its
///         sky or MainLoop's clear, both at first frame 1), a Redguard sky shown later in that pane opens at frame 0, a
///         frame RG.EXE never draws first: one drift step (1/12 s at the Assumed 12 frames a second) before its first
///         frame 1, which is the frame <c>render classic-world</c> draws for it. Shared is not changed for it.
///     </para>
/// </remarks>
internal sealed class BosLevelClearBackground : IScreenBackgroundSource
{
    /// <summary>The image's content key: any constant serves, as the one texel never changes (ASCII "BoSClear").</summary>
    public const ulong ContentKey = 0x426F53436C656172UL;

    /// <summary>The Inspection panel's description of the background.</summary>
    public const string Summary =
        "black, the frame clear both consoles draw before the world every frame, so the void past a level's edge is " +
        "black: PS2 SLUS_205.39 0x0018C3D0 draws it in RGBAQ 0x80000000 (its gray and tint inputs 0x00209FAC, " +
        "0x00209FB0, 0x0020A39C and 0x0020AB28 are never written), Xbox default.xbe 0x00090070 clears through " +
        "0x000A9EA0 with the never-written color words 0x00655A84 to 0x00655A8C; no fog, far plane, level or display " +
        "setting changes it";

    private BosLevelClearBackground()
    {
    }

    /// <summary>The shared stateless instance.</summary>
    public static BosLevelClearBackground Instance { get; } = new();

    /// <inheritdoc />
    public double FramesPerSecond => 0;

    /// <inheritdoc />
    public long FirstFrame => 0;

    /// <inheritdoc />
    public ScreenBackgroundImage Describe(in ScreenBackgroundRequest request)
    {
        return new ScreenBackgroundImage(1, 1, ContentKey);
    }

    /// <inheritdoc />
    public void Fill(in ScreenBackgroundRequest request, in ScreenBackgroundImage image, ScreenBackgroundPixels pixels)
    {
        if (image.Width != 1 || image.Height != 1 || image.ContentKey != ContentKey || pixels.Width != 1 ||
            pixels.Height != 1)
        {
            throw new ArgumentException("The image was not described for this request and these rows.", nameof(image));
        }

        pixels.Row(0)[0] = ScreenBackgroundPixels.Pack(0, 0, 0);
    }
}
