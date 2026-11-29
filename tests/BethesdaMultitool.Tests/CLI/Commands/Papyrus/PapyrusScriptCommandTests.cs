using System.Globalization;
using BethesdaMultitool.CLI.Commands.Papyrus;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Tests.Core.Formats.Papyrus;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Papyrus;

/// <summary>
///     VMAD-PAPYRUS-LINK: <c>papyrus script &lt;plugin&gt; &lt;script&gt; [-f F] [--listing]</c> on a temporary Data
///     folder holding a one-record plugin (TES4 with HEDR 1.7, as SkyrimActorInspectorTests builds it; its file name
///     names the game) and the synthetic PEX of <see cref="PexParserTests.BuildFixture" /> at
///     <c>Scripts\ExampleScript.pex</c>. The stated line goes to standard error, the text to standard output.
/// </summary>
public sealed class PapyrusScriptCommandTests : IDisposable
{
    /// <summary>HEDR version 1.7, one record, next object 0x801 (a static field: CA1861).</summary>
    private static readonly byte[] Hedr = [0x9A, 0x99, 0xD9, 0x3F, 1, 0, 0, 0, 1, 8, 0, 0];

    /// <summary>The command's arguments in order (a static field: CA1861).</summary>
    private static readonly string[] ArgumentNames = ["plugin", "script"];

    private readonly string _data = Directory.CreateTempSubdirectory("bmt-papyrus-script-cli-").FullName;

    /// <summary>Creates the Data folder: the Skyrim plugin and the script.</summary>
    public PapyrusScriptCommandTests()
    {
        File.WriteAllBytes(Path.Combine(_data, "Skyrim.esm"), PluginHeader());
        Directory.CreateDirectory(Path.Combine(_data, "Scripts"));
        File.WriteAllBytes(Path.Combine(_data, "Scripts", "ExampleScript.pex"),
            PexParserTests.BuildFixture(PexGameId.Skyrim, 1));
    }

    private string Plugin => Path.Combine(_data, "Skyrim.esm");

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_data, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder left behind is not a test failure.
        }
    }

    /// <summary>
    ///     Registered under <c>papyrus</c> with its two arguments and two options; every description resolves from
    ///     Resources.resw. Near miss: a missing resw entry resolves to its own key.
    /// </summary>
    [Fact]
    public void The_command_is_registered_with_its_help()
    {
        var script = Assert.Single(PapyrusCommand.Create().Subcommands, command => command.Name == "script");

        Assert.Equal(ArgumentNames, script.Arguments.Select(argument => argument.Name));
        Assert.Contains(script.Options, option => option.Name == "--function" && option.Aliases.Contains("-f"));
        Assert.Contains(script.Options, option => option.Name == "--listing");
        Assert.Empty(script.Parse("Skyrim.esm QF_X -f Fragment_5 --listing").Errors);
        var descriptions = script.Options.Where(option => option.Name != "--help")
            .Select(option => option.Description).Append(script.Description)
            .Concat(script.Arguments.Select(argument => argument.Description)).ToArray();
        Assert.Equal(5, descriptions.Length);
        Assert.All(descriptions, description =>
        {
            Assert.False(string.IsNullOrWhiteSpace(description));
            Assert.DoesNotContain("Cli_PapyrusScriptCommand_", description, StringComparison.Ordinal);
        });
    }

    /// <summary>With -f, only the function is printed and the exit code is 0. Near miss: the whole source.</summary>
    [Fact]
    public void A_function_is_printed_alone()
    {
        var (exit, output, error) = Run(Plugin, "ExampleScript", "OnInit", false);

        Assert.Equal(0, exit);
        Assert.StartsWith("Event OnInit()", output, StringComparison.Ordinal);
        Assert.DoesNotContain("ScriptName", output, StringComparison.Ordinal);
        Assert.Equal(@"Scripts\ExampleScript.pex from " + Path.GetFileName(_data), error.Trim());
    }

    /// <summary>
    ///     A function the script lacks exits 1 with the stated line and the whole source. Near miss: exit 0, or
    ///     nothing printed.
    /// </summary>
    [Fact]
    public void A_missing_function_exits_1_with_the_whole_source()
    {
        var (exit, output, error) = Run(Plugin, "ExampleScript", "Fragment_9", false);

        Assert.Equal(1, exit);
        Assert.StartsWith("Error: ", error, StringComparison.Ordinal);
        Assert.Contains("has no function Fragment_9", error, StringComparison.Ordinal);
        Assert.Contains("ScriptName ExampleScript", output, StringComparison.Ordinal);
    }

    /// <summary>--listing prints the VM listing. Near miss: the source.</summary>
    [Fact]
    public void The_listing_replaces_the_source()
    {
        var (exit, output, _) = Run(Plugin, "ExampleScript", null, true);

        Assert.Equal(0, exit);
        Assert.Contains(".object ExampleScript", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Event OnInit()", output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The plugin's game decides: the same folder and script named from a New Vegas plugin exits 1 and prints no
    ///     text. Near miss: the Skyrim plugin beside it opens the script.
    /// </summary>
    [Fact]
    public void A_plugin_of_a_game_without_papyrus_opens_nothing()
    {
        var newVegas = Path.Combine(_data, "FalloutNV.esm");
        File.WriteAllBytes(newVegas, PluginHeader());

        var (exit, output, error) = Run(newVegas, "ExampleScript", null, false);
        var (skyrimExit, _, _) = Run(Plugin, "ExampleScript", null, false);

        Assert.Equal(1, exit);
        Assert.Empty(output);
        Assert.Contains("No script folder is known for ExampleScript", error, StringComparison.Ordinal);
        Assert.Equal(0, skyrimExit);
    }

    /// <summary>A plugin path that does not exist exits 1 and says so.</summary>
    [Fact]
    public void A_missing_plugin_exits_1()
    {
        var (exit, output, error) = Run(Path.Combine(_data, "Missing.esm"), "ExampleScript", null, false);

        Assert.Equal(1, exit);
        Assert.Empty(output);
        Assert.Contains("File not found: ", error, StringComparison.Ordinal);
    }

    private static (int Exit, string Output, string Error) Run(string plugin, string script, string? function,
        bool listing)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = PapyrusScriptCommand.Execute(plugin, script, function, listing, output, error);
        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>The TES4 record GameDetector reads: HEDR alone; the plugin's file name names its game.</summary>
    private static byte[] PluginHeader() => EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("TES4", 0, ("HEDR", Hedr));
}
