using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Fallout 3 / New Vegas hand-to-hand weapons keep HEAD's plan for both sexes although the actor scanner now reads
///     an ARMA's female model from MOD3 for worn armor: the weapon route reads only the addon's MALE path for these
///     games (which addon, and which sex's model, the game takes for a weapon has not been read). At HEAD every Fallout
///     hand-to-hand ARMA had a null female path (no MOD2), so each case below is HEAD's plan, walked by hand from
///     HEAD's NpcWeaponResolver: the addons keyed by their male path, each sex selecting the male path, the standalone
///     weapon mesh hidden because that path is the weapon's model, and equal paths merged into one visual. Near miss:
///     the scanner fix reaching the weapon route (a female draws the female addon, alone or beside the rigid weapon,
///     or two addon visuals for Spiked Knuckles).
/// </summary>
public sealed class FalloutHandToHandWeaponAddonTests
{
    private const string BrassKnuckles = @"Weapons\Hand2Hand\BrassKnuckles.NIF";
    private const string BrassKnucklesFemale = @"Weapons\Hand2Hand\BrassKnucklesf.NIF";
    private const string SpikedKnuckles = @"Weapons\Hand2Hand\SpikedKnuckles.NIF";
    private const string SpikedKnucklesFemale = @"Weapons\Hand2Hand\SpikedKnucklesf.NIF";

    /// <summary>
    ///     Brass Knuckles shape: MODL is the weapon's model, MOD3 differs. Both sexes: the male addon alone, standalone
    ///     hidden, owner field MaleModelPath (HEAD). Near miss: a female drawing BrassKnucklesf.NIF.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    internal void Resolve_AddonWithFemaleModel_PlansTheMaleAddonAloneAsAtHead(BethesdaGame game, bool isFemale)
    {
        var visual = Resolve(game, isFemale, BrassKnuckles, Addon("ARMABrassKnuckles", BrassKnuckles,
            BrassKnucklesFemale));

        Assert.False(visual.RenderStandaloneMesh);
        var addon = Assert.Single(visual.AddonMeshes!);
        Assert.Equal(@"meshes\" + BrassKnuckles, addon.MeshPath, true);
        Assert.Equal("MaleModelPath", Assert.Single(addon.AssetOwners).Field);
    }

    /// <summary>
    ///     Spiked Knuckles shape: ARMASpikedKnuckles (MODL SpikedKnuckles, MOD3 SpikedKnucklesf) and the TEST addon
    ///     0x0009FB03 (MOD3 equal to MODL). HEAD: both found by the male path, both select SpikedKnuckles.NIF for
    ///     either sex, merged into ONE visual with two owners (MaleModelPath), standalone hidden. Near miss: a female
    ///     drawing two addon visuals (SpikedKnucklesf.NIF and SpikedKnuckles.NIF).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    internal void Resolve_TwoAddonsOnOneWeapon_PlansOneMergedMaleVisualAsAtHead(BethesdaGame game, bool isFemale)
    {
        var visual = Resolve(game, isFemale, SpikedKnuckles,
            Addon("ARMASpikedKnuckles", SpikedKnuckles, SpikedKnucklesFemale),
            Addon("TEST", SpikedKnuckles, SpikedKnuckles));

        Assert.False(visual.RenderStandaloneMesh);
        var addon = Assert.Single(visual.AddonMeshes!);
        Assert.Equal(@"meshes\" + SpikedKnuckles, addon.MeshPath, true);
        Assert.Equal(2, addon.AssetOwners.Count);
        Assert.All(addon.AssetOwners, owner => Assert.Equal("MaleModelPath", owner.Field));
    }

    /// <summary>An ARMA with no MOD3: the male addon alone for both sexes, standalone hidden (HEAD).</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    internal void Resolve_AddonWithoutFemaleModel_PlansTheMaleAddonAloneAsAtHead(BethesdaGame game, bool isFemale)
    {
        var visual = Resolve(game, isFemale, BrassKnuckles, Addon("ARMABrassKnuckles", BrassKnuckles, null));

        Assert.False(visual.RenderStandaloneMesh);
        Assert.Equal(@"meshes\" + BrassKnuckles, Assert.Single(visual.AddonMeshes!).MeshPath, true);
    }

    private static ArmaAddonScanEntry Addon(string editorId, string maleModel, string? femaleModel) => new()
    {
        EditorId = editorId,
        BipedFlags = 0x10,
        MaleModelPath = maleModel,
        FemaleModelPath = femaleModel
    };

    private static WeaponVisual Resolve(BethesdaGame game, bool isFemale, string weaponModel,
        params ArmaAddonScanEntry[] addons)
    {
        var addonsById = new Dictionary<uint, ArmaAddonScanEntry>();
        for (var index = 0; index < addons.Length; index++)
        {
            addonsById[(uint)(10 + index)] = addons[index];
        }

        var resolver = new NpcWeaponResolver(
            new Dictionary<uint, PackageScanEntry>(),
            new Dictionary<uint, WeapScanEntry>
            {
                [2] = new WeapScanEntry
                {
                    ModelPath = weaponModel,
                    WeaponType = WeaponType.HandToHandMelee,
                    Damage = 18,
                    ShotsPerSec = 1.3f,
                    Health = 100,
                    HandGripAnim = 0xff
                }
            },
            addonsById,
            new Dictionary<uint, List<uint>>(),
            new Dictionary<uint, IdleScanEntry>(),
            game: game);

        var visual = resolver.Resolve(new NpcScanEntry { IsFemale = isFemale }, [new InventoryItem(2, 1)]);
        Assert.True(visual.IsVisible);
        return visual;
    }
}
