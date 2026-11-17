using System.Text.Json;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind.MorrowindActorFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>The JSON shape of a Morrowind composition (<see cref="MorrowindActorPlanJsonWriter" />).</summary>
public sealed class MorrowindActorPlanJsonWriterTests
{
    /// <summary>The design's eight rule keys (5.3), then the six added for the other labeled rules.</summary>
    private static readonly string[] RuleKeys =
    [
        "slotTable",
        "raceSkin",
        "itemPrecedence",
        "leftSideMirror",
        "leveledLists",
        "weaponsAndLights",
        "beastFootwear",
        "pose",
        "skeleton",
        "headAndHair",
        "femaleFallback",
        "itemPartWithoutBody",
        "scale",
        "raceWithoutTail"
    ];

    /// <summary>
    ///     The unarmored fixture man at FormID 0x00000A3C: the documented fields, 21 parts, the first part's side
    ///     "none", the left hand's side "left", a null refusal and the rule keys. Near miss: the side written as an
    ///     integer (-1, 1), or the FormID as a decimal number.
    /// </summary>
    [Fact]
    public void WritesTheDocumentedShape()
    {
        var fixtures = Standard();
        fixtures.NpcAt(0x00000A3C, "fargoth", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null);
        var plan = MorrowindActorComposer.Compose(fixtures.Build(), 0x00000A3C);

        using var document = Write(plan);
        var root = document.RootElement;

        Assert.Equal("Morrowind", root.GetProperty("game").GetString());
        Assert.Equal("Morrowind.esm", root.GetProperty("source").GetString());
        var actor = root.GetProperty("actor");
        Assert.Equal("fargoth", actor.GetProperty("id").GetString());
        Assert.Equal("0x00000A3C", actor.GetProperty("formId").GetString());
        Assert.Equal("NPC", actor.GetProperty("kind").GetString());
        Assert.Equal("Dark Elf", actor.GetProperty("race").GetString());
        Assert.False(actor.GetProperty("female").GetBoolean());
        Assert.False(actor.GetProperty("beast").GetBoolean());
        Assert.Equal(@"meshes\base_anim.nif", root.GetProperty("skeleton").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("refusal").ValueKind);
        var parts = root.GetProperty("parts");
        Assert.Equal(21, parts.GetArrayLength());
        Assert.Equal("Head", parts[0].GetProperty("slot").GetString());
        Assert.Equal("none", parts[0].GetProperty("side").GetString());
        Assert.Equal("Head", parts[0].GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, parts[0].GetProperty("item").ValueKind);
        var leftHand = Assert.Single(parts.EnumerateArray(),
            part => part.GetProperty("slot").GetString() == "LeftHand");
        Assert.Equal("left", leftHand.GetProperty("side").GetString());
        Assert.Equal("Left Hand", leftHand.GetProperty("node").GetString());
        Assert.Equal("RaceSkin", leftHand.GetProperty("source").GetString());
        Assert.Equal(0, root.GetProperty("notes").GetArrayLength());
        var rules = root.GetProperty("rules").EnumerateObject().ToList();
        Assert.Equal(RuleKeys, rules.Select(rule => rule.Name));
        Assert.Equal("ours", rules.Single(rule => rule.Name == "itemPrecedence").Value.GetString());
        Assert.Equal("measured table; its use inferred; selection ours",
            rules.Single(rule => rule.Name == "raceSkin").Value.GetString());
        Assert.StartsWith("ours: a race with no tail part",
            rules.Single(rule => rule.Name == "raceWithoutTail").Value.GetString(), StringComparison.Ordinal);
    }

    /// <summary>A refused plan prints its refusal's kind and subject. Near miss: a refusal printed as null.</summary>
    [Fact]
    public void WritesTheRefusalWithItsSubject()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("braynas", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair);
        var plan = MorrowindActorComposer.Compose(fixtures.Build("b_n_dark elf_m_ankle"), npc);

        using var document = Write(plan);
        var refusal = document.RootElement.GetProperty("refusal");

        Assert.Equal("RaceSkinPartNotFound", refusal.GetProperty("kind").GetString());
        Assert.Equal("Dark Elf/10", refusal.GetProperty("subject").GetString());
    }

    private static JsonDocument Write(MorrowindActorPlan plan)
    {
        using var stream = new MemoryStream();
        MorrowindActorPlanJsonWriter.Write(stream, plan, "Morrowind.esm");
        stream.Position = 0;
        return JsonDocument.Parse(stream);
    }
}
