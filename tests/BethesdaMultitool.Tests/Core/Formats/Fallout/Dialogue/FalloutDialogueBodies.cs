using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The dialogue calls as the compiler writes them, for the dialogue model's tests: written BIG-endian by
///     <see cref="FalloutScriptBody" />, the values in push order.
/// </summary>
internal static class FalloutDialogueBodies
{
    /// <summary>gsay_reply(1, message).</summary>
    public static FalloutScriptBody Reply(this FalloutScriptBody body, int message)
    {
        return body.Int(1).Int(message).Word(0x811E);
    }

    /// <summary>giq_option(iq, 1, message, target, 50): five values.</summary>
    public static FalloutScriptBody Option(this FalloutScriptBody body, int iq, int message, int target)
    {
        return body.Int(iq).Int(1).Int(message).Int(target).Int(50).Word(0x8121);
    }

    /// <summary>float_msg(object, message_str(1, 105), 2).</summary>
    public static FalloutScriptBody FloatMessage(this FalloutScriptBody body, Action<FalloutScriptBody> target)
    {
        target(body);
        return body.Int(1).Int(105).Word(0x8105).Int(2).Word(0x810A);
    }

    /// <summary>A call of lookup_string_proc(fetch_global(variable)) with no arguments; its result dropped.</summary>
    public static FalloutScriptBody RunTimeCall(this FalloutScriptBody body, int variable)
    {
        var label = "run-time " + variable + " " + body.Length;
        return body.Target(label).Word(0x800D).Int(0).Int(variable).Word(0x8012).Word(0x8028).Word(0x8005)
            .Label(label).Word(0x801A);
    }
}
