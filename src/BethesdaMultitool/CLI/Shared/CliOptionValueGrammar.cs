using System.CommandLine;
using System.CommandLine.Parsing;
using System.Runtime.CompilerServices;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>
///     Rejects a known option identifier taken as another option's value.
///     <para>
///         System.CommandLine 2.0 hands the token after an option that requires a value to that option even when the
///         token names another option of the command, and reports no error: <c>mesh dump x --purpose --native</c> parsed
///         cleanly and fell back to the default purpose, and <c>mesh package a b --source-snapshot --overwrite</c> wrote a
///         snapshot to a file named <c>--overwrite</c>. Every option that requires a value gets one validator that reports
///         such a token as a usage error. A value that only looks like an option (<c>-x.json</c>) is not an identifier of
///         the command and is still accepted.
///     </para>
/// </summary>
internal static class CliOptionValueGrammar
{
    private static readonly ConditionalWeakTable<Option, object> Applied = new();
    private static readonly object Marker = new();

    /// <summary>Adds the validator to every value-requiring option of a command and its subcommands, once per option.</summary>
    /// <param name="command">The command whose tree is covered; options already covered are left unchanged.</param>
    internal static void Apply(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        foreach (var option in command.Options)
        {
            Apply(option);
        }

        foreach (var subcommand in command.Subcommands)
        {
            Apply(subcommand);
        }
    }

    /// <summary>Whether an option requires a value and carries the validator.</summary>
    /// <param name="option">The option to inspect.</param>
    /// <returns>True when the option requires at least one value and was covered by <see cref="Apply(Command)" />.</returns>
    internal static bool IsApplied(Option option)
    {
        ArgumentNullException.ThrowIfNull(option);
        return Applied.TryGetValue(option, out _);
    }

    /// <summary>Whether an option takes the next token as its value regardless of what that token names.</summary>
    /// <param name="option">The option to inspect.</param>
    /// <returns>True when the option's arity requires at least one value.</returns>
    internal static bool RequiresValue(Option option)
    {
        ArgumentNullException.ThrowIfNull(option);
        return option.Arity.MinimumNumberOfValues > 0;
    }

    private static void Apply(Option option)
    {
        if (!RequiresValue(option) || !Applied.TryAdd(option, Marker))
        {
            return;
        }

        option.Validators.Add(Validate);
    }

    private static void Validate(OptionResult result)
    {
        foreach (var token in result.Tokens)
        {
            if (NamesAnOption(result, token.Value))
            {
                result.AddError($"Option '{result.Option.Name}' requires a value, but '{token.Value}' is an option.");
            }
        }
    }

    private static bool NamesAnOption(SymbolResult result, string value)
    {
        for (var parent = result.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is not CommandResult commandResult)
            {
                continue;
            }

            foreach (var option in commandResult.Command.Options)
            {
                if (string.Equals(option.Name, value, StringComparison.Ordinal) || option.Aliases.Contains(value))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
