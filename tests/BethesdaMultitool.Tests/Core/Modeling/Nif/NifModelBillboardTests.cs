using System.Numerics;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Slice 8, NiBillboardNode: modes 0-5 and 9 map to <see cref="SceneBillboard" /> aims per nif.xml, every other value
///     keeps its raw mode with no aim, and Front, Up and Roll stay null until an RE item establishes the NIF convention.
/// </summary>
public class NifModelBillboardTests
{
    /// <summary>A quarter turn about X, row by row: local +Z maps to -Y.</summary>
    private static readonly float[] QuarterTurnAboutX = [1f, 0f, 0f, 0f, 0f, -1f, 0f, 1f, 0f];

    /// <summary>
    ///     0 NiNode "Root" (uniform scale <paramref name="rootScale" />) [1]; 1 NiBillboardNode "Billboard" with the given
    ///     mode and rotation, no children.
    /// </summary>
    private static byte[] Fixture(ushort mode, float[]? rotation = null, float rootScale = 1f, bool bigEndian = false)
    {
        var builder = new NifTestFileBuilder(bigEndian, 34);
        AddNode(builder, builder.AddString("Root"), [1], scale: rootScale);
        var name = builder.AddString("Billboard");
        builder.AddBlock("NiBillboardNode", w => NifTestBlockLayouts.NodeWithTail(w, 34, name, [],
            tail => NifTestBlockLayouts.BillboardTail(tail, mode), rotation: rotation));
        return builder.Build();
    }

    /// <summary>
    ///     Modes 0, 2, 3 and 4 fix the aim and the rotation policy and lock no axis; every billboard keeps its raw mode, a
    ///     zero pivot and anchor, and null Front, Up and Roll (so the RIGID_FACE_CAMERA roll is not asserted either).
    /// </summary>
    [Theory]
    [InlineData(0, SceneBillboardAim.CameraPlane, false, false)]
    [InlineData(2, SceneBillboardAim.CameraPlane, true, true)]
    [InlineData(3, SceneBillboardAim.CameraPosition, false, false)]
    [InlineData(4, SceneBillboardAim.CameraPosition, true, true)]
    [InlineData(4, SceneBillboardAim.CameraPosition, true, false)]
    public void FacingModes_MapToAimAndRotationPolicy(int mode, SceneBillboardAim aim, bool rigid, bool bigEndian)
    {
        var result = Read(Fixture((ushort)mode, bigEndian: bigEndian));
        var billboard = Assert.IsType<SceneBillboard>(result.Document.Nodes[1].Billboard);

        Assert.Equal(aim, billboard.Aim);
        Assert.Equal(rigid, billboard.Rigid);
        Assert.Null(billboard.LockedAxis);
        Assert.Equal((ulong)mode, billboard.RawMode);
        Assert.Equal(Vector3.Zero, billboard.Pivot);
        Assert.Equal(Vector3.Zero, billboard.Anchor);
        Assert.Null(billboard.Front);
        Assert.Null(billboard.Up);
        Assert.Null(billboard.Roll);
        Assert.Null(result.Document.Nodes[0].Billboard);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:1").Kind);
        Assert.DoesNotContain(result.Document.Diagnostics, d => d.Code == NifModelLayerReader.BillboardDiagnostic);
        SceneValidation.ValidateStructure(result.Document);
    }

    /// <summary>
    ///     Modes 1, 5 and 9 lock rotation to the world image of the node's local +Z, magnitude kept: the node's quarter
    ///     turn about X sends +Z to -Y and the root's scale 2 doubles it, so the axis is (0, -2, 0). The rotation policy
    ///     stays unresolved. Controls: the unmapped local axis (0, 0, 1) and the normalized axis (0, -1, 0) both differ.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    public void RotateAboutUpModes_LockTheWorldImageOfLocalZ(int mode)
    {
        var document = Read(Fixture((ushort)mode, QuarterTurnAboutX, 2f)).Document;
        var billboard = Assert.IsType<SceneBillboard>(document.Nodes[1].Billboard);

        Assert.Equal(SceneBillboardAim.CameraPosition, billboard.Aim);
        Assert.Null(billboard.Rigid);
        var axis = Assert.IsType<Vector3>(billboard.LockedAxis);
        Assert.Equal(0f, axis.X, 1e-6f);
        Assert.Equal(-2f, axis.Y, 1e-6f);
        Assert.Equal(0f, axis.Z, 1e-6f);
        Assert.True(Vector3.Distance(axis, Vector3.UnitZ) > 1f);
        Assert.True(Vector3.Distance(axis, -Vector3.UnitY) > 0.5f);
        Assert.Null(billboard.Front);
        Assert.Null(billboard.Up);
        Assert.Null(billboard.Roll);
        SceneValidation.ValidateStructure(document);
    }

    /// <summary>
    ///     Mode 8 (four FNV files, RE-14), mode 10 and any value nif.xml does not define keep the raw mode with no aim and
    ///     are reported. Control: mode 0 has an aim and reports nothing (above).
    /// </summary>
    [Theory]
    [InlineData(8)]
    [InlineData(10)]
    [InlineData(7)]
    public void UnestablishedModes_KeepTheRawMode_WithNoAim(int mode)
    {
        var document = Read(Fixture((ushort)mode)).Document;
        var billboard = Assert.IsType<SceneBillboard>(document.Nodes[1].Billboard);

        Assert.Null(billboard.Aim);
        Assert.Null(billboard.Rigid);
        Assert.Null(billboard.LockedAxis);
        Assert.Equal((ulong)mode, billboard.RawMode);
        Assert.Contains(document.Diagnostics, d => d.Code == NifModelLayerReader.BillboardDiagnostic);
        Assert.Equal((ulong)mode, (ulong)BlockPayload(document, 1)["node"]!["billboard"]!["mode"]!);
        SceneValidation.ValidateStructure(document);
    }
}
