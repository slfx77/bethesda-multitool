// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Formats.Havok.Havok2010ProjectFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Character-local property metadata/value identity and graph-name boundaries.</summary>
public sealed class Havok2010CharacterPropertyReaderTests
{
    /// <summary>Graph property zero names IsMale while the same character-local property resides at index two.</summary>
    [Fact]
    public void PreservesDistinctGraphAndCharacterPropertyIndices()
    {
        var graph = Havok2010PackfileReader.Read(Havok2010BehaviorFixture.Create(includeStartup: true).Bytes,
            TestContext.Current.CancellationToken);
        var character = Read(Fixture.CharacterWithProperties());
        var graphName = Assert.Single(Assert.Single(graph.BehaviorGraphStrings).CharacterPropertyNames);
        var names = Assert.Single(character.CharacterStrings).CharacterPropertyNames;
        var data = Assert.Single(character.Characters);
        var values = Assert.Single(character.VariableValueSets);
        Assert.Equal("IsMale", graphName);
        Assert.Equal(new[] { "IsFemale", "Unrelated", "IsMale" }, names);
        Assert.Equal(values.Address, data.CharacterPropertyValues);
        Assert.Equal(Assert.Single(character.CharacterStrings).Address, data.StringData);
        Assert.Equal(3, data.CharacterPropertyInfos.Length);
        Assert.Equal((sbyte)0, data.CharacterPropertyInfos[0].Type);
        Assert.Equal((sbyte)0, data.CharacterPropertyInfos[2].Type);
        Assert.Equal(0u, values.WordVariableValues[0]);
        Assert.Equal(1u, values.WordVariableValues[2]);
        Assert.NotEqual(graphName, names[0]);
        Assert.Equal(graphName, names[2]);
    }

    /// <summary>Owned values retain unusual raw metadata and nonfinite bit patterns without decoding policy.</summary>
    [Fact]
    public void OwnsPropertyNamesMetadataAndValues()
    {
        var fixture = Fixture.CharacterWithProperties();
        var character = Read(fixture);
        Array.Fill(fixture.Bytes, (byte)0);
        Assert.Equal("IsMale", Assert.Single(character.CharacterStrings).CharacterPropertyNames[2]);
        Assert.Equal(new Havok2010VariableInfo(-2, 0x8001, 4),
            Assert.Single(character.Characters).CharacterPropertyInfos[1]);
        Assert.Equal(0x7fc01234u, Assert.Single(character.VariableValueSets).WordVariableValues[1]);
    }

    /// <summary>Structural reading retains ambiguous/null names for semantic admission instead of inventing identities.</summary>
    [Fact]
    public void PreservesNullAndDuplicatePropertyNames()
    {
        var character = Read(Fixture.CharacterWithProperties(["IsMale", null, "IsMale"]));
        Assert.Equal(new string?[] { "IsMale", null, "IsMale" },
            Assert.Single(character.CharacterStrings).CharacterPropertyNames);
        Assert.Equal(new uint[] { 0, 0x7fc01234, 1 }, Assert.Single(character.VariableValueSets).WordVariableValues);
    }

    /// <summary>Existing characters without property storage stay empty and do not acquire synthesized values.</summary>
    [Fact]
    public void LeavesAbsentPropertiesAbsent()
    {
        var character = Read(Fixture.Character());
        var data = Assert.Single(character.Characters);
        Assert.Empty(data.CharacterPropertyInfos);
        Assert.Null(data.CharacterPropertyValues);
        Assert.Empty(Assert.Single(character.CharacterStrings).CharacterPropertyNames);
        Assert.Empty(character.VariableValueSets);
    }

    /// <summary>Both property name and six-byte metadata arrays reject counts beyond capacity before allocation.</summary>
    /// <param name="field">Array header within the independent fixture data.</param>
    [Theory]
    [InlineData(64 + 0x50)]
    [InlineData(Fixture.StringObject + 0x38)]
    public void RejectsPropertyCountBeyondCapacity(int field)
    {
        var fixture = Fixture.CharacterWithProperties();
        Fixture.Put(fixture.Bytes, fixture.DataStart + field + 4, int.MaxValue);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>A valid count cannot make incomplete metadata or name-pointer storage readable.</summary>
    /// <param name="field">Array relocation redirected to the last four bytes of source data.</param>
    [Theory]
    [InlineData(64 + 0x50)]
    [InlineData(Fixture.StringObject + 0x38)]
    public void RejectsIncompletePropertyStorage(int field)
    {
        var fixture = Fixture.CharacterWithProperties();
        Fixture.Put(fixture.Bytes, fixture.PointerFixups[field] + 4, Fixture.PayloadLength - 4);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Property-value pointers must retain declared object identities rather than arbitrary in-range bytes.</summary>
    [Fact]
    public void RejectsUndeclaredPropertyValueSet()
    {
        var fixture = Fixture.CharacterWithProperties();
        Fixture.Put(fixture.Bytes, fixture.PointerFixups[64 + 0x68] + 4, 400);
        var error = Assert.Throws<InvalidDataException>(() => Read(fixture));
        Assert.Contains("virtual object", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Reads one independent fixture with the current test cancellation token.</summary>
    /// <param name="fixture">Owned synthetic character source.</param>
    /// <returns>Raw structural storage without property binding or graph execution.</returns>
    private static Havok2010Packfile Read(Fixture fixture) =>
        Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
}
