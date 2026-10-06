using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.CLI.Shared;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Pins System.CommandLine 2.0's habit of handing the next option to an option that requires a value, and the grammar
///     that turns that into a usage error across the whole CLI (CliOptionValueGrammar).
/// </summary>
public sealed class CliOptionValueGrammarTests
{
    /// <summary>
    ///     The control: with no grammar the library takes the following option as the value and reports nothing, which is
    ///     the silent fall-through the grammar exists to stop. If a library update changes this, this case says so.
    /// </summary>
    [Fact]
    public void WithoutTheGrammar_AFollowingOptionBecomesTheValueSilently()
    {
        var (root, value, flag) = CreateProbe();
        var parsed = root.Parse(["probe", "--value", "--flag"]);
        Assert.Empty(parsed.Errors);
        Assert.Equal("--flag", parsed.GetValue(value));
        Assert.False(parsed.GetValue(flag));
    }

    /// <summary>With the grammar the same tokens are one usage error naming both options.</summary>
    [Fact]
    public void WithTheGrammar_AFollowingOptionIsAUsageError()
    {
        var (root, _, _) = CreateProbe();
        CliOptionValueGrammar.Apply(root);
        var error = Assert.Single(root.Parse(["probe", "--value", "--flag"]).Errors);
        Assert.Contains("'--value' requires a value, but '--flag' is an option", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Ordinary values and values that merely start with a dash, but name no option, still parse.</summary>
    [Fact]
    public void WithTheGrammar_OrdinaryAndDashedValuesStillParse()
    {
        var (root, value, flag) = CreateProbe();
        CliOptionValueGrammar.Apply(root);
        var ordinary = root.Parse(["probe", "--value", "a.json", "--flag"]);
        Assert.Empty(ordinary.Errors);
        Assert.Equal("a.json", ordinary.GetValue(value));
        Assert.True(ordinary.GetValue(flag));
        var dashed = root.Parse(["probe", "--value", "-x.json"]);
        Assert.Empty(dashed.Errors);
        Assert.Equal("-x.json", dashed.GetValue(value));
    }

    /// <summary>Applying twice adds one validator, not two; an option that takes no value is never covered.</summary>
    [Fact]
    public void Apply_IsIdempotent_AndSkipsOptionsThatTakeNoValue()
    {
        var (root, value, flag) = CreateProbe();
        CliOptionValueGrammar.Apply(root);
        CliOptionValueGrammar.Apply(root);
        Assert.Single(root.Parse(["probe", "--value", "--flag"]).Errors);
        Assert.True(CliOptionValueGrammar.IsApplied(value));
        Assert.False(CliOptionValueGrammar.IsApplied(flag));
    }

    /// <summary>The process's real command tree covers every option that requires a value, outside mesh too.</summary>
    [Fact]
    public void TheRealCli_CoversEveryOptionThatRequiresAValue()
    {
        var covered = 0;
        foreach (var option in AllOptions(Program.CreateCliCommand()))
        {
            if (CliOptionValueGrammar.RequiresValue(option))
            {
                Assert.True(CliOptionValueGrammar.IsApplied(option), option.Name);
                covered++;
            }
            else
            {
                Assert.False(CliOptionValueGrammar.IsApplied(option), option.Name);
            }
        }

        Assert.True(covered > 0, "the CLI declares no option that requires a value");
    }

    /// <summary>
    ///     Each malformed command line used to parse cleanly and run with a swallowed option (exit 1 or a wrong default);
    ///     each is now a usage error. The audio case is outside the mesh family, so only the root-level application covers it.
    ///     MeshDumpPurposeTests and MeshPackageSourceSnapshotTests cover <c>--purpose</c> and <c>--source-snapshot</c>.
    /// </summary>
    /// <param name="commandLine">The command line after the executable name, space separated.</param>
    [Theory]
    [InlineData("mesh fidelity x.nif --format --json")]
    [InlineData("mesh convert x.nif o.glb --format glb --entry --overwrite")]
    [InlineData("audio decode x.voc -o --all")]
    public void TheRealCli_RejectsAnOptionSwallowedAsAValue(string commandLine)
    {
        var parsed = Program.CreateCliCommand().Parse(commandLine.Split(' '));
        Assert.Contains(parsed.Errors, error => error.Message.Contains("requires a value, but", StringComparison.Ordinal));
    }

    /// <summary>The mesh family maps those errors to its usage exit code, like every other mesh parse error.</summary>
    [Fact]
    public void Mesh_MapsTheGrammarErrorToTheUsageExitCode()
    {
        var parsed = Program.CreateCliCommand().Parse(["mesh", "fidelity", "x.nif", "--format", "--json"]);
        Assert.Equal(MeshCommand.UsageExitCode, MeshCommand.MapUsageExitCode(parsed, 1));
    }

    private static (RootCommand Root, Option<string> Value, Option<bool> Flag) CreateProbe()
    {
        var value = new Option<string>("--value") { Arity = ArgumentArity.ExactlyOne };
        var flag = new Option<bool>("--flag");
        var probe = new Command("probe");
        probe.Options.Add(value);
        probe.Options.Add(flag);
        var root = new RootCommand();
        root.Subcommands.Add(probe);
        return (root, value, flag);
    }

    private static IEnumerable<Option> AllOptions(Command command)
    {
        foreach (var option in command.Options)
        {
            yield return option;
        }

        foreach (var subcommand in command.Subcommands)
        {
            foreach (var option in AllOptions(subcommand))
            {
                yield return option;
            }
        }
    }
}
