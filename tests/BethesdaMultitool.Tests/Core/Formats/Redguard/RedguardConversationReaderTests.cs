using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

public sealed class RedguardConversationReaderTests : IDisposable
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
    private static readonly byte[] TowerVoice = [1, 0];
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-redguard-conversations-");

    [Theory]
    [InlineData(true, "HaveItem(11, Harbor pass) = 0")]
    [InlineData(false, "HaveItem(11) = 0")]
    public void RegisteredMapResolvesItsObjectScriptAndSelectedTextDatabase(bool withItem, string condition)
    {
        WriteInstall();
        if (withItem)
        {
            File.WriteAllText(Path.Combine(_root.FullName, "ITEM.INI"), "[items]\nname[11]=pass");
        }

        var token = TestContext.Current.CancellationToken;
        var menu = Assert.Single(RedguardConversationReader.Read(_root.FullName, out _, token));
        Assert.Equal(("PORT", "GUIDE", 0), (menu.Map, menu.Actor, menu.Offset));
        var mapPath = Path.Combine(_root.FullName, "maps", "PORT.RGM");
        var map = RedguardRgmFile.Parse(File.ReadAllBytes(mapPath), "PORT");
        var records = RedguardMapRecordSource.Build("PORT", map, null, null);
        var guide = Assert.Single(records, record => record.EditorId == "PORT_GUIDE");
        Assert.Equal(guide.FormId, menu.ActorRecordId);
        var choice = Assert.Single(menu.Choices);
        Assert.Equal((19, "?ask", "Ask about the harbor", condition),
            (choice.Answer, choice.Tag, choice.Text, choice.Condition));
        Assert.Equal(RedguardTextRecordSource.TextFormId("?ask"), choice.RecordId);
        Assert.True(choice.ReplyComplete);
        Assert.Equal(0, Assert.Single(choice.Ends).MenuOffset);
        Assert.Collection(choice.Lines,
            player => Assert.Equal(("pl01", true, false), (player.Tag, player.Player, player.Voiced)),
            actor => Assert.Equal(("ac01", false, true), (actor.Tag, actor.Player, actor.Voiced)));

        var view = RedguardDialogueView.Read(mapPath, English, token);
        var group = Assert.Single(view.Tree.QuestTrees.Values);
        var offer = Assert.Single(Assert.Single(group.Topics).InfoChain);
        var answer = Assert.Single(offer.ChoiceTopics);
        Assert.Equal(choice.Text, answer.TopicName);
        Assert.Collection(answer.InfoChain,
            row => Assert.Equal("Where is the harbor?", Assert.Single(row.Info.Responses).Text),
            row => Assert.Equal("Below the tower.", Assert.Single(row.Info.Responses).Text));
        var detail = Assert.IsType<RedguardDialogueLine>(answer.InfoChain[1].Info.Classic);
        Assert.Equal(RedguardTextRecordSource.TextFormId("ac01"), detail.Line!.RecordId);
        Assert.Same(answer, Assert.Single(answer.InfoChain[1].ChoiceTopics));
    }

    [Theory]
    [InlineData("ENGDEMO.RTX", "Dialogue_Redguard_NoRtx")]
    [InlineData("soup386/SOUP386.DEF", "Dialogue_Redguard_NoDef")]
    [InlineData("maps", "Dialogue_Redguard_NoMaps")]
    [InlineData("WORLD.INI", "Dialogue_Redguard_NoWorldRegistry")]
    [InlineData("maps/PORT.RGM", "Dialogue_Redguard_NoMenus")]
    public void MissingPrerequisiteReachesTheView(string relative, string reason)
    {
        WriteInstall();
        var path = Path.Combine(_root.FullName, relative);
        if (Directory.Exists(path))
        {
            Directory.Move(path, path + ".held");
        }
        else
        {
            File.Delete(path);
        }
        AssertEmpty(reason);
    }

    [Fact]
    public void UnrelatedFolderHasNoInstall() => AssertEmpty("Dialogue_Redguard_NoInstall");

    [Fact]
    public void AScriptThatDoesNotReadHidesNoOtherObjectsMenus()
    {
        WriteInstall();
        File.WriteAllBytes(Path.Combine(_root.FullName, "maps", "PORT.RGM"),
            BuildMap(RedguardTalkScriptTests.InventoryScript(), silentScript: 3)); // Three bytes of no instruction.

        var menu = Assert.Single(RedguardConversationReader.Read(_root.FullName, out _,
            TestContext.Current.CancellationToken));

        Assert.Equal("GUIDE", menu.Actor);
    }

    [Fact]
    public void AChangedFunctionSlotExplainsTheEmptyView()
    {
        WriteInstall();
        var declarations = RedguardTalkScriptTests.SupportedDefinitions();
        declarations[39] = "task Talk parms 1";
        File.WriteAllLines(Path.Combine(_root.FullName, "soup386", "SOUP386.DEF"), declarations);
        AssertEmpty("Dialogue_Redguard_UnsupportedDef");
    }

    [Fact]
    public void CancellationReachesTheCallerBeforeInstallDetection()
    {
        var cancelled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() =>
            RedguardConversationReader.Read(_root.FullName, out _, cancelled));
        Assert.Throws<OperationCanceledException>(() => RedguardDialogueView.Read(_root.FullName, English, cancelled));
    }

    private void AssertEmpty(string reason)
    {
        var view = RedguardDialogueView.Read(_root.FullName, English, TestContext.Current.CancellationToken);
        Assert.Empty(view.Tree.QuestTrees);
        Assert.Equal(reason, view.EmptyStatusKey);
    }

    private void WriteInstall()
    {
        File.WriteAllText(Path.Combine(_root.FullName, "WORLD.INI"), "[world]\nworld_map[0]=MAPS\\port.rgm");
        File.WriteAllText(Path.Combine(_root.FullName, "SYSTEM.INI"), "[system]\nrtx_filename=ENGDEMO.RTX");
        File.WriteAllBytes(Path.Combine(_root.FullName, "ENGLISH.RTX"), RedguardRtxFileTests.Build());
        File.WriteAllBytes(Path.Combine(_root.FullName, "ENGDEMO.RTX"), RedguardRtxFileTests.Build(
            ("?ask", RedguardRtxFileTests.Payload("Ask about the harbor")),
            ("pl01", RedguardRtxFileTests.Payload("Where is the harbor?")),
            ("ac01", RedguardRtxFileTests.Payload("Below the tower.", TowerVoice)),
            ("pass", RedguardRtxFileTests.Payload("Harbor pass"))));
        var soup = _root.CreateSubdirectory("soup386");
        File.WriteAllLines(Path.Combine(soup.FullName, "SOUP386.DEF"), RedguardTalkScriptTests.SupportedDefinitions());
        var maps = _root.CreateSubdirectory("maps");
        var script = RedguardTalkScriptTests.InventoryScript();
        File.WriteAllBytes(Path.Combine(maps.FullName, "PORT.RGM"), BuildMap(script));
        File.WriteAllBytes(Path.Combine(maps.FullName, "UNLISTED.RGM"), []); // WORLD.INI excludes this file.
    }

    private static byte[] BuildMap(byte[] script, int silentScript = 0)
    {
        var table = new byte[RedguardRgmFile.ObjectTableHeaderLength + 2 * RedguardRgmFile.ObjectRecordLength];
        BinaryPrimitives.WriteInt32LittleEndian(table, 2);
        "SILENT"u8.CopyTo(table.AsSpan(RedguardRgmFile.ObjectTableHeaderLength + 4));
        BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(RedguardRgmFile.ObjectTableHeaderLength + 77),
            silentScript);
        var guide = table.AsSpan(RedguardRgmFile.ObjectTableHeaderLength + RedguardRgmFile.ObjectRecordLength);
        "GUIDE"u8.CopyTo(guide[4..]);
        BinaryPrimitives.WriteInt32LittleEndian(guide[77..], script.Length);
        BinaryPrimitives.WriteInt32LittleEndian(guide[81..], 5);
        return [.. Chunk("RAHD"u8, table), .. Chunk("RASC"u8, [0, 0, 0, 0, 0, .. script]), .. "END "u8];
    }

    private static byte[] Chunk(ReadOnlySpan<byte> tag, byte[] payload)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, payload.Length);
        return [.. tag, .. length, .. payload];
    }

    public void Dispose() => _root.Delete(recursive: true);
}
