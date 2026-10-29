// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Default bow ammunition preserves native container order and refuses unresolved selected inputs.</summary>
public sealed class OriginalSkyrimAmmunitionResolverTests
{
    /// <summary>Container order wins over dictionary order and stack size without rewriting source inventory.</summary>
    [Fact]
    public void FirstPositiveAmmoWinsConstantTiesInContainerOrderAndKeepsItsCountAndOwner()
    {
        var index = Index(); // Dictionary order deliberately opposes the first inventory order.
        var issues = new List<string>();
        InventoryItem[] inventory = [new(0x999, 99), new(0x200, 12), new(0x100, 999)];

        var first = OriginalSkyrimAmmunitionResolver.Resolve(index, inventory, Bow(), false, issues);
        var reversed = OriginalSkyrimAmmunitionResolver.Resolve(index,
            [new(0x100, 999), new(0x200, 12)], Bow(), false, issues);

        Assert.NotNull(first);
        Assert.Equal(0x200u, first.FormId);
        Assert.Equal(12, first.Count);
        Assert.Equal(@"meshes\Weapons\second.nif", first.MeshPath);
        Assert.Equal("AMMO", first.Owner.Signature);
        Assert.Equal(0x200u, first.Owner.FileLocalFormId);
        Assert.Equal(456L, first.Owner.RecordOffset);
        Assert.Equal("StoredBytes", first.Owner.Status);
        Assert.NotNull(reversed);
        Assert.Equal(0x100u, reversed.FormId);
        Assert.Equal(999, reversed.Count);
        Assert.Empty(issues);
        Assert.Equal(new InventoryItem[] { new(0x999, 99), new(0x200, 12), new(0x100, 999) }, inventory);
    }

    /// <summary>A selected malformed arrow remains an explicit failure rather than falling through to a later arrow.</summary>
    [Fact]
    public void MalformedFirstAmmoIsNotReplacedWithALaterRenderableCandidate()
    {
        var index = Index();
        index.Ammunition[0x100] = index.Ammunition[0x100] with { PreparationIssues = ["Broken first MODS"] };
        var issues = new List<string>();

        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(index,
            [new(0x100, 1), new(0x200, 12)], Bow(), false, issues);

        Assert.Null(ammo);
        Assert.Contains(issues, issue => issue.Contains("00000100") && issue.Contains("Broken first MODS"));
    }

    /// <summary>Nonpositive inventory entries neither win selection nor introduce unresolved source issues.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-7)]
    public void NonpositiveAmmoAndLeveledEntriesDoNotParticipateInSelection(int count)
    {
        var index = Index();
        index.Ammunition[0x100] = index.Ammunition[0x100] with { PreparationIssues = ["Unused malformed arrow"] };
        index.LeveledItems[0x300] = [0x100];
        var issues = new List<string>();

        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(index,
            [new(0x100, count), new(0x300, count), new(0x200, 12)], Bow(), false, issues);

        Assert.NotNull(ammo);
        Assert.Equal(0x200u, ammo.FormId);
        Assert.Equal(12, ammo.Count);
        Assert.Empty(issues);
    }

    /// <summary>Repeated positive selected stacks are not silently summed or truncated.</summary>
    [Fact]
    public void DuplicateSelectedPositiveStacksRequireAnExplicitCountDecision()
    {
        var issues = new List<string>();

        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(Index(),
            [new(0x100, 2), new(0x200, 12), new(0x100, 3)], Bow(), false, issues);

        Assert.Null(ammo);
        Assert.Contains(issues, issue => issue.Contains("duplicated", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Generated and leveled inventories do not masquerade as unchanged base-container ammunition.</summary>
    [Theory]
    [InlineData("generated")]
    [InlineData("leveled")]
    public void UnqualifiedInventorySourcesDoNotProduceAQuiver(string source)
    {
        var index = Index();
        index.LeveledItems[0x300] = [0x200];
        InventoryItem[] inventory = source == "leveled"
            ? [new(0x100, 12), new(0x300, 1)] : [new(0x100, 12)];
        var issues = new List<string>();

        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(index, inventory, Bow(), source == "generated", issues);

        Assert.Null(ammo);
        Assert.Contains(issues, issue => issue.Contains(source, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Hidden equipment and other weapon or game routes do not consume ammunition-only failures.</summary>
    [Theory]
    [InlineData("other-game")]
    [InlineData("hidden")]
    [InlineData("no-weapon")]
    [InlineData("sword")]
    [InlineData("unknown-type")]
    [InlineData("crossbow")]
    public void OnlyTheVisibleSkyrimBowRouteConsumesAmmoPreparation(string scenario)
    {
        var index = Index(scenario == "other-game" ? BethesdaGame.FalloutNewVegas : BethesdaGame.Skyrim);
        index.Ammunition[0x100] = index.Ammunition[0x100] with { PreparationIssues = ["Must not be consumed"] };
        var weapon = scenario == "no-weapon" ? null : new WeaponVisual
        {
            IsVisible = scenario != "hidden",
            SkyrimWeaponType = scenario switch
            {
                "sword" => OriginalSkyrimWeaponType.OneHandSword,
                "unknown-type" => null,
                "crossbow" => OriginalSkyrimWeaponType.Crossbow,
                _ => OriginalSkyrimWeaponType.Bow
            },
            AttachmentMode = WeaponAttachmentMode.HolsterPose
        };
        var issues = new List<string>();

        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(index, [new(0x100, 12)], weapon, true, issues);

        Assert.Null(ammo);
        Assert.Empty(issues);
    }

    /// <summary>An absent authored model cannot become a nonempty path through mesh-prefix normalization.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingAuthoredModelDoesNotBecomeAMeshesDirectoryOrFallBack(string? path)
    {
        var index = Index();
        index.Ammunition[0x100] = index.Ammunition[0x100] with { ModelPath = path };
        var issues = new List<string>();

        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(index,
            [new(0x100, 12), new(0x200, 1)], Bow(), false, issues);

        Assert.Null(ammo);
        Assert.Contains(issues, issue => issue.Contains("model", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Texture selection preserves ordered duplicates and selected TXST identities after index mutation.</summary>
    [Fact]
    public void TextureReferencesKeepWireZeroNullSentinelAndSelectedRecordSemantics()
    {
        var index = Index();
        var texture = new TextureSetRecord { FormId = 0x400, DiffuseTexture = "selected.dds" };
        index.TextureSets[0x400] = texture;
        // A plugin record cannot replace the engine's built-in null-texture sentinel.
        index.TextureSets[0x28] = new TextureSetRecord { FormId = 0x28, DiffuseTexture = "decoy.dds" };
        var entries = new List<AlternateTextureEntry>
        {
            new("NoOp", 0, 0), new("Hide", 0x28, 3), new("Paint", 0x400, 7), new("Repaint", 0x400, 7)
        };
        index.Ammunition[0x100] = index.Ammunition[0x100] with { AlternateTextures = entries };
        var issues = new List<string>();

        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(index, [new(0x100, 12)], Bow(), false, issues);
        entries.Clear();
        index.TextureSets[0x400] = texture with { DiffuseTexture = "later.dds" };

        Assert.NotNull(ammo);
        Assert.Empty(issues);
        Assert.Equal(new[] { "Hide", "Paint", "Repaint" }, ammo.AlternateTextures.Select(pair => pair.Key.ShapeName));
        Assert.Null(ammo.AlternateTextures[0].Value);
        Assert.Equal(0x28u, ammo.AlternateTextures[0].Key.TextureSetFormId);
        Assert.Same(texture, ammo.AlternateTextures[1].Value);
        Assert.Same(texture, ammo.AlternateTextures[2].Value);
        Assert.Equal(7, ammo.AlternateTextures[1].Key.Index);
        Assert.Equal(7, ammo.AlternateTextures[2].Key.Index);
    }

    /// <summary>A missing real texture-set reference cannot be treated as the built-in null sentinel.</summary>
    [Fact]
    public void MissingNonzeroTextureSetRefusesTheSelectedArrowWithoutLaterFallback()
    {
        var index = Index();
        index.Ammunition[0x100] = index.Ammunition[0x100] with
        {
            AlternateTextures = [new("Unknown", 0x00ABCDEF, 1)]
        };
        var issues = new List<string>();

        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(index,
            [new(0x100, 12), new(0x200, 1)], Bow(), false, issues);

        Assert.Null(ammo);
        Assert.Contains(issues, issue => issue.Contains("TXST 00ABCDEF"));
    }

    /// <summary>Only the qualified quiver setting is accepted; malformed overrides remain observable.</summary>
    [Theory]
    [InlineData("absent", true)]
    [InlineData("twenty", true)]
    [InlineData("other", false)]
    [InlineData("malformed", false)]
    public void QuiverLimitRequiresAbsentOriginalDefaultOrAnExplicitQualifiedOverride(string settingKind, bool accepted)
    {
        var index = Index();
        if (settingKind != "absent")
        {
            index.QuiverSettings[0x500] = new OriginalSkyrimQuiverSettingScanEntry
            {
                FormId = 0x500, EditorId = "iMaxArrowsInQuiver",
                MaximumArrows = settingKind == "other" ? 21 : 20,
                PreparationIssues = settingKind == "malformed" ? ["Incomplete GMST declaration"] : []
            };
        }
        var issues = new List<string>();

        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(index, [new(0x100, 12)], Bow(), false, issues);

        if (accepted)
        {
            Assert.NotNull(ammo);
            Assert.Equal(12, ammo.Count);
            Assert.Empty(issues);
        }
        else
        {
            Assert.Null(ammo);
            Assert.NotEmpty(issues);
        }
    }

    /// <summary>Texture variants preserve the selected count and provenance or the explicit preparation refusal.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextureVariantsRetainEitherSelectedAmmunitionOrItsPreparationIssue(bool hasIssue)
    {
        var issues = new List<string>();
        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(Index(), [new(0x100, 12)], Bow(), false, issues);
        Assert.NotNull(ammo);
        ammo = ammo with { InventoryActorFormId = 0x13480 };
        var original = new NpcAppearance
        {
            Game = BethesdaGame.Skyrim, NpcFormId = 0x13480, WeaponVisual = Bow(),
            FaceGenTextureCoeffs = [1], Ammunition = hasIssue ? null : ammo,
            AmmunitionIssues = hasIssue ? ["Selected AMMO cannot be prepared"] : []
        };

        var variant = original.CloneWithTextureVariant([2], "variant");

        Assert.Equal(new float[] { 2 }, variant.FaceGenTextureCoeffs);
        Assert.Equal(new float[] { 1 }, original.FaceGenTextureCoeffs);
        Assert.Equal("variant", variant.RenderVariantLabel);
        Assert.Null(original.RenderVariantLabel);
        Assert.Same(original.WeaponVisual, variant.WeaponVisual);
        if (hasIssue)
        {
            Assert.Null(variant.Ammunition);
            Assert.Equal("Selected AMMO cannot be prepared", Assert.Single(variant.AmmunitionIssues));
        }
        else
        {
            Assert.Same(ammo, variant.Ammunition);
            Assert.Equal(0x13480u, variant.Ammunition!.InventoryActorFormId);
            Assert.Equal(12, variant.Ammunition.Count);
            Assert.Empty(variant.AmmunitionIssues);
        }
    }

    /// <summary>Inventory without an ammunition candidate introduces no speculative quiver failure.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrUnrelatedInventoryDoesNotInventAnAmmoIssue(bool absent)
    {
        var issues = new List<string>();
        var ammo = OriginalSkyrimAmmunitionResolver.Resolve(Index(),
            absent ? null : [new(0x999, 12)], Bow(), false, issues);
        Assert.Null(ammo);
        Assert.Empty(issues);
    }

    /// <summary>Builds two ordered synthetic AMMO records with distinct source owners.</summary>
    /// <param name="game">Game route to exercise.</param>
    /// <returns>A fresh mutable test index, with no external resources.</returns>
    private static NpcAppearanceIndex Index(BethesdaGame game = BethesdaGame.Skyrim)
    {
        var index = new NpcAppearanceIndex { Game = game };
        index.Ammunition[0x100] = new OriginalSkyrimAmmoScanEntry { FormId = 0x100, ModelPath = @"Weapons\first.nif" };
        index.Ammunition[0x200] = new OriginalSkyrimAmmoScanEntry { FormId = 0x200, ModelPath = @"Weapons\second.nif" };
        index.StoredOwners[0x100] = new AssetRecordOwner("StoredBytes", "AMMO", 0x100, null, null, null, 123, 0);
        index.StoredOwners[0x200] = new AssetRecordOwner("StoredBytes", "AMMO", 0x200, null, null, null, 456, 0);
        return index;
    }

    /// <summary>Creates the already-selected, visible original Skyrim sheathed-bow decision.</summary>
    /// <returns>A fresh synthetic weapon carrier.</returns>
    private static WeaponVisual Bow() => new()
    {
        WeaponFormId = 0x13985, IsVisible = true, SkyrimWeaponType = OriginalSkyrimWeaponType.Bow,
        AttachmentMode = WeaponAttachmentMode.HolsterPose, SourceKind = WeaponVisualSourceKind.EsmBestWeapon
    };
}
