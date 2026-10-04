using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     One NiCamera block for a fixture, written field by field from nif.xml (NiCamera inherits NiAVObject, line 10490:
///     Camera Flags ushort, Frustum Left, Right, Top, Bottom, Near, Far floats, Use Orthographic Projection bool, Viewport
///     Left, Right, Top, Bottom floats, LOD Adjust float, Scene Ref, Num Screen Polygons uint, Num Screen Textures uint),
///     except that each screen count is followed by that many link IDs, as FNV PC <c>NiCamera::LoadBinary</c> (0xA71450)
///     reads them (nif.xml models a bare uint; every retail count is 0). The defaults are the census's: the exporter's
///     camera basis and the commonest frustum, stored bit for bit as <c>vatscameras/stationary.nif</c> stores it.
/// </summary>
internal sealed record NifTestCameraBlock
{
    /// <summary>The exporter's camera basis, rows in file order (602 of 627 retail cameras within 7.41e-8).</summary>
    public static readonly float[] ExporterBasis = [0f, 0f, 1f, 0f, 1f, 0f, -1f, 0f, 0f];

    /// <summary>
    ///     The commonest retail frustum, a 75-degree horizontal field of view at 4:3: bits BF446F8A, 3F446F8A, 3F1353A8,
    ///     BF1353A8, 3F800000, 459C4000 (Left, Right, Top, Bottom, Near 1, Far 5000).
    /// </summary>
    public static readonly float[] VatsFrustum =
    [
        BitConverter.UInt32BitsToSingle(0xBF446F8A), BitConverter.UInt32BitsToSingle(0x3F446F8A),
        BitConverter.UInt32BitsToSingle(0x3F1353A8), BitConverter.UInt32BitsToSingle(0xBF1353A8), 1f, 5000f
    ];

    /// <summary>The NiObjectNET Name string index (-1 for none).</summary>
    public int Name { get; init; } = -1;

    /// <summary>The NiAVObject Flags (a uint above BS 26, a ushort otherwise).</summary>
    public uint Flags { get; init; } = 0x0E;

    /// <summary>The stored Translation.</summary>
    public (float X, float Y, float Z) Translation { get; init; }

    /// <summary>The stored Rotation, nine floats in file order.</summary>
    public float[] Rotation { get; init; } = ExporterBasis;

    /// <summary>The stored Scale.</summary>
    public float Scale { get; init; } = 1f;

    /// <summary>The NiObjectNET Controller link (-1 for none).</summary>
    public int Controller { get; init; } = -1;

    /// <summary>The stored Camera Flags.</summary>
    public ushort CameraFlags { get; init; }

    /// <summary>Frustum Left, Right, Top, Bottom, Near and Far.</summary>
    public float[] Frustum { get; init; } = VatsFrustum;

    /// <summary>The stored Use Orthographic Projection byte.</summary>
    public byte Orthographic { get; init; }

    /// <summary>Viewport Left, Right, Top and Bottom.</summary>
    public float[] Viewport { get; init; } = [0f, 1f, 1f, 0f];

    /// <summary>The stored LOD Adjust.</summary>
    public float LodAdjust { get; init; } = 1f;

    /// <summary>The Scene link (-1 for none).</summary>
    public int Scene { get; init; } = -1;

    /// <summary>The link IDs after Num Screen Polygons (their count is the stored count).</summary>
    public int[] ScreenPolygons { get; init; } = [];

    /// <summary>The link IDs after Num Screen Textures (their count is the stored count).</summary>
    public int[] ScreenTextures { get; init; } = [];

    /// <summary>Writes the block body.</summary>
    /// <param name="w">The block writer.</param>
    /// <param name="bs">The BS version (selects the width of the NiAVObject Flags).</param>
    public void Write(NifTestBlockWriter w, uint bs)
    {
        NifTestBlockLayouts.ObjectNet(w, Name, controller: Controller);
        NifTestBlockLayouts.AvObject(w, bs, Flags, Translation, Rotation, Scale);
        w.U16(CameraFlags);
        w.F32s(Frustum);
        w.U8(Orthographic);
        w.F32s(Viewport);
        w.F32(LodAdjust);
        w.Ref(Scene);
        w.U32((uint)ScreenPolygons.Length);
        foreach (var link in ScreenPolygons)
        {
            w.Ref(link);
        }

        w.U32((uint)ScreenTextures.Length);
        foreach (var link in ScreenTextures)
        {
            w.Ref(link);
        }
    }
}
