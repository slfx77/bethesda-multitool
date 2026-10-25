using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Exercises display scopes through the real command tree and invariant model-info JSON.</summary>
public sealed class CliHelpLocalizationTests
{
    /// <summary>Expands authored help while preserving syntax, JSON, culture and nested exception cleanup.</summary>
    [Fact]
    public async Task PseudoHelpPreservesCommandSyntaxAndJsonAndRestoresNestedScopes()
    {
        var priorCatalog = CliText.Catalog;
        var priorCulture = CultureInfo.CurrentCulture;
        var priorUiCulture = CultureInfo.CurrentUICulture;
        var english = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var pseudo = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"), pseudoLocalize: true);
        var directory = Directory.CreateTempSubdirectory("bmt-cli-localization-");
        try
        {
            var path = Path.Combine(directory.FullName, "model.nif");
            await File.WriteAllBytesAsync(path, NifModelTestSupport.SingleTriShape(
                new NifTestGeometryStreams
                {
                    Vertices = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
                    Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f]
                }, [0, 1, 2]), TestContext.Current.CancellationToken);

            var baseline = Describe(Program.CreateCliCommand());
            using var baselineJson = await ReadModelInfoAsync(path);
            using (CliText.Use(pseudo))
            {
                await Task.Yield();
                var command = Program.CreateCliCommand();
                var localized = Describe(command);
                Assert.Equal(baseline.Keys.Order(StringComparer.Ordinal), localized.Keys.Order(StringComparer.Ordinal));
                foreach (var (identity, original) in baseline)
                {
                    var current = localized[identity];
                    Assert.Equal(original.Syntax, current.Syntax);
                    if (!original.Authored || string.IsNullOrEmpty(original.Description))
                    {
                        continue;
                    }

                    Assert.NotEqual(original.Description, current.Description);
                    Assert.StartsWith("[", current.Description, StringComparison.Ordinal);
                    Assert.Contains(original.Description, current.Description, StringComparison.Ordinal);
                }

                using var help = new StringWriter(CultureInfo.InvariantCulture);
                using var error = new StringWriter(CultureInfo.InvariantCulture);
                var helpExit = await command.Parse(["assets", "--help"]).InvokeAsync(
                    new InvocationConfiguration { Output = help, Error = error }, TestContext.Current.CancellationToken);
                Assert.Equal(0, helpExit);
                Assert.Contains("~~~~", help.ToString(), StringComparison.Ordinal);
                Assert.Contains("--help", help.ToString(), StringComparison.Ordinal);
                Assert.Empty(error.ToString());
                Assert.Empty(command.Parse(["mesh", "info", path, "--json"]).Errors);
                Assert.True(Program.RequestsJsonOutput(["mesh", "info", path, "--json"]));

                Assert.Throws<InvalidOperationException>((Action)(() =>
                {
                    using var nested = CliText.Use(english);
                    Assert.Same(english, CliText.Catalog);
                    Assert.Equal("Error:", CliText.Get("Cli_Common_ErrorPrefix"));
                    throw new InvalidOperationException("Scope control.");
                }));
                Assert.Same(pseudo, CliText.Catalog);

                using var localizedJson = await ReadModelInfoAsync(path);
                Assert.Equal(JsonIdentity(baselineJson.RootElement), JsonIdentity(localizedJson.RootElement));
                Assert.Equal("multitool.mesh-info/1", localizedJson.RootElement.GetProperty("schema").GetString());
                Assert.Equal(3, localizedJson.RootElement.GetProperty("vertices").GetInt32());
                Assert.Same(priorCulture, CultureInfo.CurrentCulture);
                Assert.Same(priorUiCulture, CultureInfo.CurrentUICulture);
            }

            Assert.Same(priorCatalog, CliText.Catalog);
            Assert.Equal("Error:", CliText.Get("Cli_Common_ErrorPrefix"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Captures command names, aliases, arity and authored descriptions without invoking default factories.</summary>
    /// <param name="root">The actual application command tree.</param>
    /// <returns>Stable syntax and display metadata keyed by command path.</returns>
    private static Dictionary<string, (string? Description, string Syntax, bool Authored)> Describe(Command root)
    {
        var result = new Dictionary<string, (string? Description, string Syntax, bool Authored)>(StringComparer.Ordinal);
        DescribeCommand(root, "", result);
        return result;
    }

    /// <summary>Visits each registered symbol while distinguishing library-provided help and version options.</summary>
    /// <param name="command">The current command.</param>
    /// <param name="parent">The parent command path.</param>
    /// <param name="destination">The metadata collected for comparison.</param>
    private static void DescribeCommand(Command command, string parent,
        IDictionary<string, (string? Description, string Syntax, bool Authored)> destination)
    {
        var path = parent + "/" + command.Name;
        destination.Add(path, (command.Description, command.Name + ";" + string.Join('|', command.Aliases), true));
        foreach (var option in command.Options)
        {
            destination.Add(path + "/option:" + option.Name,
                (option.Description,
                    string.Join('|', option.Aliases) + ";" + option.Arity.MinimumNumberOfValues + ";" +
                    option.Arity.MaximumNumberOfValues + ";" + option.Required,
                    option.GetType().Name is not ("HelpOption" or "VersionOption")));
        }

        foreach (var argument in command.Arguments)
        {
            destination.Add(path + "/argument:" + argument.Name,
                (argument.Description, argument.Name + ";" + argument.Arity.MinimumNumberOfValues + ";" +
                    argument.Arity.MaximumNumberOfValues, true));
        }

        foreach (var child in command.Subcommands)
        {
            DescribeCommand(child, path, destination);
        }
    }

    /// <summary>Runs the existing model-info CLI implementation against a tiny original synthetic NIF.</summary>
    /// <param name="path">The same fixture path for both display scopes.</param>
    /// <returns>The parsed invariant JSON document.</returns>
    private static async Task<JsonDocument> ReadModelInfoAsync(string path)
    {
        using var output = new MemoryStream();
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var memory = new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
        var exit = await MeshCommand.ExecuteInfoAsync(path, null, "fnv", true, false, text, output, error,
            TestContext.Current.CancellationToken, memory);
        Assert.Equal(0, exit);
        Assert.Empty(error.ToString());
        return JsonDocument.Parse(output.ToArray());
    }

    /// <summary>Compares JSON fields and values; elapsed time and live memory measurements may differ between runs.</summary>
    /// <param name="value">The parsed command result.</param>
    /// <returns>The ordered schema and nonmeasurement value identity.</returns>
    private static string[] JsonIdentity(JsonElement value)
    {
        var result = new List<string>();
        AppendJsonIdentity(value, "$", result);
        return result.ToArray();
    }

    /// <summary>Recursively records machine field names and values without treating measurements as display text.</summary>
    /// <param name="value">The current JSON value.</param>
    /// <param name="path">Its exact property or array path.</param>
    /// <param name="destination">The collected identity entries.</param>
    private static void AppendJsonIdentity(JsonElement value, string path, ICollection<string> destination)
    {
        if (path == "$.memory.admissionWait")
        {
            Assert.Equal(JsonValueKind.String, value.ValueKind);
            Assert.True(TimeSpan.TryParseExact(value.GetString(), "c", CultureInfo.InvariantCulture,
                out var admissionWait));
            Assert.True(admissionWait >= TimeSpan.Zero);
        }

        var scalar = value.ValueKind switch
        {
            JsonValueKind.String when path != "$.memory.admissionWait" => ":" + value.GetString(),
            JsonValueKind.Number when path != "$.elapsedSeconds" && !path.StartsWith("$.memory.", StringComparison.Ordinal)
                => ":" + value.GetRawText(),
            _ => string.Empty
        };
        destination.Add(path + ":" + value.ValueKind + scalar);
        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in value.EnumerateObject())
            {
                AppendJsonIdentity(property.Value, path + "." + property.Name, destination);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                AppendJsonIdentity(item, path + "[" + index++ + "]", destination);
            }
        }
    }
}
