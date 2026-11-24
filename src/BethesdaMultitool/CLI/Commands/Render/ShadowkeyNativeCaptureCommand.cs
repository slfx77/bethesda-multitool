using System.CommandLine;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>Registers a bounded native offscreen diagnostic route with explicit portable unavailability.</summary>
internal static class ShadowkeyNativeCaptureCommand
{
    /// <summary>Builds the command without opening inputs, creating outputs, or initializing a native device.</summary>
    /// <returns>The same syntax on portable and Windows builds; portable execution returns status two.</returns>
    internal static Command Create()
    {
        var command = new Command("capture-shadowkey-native",
            CliText.Get("Cli_ShadowkeyNativeCaptureCommand_Create_command_Help"));
        var pack = new Argument<string>("pack") { Description = CliText.Get("Cli_ShadowkeyNativeCaptureCommand_Create_pack_Help") };
        var output = new Option<string>("--output", "-o") { Required = true, Description = CliText.Get("Cli_ShadowkeyNativeCaptureCommand_Create_output_Help") };
        var slot = new Option<int>("--slot") { Required = true, Description = CliText.Get("Cli_ShadowkeyNativeCaptureCommand_Create_slot_Help") };
        var frame = new Option<int>("--frame") { DefaultValueFactory = _ => 0, Description = CliText.Get("Cli_ShadowkeyNativeCaptureCommand_Create_frame_Help") };
        var skin = new Option<int>("--skin") { DefaultValueFactory = _ => 0, Description = CliText.Get("Cli_ShadowkeyNativeCaptureCommand_Create_skin_Help") };
        command.Arguments.Add(pack);
        command.Options.Add(output);
        command.Options.Add(slot);
        command.Options.Add(frame);
        command.Options.Add(skin);
        command.SetAction((parsed, token) =>
        {
            try
            {
                var options = new ShadowkeyNativeCaptureOptions(parsed.GetValue(pack)!, parsed.GetValue(output)!,
                    parsed.GetValue(slot), parsed.GetValue(frame), parsed.GetValue(skin));
                if (WindowsNativeCapture.Backend is { } native)
                {
                    return native.ShadowkeyAsync(options, token);
                }

                _ = options;
                if (token.IsCancellationRequested) return Task.FromResult(3);
                Console.Error.WriteLine("Native Shadowkey capture is unavailable in this portable build; use the Windows GUI build.");
                return Task.FromResult(2);
            }
            catch (ArgumentException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return Task.FromResult(1);
            }
        });
        return command;
    }
}
