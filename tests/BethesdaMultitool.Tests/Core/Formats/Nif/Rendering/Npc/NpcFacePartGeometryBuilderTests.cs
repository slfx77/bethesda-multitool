using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Which race face parts the shared face-part builder lists and builds, and with which RACE texture. Fallout 3 and
///     New Vegas gate and texture every part by its RACE ICON, the ears included: BSFaceGenManager::CreateFaceGenHead
///     needs both MODL and ICON for each of its eight parts and loads the ICON into slot 0
///     (facegen_shader_binding_decompiled_pdb_xenon.txt:2271-2295, 2447-2458). Oblivion keeps its own ear textures.
/// </summary>
public sealed class NpcFacePartGeometryBuilderTests
{
    private const string EarNif = @"meshes\Characters\Head\EarsHuman.nif";
    private const string EarIcon = @"textures\Characters\Head\EarsHuman.dds";
    private const string MouthNif = @"meshes\Characters\Mouth\MouthHuman.nif";
    private const string MouthIcon = @"textures\Characters\Mouth\MouthHuman.dds";

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void EnumerateParts_FalloutEarsCarryTheirRaceIconLikeTheOtherParts(BethesdaGame game)
    {
        var parts = NpcFacePartGeometryBuilder.EnumerateParts(Appearance(game, EarIcon));

        Assert.Equal([NpcFacePartKind.Ears, NpcFacePartKind.Mouth], parts.Select(static part => part.Kind));
        Assert.Equal(EarIcon, parts[0].RaceTexturePath);
        Assert.Equal(MouthIcon, parts[1].RaceTexturePath);
    }

    [Fact]
    public void EnumerateParts_OblivionPartsCarryNoRaceTexture()
    {
        var parts = NpcFacePartGeometryBuilder.EnumerateParts(Appearance(BethesdaGame.Oblivion, EarIcon));

        Assert.Equal([NpcFacePartKind.Ears, NpcFacePartKind.Mouth], parts.Select(static part => part.Kind));
        Assert.All(parts, static part => Assert.Null(part.RaceTexturePath));
    }

    /// <summary>
    ///     A Fallout ear whose RACE names no ICON is not built, and the gate is the only reason: the same ear with its
    ///     ICON gets past it and stops only because the empty archive set holds no NIF.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Build_FalloutEarWithoutAnIconIsNotBuilt(BethesdaGame game)
    {
        using var directory = new TemporaryDirectory();
        using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([directory.Path]));
        using var textures = new NifTextureResolver();
        var withoutIcon = Appearance(game, null);
        var withIcon = Appearance(game, EarIcon);

        var skipped = BuildEars(withoutIcon, meshes, textures);
        var attempted = BuildEars(withIcon, meshes, textures);

        Assert.Equal(NpcFacePartBuildStatus.NoRaceTexture, skipped.Status);
        Assert.False(skipped.IsBuilt);
        Assert.Equal(NpcFacePartBuildStatus.NifUnavailable, attempted.Status);
    }

    private static NpcFacePartGeometry BuildEars(
        NpcAppearance npc,
        MeshArchiveSet meshes,
        NifTextureResolver textures)
    {
        var ears = NpcFacePartGeometryBuilder.EnumerateParts(npc)[0];
        Assert.Equal(NpcFacePartKind.Ears, ears.Kind);
        return NpcFacePartGeometryBuilder.Build(
            npc,
            ears,
            false,
            meshes,
            textures,
            new Dictionary<string, EgmRenderSource>(StringComparer.OrdinalIgnoreCase),
            null,
            null,
            null);
    }

    private static NpcAppearance Appearance(BethesdaGame game, string? earTexturePath)
    {
        return new NpcAppearance
        {
            Game = game,
            NpcFormId = 0x00000800,
            EarNifPath = EarNif,
            EarTexturePath = earTexturePath,
            MouthNifPath = MouthNif,
            MouthTexturePath = MouthIcon
        };
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"NpcFacePartGeometryBuilderTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, true);
            }
        }
    }
}
