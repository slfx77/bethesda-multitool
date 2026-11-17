using System.Text.Json;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind.MorrowindActorFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>The JSON shape of a Morrowind composition (<see cref="MorrowindActorPlanJsonWriter" />).</summary>
public sealed class MorrowindActorPlanJsonWriterTests
{
    /// <summary>The 19 rule keys of the MW-ACTORS-RULES design (6.10), in order.</summary>
    private static readonly string[] RuleKeys =
    [
        "wornSet",
        "leveledLists",
        "armorRating",
        "autoCalculatedSkills",
        "beastRestrictions",
        "layers",
        "femaleParts",
        "raceSkin",
        "slotNodes",
        "headAndHair",
        "skeleton",
        "skeletonXFile",
        "weapons",
        "lights",
        "shapeNames",
        "raceScale",
        "skinBlend",
        "pose",
        "creatures"
    ];

    /// <summary>
    ///     The armorRating label: the rule read, its float rounding inferred, the two Unarmored defaults the
    ///     program's own (read; the fallback inferred), the other defaults ours (MW-ACTORS-RULES fix pass, B3).
    /// </summary>
    private const string ArmorRatingLabel =
        "read: A R3.17, A rule 1; its float rounding inferred (design 4.1.6); settings from GMST; defaults: " +
        "fUnarmoredBase1 0.05 and fUnarmoredBase2 0.1 the program's table (read; its falling back to them " +
        "inferred), the others ours";

    private static readonly int[] LightRotationLastRow = [0, -1, 0];

    /// <summary>
    ///     The unarmored fixture man at FormID 0x00000A3C: the documented fields, 21 parts, the first part's side
    ///     "none", layer "Skin" and shape "Tri Head", the left hand's side "left", a null refusal, the skeleton files,
    ///     27 slots with the tail drawing nothing, the light rotation's last row and the rule keys. Near miss: the
    ///     side written as an integer (-1, 1), or the FormID as a decimal number.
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
        Assert.Equal(@"meshes\xbase_anim.nif", root.GetProperty("skeletonFiles")[0].GetString());
        Assert.Equal(128, root.GetProperty("raceScale").GetProperty("widthOffset").GetInt32());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("refusal").ValueKind);
        Assert.Equal(0, root.GetProperty("equipment").GetArrayLength());
        var parts = root.GetProperty("parts");
        Assert.Equal(21, parts.GetArrayLength());
        Assert.Equal("Head", parts[0].GetProperty("slot").GetString());
        Assert.Equal("none", parts[0].GetProperty("side").GetString());
        Assert.Equal("Skin", parts[0].GetProperty("layer").GetString());
        Assert.Equal("Tri Head", parts[0].GetProperty("shapeName").GetString());
        Assert.Equal(0, parts[0].GetProperty("bodyPartIndex").GetInt32());
        Assert.Equal("Head", parts[0].GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, parts[0].GetProperty("item").ValueKind);
        var leftHand = Assert.Single(parts.EnumerateArray(),
            part => part.GetProperty("slot").GetString() == "LeftHand");
        Assert.Equal("left", leftHand.GetProperty("side").GetString());
        Assert.Equal("Left Hand", leftHand.GetProperty("node").GetString());
        Assert.Equal("RaceSkin", leftHand.GetProperty("source").GetString());
        var slots = root.GetProperty("slots");
        Assert.Equal(27, slots.GetArrayLength());
        Assert.Equal("Tail", slots[26].GetProperty("slot").GetString());
        Assert.Equal(JsonValueKind.Null, slots[26].GetProperty("drawnLayer").ValueKind);
        Assert.Equal("empty", slots[26].GetProperty("layers")[0].GetProperty("state").GetString());
        Assert.Equal("bodyPart", slots[0].GetProperty("layers")[0].GetProperty("state").GetString());
        Assert.Equal(0, root.GetProperty("notes").GetArrayLength());
        Assert.Equal(LightRotationLastRow,
            root.GetProperty("placement").GetProperty("lightRotationRows")[2].EnumerateArray()
                .Select(value => value.GetInt32()));
        var rules = root.GetProperty("rules").EnumerateObject().ToList();
        Assert.Equal(RuleKeys, rules.Select(rule => rule.Name));
        Assert.StartsWith("read:", rules.Single(rule => rule.Name == "wornSet").Value.GetString(),
            StringComparison.Ordinal);
        Assert.StartsWith("ours:", rules.Single(rule => rule.Name == "autoCalculatedSkills").Value.GetString(),
            StringComparison.Ordinal);
        Assert.Equal(ArmorRatingLabel, rules.Single(rule => rule.Name == "armorRating").Value.GetString());
    }

    /// <summary>
    ///     MW-ACTORS-PLACE: the placement states the rigid rule in rows, both sides, and its source. Near miss: the
    ///     placement before it, which stated the left mirror only (no "rigidPlacement" entry).
    /// </summary>
    [Fact]
    public void ThePlacementStatesTheRigidRuleAndItsSource()
    {
        var fixtures = Standard();
        fixtures.NpcAt(0x00000A3C, "fargoth", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null);
        var plan = MorrowindActorComposer.Compose(fixtures.Build(), 0x00000A3C);

        using var document = Write(plan);
        var placement = document.RootElement.GetProperty("placement");

        Assert.True(placement.TryGetProperty("rigidPlacement", out var rule));
        var text = rule.GetString();
        Assert.NotNull(text);
        Assert.Contains("S x K x N x P", text, StringComparison.Ordinal);
        Assert.Contains("S x K x diag(-1, 1, 1) x N x P", text, StringComparison.Ordinal);
        Assert.EndsWith("(read: Morrowind.exe, the model cache builder and the part attach)", text,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A refused plan prints its refusal's kind and subject: an NPC whose RNAM names no race. Near miss: a
    ///     refusal printed as null.
    /// </summary>
    [Fact]
    public void WritesTheRefusalWithItsSubject()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("braynas", "No Such Race", false, DarkElfMaleHead, DarkElfMaleHair);
        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        using var document = Write(plan);
        var refusal = document.RootElement.GetProperty("refusal");

        Assert.Equal("RaceNotFound", refusal.GetProperty("kind").GetString());
        Assert.Equal("No Such Race", refusal.GetProperty("subject").GetString());
    }

    private static JsonDocument Write(MorrowindActorPlan plan)
    {
        using var stream = new MemoryStream();
        MorrowindActorPlanJsonWriter.Write(stream, plan, "Morrowind.esm");
        stream.Position = 0;
        return JsonDocument.Parse(stream);
    }
}
