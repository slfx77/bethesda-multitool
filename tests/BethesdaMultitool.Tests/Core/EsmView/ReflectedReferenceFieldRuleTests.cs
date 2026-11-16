using System.Reflection;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.AI;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     The record panel's rule for which reflected model properties are references. The fixtures are the real model
///     types, read by reflection, so a property whose name or type changes moves the result.
/// </summary>
public sealed class ReflectedReferenceFieldRuleTests
{
    /// <summary>The typed records that reach the panel's reflection loop and hold registry-only links.</summary>
    private static readonly Type[] ReflectionRouteTypes =
    [
        typeof(ProjectileRecord),
        typeof(ExplosionRecord),
        typeof(BaseEffectRecord),
        typeof(WeatherRecord)
    ];

    [Theory]
    [InlineData(typeof(ProjectileRecord), "Light")]
    [InlineData(typeof(ProjectileRecord), "MuzzleFlashLight")]
    [InlineData(typeof(ProjectileRecord), "Explosion")]
    [InlineData(typeof(ProjectileRecord), "Sound")]
    [InlineData(typeof(ProjectileRecord), "CountdownSound")]
    [InlineData(typeof(ProjectileRecord), "DeactivateSound")]
    [InlineData(typeof(ProjectileRecord), "DefaultWeaponSource")]
    [InlineData(typeof(ExplosionRecord), "Light")]
    [InlineData(typeof(ExplosionRecord), "Sound1")]
    [InlineData(typeof(ExplosionRecord), "ImpactDataSet")]
    [InlineData(typeof(ExplosionRecord), "Sound2")]
    [InlineData(typeof(ExplosionRecord), "Enchantment")]
    [InlineData(typeof(BaseEffectRecord), "AssociatedItem")]
    [InlineData(typeof(BaseEffectRecord), "Projectile")]
    [InlineData(typeof(BaseEffectRecord), "Explosion")]
    [InlineData(typeof(WeatherRecord), "ImageSpaceModifier")]
    public void Registry_only_links_are_references(Type recordType, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(recordType);
        var propertyType = PropertyType(recordType, propertyName);

        Assert.True(ReflectedReferenceFieldRule.IsReferenceField(propertyName, propertyType));
    }

    /// <summary>
    ///     Neither name is in EsmFormIdPropertyRegistry. TerminalRecord.SoundLoopFormId (the registry holds
    ///     LoopSoundFormId) is a reference only through the FormId suffix: it fails a registry-only rule and a
    ///     legacy-list-only rule. AttackRace (a legacy name no model property carries, so it is asserted by name) is a
    ///     reference only through the legacy list: it fails a registry-only rule and a suffix-only rule.
    /// </summary>
    [Fact]
    public void Legacy_and_FormId_suffix_stay_references()
    {
        var soundLoopType = PropertyType(typeof(TerminalRecord), "SoundLoopFormId");

        Assert.True(ReflectedReferenceFieldRule.IsReferenceField("SoundLoopFormId", soundLoopType));
        Assert.True(ReflectedReferenceFieldRule.IsReferenceField("AttackRace", typeof(uint)));
    }

    [Theory]
    [InlineData(typeof(ProjectileRecord), "FormId")]
    [InlineData(typeof(ProjectileRecord), "SoundLevel")]
    [InlineData(typeof(ExplosionRecord), "Flags")]
    [InlineData(typeof(BaseEffectRecord), "Archetype")]
    [InlineData(typeof(NpcRecord), "HairColor")]
    [InlineData(typeof(PackageTarget), "FormIdOrType")]
    [InlineData(typeof(DialogueCondition), "Reference")]
    public void Values_and_identity_are_not_references(Type recordType, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(recordType);
        var propertyType = PropertyType(recordType, propertyName);

        Assert.False(ReflectedReferenceFieldRule.IsReferenceField(propertyName, propertyType));
    }

    [Fact]
    public void Only_uint_types_qualify()
    {
        Assert.False(ReflectedReferenceFieldRule.IsReferenceField("Script", typeof(string)));
        Assert.False(ReflectedReferenceFieldRule.IsReferenceField("Explosion", typeof(int)));
    }

    [Fact]
    public void Reflection_route_census_is_sixteen()
    {
        var count = 0;
        foreach (var recordType in ReflectionRouteTypes)
        {
            foreach (var property in recordType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (ReflectedReferenceFieldRule.IsReferenceField(property.Name, property.PropertyType) &&
                    !property.Name.EndsWith("FormId", StringComparison.Ordinal) &&
                    !ReflectedReferenceFieldRule.LegacyNames.Contains(property.Name))
                {
                    count++;
                }
            }
        }

        Assert.Equal(16, count);
    }

    /// <summary>
    ///     The rule accepts both names. Only SubTerminal can change a visible row: no reader fills ResultScript, so it
    ///     is always null and the panel skips it, before and after.
    /// </summary>
    [Theory]
    [InlineData("ResultScript")]
    [InlineData("SubTerminal")]
    public void Nested_terminal_links_are_references(string propertyName)
    {
        var propertyType = PropertyType(typeof(TerminalMenuItem), propertyName);

        Assert.Equal(typeof(uint?), propertyType);
        Assert.True(ReflectedReferenceFieldRule.IsReferenceField(propertyName, propertyType));
    }

    private static Type PropertyType(Type owner, string propertyName)
    {
        var property = owner.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        Assert.NotNull(property);
        return property.PropertyType;
    }
}
