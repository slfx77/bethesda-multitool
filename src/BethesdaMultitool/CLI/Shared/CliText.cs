using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Settings;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>Resolves authored CLI display text within one invocation, independently of machine output.</summary>
internal static class CliText
{
    private static readonly AsyncLocal<CliTextScope?> Current = new();
    private static readonly Lazy<IStringCatalog> English =
        new(() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")));

    /// <summary>Gets the current scope, retained across asynchronous command execution.</summary>
    internal static CliTextScope? Scope
    {
        get => Current.Value;
        set => Current.Value = value;
    }

    /// <summary>Gets the invocation's display snapshot, or deterministic English for direct command construction.</summary>
    internal static IStringCatalog Catalog => Scope?.Catalog ?? English.Value;

    /// <summary>Resolves a human-facing caption without translating command tokens or source values.</summary>
    /// <param name="key">The authored resource identifier.</param>
    /// <returns>The selected caption with English fallback.</returns>
    internal static string Get(string key) => Catalog.GetString(key);

    /// <summary>Formats a human-facing caption using the invocation's explicit display culture.</summary>
    /// <param name="key">The authored composite-format resource identifier.</param>
    /// <param name="arguments">Values inserted into the caption.</param>
    /// <returns>The formatted display caption.</returns>
    internal static string Format(string key, params object?[] arguments) => Catalog.Format(key, arguments);

    /// <summary>Temporarily supplies a display snapshot, restoring the previous scope on disposal.</summary>
    /// <param name="catalog">The catalog retained for this invocation.</param>
    /// <returns>The scope the invocation must dispose after all command work finishes.</returns>
    internal static CliTextScope Use(IStringCatalog catalog) => new(catalog);

    /// <summary>Reads the existing preference file once and owns its language for the complete CLI invocation.</summary>
    /// <returns>A scope independent of Windows UI and process culture.</returns>
    /// <remarks>Invalid or inaccessible preferences remain untouched and produce a stderr warning with English fallback.</remarks>
    internal static CliTextScope UsePreferences()
    {
        try
        {
            using var store = new PreferencesStore(SettingsLocation.ForApplication("BethesdaMultitool"));
            var preferences = store.LoadAsync().GetAwaiter().GetResult();
            var language = new DisplayLanguage(ApplicationStrings.Create, language: preferences.Language);
            return Use(language.Catalog);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            Console.Error.WriteLine(English.Value.Format("Cli_PreferencesLoadWarning", exception.Message));
            return Use(English.Value);
        }
    }
}
