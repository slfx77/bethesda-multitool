// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Private behavior follows root-linked original BGED metadata, never an incidental file or actor rig.</summary>
public sealed class OriginalSkyrimBowMetadataTests
{
    /// <summary>The authored mesh-root-relative path is preserved through the existing virtual-path resolver.</summary>
    [Fact]
    public void ResolvesOnlyTheRootLinkedPrivateCharacter()
    {
        var bytes = Fixture();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.Equal("meshes/Weapons/Bow/BowProject.hkx", OriginalSkyrimWeaponAttachment.ReadPrivateProject(bytes, info, 0));
    }

    /// <summary>Ambiguous identity, base-skeleton ownership and escaping source references never select an actor project.</summary>
    [Theory]
    [InlineData("absent")]
    [InlineData("duplicate")]
    [InlineData("base")]
    [InlineData("wrong-name")]
    [InlineData("bad-path")]
    [InlineData("bad-reference")]
    [InlineData("controller")]
    [InlineData("short")]
    public void RefusesUnqualifiedPrivateOwnership(string mutation)
    {
        var bytes = Fixture(mutation);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var error = Record.Exception(() => OriginalSkyrimWeaponAttachment.ReadPrivateProject(bytes, info, 0));
        Assert.True(error is InvalidDataException or NotSupportedException, error?.ToString());
    }

    private static byte[] Fixture(string? mutation = null)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var name = builder.AddString("BowRoot");
        var bged = builder.AddString(mutation == "wrong-name" ? "Other" : "BGED");
        var path = builder.AddString(mutation == "bad-path" ? @"..\outside.hkx" : @"Weapons\Bow\BowProject.hkx");
        builder.AddBlock("NiNode", writer =>
        {
            writer.StringIndex(name);
            var refs = mutation switch { "absent" => Array.Empty<int>(), "duplicate" => new[] { 1, 1 },
                "bad-reference" => new[] { 99 }, _ => new[] { 1 } };
            writer.U32((uint)refs.Length);
            foreach (var reference in refs) writer.Ref(reference);
            writer.Ref(mutation == "controller" ? 1 : -1);
            writer.U32(0x0E).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            NifTestBlockLayouts.NodeTail(writer, []);
        });
        builder.AddBlock("BSBehaviorGraphExtraData", writer =>
        {
            writer.StringIndex(bged).StringIndex(path);
            if (mutation != "short") writer.Bool(mutation == "base");
        });
        return builder.Build();
    }
}
