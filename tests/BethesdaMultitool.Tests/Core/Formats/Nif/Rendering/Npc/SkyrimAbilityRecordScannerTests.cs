using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>The records between a Skyrim person and the smoke around it.</summary>
public sealed class SkyrimAbilityRecordScannerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_ability_gives_the_effects_that_no_condition_guards(bool bigEndian)
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "SPEL", bigEndian,
            ("SPIT", SpellData(4, bigEndian)), ("EFID", Word(0x11, bigEndian)), ("EFIT", new byte[12]),
            ("EFID", Word(0x12, bigEndian)), ("CTDA", new byte[32]), ("EFID", Word(0x13, bigEndian)));

        Assert.Equal([0x11u, 0x13u], SkyrimAbilityRecordScanner.Spell(bytes, bigEndian, record));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(3u)]
    public void A_spell_that_is_cast_is_no_ability(uint type)
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "SPEL", false,
            ("SPIT", SpellData(type, false)), ("EFID", Word(0x11, false)));

        Assert.Null(SkyrimAbilityRecordScanner.Spell(bytes, false, record));
    }

    [Fact]
    public void A_magic_effect_gives_its_scripts_with_the_values_of_their_properties()
    {
        var scripts = new VmadTestBytes().Header(5, 2, 1).Script("SmokeScript", 0, 2)
            .Property("Smoke", 1).Raw(0x00, 0x00, 0xFF, 0xFF, 0x22, 0x00, 0x00, 0x00)
            .Property("Nothing", 1).Raw(0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00).ToArray();
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "MGEF", false, ("VMAD", scripts));

        var script = Assert.Single(SkyrimAbilityRecordScanner.MagicEffect(bytes, false, record)!);

        Assert.Equal("SmokeScript", script.Name);
        Assert.Equal(new ScriptForm(0x22), script.Properties["smoke"]);
        Assert.Null(script.Properties["Nothing"]);
    }

    [Fact]
    public void A_visual_effect_names_its_art_object_and_that_names_its_model()
    {
        var (effect, effectRecord) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "RFCT", false,
            ("DATA", [.. Word(0x33, false), .. Word(0x44, false), .. Word(0, false)]));
        var (empty, emptyRecord) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "RFCT", false, ("DATA", new byte[12]));
        var (art, artRecord) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "ARTO", false,
            ("MODL", EsmTestRecordBuilder.NullTermString(@"Actors\Smoke.nif")));

        Assert.Equal(0x33u, SkyrimAbilityRecordScanner.VisualEffect(effect, false, effectRecord));
        Assert.Null(SkyrimAbilityRecordScanner.VisualEffect(empty, false, emptyRecord));
        Assert.Equal(@"Actors\Smoke.nif", SkyrimAbilityRecordScanner.ArtObject(art, false, artRecord));
    }

    [Fact]
    public void A_person_has_the_scripts_of_the_race_and_its_own_that_can_show_something()
    {
        var index = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        index.Abilities.Add(1, [10]);
        index.Abilities.Add(2, [11, 12, 10]);
        index.EffectScripts.Add(10, [Script("OfTheRace", 20)]);
        index.EffectScripts.Add(11, [Script("OfThePerson", 21)]);
        index.EffectScripts.Add(12, [Script("OnlyMusic", 22)]);
        index.VisualEffectArt.Add(20, 30);
        index.VisualEffectArt.Add(21, 31);
        index.ArtModels.Add(30, @"Actors\Leaves.nif");
        index.ArtModels.Add(31, @"Actors\Smoke.nif");

        var scripts = SkyrimAbilityResolver.Resolve(index, new NpcScanEntry(), new RaceScanEntry { AbilityFormIds = [1] }, [2, 1]);

        Assert.Equal(["OfTheRace", "OfThePerson"], scripts.Select(static script => script.Script.Name));
        Assert.Equal(@"meshes\Actors\Leaves.nif", scripts[0].Models[20]);
        Assert.Equal(@"meshes\Actors\Smoke.nif", scripts[1].Models[21]);
    }

    private static SkyrimEffectScript Script(string name, uint form) =>
        new(name, new Dictionary<string, object?> { ["Shown"] = new ScriptForm(form), ["Speed"] = 2d });

    private static byte[] SpellData(uint type, bool bigEndian) =>
        [.. Word(0, bigEndian), .. Word(0, bigEndian), .. Word(type, bigEndian), .. new byte[24]];

    private static byte[] Word(uint value, bool bigEndian)
    {
        var bytes = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }

        return bytes;
    }
}
