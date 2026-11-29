using System.Globalization;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Papyrus;

/// <summary>
///     VMAD-PAPYRUS-LINK: what the Papyrus view shows for a script or fragment link, over an in-memory Data folder
///     (<see cref="MemoryGameFileSystem" />) holding the synthetic PEX of <see cref="PexParserTests.BuildFixture" />
///     (object ExampleScript, one event OnInit). Each test names its near miss.
/// </summary>
public sealed class PapyrusScriptViewerTests
{
    private const string ScriptPath = @"Scripts\ExampleScript.pex";
    private const string Folder = @"D:\Game\Data";

    /// <summary>Five bytes that are no PEX: no magic number (a static field: CA1861).</summary>
    private static readonly byte[] NotPex = [1, 2, 3, 4, 5];

    private static IStringCatalog Strings { get; } = ApplicationStrings.Create(CultureInfo.InvariantCulture);

    [Fact]
    public void A_fragment_link_opens_on_its_function()
    {
        using var data = new MemoryGameFileSystem("Data", (ScriptPath, SkyrimPex()));

        var view = PapyrusScriptViewer.Open(data, Folder, BethesdaGame.Skyrim,
            new PapyrusScriptLink("ExampleScript", "OnInit"), Strings);

        Assert.Equal(PapyrusScriptOutcome.Opened, view.Outcome);
        Assert.Equal(@"Scripts\ExampleScript.pex from Data", view.Message);
        Assert.Equal(ScriptPath, view.VirtualPath);
        Assert.NotNull(view.FunctionSource);
        Assert.StartsWith("Event OnInit()", view.FunctionSource, StringComparison.Ordinal);
        // Near miss: the whole source in the function's place.
        Assert.DoesNotContain("ScriptName", view.FunctionSource, StringComparison.Ordinal);
        Assert.Contains("ScriptName ExampleScript", view.FullSource, StringComparison.Ordinal);
        Assert.Contains(".object ExampleScript", view.Listing, StringComparison.Ordinal);
    }

    [Fact]
    public void A_script_link_opens_the_whole_script()
    {
        using var data = new MemoryGameFileSystem("Data", (ScriptPath, SkyrimPex()));

        var view = PapyrusScriptViewer.Open(data, Folder, BethesdaGame.Skyrim,
            new PapyrusScriptLink("ExampleScript", null), Strings);

        Assert.Equal(PapyrusScriptOutcome.Opened, view.Outcome);
        Assert.Null(view.FunctionSource);
        Assert.Contains("Event OnInit()", view.FullSource, StringComparison.Ordinal);
    }

    [Fact]
    public void A_function_the_script_lacks_is_stated_with_the_whole_source()
    {
        using var data = new MemoryGameFileSystem("Data", (ScriptPath, SkyrimPex()));

        var view = PapyrusScriptViewer.Open(data, Folder, BethesdaGame.Skyrim,
            new PapyrusScriptLink("ExampleScript", "Fragment_9"), Strings);

        Assert.Equal(PapyrusScriptOutcome.FunctionMissing, view.Outcome);
        Assert.Equal(@"Scripts\ExampleScript.pex has no function Fragment_9. The record names it, but the compiled "
                     + "script does not contain it", view.Message);
        Assert.Null(view.FunctionSource);
        Assert.Contains("Event OnInit()", view.FullSource, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_script_names_its_path_and_the_folder()
    {
        // Near miss: another script in the folder is not taken for it.
        using var data = new MemoryGameFileSystem("Data", (@"Scripts\OtherScript.pex", SkyrimPex()));

        var view = PapyrusScriptViewer.Open(data, Folder, BethesdaGame.Skyrim,
            new PapyrusScriptLink("ExampleScript", "OnInit"), Strings);

        Assert.Equal(PapyrusScriptOutcome.NotFound, view.Outcome);
        Assert.Equal(@"Scripts\ExampleScript.pex is in no loose folder or archive of D:\Game\Data", view.Message);
        Assert.Null(view.FullSource);
        Assert.Null(view.Listing);
    }

    [Fact]
    public void A_namespaced_name_reads_its_folder_path()
    {
        using var namespaced = new MemoryGameFileSystem("Fallout4 - Misc.ba2",
            (@"Scripts\Fragments\Quests\QF_Example.pex", Fallout4Pex()));
        // Near miss: the bare name without its namespace folders.
        using var bare = new MemoryGameFileSystem("Fallout4 - Misc.ba2", (@"Scripts\QF_Example.pex", Fallout4Pex()));
        var link = new PapyrusScriptLink("Fragments:Quests:QF_Example", null);

        var view = PapyrusScriptViewer.Open(namespaced, Folder, BethesdaGame.Fallout4, link, Strings);
        var missed = PapyrusScriptViewer.Open(bare, Folder, BethesdaGame.Fallout4, link, Strings);

        Assert.Equal(PapyrusScriptOutcome.Opened, view.Outcome);
        Assert.Equal(@"Scripts\Fragments\Quests\QF_Example.pex from Fallout4 - Misc.ba2", view.Message);
        Assert.Equal(PapyrusScriptOutcome.NotFound, missed.Outcome);
    }

    [Fact]
    public void Fallout76_reads_the_client_copy_and_says_why_a_fragment_is_missing()
    {
        using var client = new MemoryGameFileSystem("SeventySix - MiscClient.ba2",
            (@"Scripts\Client\ExampleScript.pex", Fallout76Pex()));
        // Near miss: the same script outside Client\ is not where Fallout 76 is looked up.
        using var outside = new MemoryGameFileSystem("SeventySix - MiscClient.ba2", (ScriptPath, Fallout76Pex()));
        var link = new PapyrusScriptLink("ExampleScript", "Fragment_Stage_0100_Item_00");

        var view = PapyrusScriptViewer.Open(client, Folder, BethesdaGame.Fallout76, link, Strings);
        var missed = PapyrusScriptViewer.Open(outside, Folder, BethesdaGame.Fallout76, link, Strings);

        Assert.Equal(PapyrusScriptOutcome.FunctionMissing, view.Outcome);
        Assert.EndsWith("Fallout 76 installs client copies of its scripts, which leave most fragment functions out.",
            view.Message, StringComparison.Ordinal);
        Assert.StartsWith(@"Scripts\Client\ExampleScript.pex has no function Fragment_Stage_0100_Item_00",
            view.Message, StringComparison.Ordinal);
        Assert.Equal(PapyrusScriptOutcome.NotFound, missed.Outcome);
    }

    [Fact]
    public void Another_game_missing_a_function_gets_no_client_sentence()
    {
        // Control for the Fallout 76 sentence: the same missing function under Fallout 4.
        using var data = new MemoryGameFileSystem("Fallout4 - Misc.ba2", (ScriptPath, Fallout4Pex()));

        var view = PapyrusScriptViewer.Open(data, Folder, BethesdaGame.Fallout4,
            new PapyrusScriptLink("ExampleScript", "Fragment_Stage_0100_Item_00"), Strings);

        Assert.Equal(PapyrusScriptOutcome.FunctionMissing, view.Outcome);
        Assert.DoesNotContain("Fallout 76", view.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_PEX_the_parser_refuses_is_stated_with_its_reason()
    {
        // Starfield's PEX is game 4, which the parser refuses: a Fallout 4 fixture with its game word set to 4.
        var starfield = Fallout4Pex();
        starfield[6] = 4;
        starfield[7] = 0;
        using var refusedData = new MemoryGameFileSystem("Starfield - Misc.ba2", (ScriptPath, starfield));
        // Near miss: the unpatched bytes open.
        using var openedData = new MemoryGameFileSystem("Starfield - Misc.ba2", (ScriptPath, Fallout4Pex()));
        var link = new PapyrusScriptLink("ExampleScript", null);

        var refused = PapyrusScriptViewer.Open(refusedData, Folder, BethesdaGame.Starfield, link, Strings);
        var opened = PapyrusScriptViewer.Open(openedData, Folder, BethesdaGame.Starfield, link, Strings);

        Assert.Equal(PapyrusScriptOutcome.Refused, refused.Outcome);
        Assert.StartsWith(@"Scripts\ExampleScript.pex could not be decompiled: ", refused.Message,
            StringComparison.Ordinal);
        Assert.Contains("unsupported game identifier 4", refused.Message, StringComparison.Ordinal);
        Assert.Null(refused.FullSource);
        Assert.Equal(PapyrusScriptOutcome.Opened, opened.Outcome);
    }

    [Fact]
    public void A_game_without_papyrus_reads_nothing()
    {
        using var newVegas = new MemoryGameFileSystem("Data", (ScriptPath, SkyrimPex()));
        // Near miss: the same folder under Skyrim is read.
        using var skyrim = new MemoryGameFileSystem("Data", (ScriptPath, SkyrimPex()));
        var link = new PapyrusScriptLink("ExampleScript", null);

        var view = PapyrusScriptViewer.Open(newVegas, Folder, BethesdaGame.FalloutNewVegas, link, Strings);
        PapyrusScriptViewer.Open(skyrim, Folder, BethesdaGame.Skyrim, link, Strings);

        Assert.Equal(PapyrusScriptOutcome.NoLocation, view.Outcome);
        Assert.Equal("No script folder is known for ExampleScript in this game", view.Message);
        Assert.Equal(0, newVegas.Reads);
        Assert.Equal(1, skyrim.Reads);
    }

    [Fact]
    public void Bytes_that_are_no_PEX_are_refused()
    {
        var view = PapyrusScriptViewer.FromBytes(NotPex, ScriptPath, "Skyrim - Misc.bsa", null, Strings);

        Assert.Equal(PapyrusScriptOutcome.Refused, view.Outcome);
        Assert.Contains("invalid magic number", view.Message, StringComparison.Ordinal);
        Assert.Null(view.Listing);
    }

    [Fact]
    public void An_entry_that_fails_to_extract_is_stated()
    {
        var view = PapyrusScriptViewer.Unreadable(ScriptPath, "corrupt entry", null, Strings);

        Assert.Equal(PapyrusScriptOutcome.Unreadable, view.Outcome);
        Assert.Equal(@"Scripts\ExampleScript.pex could not be read: corrupt entry", view.Message);
        Assert.Null(view.FullSource);
    }

    [Fact]
    public void A_session_without_a_plugin_file_has_no_data_folder()
    {
        var link = new PapyrusScriptLink("QF_Example_0010FF8F", "Fragment_5");
        var missing = Path.Combine(Path.GetTempPath(), "bmt-papyrus-viewer-no-such-folder", "Skyrim.esm");

        var none = PapyrusScriptViewer.OpenForPlugin(null, BethesdaGame.Skyrim, link, Strings);
        var gone = PapyrusScriptViewer.OpenForPlugin(missing, BethesdaGame.Skyrim, link, Strings);

        Assert.Equal(PapyrusScriptOutcome.NoDataFolder, none.Outcome);
        Assert.Equal("The loaded file has no folder to read QF_Example_0010FF8F from", none.Message);
        Assert.Equal(PapyrusScriptOutcome.NoDataFolder, gone.Outcome);
    }

    private static byte[] SkyrimPex() => PexParserTests.BuildFixture(PexGameId.Skyrim, 1);

    private static byte[] Fallout4Pex() => PexParserTests.BuildFixture(PexGameId.Fallout4, 9);

    private static byte[] Fallout76Pex() => PexParserTests.BuildFixture(PexGameId.Fallout76, 15);
}
