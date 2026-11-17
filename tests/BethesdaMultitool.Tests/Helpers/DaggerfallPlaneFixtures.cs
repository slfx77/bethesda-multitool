namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     ARCH3D planes rebuilt from their retail bytes as one-plane records (DF-PLANE-UV, 2026-11-16): the points (native
///     units) and stored corner words of the retail record, as the verifier's decoder printed them
///     (<c>TestOutput/matrix-plan-20261116/DF-PLANE-UV/verify/out/apply_21818.txt</c>, <c>apply_21811.txt</c>) and a
///     read-only walk of ARCH3D.BSA for record 130. Written with the independent <see cref="XnGineTestMeshBuilder" />.
/// </summary>
internal static class DaggerfallPlaneFixtures
{
    /// <summary>Record 21818's texture word: TEXTURE.031 record 1.</summary>
    public const ushort Word21818 = 0x0F81;

    /// <summary>
    ///     Record 21818 (v2.7): one 128 x 128-unit square at Y 0, 8 corners (4 corners and 4 edge midpoints), stored
    ///     (16384, 0), (-15360, 1024), (-1024, 0), (-1024, 1024) and four (0, 0), normal (0, -256, 0).
    /// </summary>
    /// <param name="planeHeaderLength">8 (Daggerfall's and Redguard's layout) or 10 (Battlespire's).</param>
    public static byte[] Record21818(int planeHeaderLength = 8)
    {
        var builder = new XnGineTestMeshBuilder("v2.7", planeHeaderLength);
        builder.AddPoint(16384, 0, 0);
        builder.AddPoint(16384, 0, 16384);
        builder.AddPoint(0, 0, 16384);
        builder.AddPoint(-16384, 0, 16384);
        builder.AddPoint(-16384, 0, 0);
        builder.AddPoint(-16384, 0, -16384);
        builder.AddPoint(0, 0, -16384);
        builder.AddPoint(16384, 0, -16384);
        builder.AddPlane(Word21818,
        [
            (0, 16384, 0),
            (1, -15360, 1024),
            (2, -1024, 0),
            (3, -1024, 1024),
            (4, 0, 0),
            (5, 0, 0),
            (6, 0, 0),
            (7, 0, 0)
        ], (0, -256, 0));
        return builder.Build();
    }

    /// <summary>
    ///     Record 21811's plane 3 (TEXTURE.031 record 13, word 0x0F8D), 6 corners: stored (16384, 0), (-15360, 1024),
    ///     (0, -1024), the spare corner 3 (16384, -1024) and two (0, 0).
    /// </summary>
    public static byte[] Record21811Plane3()
    {
        var builder = new XnGineTestMeshBuilder("v2.7", 8);
        builder.AddPoint(16384, 0, -32768);
        builder.AddPoint(16384, 0, -16384);
        builder.AddPoint(0, 0, -16384);
        builder.AddPoint(0, 0, -32768);
        builder.AddPoint(0, 0, -49152);
        builder.AddPoint(16384, 0, -49152);
        builder.AddPlane(0x0F8D,
        [
            (0, 16384, 0),
            (1, -15360, 1024),
            (2, 0, -1024),
            (3, 16384, -1024),
            (4, 0, 0),
            (5, 0, 0)
        ], (0, -256, 0));
        return builder.Build();
    }

    /// <summary>
    ///     Record 21811's plane 1 (TEXTURE.031 record 2, word 0x0F82), the control: a 64-unit square whose gradients do
    ///     not wrap; stored (1024, 1024), (0, -1024), (-1024, 0), (0, 1024).
    /// </summary>
    public static byte[] Record21811Plane1()
    {
        var builder = new XnGineTestMeshBuilder("v2.7", 8);
        builder.AddPoint(0, 0, 0);
        builder.AddPoint(-16384, 0, 0);
        builder.AddPoint(-16384, 0, -16384);
        builder.AddPoint(0, 0, -16384);
        builder.AddPlane(0x0F82,
        [
            (0, 1024, 1024),
            (1, 0, -1024),
            (2, -1024, 0),
            (3, 0, 1024)
        ], (0, -256, 0));
        return builder.Build();
    }

    /// <summary>
    ///     Record 130's plane 24 (word 0x5584), 11 corners: corner 1 stores v = -7168, the one value the reference's
    ///     unfold folds inside its pass-through range (to 1024); the gradients do not wrap.
    /// </summary>
    public static byte[] Record130Plane24()
    {
        var builder = new XnGineTestMeshBuilder("v2.7", 8);
        builder.AddPoint(-53248, -33024, -69632);
        builder.AddPoint(-53248, -33024, 69632);
        for (var z = 65536; z >= -65536; z -= 16384)
        {
            builder.AddPoint(-49152, -33024, z);
        }

        builder.AddPlane(0x5584,
        [
            (0, 5120, 7168),
            (1, 0, -7168),
            (2, -200, 210),
            (3, 4920, 1064),
            (4, 0, 0),
            (5, 0, 0),
            (6, 0, 0),
            (7, 0, 0),
            (8, 0, 0),
            (9, 0, 0),
            (10, 0, 0)
        ], (0, -256, 0));
        return builder.Build();
    }
}
