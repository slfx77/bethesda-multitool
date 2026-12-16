using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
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

        var scripts = SkyrimAbilityResolver.Resolve(index, new NpcScanEntry(), new RaceScanEntry { AbilityFormIds = [1] }, [2, 1])
            .Scripts;

        Assert.Equal(["OfTheRace", "OfThePerson"], scripts.Select(static script => script.Script.Name));
        Assert.Equal(@"meshes\Actors\Leaves.nif", scripts[0].Models[20]);
        Assert.Equal(@"meshes\Actors\Smoke.nif", scripts[1].Models[21]);
    }

    [Fact]
    public void An_ability_gives_the_glow_of_its_effect_and_the_script_that_makes_the_body_see_through()
    {
        var glow = new BethesdaBodyGlow();
        var index = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        index.Abilities.Add(1, [10, 11]);
        index.EffectGlows.Add(10, 40);
        index.BodyGlows.Add(40, glow);
        index.EffectScripts.Add(11, [new("Alpha", new Dictionary<string, object?> { ["AlphaValue"] = 0.25d })]);

        var ability = SkyrimAbilityResolver.Resolve(index, new NpcScanEntry(), null, [1]);

        Assert.Same(glow, Assert.Single(ability.Glows));
        Assert.Equal("Alpha", Assert.Single(ability.Scripts).Script.Name);
    }

    [Fact]
    public void The_own_script_of_a_person_counts_when_it_names_a_glow_or_an_ability()
    {
        var index = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        index.Abilities.Add(1, [10]);
        index.EffectGlows.Add(10, 40);
        index.BodyGlows.Add(40, new BethesdaBodyGlow());

        var scripts = SkyrimAbilityResolver.ResolveOwn(index, new NpcScanEntry(),
            [Script("Teaches", 1), Script("Glows", 40), Script("Talks", 50)]);

        Assert.Equal(["Teaches", "Glows"], scripts.Select(static script => script.Script.Name));
        Assert.Single(scripts[0].Abilities[1].Glows);
        Assert.Single(scripts[1].Glows);
    }

    [Fact]
    public void A_template_adds_its_scripts_and_replaces_none()
    {
        var index = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        index.Npcs.Add(2, new NpcScanEntry { Scripts = [Script("Ghost", 41), Script("Walks", 42)] });
        var person = new NpcScanEntry { TemplateFormId = 2, TemplateFlags = 1 << 9, Scripts = [Script("ghost", 40)] };

        var scripts = SkyrimTemplateSource.ScriptsOf(index, 1, person, new SkyrimLeveledPicks(index, 1, 1), []);

        Assert.Equal(["ghost", "Walks"], scripts.Select(static script => script.Name));
        Assert.Equal(new ScriptForm(40), scripts[0].Properties["Shown"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_magic_effect_names_the_glow_it_keeps_on_the_person(bool bigEndian)
    {
        var data = new byte[152];
        Word(0x55, bigEndian).CopyTo(data, 32);
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "MGEF", bigEndian, ("DATA", data));
        var (none, noneRecord) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "MGEF", bigEndian, ("DATA", new byte[152]));

        Assert.Equal(0x55u, SkyrimAbilityRecordScanner.MagicEffectGlow(bytes, bigEndian, record));
        Assert.Null(SkyrimAbilityRecordScanner.MagicEffectGlow(none, bigEndian, noneRecord));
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
