using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Papyrus;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Papyrus;

/// <summary>Scripts written out by hand in the shape of Skyrim's effect scripts.</summary>
public sealed class EffectScriptStartTests
{
    private static readonly PexNoneValue None = new();

    [Theory]
    [InlineData(false, 0x10u)]
    [InlineData(true, 0x20u)]
    public void The_sex_of_the_person_chooses_the_effect(bool isFemale, uint expected)
    {
        var outcome = Follow(isFemale,
        [
            Call("GetSex", "akTarget", "::temp0"),
            Line(PexOpCode.CompareEqual, Id("::temp1"), Id("::temp0"), new PexIntegerValue(0)),
            Line(PexOpCode.JumpFalse, Id("::temp1"), new PexIntegerValue(3)),
            Call("Play", "::ForMen_var", "::nothing", Id("akTarget"), new PexFloatValue(-1f)),
            Line(PexOpCode.Jump, new PexIntegerValue(2)),
            Call("Play", "::ForWomen_var", "::nothing", Id("akTarget"), new PexFloatValue(-1f))
        ]);

        Assert.Equal([expected], outcome.Played);
        Assert.Empty(outcome.Equipped);
    }

    [Fact]
    public void A_stopped_effect_and_armor_taken_off_do_not_stay()
    {
        var outcome = Follow(false,
        [
            Call("Play", "::ForMen_var", "::nothing", Id("akTarget")),
            Call("Play", "::ForWomen_var", "::nothing", Id("akTarget")),
            Call("Stop", "::ForMen_var", "::nothing", Id("akTarget")),
            Call("EquipItem", "akTarget", "::nothing", Id("::Clothes_var")),
            Call("EquipItem", "akTarget", "::nothing", Id("::ForMen_var")),
            Call("UnequipItem", "akTarget", "::nothing", Id("::ForMen_var"))
        ]);

        Assert.Equal([0x20u], outcome.Played);
        Assert.Equal([0x30u], outcome.Equipped);
    }

    [Fact]
    public void An_effect_on_something_else_is_not_on_the_person()
    {
        var outcome = Follow(false,
        [
            Call("GetLinkedRef", "akTarget", "::temp0", None),
            Call("Play", "::ForMen_var", "::nothing", Id("::temp0"))
        ]);

        Assert.Empty(outcome.Played);
    }

    [Fact]
    public void The_start_calls_a_function_of_the_script_and_uses_its_answer()
    {
        var helper = Function("Choose", [Name("person")],
        [
            Call("Play", "::ForMen_var", "::nothing", Id("person")),
            Line(PexOpCode.Return, new PexBooleanValue(true))
        ]);

        var outcome = Follow(false,
        [
            Call("Choose", "self", "::temp0", Id("akTarget")),
            Line(PexOpCode.JumpFalse, Id("::temp0"), new PexIntegerValue(2)),
            Call("Play", "::ForWomen_var", "::nothing", Id("akTarget"))
        ], helper);

        Assert.Equal([0x10u, 0x20u], outcome.Played);
    }

    [Fact]
    public void A_wait_for_something_that_never_comes_ends()
    {
        var outcome = Follow(false,
        [
            Call("Play", "::ForMen_var", "::nothing", Id("akTarget")),
            Call("IsDead", "akTarget", "::temp0"),
            Line(PexOpCode.JumpFalse, Id("::temp0"), new PexIntegerValue(-1)),
            Call("Stop", "::ForMen_var", "::nothing", Id("akTarget"))
        ]);

        Assert.Equal([0x10u], outcome.Played);
    }

    [Fact]
    public void The_first_state_has_the_start_and_a_later_state_does_not_count()
    {
        var first = Start([Call("Play", "::ForMen_var", "::nothing", Id("akTarget"))]);
        var later = Start([Call("Play", "::ForWomen_var", "::nothing", Id("akTarget"))]);

        var outcome = EffectScriptStart.Follow(
            File("Waiting", new PexState(Ref("Later"), [later]), new PexState(Ref("waiting"), [first])), Values, false);

        Assert.Equal([0x10u], outcome.Played);
    }

    [Fact]
    public void A_script_without_a_start_leaves_nothing()
    {
        var outcome = EffectScriptStart.Follow(File(string.Empty, new PexState(Ref(string.Empty), [])), Values, false);

        Assert.Empty(outcome.Played);
        Assert.Empty(outcome.Equipped);
    }

    [Fact]
    public void A_glow_with_a_length_is_a_flash_and_does_not_stay()
    {
        var outcome = Follow(false,
        [
            Call("Play", "::ForMen_var", "::nothing", Id("akTarget"), new PexFloatValue(2f)),
            Call("Play", "::ForWomen_var", "::nothing", Id("akTarget"), new PexFloatValue(-1f))
        ]);

        Assert.Equal([0x20u], outcome.Played);
    }

    [Fact]
    public void A_script_can_make_the_body_see_through_and_teach_an_ability()
    {
        var outcome = Follow(false,
        [
            Call("SetAlpha", "akTarget", "::nothing", new PexFloatValue(0.25f), new PexBooleanValue(false)),
            Call("AddSpell", "akTarget", "::nothing", Id("::ForMen_var"), new PexBooleanValue(false)),
            Call("AddSpell", "akTarget", "::nothing", Id("::ForWomen_var"), new PexBooleanValue(false)),
            Call("RemoveSpell", "akTarget", "::nothing", Id("::ForMen_var"))
        ]);

        Assert.Equal(0.25f, outcome.Opacity);
        Assert.Equal([0x20u], outcome.Learned);
    }

    [Fact]
    public void The_script_of_a_person_starts_when_the_model_is_there_and_means_the_person_by_self()
    {
        var load = Function("OnLoad", [],
        [
            Call("SetAlpha", "self", "::nothing", new PexFloatValue(0.5f)),
            Call("Play", "::ForMen_var", "::nothing", Id("self"), new PexFloatValue(-1f))
        ]);

        var outcome = EffectScriptStart.FollowPerson(File(string.Empty, new PexState(Ref(string.Empty), [load])), Values, false);

        Assert.Equal(0.5f, outcome.Opacity);
        Assert.Equal([0x10u], outcome.Played);
    }

    [Fact]
    public void A_ghost_that_lies_in_wait_looks_as_it_does_once_it_appears()
    {
        var load = Function("OnLoad", [], [Call("SetAlpha", "self", "::nothing", new PexFloatValue(0f))]);
        var end = Function("OnEndState", [],
        [
            Call("SetAlpha", "self", "::nothing", new PexFloatValue(0.3f)),
            // The property belongs to the script that this one extends.
            Call("Play", "::OfTheParent_var", "::nothing", Id("self"), new PexFloatValue(-1f))
        ]);
        var values = new Dictionary<string, object?>(Values, StringComparer.OrdinalIgnoreCase) { ["OfTheParent"] = new ScriptForm(0x40) };

        var outcome = EffectScriptStart.FollowPerson(File("waiting", new PexState(Ref("waiting"), [load, end])), values, false);

        Assert.Equal(0.3f, outcome.Opacity);
        Assert.Equal([0x40u], outcome.Played);
    }

    private static readonly Dictionary<string, object?> Values = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ForMen"] = new ScriptForm(0x10),
        ["ForWomen"] = new ScriptForm(0x20),
        ["Clothes"] = new ScriptForm(0x30)
    };

    private static EffectScriptOutcome Follow(bool isFemale, ImmutableArray<PexInstruction> lines, params PexFunction[] others) =>
        EffectScriptStart.Follow(File(string.Empty, new PexState(Ref(string.Empty), [Start(lines), .. others])), Values, isFemale);

    private static PexFile File(string firstState, params PexState[] states)
    {
        var script = new PexObject(Ref("Effect"), 0, Ref("ActiveMagicEffect"), Ref(string.Empty), false, 0, Ref(firstState), [],
            [.. Values.Keys.Select(static name => new PexVariable(Ref($"::{name}_var"), Ref("Form"), 0, None, false))],
            [.. Values.Keys.Select(static name => new PexProperty(Ref(name), Ref("Form"), Ref(string.Empty), 0,
                PexPropertyFlags.Auto, Ref($"::{name}_var"), null, null))],
            [.. states]);
        return new PexFile(new PexHeader(PexEndianness.Big, 3, 2, PexGameId.Skyrim, 0, "Effect.psc", "user", "computer"),
            [], null, [], [script], 0);
    }

    private static PexFunction Start(ImmutableArray<PexInstruction> lines) =>
        Function("OnEffectStart", [Name("akTarget"), Name("akCaster")], lines);

    private static PexFunction Function(string name, ImmutableArray<PexTypedName> parameters, ImmutableArray<PexInstruction> lines) =>
        new(Ref(name), Ref("None"), Ref(string.Empty), 0, PexFunctionFlags.None, parameters,
            [Name("::temp0"), Name("::temp1"), Name("::nothing")], lines);

    private static PexInstruction Call(string method, string target, string result, params PexValue[] arguments) =>
        new(PexOpCode.CallMethod, [Id(method), Id(target), Id(result)], [.. arguments]);

    private static PexInstruction Line(PexOpCode operation, params PexValue[] operands) => new(operation, [.. operands], []);

    private static PexTypedName Name(string name) => new(Ref(name), Ref("Form"));

    private static PexIdentifierValue Id(string name) => new(Ref(name));

    private static PexStringReference Ref(string text) => new(0, text);
}
