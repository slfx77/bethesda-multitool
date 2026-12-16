// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Composed-preview hand assignments and independently calculated occupied-slot weapon adjustments.</summary>
public sealed class OriginalSkyrimPreviewContextTests
{
    /// <summary>Only winning ARMO-owned slots contribute, including repeated occurrences of the same addon.</summary>
    [Fact]
    public void OccupiedSlotsRetainRepeatedAddonAndExcludeRetiredOrExtensionInputs()
    {
        var retired = Part(1, 12, 12, null, skin: true);
        var coat = Part(2, 28, 12, .2f, priority: 1);
        var plan = Plan(sources: [retired, coat]);
        var multiplier = Multiplier(.5f);
        var result = Prepare(plan, multiplier);
        var context = Assert.IsType<OriginalSkyrimPreviewContext>(result.Context);
        Assert.Null(result.UnavailableReason);
        Assert.Equal(.65f, context.WeaponAdjustment, 6); // 50/100 * .5 + .2 + .2.
        Assert.Same(multiplier, context.Multiplier);
        Assert.Equal(new[] { 2, 3 }, context.SlotContributions.Select(value => value.Slot));
        Assert.All(context.SlotContributions, value =>
        {
            Assert.Equal(2u, value.ArmorFormId);
            Assert.Equal(102u, value.AddonFormId);
            Assert.Equal(.2f, value.Adjustment);
        });
        Assert.Equal(0, context.LeftHandType);
        Assert.Equal(0, context.RightHandType);
        Assert.Null(context.RightHandWeaponFormId);
        Assert.Null(context.RightHandWeaponType);
    }

    /// <summary>Slot accumulation order is independent of source enumeration; actor weight is added after that sum.</summary>
    [Fact]
    public void SumsInSlotOrderBeforeAddingActorWeight()
    {
        var result = Prepare(Plan(sources:
            [Part(3, 4, 4, .2f), Part(2, 2, 2, -1e20f), Part(1, 1, 1, 1e20f)]), Multiplier(.5f));
        var context = Assert.IsType<OriginalSkyrimPreviewContext>(result.Context);
        Assert.Equal(.45f, context.WeaponAdjustment);
        Assert.Equal(new[] { 0, 1, 2 }, context.SlotContributions.Select(value => value.Slot));
    }

    /// <summary>A non-owning extension needs no DNAM value; an owned slot cannot substitute zero for missing data.</summary>
    [Theory]
    [InlineData(0u, true)]
    [InlineData(4u, false)]
    public void OnlyEligibleOccupiedSlotsRequireDnam(uint owningSlots, bool available)
    {
        var result = Prepare(Plan(sources: [Part(1, 4, owningSlots, null)]), Multiplier(.5f));
        Assert.Equal(available, result.Context is not null);
        if (available)
        {
            Assert.Equal(.25f, result.Context!.WeaponAdjustment);
            Assert.Empty(result.Context.SlotContributions);
        }
        else
        {
            Assert.Contains("slot 2", result.UnavailableReason);
        }
    }

    /// <summary>Actor weights need explicit finite authored evidence within the original domain.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(-1f)]
    [InlineData(101f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void RefusesMissingOrInvalidWeight(float? weight)
    {
        var result = Prepare(Plan(weight: weight), Multiplier(.5f));
        Assert.Null(result.Context);
        Assert.Contains("actor weight", result.UnavailableReason);
    }

    /// <summary>Unavailable source-qualified settings remain unavailable instead of acquiring the native default.</summary>
    [Fact]
    public void RefusesUnavailableMultiplierAndMalformedSelectedDnam()
    {
        var unavailable = Prepare(Plan(), Multiplier(null));
        Assert.Null(unavailable.Context);
        Assert.Contains("multiplier", unavailable.UnavailableReason);
        foreach (var item in new[]
        {
            Part(1, 4, 4, float.NaN),
            Part(1, 4, 4, float.PositiveInfinity),
            Part(1, 4, 4, .2f, issues: ["duplicate DNAM"])
        })
        {
            var result = Prepare(Plan(sources: [item]), Multiplier(.5f));
            Assert.Null(result.Context);
            Assert.Contains("ARMA 00000065", result.UnavailableReason);
        }
    }

    /// <summary>Finite native arithmetic is clamped only after combining all qualified inputs.</summary>
    [Theory]
    [InlineData(-2f, 0f)]
    [InlineData(2f, 1f)]
    public void ClampsFinalAdjustment(float multiplier, float expected)
    {
        Assert.Equal(expected, Assert.IsType<OriginalSkyrimPreviewContext>(
            Prepare(Plan(weight: 100), Multiplier(multiplier)).Context).WeaponAdjustment);
    }

    /// <summary>Sheathing preserves each qualified physical weapon's original behavior hand type.</summary>
    /// <param name="scenario">The admitted selected weapon fixture.</param>
    /// <param name="expectedType">Its independently known original WEAP subtype.</param>
    [Theory]
    [InlineData(null, 1)]
    [InlineData("dagger", 2)]
    [InlineData("axe", 3)]
    [InlineData("mace", 4)]
    [InlineData("two-hand-sword", 5)]
    [InlineData("two-hand-axe", 6)]
    [InlineData("bow", 7)]
    [InlineData("staff", 8)]
    public void SelectedHolsteredWeaponRetainsOriginalHandType(string? scenario, int expectedType)
    {
        var context = Assert.IsType<OriginalSkyrimPreviewContext>(Prepare(Plan(weapon: Sword(scenario)), Multiplier(.5f)).Context);
        Assert.Equal(expectedType, context.RightHandType);
        Assert.Equal((OriginalSkyrimWeaponType)expectedType, context.RightHandWeaponType);
        Assert.Equal(0, context.LeftHandType);
        Assert.Equal(0x800u, context.RightHandWeaponFormId);
        Assert.False(context.WeaponDrawn);
    }

    /// <summary>User-requested weapon exclusion is an explicit empty composed hand, not an inference about the live actor.</summary>
    [Fact]
    public void ExplicitNoWeaponOptionProducesEmptyPreviewHands()
    {
        var plan = Plan(weapon: Sword("bow"), options: new NpcCompositionOptions { IncludeWeapon = false });
        var context = Assert.IsType<OriginalSkyrimPreviewContext>(Prepare(plan, Multiplier(.5f)).Context);
        Assert.Equal(0, context.RightHandType);
        Assert.Null(context.RightHandWeaponFormId);
        Assert.Null(context.RightHandWeaponType);
    }

    /// <summary>A shield whose equipment slot is unknown leaves the left hand undecided.</summary>
    [Fact]
    public void RefusesAShieldWithoutSlotEvidence()
    {
        var result = Prepare(Plan(sources: [Part(1, 1u << 9, 1u << 9, 0)], weapon: Sword()), Multiplier(.5f));
        Assert.Null(result.Context);
        Assert.False(string.IsNullOrWhiteSpace(result.UnavailableReason));
    }

    /// <summary>A weapon that the picture leaves out leaves the hand empty; the person is posed without it.</summary>
    [Theory]
    [InlineData("bow-ammo")]
    [InlineData("crossbow")]
    [InlineData("dagger-ammo")]
    [InlineData("unresolved")]
    [InlineData("leveled")]
    [InlineData("missing-plan")]
    [InlineData("missing-attachment")]
    [InlineData("addon")]
    [InlineData("ammo")]
    [InlineData("drawn")]
    public void AWeaponThatIsNotShownLeavesTheHandEmpty(string scenario)
    {
        var result = Prepare(Plan(weapon: Sword(scenario),
            omitWeaponPlan: scenario == "missing-plan", attachmentFailure: scenario == "missing-attachment"), Multiplier(.5f));
        var context = Assert.IsType<OriginalSkyrimPreviewContext>(result.Context);
        Assert.Equal(0, context.RightHandType);
        Assert.Null(context.RightHandWeaponFormId);
    }

    /// <summary>Automatic preparation cannot replace a requested bind/explicit pose or invent a full-body head-only context.</summary>
    [Theory]
    [InlineData("bind")]
    [InlineData("explicit")]
    [InlineData("head")]
    public void RefusesPoseOverridesAndHeadOnlyComposition(string scenario)
    {
        var options = new NpcCompositionOptions
        {
            BindPose = scenario == "bind", HeadOnly = scenario == "head", AnimOverride = scenario == "explicit" ? "manual.kf" : null
        };
        Assert.Null(Prepare(Plan(options: options), Multiplier(.5f)).Context);
    }

    /// <summary>Overflow and cancellation cannot publish partially accumulated context.</summary>
    [Fact]
    public void RefusesOverflowAndHonorsCancellation()
    {
        var plan = Plan(sources: [Part(1, 12, 12, float.MaxValue)]);
        Assert.Null(Prepare(plan, Multiplier(.5f)).Context);
        Assert.Throws<OperationCanceledException>(() => OriginalSkyrimPreviewContextPreparation.Prepare(
            plan, Biped(plan), Multiplier(.5f), new CancellationToken(true)));
    }

    private static OriginalSkyrimPreviewContextResult Prepare(NpcCompositionPlan plan,
        OriginalSkyrimWeaponAdjustmentMultiplierResolution multiplier) =>
        OriginalSkyrimPreviewContextPreparation.Prepare(plan, Biped(plan), multiplier, TestContext.Current.CancellationToken);

    private static OriginalSkyrimBipedState Biped(NpcCompositionPlan plan) =>
        new(plan.BodyParts.Select(value => value.SkyrimSource!).Concat(plan.BodyEquipment));

    // Explicit synthetic qualified result: production callers pass the existing source-proof resolver's output.
    private static OriginalSkyrimWeaponAdjustmentMultiplierResolution Multiplier(float? value) =>
        new(value, false, null, [], [], value.HasValue ? "synthetic qualified override" : "synthetic unavailable winner");

    private static EquippedItem Part(uint id, uint slots, uint owningSlots, float? adjustment,
        byte priority = 0, bool skin = false, string[]? issues = null) => new()
    {
        BipedFlags = skin ? slots : owningSlots, MeshPath = $"meshes/{id}.nif",
        SkyrimArmature = new OriginalSkyrimArmature(id, id + 100, slots, owningSlots, priority, 1,
            $"meshes/{id}.nif", null, skin, false, null)
        {
            WeaponAdjustment = adjustment, WeaponAdjustmentIssues = issues ?? [],
            // Explicit synthetic absence proof; the shield control deliberately remains unqualified.
            EquipmentSlot = (owningSlots & (1u << 9)) == 0
                ? new OriginalSkyrimEquipmentSlotResolution(false, null, null, [], null) : null
        }
    };

    private static WeaponVisual Sword(string? scenario = null) => new()
    {
        WeaponFormId = 0x800, MeshPath = "meshes/sword.nif",
        SkyrimWeaponType = scenario switch
        {
            "dagger" or "dagger-ammo" => OriginalSkyrimWeaponType.OneHandDagger,
            "bow" or "bow-ammo" => OriginalSkyrimWeaponType.Bow,
            "axe" => OriginalSkyrimWeaponType.OneHandAxe,
            "mace" => OriginalSkyrimWeaponType.OneHandMace,
            "two-hand-sword" => OriginalSkyrimWeaponType.TwoHandSword,
            "two-hand-axe" => OriginalSkyrimWeaponType.TwoHandAxe,
            "staff" => OriginalSkyrimWeaponType.Staff,
            "crossbow" => OriginalSkyrimWeaponType.Crossbow,
            _ => OriginalSkyrimWeaponType.OneHandSword
        },
        SourceKind = scenario switch
        {
            "unresolved" => WeaponVisualSourceKind.OmittedUnresolved,
            "leveled" => WeaponVisualSourceKind.OmittedLeveledContextRequired,
            _ => WeaponVisualSourceKind.EsmBestWeapon
        },
        IsVisible = scenario is not ("unresolved" or "leveled"),
        AttachmentMode = scenario == "drawn" ? WeaponAttachmentMode.EquippedHandMounted : WeaponAttachmentMode.HolsterPose,
        AmmoFormId = scenario is "ammo" or "dagger-ammo" or "bow-ammo" ? 0x900u : null,
        AddonMeshes = scenario == "addon" ? [new WeaponAddonVisual { MeshPath = "meshes/extra.nif" }] : null
    };

    private static NpcCompositionPlan Plan(float? weight = 50f, IReadOnlyList<EquippedItem>? sources = null,
        WeaponVisual? weapon = null, NpcCompositionOptions? options = null, bool omitWeaponPlan = false, bool attachmentFailure = false)
    {
        sources ??= [];
        options ??= new NpcCompositionOptions();
        return new NpcCompositionPlan
        {
            Appearance = new NpcAppearance { Game = BethesdaGame.Skyrim, NpcFormId = 1, Weight = weight, WeaponVisual = weapon },
            Options = options, Head = new NpcHeadCompositionPlan(),
            BodyParts = sources.Where(value => value.SkyrimArmature!.IsSkin)
                .Select(value => new NpcBodyMeshPlan { MeshPath = value.MeshPath, SkyrimSource = value }).ToArray(),
            BodyEquipment = sources.Where(value => !value.SkyrimArmature!.IsSkin).ToArray(),
            Weapon = weapon is not { IsVisible: true } || !options.IncludeWeapon || omitWeaponPlan ? null : new NpcWeaponCompositionPlan
            {
                WeaponVisual = weapon, AttachmentOmitReason = attachmentFailure ? "missing exact mount" : null
            }
        };
    }
}
