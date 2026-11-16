using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The actor templates of <c>startup.scr</c> and the SPAWNs that name them
///     (<see cref="OblivionMobileActorTemplates" />), on synthetic BIG-endian script bytes built by
///     <see cref="OblivionMobileScriptBytes" />. Every expected value is derived by hand from the bytes and the rules of
///     TestOutput/mobile-20261111/OBL-ACTORS/review/REVIEW.md findings 2 and 14 (the block string table, the last block of
///     a row, the last key 0); the derivations are in that package's PACKAGE.md section 4.
/// </summary>
public sealed class OblivionMobileActorTemplatesTests
{
    /// <summary>The rows A1 expects, in order.</summary>
    private static readonly byte[] JoinRows = [3, 7];

    /// <summary>
    ///     A1: an inline kind-1 string, then templates 3 and 7, give the table "Iron", "/a.cml", "/b.cml"; row 3 holds
    ///     index 1 and row 7 index 2. Near misses: a 1-based index (2 and 3); a table of template strings only (0 and 1);
    ///     every lang reference counted (A3).
    /// </summary>
    [Fact]
    public void Template_JoinsItsSpriteSetThroughTheBlockStringTable()
    {
        var templates = OblivionMobileActorTemplates.Read(Startup(InlineArmor(1, "Iron"), Template(3, "/a.cml"),
            Template(7, "/b.cml")));

        Assert.Equal(JoinRows, templates.Select(static template => template.Row));
        Assert.Equal("/a.cml", templates[0].SpriteSet);
        Assert.Equal(1, templates[0].StringIndex);
        Assert.True(templates[0].SpriteSetFromKey1);
        Assert.Equal("/b.cml", templates[1].SpriteSet);
        Assert.Equal(2, templates[1].StringIndex);
        Assert.True(templates[1].SpriteSetFromKey1);
    }

    /// <summary>
    ///     A2: two blocks of row 3; the second replaces the whole row: sprite set "/c.cml" at index 1, Level 4, Team not
    ///     named and 0. Near misses: the first block kept ("/a.cml", Level 5); the keys merged (Team 1).
    /// </summary>
    [Fact]
    public void ALaterBlock_ReplacesItsWholeRow()
    {
        byte[] first = [0x1E, 0x00, 0x00, 0x03, 0x01, .. OblivionMobileScriptBytes.Text8("/a.cml"), 0x02, 0x05, 0x0D, 0x01,
            0x1F];
        byte[] second = [0x1E, 0x00, 0x00, 0x03, 0x01, .. OblivionMobileScriptBytes.Text8("/c.cml"), 0x02, 0x04, 0x1F];

        var template = Assert.Single(OblivionMobileActorTemplates.Read(Startup(first, second)));

        Assert.Equal(3, template.Row);
        Assert.Equal("/c.cml", template.SpriteSet);
        Assert.Equal(1, template.StringIndex);
        Assert.Equal(4, template.Value(2));
        Assert.False(template.Names(13));
        Assert.Equal(0, template.Value(13));
    }

    /// <summary>
    ///     A3: a kind-2 key 1 that is a lang reference (<c>F0 2A</c>, id 42) stores no string, so template 1's
    ///     "/p.cml" is index 0. Near miss: every key 1 counted (index 1).
    /// </summary>
    [Fact]
    public void ALangReference_TakesNoStringIndex()
    {
        byte[] potion = [0x1E, 0x02, 0x00, 0x01, 0x01, 0xF0, 0x2A, 0x1F];

        var template = Assert.Single(OblivionMobileActorTemplates.Read(Startup(potion, Template(1, "/p.cml"))));

        Assert.Equal("/p.cml", template.SpriteSet);
        Assert.Equal(0, template.StringIndex);
    }

    /// <summary>
    ///     A4: three SPAWNs in label 1 of <c>l.scr</c> (code at byte 7, each 9 bytes but the inline name's 3): offsets 7,
    ///     16 and 25; slots 2, 4, 5; templates 3, 3, 7; names none, lang 7, "Bob". Near miss: the slot read as the
    ///     template (2, 4, 5).
    /// </summary>
    [Fact]
    public void Spawns_AreReadWithTheirTemplateAndName()
    {
        var script = OblivionMobileScript.Parse(OblivionMobileScriptBytes.Build(
        [
            OblivionMobileScriptBytes.Chunk(1,
            [
                .. OblivionMobileScriptBytes.Spawn(0, 2, 3, 0, 0),
                .. OblivionMobileScriptBytes.Spawn(0xF007, 4, 3, 0, 0),
                .. OblivionMobileScriptBytes.Spawn(3, 5, 7, 0, 0, "Bob"),
                0x02
            ])
        ]), "l.scr");

        var spawns = OblivionMobileActorTemplates.Spawns([script]);

        Assert.Equal(3, spawns.Count);
        Assert.All(spawns, static spawn => Assert.Equal("l.scr", spawn.Script));
        Assert.Equal(7, spawns[0].Offset);
        Assert.Equal(16, spawns[1].Offset);
        Assert.Equal(25, spawns[2].Offset);
        Assert.Equal(2, spawns[0].Slot);
        Assert.Equal(3, spawns[0].Template);
        Assert.Equal(OblivionMobileOperandKind.NoText, spawns[0].Name.Kind);
        Assert.Equal(4, spawns[1].Slot);
        Assert.Equal(3, spawns[1].Template);
        Assert.Equal(OblivionMobileOperandKind.LangId, spawns[1].Name.Kind);
        Assert.Equal(7, spawns[1].Name.Value);
        Assert.Equal(5, spawns[2].Slot);
        Assert.Equal(7, spawns[2].Template);
        Assert.Equal(OblivionMobileOperandKind.InlineText, spawns[2].Name.Kind);
        Assert.Equal("Bob", spawns[2].Name.Text);
    }

    /// <summary>
    ///     A5: a script other than <c>startup.scr</c> with an inline kind-1 key 1 is named; <c>startup.scr</c>, which
    ///     carries a template string, is not. Near misses: an empty list; <c>startup.scr</c> listed.
    /// </summary>
    [Fact]
    public void ABlockStringOutsideStartup_IsNamed()
    {
        var level = OblivionMobileScript.Parse(
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)], InlineArmor(2, "Rope")), "l.scr");

        var writers = OblivionMobileActorTemplates.BlockStringWriters([Startup(Template(1, "/p.cml")), level]);

        Assert.Equal("l.scr", Assert.Single(writers));
    }

    /// <summary>
    ///     A6: row 4's block names keys 0 and 2 only, so the row keeps index 0 and spawns with table[0] = "/a.cml"; with
    ///     no string in the table the row has none, "no string at index 0". Near misses: no sprite set (the field rule);
    ///     "/a.cml" said to come from key 1.
    /// </summary>
    [Fact]
    public void ARowWithoutKey1_TakesStringZero()
    {
        byte[] noKey1 = [0x1E, 0x00, 0x00, 0x04, 0x02, 0x05, 0x1F];

        var templates = OblivionMobileActorTemplates.Read(Startup(Template(3, "/a.cml"), noKey1));
        var row4 = templates[1];
        Assert.Equal(4, row4.Row);
        Assert.Equal("/a.cml", row4.SpriteSet);
        Assert.Equal(0, row4.StringIndex);
        Assert.False(row4.SpriteSetFromKey1);
        Assert.Equal(5, row4.Value(2));

        var alone = Assert.Single(OblivionMobileActorTemplates.Read(Startup(noKey1)));
        Assert.Null(alone.SpriteSet);
        Assert.Null(alone.StringIndex);
        Assert.Equal("no string at index 0", alone.SpriteSetText);
    }

    /// <summary>
    ///     A7: a block whose key 0 is 3 and then 6 fills row 6 (the last key 0 wins); a block of row 25 is past the 25
    ///     rows and fills none. Near misses: row 3 (the decoder's first-field <c>Slot</c>); a row 25.
    /// </summary>
    [Fact]
    public void TheLastKey0_SelectsTheRow()
    {
        byte[] twoKeys = [0x1E, 0x00, 0x00, 0x03, 0x00, 0x06, 0x01, .. OblivionMobileScriptBytes.Text8("/a.cml"), 0x1F];

        var template = Assert.Single(OblivionMobileActorTemplates.Read(Startup(twoKeys, Template(25, "/z.cml"))));

        Assert.Equal(6, template.Row);
        Assert.Equal("/a.cml", template.SpriteSet);
        Assert.Equal(0, template.StringIndex);
    }

    /// <summary>A kind-0 block: key 0 the row, key 1 the sprite set.</summary>
    private static byte[] Template(byte row, string spriteSet)
    {
        return [0x1E, 0x00, 0x00, row, 0x01, .. OblivionMobileScriptBytes.Text8(spriteSet), 0x1F];
    }

    /// <summary>A kind-1 block whose key 1 is inline text (a u8 length below 0xF0, then the bytes).</summary>
    private static byte[] InlineArmor(byte row, string name)
    {
        return [0x1E, 0x01, 0x00, row, 0x01, .. OblivionMobileScriptBytes.Text8(name), 0x1F];
    }

    /// <summary><c>startup.scr</c> with the blocks in order and label 1, a lone RET.</summary>
    private static OblivionMobileScript Startup(params byte[][] blocks)
    {
        return OblivionMobileScript.Parse(
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)], [.. blocks.SelectMany(static block => block)]),
            OblivionMobileActorTemplates.StartupScript);
    }
}
