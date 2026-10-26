// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Formats.Havok.Havok2010ProjectFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Signature-qualified layouts and hostile structural boundaries for authored behavior references.</summary>
public sealed class Havok2010ProjectReaderTests
{
    [Fact]
    public void ReadsLinkedProjectAndCharacterStringsInAuthoredOrder()
    {
        var token = TestContext.Current.CancellationToken;
        var project = Havok2010PackfileReader.Read(Fixture.Project().Bytes, token);
        var data = Assert.Single(project.Projects);
        var strings = Assert.Single(project.ProjectStrings);
        Assert.Equal(data.StringData, strings.Address);
        Assert.Equal(@"Characters\authored.hkx", Assert.Single(strings.CharacterFilenames));
        Assert.Empty(project.Characters);
        Assert.Empty(project.SplineAnimations);
        var character = Havok2010PackfileReader.Read(Fixture.Character(filenames:
            [@"Custom\first.hkx", @"Custom\second.hkx"]).Bytes, token);
        Assert.Equal(Assert.Single(character.Characters).StringData, Assert.Single(character.CharacterStrings).Address);
        var references = Assert.Single(character.CharacterStrings);
        Assert.Equal(new[] { @"Animations\male\Idle.hkx", @"Animations\Other.hkx" }, references.AnimationNames);
        Assert.Equal(new[] { @"Custom\first.hkx", @"Custom\second.hkx" }, references.AnimationFilenames);
        Assert.Equal(@"Character Assets\skeleton.hkx", references.RigName);
        Assert.Equal(@"Behaviors\master.hkx", references.BehaviorFilename);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RejectsDifferentClassSignature(bool project)
    {
        var fixture = project ? Fixture.Project() : Fixture.Character();
        Fixture.Put(fixture.Bytes, fixture.StringSignature, 1);
        Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RejectsTruncatedFixedStringObject(bool project)
    {
        var fixture = project ? Fixture.Project() : Fixture.Character();
        Fixture.Put(fixture.Bytes, fixture.OwnerStringFixup + 4, Fixture.PayloadLength - 4);
        Fixture.Put(fixture.Bytes, fixture.StringVirtualFixup, Fixture.PayloadLength - 4);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true, 0x80000000u)]
    [InlineData(false, 0x80000000u)]
    [InlineData(true, 0x7fffffffu)]
    [InlineData(false, 0x7fffffffu)]
    public void RejectsInvalidReferenceArrayCount(bool project, uint count)
    {
        var fixture = project ? Fixture.Project() : Fixture.Character();
        Fixture.Put(fixture.Bytes, fixture.DataStart + Fixture.StringObject + 0x24, count);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }
}
